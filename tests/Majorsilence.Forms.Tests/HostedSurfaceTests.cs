using System;
using System.Drawing;
using System.Threading.Tasks;
using Majorsilence.Forms.Backends;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests;

/// <summary>
/// Verifies that <see cref="HostedSurface"/> — the embeddable root used by the Avalonia and Uno
/// presenters — renders its content and routes input through the standard pipeline when bound to an
/// arbitrary <see cref="IWindowBackend"/> supplied by a host toolkit.
/// </summary>
public class HostedSurfaceTests
{
    // A minimal stand-in for a host toolkit's presenter (Avalonia/Uno). Geometry is fixed; everything
    // else is a no-op, mirroring what an embedding control provides over the IWindowBackend seam.
    // Also records native-overlay calls to verify the NativeControlHost airspace seam.
    internal sealed class FakeHostBackend : IWindowBackend, INativeControlHostBackend
    {
        public Size ClientSizeValue = new (200, 100);

        public int Attaches;
        public int Detaches;
        public object? LastAttached;
        public Rectangle LastBounds;
        public Rectangle LastClip;
        public bool LastVisible;

        public void AttachNativeControl (NativeControlHost host, object nativeControl)
        {
            Attaches++;
            LastAttached = nativeControl;
        }

        public void UpdateNativeControl (NativeControlHost host, Rectangle logicalBounds, Rectangle clipBounds, bool visible)
        {
            LastBounds = logicalBounds;
            LastClip = clipBounds;
            LastVisible = visible;
        }

        public void DetachNativeControl (NativeControlHost host) => Detaches++;

        public Point Location { get; set; }
        public Size Size { get; set; } = new (200, 100);
        public Size ClientSize => ClientSizeValue;
        public double Scaling => 1.0;

        public void Show () { }
        public void ShowDialog (IWindowBackend? owner) { }
        public void Hide () { }
        public void Close () { }
        public void Activate () { }

        public bool ShowActivated { get; set; } = true;

        public string Title { set { } }
        public bool Topmost { get; set; }
        public void SetSystemDecorations (bool useSystemDecorations) { }
        public void SetCursor (CursorType cursor) { }
        public void SetIcon (byte[]? iconPng) { }
        public Size MinimumSize { set { } }
        public Size MaximumSize { set { } }
        public bool CanResize { get; set; }
        public bool ShowInTaskbar { get; set; }
        public double Opacity { get; set; } = 1.0;
        public FormWindowState WindowState { get; set; } = FormWindowState.Normal;
        public bool Enabled { get; set; } = true;

        public Point PointToClient (Point screen) => screen;
        public Point PointToScreen (Point client) => client;
        public void BeginMoveDrag () { }
        public void BeginResizeDrag (WindowEdge edge) { }

        // Emulates a backend (e.g. Uno) that repaints synchronously when invalidated. When enabled, each
        // Invalidate() immediately renders the target surface and samples one pixel's luma — so a theme
        // change that repaints mid-broadcast (before ControlStyle caches refresh) would be caught.
        public HostedSurface? RenderTarget;
        public bool SyncRenderOnInvalidate;
        public Point SamplePoint;
        public byte SampledLuma;
        private bool _rendering;

        public int Invalidates;

        public void Invalidate ()
        {
            Invalidates++;

            if (!SyncRenderOnInvalidate || RenderTarget is null || _rendering)
                return;

            _rendering = true;
            try {
                using var sk = SKSurface.Create (new SKImageInfo (ClientSizeValue.Width, ClientSizeValue.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
                sk.Canvas.Clear (SKColors.Transparent);
                RenderTarget.RenderFrame (new Majorsilence.Forms.Drawing.Rendering.RenderCanvas (sk.Canvas), ClientSizeValue.Width, ClientSizeValue.Height, 1.0);
                sk.Canvas.Flush ();
                using var img = sk.Snapshot ();
                using var px = img.PeekPixels ();
                var c = px.GetPixelColor (SamplePoint.X, SamplePoint.Y);
                SampledLuma = (byte) ((c.Red + c.Green + c.Blue) / 3);
            } finally {
                _rendering = false;
            }
        }

        public Task<string[]> ShowOpenFileDialog (OpenFileRequest request) => Task.FromResult (Array.Empty<string> ());
        public Task<string?> ShowSaveFileDialog (SaveFileRequest request) => Task.FromResult<string?> (null);
        public Task<string?> ShowOpenFolderDialog (FolderDialogRequest request) => Task.FromResult<string?> (null);
    }

    private static byte[] RenderToPng (HostedSurface surface, int w, int h)
    {
        using var sk = SKSurface.Create (new SKImageInfo (w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        sk.Canvas.Clear (SKColors.Transparent);
        surface.RenderFrame (new Majorsilence.Forms.Drawing.Rendering.RenderCanvas (sk.Canvas), w, h, 1.0);
        sk.Canvas.Flush ();
        using var img = sk.Snapshot ();
        using var data = img.Encode (SKEncodedImageFormat.Png, 100);
        return data.ToArray ();
    }

    private static int NonTransparentPixelCount (HostedSurface surface, int w, int h)
    {
        using var sk = SKSurface.Create (new SKImageInfo (w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        sk.Canvas.Clear (SKColors.Transparent);
        surface.RenderFrame (new Majorsilence.Forms.Drawing.Rendering.RenderCanvas (sk.Canvas), w, h, 1.0);
        sk.Canvas.Flush ();
        using var img = sk.Snapshot ();
        using var pixmap = img.PeekPixels ();

        var count = 0;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (pixmap.GetPixelColor (x, y).Alpha != 0)
                    count++;
        return count;
    }

    [Fact]
    public void Renders_Content ()
    {
        using var surface = new HostedSurface (new FakeHostBackend ());
        var button = new Button { Text = "Embedded" };
        surface.Content = button;

        // A docked-fill button paints its background + text, so the embedded scene is non-empty.
        var painted = NonTransparentPixelCount (surface, 200, 100);
        Assert.True (painted > 0, "Hosted content should paint visible pixels.");
    }

    [Fact]
    public void Empty_Surface_Is_Transparent ()
    {
        // With no content and the default transparent background, nothing should be painted — the host's
        // own background shows through.
        using var surface = new HostedSurface (new FakeHostBackend ());

        var painted = NonTransparentPixelCount (surface, 200, 100);
        Assert.Equal (0, painted);
    }

    [Fact]
    public void HostedSurface_Rule_Makes_It_Opaque ()
    {
        // #100: the selector's promise -- a background-color rule replaces the transparent default.
        Theme.LoadFromCss ("HostedSurface { background-color: #ff00ff; }");
        try {
            using var surface = new HostedSurface (new FakeHostBackend ());

            using var sk = SKSurface.Create (new SKImageInfo (200, 100, SKColorType.Bgra8888, SKAlphaType.Premul));
            sk.Canvas.Clear (SKColors.Transparent);
            surface.RenderFrame (new Majorsilence.Forms.Drawing.Rendering.RenderCanvas (sk.Canvas), 200, 100, 1.0);
            sk.Canvas.Flush ();
            using var img = sk.Snapshot ();
            using var pixmap = img.PeekPixels ();

            var magenta = 0;
            for (var y = 0; y < 100; y++)
                for (var x = 0; x < 200; x++)
                    if (pixmap.GetPixelColor (x, y) == new SKColor (255, 0, 255))
                        magenta++;

            Assert.True (magenta > 200 * 100 * 9 / 10, $"the rule's background should fill the surface; {magenta} of 20000 pixels are magenta");
        } finally {
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }
    }

    [Fact]
    public void Routes_Click_To_Content ()
    {
        using var surface = new HostedSurface (new FakeHostBackend ());
        var clicked = false;
        var button = new Button { Text = "Click" };
        button.Click += (_, _) => clicked = true;
        surface.Content = button;

        // Lay the scene out (RenderFrame performs layout so the docked button gets its bounds).
        _ = RenderToPng (surface, 200, 100);

        // Drive the neutral input path the presenters use (physical == logical at scale 1).
        surface.HandlePointerPressed (MouseButtons.Left, 100, 50, Keys.None);
        surface.HandlePointerReleased (MouseButtons.Left, 100, 50, Keys.None);

        Assert.True (clicked, "A click on the embedded surface should reach the hosted control.");
    }

    [Fact]
    public void NativeControlHost_Attaches_And_Positions ()
    {
        var backend = new FakeHostBackend ();
        using var surface = new HostedSurface (backend);

        var panel = new Panel ();
        var nativeObject = new object ();
        var nativeHost = new NativeControlHost {
            Left = 30, Top = 40, Width = 120, Height = 50,
            NativeControl = nativeObject
        };
        panel.Controls.Add (nativeHost);
        surface.Content = panel;

        // A paint pass triggers the host's lazy attach + position sync through the backend seam.
        _ = RenderToPng (surface, 200, 100);

        Assert.Equal (1, backend.Attaches);
        Assert.Same (nativeObject, backend.LastAttached);
        Assert.True (backend.LastVisible);
        Assert.Equal (new Rectangle (30, 40, 120, 50), backend.LastBounds);
        // Fully visible (fits in the panel viewport) → clip equals bounds.
        Assert.Equal (backend.LastBounds, backend.LastClip);

        // Clearing the native control detaches it from the overlay.
        nativeHost.NativeControl = null;
        Assert.Equal (1, backend.Detaches);
    }

    private static byte LumaAt (HostedSurface surface, int w, int h, int x, int y)
    {
        using var sk = SKSurface.Create (new SKImageInfo (w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        sk.Canvas.Clear (SKColors.Transparent);
        surface.RenderFrame (new Majorsilence.Forms.Drawing.Rendering.RenderCanvas (sk.Canvas), w, h, 1.0);
        sk.Canvas.Flush ();
        using var img = sk.Snapshot ();
        using var pixmap = img.PeekPixels ();
        var c = pixmap.GetPixelColor (x, y);
        return (byte) ((c.Red + c.Green + c.Blue) / 3);
    }

    [Fact]
    public void ThemeChange_Actually_Recolors_Embedded_Render ()
    {
        using var surface = new HostedSurface (new FakeHostBackend ());
        surface.Content = new Panel ();   // fills the surface; paints Theme.ControlMidColor

        try {
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
            var light = LumaAt (surface, 200, 100, 150, 50);

            Theme.SetBuiltInTheme (BuiltInTheme.Dark);
            var dark = LumaAt (surface, 200, 100, 150, 50);

            // The embedded panel must actually re-render darker after the host switches to a dark theme.
            Assert.True (light > dark + 40, $"Embedded render should darken on dark theme (light={light}, dark={dark}).");
        } finally {
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }
    }

    [Fact]
    public void ThemeChange_With_Synchronous_Repaint_Uses_Fresh_Colors ()
    {
        // Reproduces the Uno failure: a backend that repaints synchronously on Invalidate must still see
        // refreshed ControlStyle colors (e.g. a TextBox's cached ControlLowColor) — i.e. embedded surfaces
        // must be notified AFTER the Theme.ThemeChanged broadcast, not during it.
        var backend = new FakeHostBackend { SamplePoint = new Point (60, 20) };
        using var surface = new HostedSurface (backend);
        backend.RenderTarget = surface;

        var panel = new Panel ();
        panel.Controls.Add (new TextBox { Left = 10, Top = 10, Width = 120, Height = 28 });
        surface.Content = panel;

        _ = RenderToPng (surface, 200, 100);
        backend.SyncRenderOnInvalidate = true;

        try {
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
            var light = backend.SampledLuma;

            Theme.SetBuiltInTheme (BuiltInTheme.Dark);
            var dark = backend.SampledLuma;

            Assert.True (light > dark + 40, $"TextBox should recolor on synchronous repaint (light={light}, dark={dark}).");
        } finally {
            backend.SyncRenderOnInvalidate = false;
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }
    }

    [Fact]
    public void TextBox_Text_Recolors_On_Theme_Change_Without_Edit ()
    {
        using var surface = new HostedSurface (new FakeHostBackend ());
        var tb = new TextBox { Text = "hello", Left = 5, Top = 5, Width = 120, Height = 28 };
        var panel = new Panel ();
        panel.Controls.Add (tb);
        surface.Content = panel;

        _ = RenderToPng (surface, 200, 100);   // builds the cached text layout (colour baked in)
        var before = tb.document.GetTextBlock ();

        try {
            // A theme change must drop the cached layout so the text repaints in the new colour without
            // requiring the user to focus or edit the field first.
            Theme.SetBuiltInTheme (BuiltInTheme.Dark);
            var after = tb.document.GetTextBlock ();
            Assert.NotSame (before, after);
        } finally {
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }
    }

    [Fact]
    public void ThemeChange_Repaints_Nested_Embedded_Controls ()
    {
        using var surface = new HostedSurface (new FakeHostBackend ());

        var panel = new Panel ();
        var nested = new Label { Text = "nested", Left = 5, Top = 5, Width = 80, Height = 20 };
        panel.Controls.Add (nested);
        surface.Content = panel;

        // Paint once to clear the initial dirty state.
        _ = RenderToPng (surface, 200, 100);
        Assert.False (nested.NeedsPaint);

        try {
            // A host-driven theme change must reach the embedded surface (not in Application.OpenForms)
            // and recurse into nested controls so they repaint with the new colors.
            Theme.SetBuiltInTheme (BuiltInTheme.Dark);
            Assert.True (nested.NeedsPaint, "Nested embedded control should be marked for repaint on theme change.");
        } finally {
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }
    }

    [Fact]
    public void NativeControlHost_Clips_To_Ancestor_Viewport ()
    {
        var backend = new FakeHostBackend ();
        using var surface = new HostedSurface (backend);

        var outer = new Panel ();
        surface.Content = outer;

        // A small inner container whose viewport is smaller than the host placed inside it.
        var inner = new Panel { Left = 10, Top = 10, Width = 100, Height = 60 };
        outer.Controls.Add (inner);

        var nativeHost = new NativeControlHost {
            Left = 0, Top = 0, Width = 200, Height = 200,
            NativeControl = new object ()
        };
        inner.Controls.Add (nativeHost);

        _ = RenderToPng (surface, 300, 200);

        // Host occupies (10,10,200,200) in form coords but is clipped to the inner panel's viewport.
        Assert.Equal (new Rectangle (10, 10, 200, 200), backend.LastBounds);
        Assert.Equal (new Rectangle (10, 10, 100, 60), backend.LastClip);
        Assert.NotEqual (backend.LastBounds, backend.LastClip);
        Assert.True (backend.LastVisible);
    }

    [Fact]
    public void A_Hidden_Child_Does_Not_Leave_The_Tree_Permanently_Dirty ()
    {
        using var surface = new HostedSurface (new FakeHostBackend ());

        var panel = new Panel ();
        var shown = new Label { Text = "shown", Left = 5, Top = 5, Width = 80, Height = 20 };
        var hidden = new Label { Text = "hidden", Left = 5, Top = 30, Width = 80, Height = 20, Visible = false };
        panel.Controls.Add (shown);
        panel.Controls.Add (hidden);
        surface.Content = panel;

        _ = RenderToPng (surface, 200, 100);

        // PaintChildren skips hidden controls, so the hidden label's own dirty flag is never cleared.
        // If it still counted as needing paint the backend's 16ms render timer would repaint the whole
        // window on every tick forever -- every form carries hidden implicit children (scrollbars, size
        // grip, title bar), so this pinned the CPU of every app at idle.
        Assert.False (panel.NeedsPaint, "a hidden child must not leave the tree permanently dirty");

        // Showing it again has to bring it back into the paint pass.
        hidden.Visible = true;
        Assert.True (panel.NeedsPaint, "showing a hidden child must mark the tree for repaint");
    }

    [Fact]
    public void CapturePng_renders_a_window_on_a_backend_other_than_Headless ()
    {
        var backend = new FakeHostBackend ();
        using var surface = new HostedSurface (backend);
        surface.Content = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb (255, 0, 0) };

        // The gap this closes: the headless renderer refuses a window it does not host.
        Assert.False (Majorsilence.Forms.Headless.HeadlessRenderer.IsHosted (surface));
        Assert.Throws<InvalidOperationException> (() => Majorsilence.Forms.Headless.HeadlessRenderer.CapturePng (surface));

        var before = backend.Invalidates;
        var png = surface.CapturePng ();

        using var bitmap = SKBitmap.Decode (png);
        Assert.Equal (backend.ClientSize.Width, bitmap.Width);
        Assert.Equal (backend.ClientSize.Height, bitmap.Height);
        Assert.Equal (new SKColor (255, 0, 0), bitmap.GetPixel (100, 50));

        // Painting for the capture clears the dirty flags a host frame loop checks, so it must ask the
        // host for a frame, or the screen would miss a change made just before the screenshot.
        Assert.True (backend.Invalidates > before);
    }
}
