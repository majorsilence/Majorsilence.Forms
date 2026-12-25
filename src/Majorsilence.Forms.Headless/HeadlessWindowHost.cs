using System;
using System.Drawing;
using System.Threading.Tasks;
using Majorsilence.Forms.Backends;

namespace Majorsilence.Forms.Headless
{
    /// <summary>
    /// An <see cref="IWindowBackend"/> that "presents" by rendering the owning window into an
    /// offscreen SkiaSharp surface. Geometry/appearance are plain in-memory state; input and
    /// chrome operations are no-ops. Mirrors the structure a real (Uno/Avalonia) window host follows.
    /// </summary>
    internal sealed class HeadlessWindowHost : IWindowBackend, IPickedFileBackend, ISavedFileBackend, IMaximizedBoundsBackend, ITransparencyKeyBackend, IOverlayWindowBackend, IDesktopScalingBackend
    {
        private readonly WindowBase _owner;
        private Size _size = new (800, 600);
        private Point _location;

        public HeadlessWindowHost (WindowBase owner) => _owner = owner;

        // ── Geometry ──
        public Point Location { get => _location; set => _location = value; }
        // Clamped to the minimum and maximum, as a real window's size is: a size outside them never sticks.
        public Size Size { get => _size; set => _size = Clamp (value); }
        public Size ClientSize => _size;

        // Defaults to 1.0; set the MF_HEADLESS_SCALE env var to simulate a HiDPI display (e.g. "2").
        public double Scaling =>
            double.TryParse (Environment.GetEnvironmentVariable ("MF_HEADLESS_SCALE"), out var s) && s > 0 ? s : 1.0;

        // Test seam: the desktop's own factor, when it is not the display's. Null (the default) is a desktop
        // in device pixels, as on Windows and X11; 1 with MF_HEADLESS_SCALE=2 is a Retina display on macOS,
        // whose desktop -- window positions, PointToScreen, screen bounds -- is in points (#775). Read live, so
        // a test can move a shown window to a display of another scale.
        internal static double? DesktopScalingOverride { get; set; }

        public double DesktopScaling => DesktopScalingOverride is > 0 and var desktop ? desktop : Scaling;

        // ── Lifecycle ──
        // Rendering is on-demand (CapturePng), not on Show — Show only activates the window.
        // Tracked so a test can tell whether a form actually raised an OS window -- the whole question
        // behind Form.TopLevel.
        public bool IsShown { get; private set; }

        // How many times the backend was actually asked to show this window. One form must never raise
        // two window surfaces: input lands on one and painting goes to the other.
        /// <summary>The managed thread this host was constructed on. Test support: a window must be
        /// created on the backend's UI thread, and on macOS the process dies if it is not.</summary>
        public int CreatedOnThreadId { get; } = System.Environment.CurrentManagedThreadId;

        public int ShowCount { get; private set; }

        public void Show ()
        {
            IsShown = true;
            ShowCount++;
            _owner.OnBackendActivated ();
        }

        // The owner backend the last modal show was given, so a test can confirm the modal path
        // establishes an owner relationship (on the real backends that is the native WM_TRANSIENT_FOR
        // link that keeps a dialog stacked above its parent).
        public IWindowBackend? LastDialogOwner { get; private set; }

        public void ShowDialog (IWindowBackend? owner)
        {
            // Avalonia ("Cannot show window with non-visible owner") and WPF refuse an owner that is not on
            // screen, so a dialog owned by a hidden form must fail here too rather than pass unnoticed.
            if (owner is HeadlessWindowHost { IsShown: false })
                throw new InvalidOperationException ("Cannot show window with non-visible owner.");

            LastDialogOwner = owner;
            Show ();
        }

        public void Hide () => IsShown = false;

        public void Close ()
        {
            if (_owner.OnBackendClosing ())   // true == cancelled
                return;
            _owner.OnBackendClosed ();
        }

        // Deliberately raises the window, as the real platforms do: Activate orders a window on screen
        // even when it was never shown. Modelling that is what lets a test catch code activating a window
        // its form does not own -- which strands it, because the platform's later Hide then does nothing.
        public void Activate ()
        {
            IsShown = true;
            _owner.OnBackendActivated ();
        }

        /// <summary>Whether Show() also activates. Recorded so tests can assert on it.</summary>
        public bool ShowActivated { get; set; } = true;

        /// <summary>Whether this window stands in for a host that can let the pointer through (tests).</summary>
        internal bool SupportsPointerTransparency { get; set; } = true;

        /// <summary>Whether the pointer was asked to pass through this window (tests).</summary>
        internal bool IsPointerTransparent { get; private set; }

        public bool TrySetPointerTransparent () => IsPointerTransparent = SupportsPointerTransparency;

        // ── Appearance / behaviour ──
        public string Title { set { } }
        public bool Topmost { get; set; }
        public void SetSystemDecorations (bool useSystemDecorations) { }
        // The cursor the window last asked for: what a real window would be showing. Recorded so a test
        // can see the cursor plumbing (Cursor.Current, UseWaitCursor, a control's Cursor) reach the window.
        public CursorType Cursor { get; private set; } = CursorType.Arrow;

        public void SetCursor (CursorType cursor)
        {
            Cursor = cursor;
            CustomCursor = null;
            CustomCursorHotSpot = System.Drawing.Point.Empty;
        }

        // The image of a cursor loaded from .cur/.ico data while one is shown, else null; Cursor then reads
        // Arrow, what a backend without bitmap cursors would show.
        public Majorsilence.Forms.Drawing.Bitmap? CustomCursor { get; private set; }
        public System.Drawing.Point CustomCursorHotSpot { get; private set; }

        public void SetCustomCursor (Majorsilence.Forms.Drawing.Bitmap image, System.Drawing.Point hotSpot)
        {
            Cursor = CursorType.Arrow;
            CustomCursor = image;
            CustomCursorHotSpot = hotSpot;
        }

        /// <summary>Whether this window reports itself as a single-view (touch) host, so a test can exercise the phone-shaped paths.</summary>
        public bool IsSingleView { get; set; }

        /// <summary>Test seam: with <see cref="IsSingleView"/>, whether this window is an overlay rather than the root view.</summary>
        internal bool IsOverlay { get; set; }

        bool IOverlayWindowBackend.IsOverlay => IsOverlay;

        // Records the framework's most recent on-screen-keyboard request. Headless has no keyboard to
        // show; this exists so a test can assert SoftKeyboardObserver drove the seam correctly.
        public bool TextInputActive { get; private set; }
        public TextInputKind LastTextInputKind { get; private set; }
        public int TextInputActivationCount { get; private set; }
        public void SetTextInputActive (bool active, TextInputKind kind)
        {
            TextInputActive = active;
            LastTextInputKind = kind;
            if (active)
                TextInputActivationCount++;
        }
        public void SetIcon (byte[]? iconPng) { }
        public Size MinimumSize { set { _minimum = value; _size = Clamp (_size); } }
        public Size MaximumSize { set { _maximum = value; _size = Clamp (_size); } }

        private Size _minimum;
        private Size _maximum;

        // An empty bound (0 on an axis) does not constrain that axis.
        private Size Clamp (Size size)
        {
            var width = size.Width;
            var height = size.Height;

            if (_minimum.Width > 0) width = Math.Max (width, _minimum.Width);
            if (_minimum.Height > 0) height = Math.Max (height, _minimum.Height);
            if (_maximum.Width > 0) width = Math.Min (width, _maximum.Width);
            if (_maximum.Height > 0) height = Math.Min (height, _maximum.Height);

            return new Size (width, height);
        }
        public bool CanResize { get; set; } = true;
        public bool ShowInTaskbar { get; set; } = true;
        public double Opacity { get; set; } = 1.0;
        public FormWindowState WindowState { get; set; } = FormWindowState.Normal;
        public bool Enabled { get; set; } = true;

        // The maximize hint the window was last given (Form.MaximizedBounds). Headless has no window
        // manager to apply it; this exists so a test can assert the form handed it over.
        public Rectangle MaximizedBounds { get; private set; }
        public void SetMaximizedBounds (Rectangle bounds) => MaximizedBounds = bounds;

        // Form.TransparencyKey: nothing to make see-through, but the frame is keyed, so tests can see it.
        public bool ClearsKeyedPixels => true;
        public Color TransparencyKey { get; private set; }
        public void SetTransparencyKey (Color key) => TransparencyKey = key;

        // ── Coordinate conversion ──
        //
        // Client (0,0) is offset from the window's own origin by whatever chrome the platform draws
        // above/left of the client area -- a native title bar, typically. Headless has none by default,
        // so the two coincide and every existing measurement is unchanged; ChromeOffset lets a test
        // simulate a platform that does, which is the only way to catch code that treats a window's
        // Location as its client origin. Real windows differ by ~32px there, which is enough for a drag
        // overlay to hit-test its drop guides clean past where they were drawn.
        public static Size ChromeOffset { get; set; }

        // Logical client in, desktop pixels out -- what the real backends do (Avalonia's PointToScreen
        // returns a PixelPoint, the WinForms host scales by Scaling before asking Win32), and what
        // Control.PointToScreen assumes when it scales a child's offset by DesktopScaling. Unscaled, the
        // two disagreed at any scale but 1: form.PointToClient (child.PointToScreen (p)) doubled p.
        // In desktop units, as Avalonia's own PointToScreen is: points on macOS, device pixels elsewhere.
        public Point PointToClient (Point screen) =>
            new ((int) Math.Round ((screen.X - _location.X - ChromeOffset.Width) / DesktopScaling),
                 (int) Math.Round ((screen.Y - _location.Y - ChromeOffset.Height) / DesktopScaling));

        public Point PointToScreen (Point client) =>
            new ((int) Math.Round (client.X * DesktopScaling) + _location.X + ChromeOffset.Width,
                 (int) Math.Round (client.Y * DesktopScaling) + _location.Y + ChromeOffset.Height);

        // ── Drag (no chrome in headless) ──
        //
        // Counted rather than ignored: whether a caption drag actually moved the window is the whole
        // question when an application claims that gesture for itself.
        public static int MoveDragCount { get; set; }

        public void BeginMoveDrag () => MoveDragCount++;
        public void BeginResizeDrag (WindowEdge edge) { }

        // ── Rendering ── (headless renders on demand via Render(), so there is nothing to schedule)

        /// <summary>How many times the window has been asked to repaint. Nothing headless acts on an
        /// invalidate, but whether one arrives at all is observable behaviour worth asserting: the
        /// core marshals repaints to the UI thread, and a repaint posted with no message loop to drain
        /// it never happens. Same shape as <see cref="MoveDragCount"/>.</summary>
        public int InvalidateCount { get; private set; }

        public void Invalidate () => InvalidateCount++;

        /// <summary>How many times <c>Control.Update</c>/<c>Refresh</c> asked for the painted frame to be
        /// presented before returning. There is no screen to put it on; the request is what a test asserts.</summary>
        public int PresentNowCount { get; private set; }

        public void PresentNow () => PresentNowCount++;

        // ── Pickers (unavailable headless) ──
        public Task<string[]> ShowOpenFileDialog (OpenFileRequest request)
            => Task.FromResult (HeadlessRenderer.OpenFileResponse?.Invoke (request) ?? Array.Empty<string> ());

        public Task<PickedFile[]> ShowOpenFilePicker (OpenFileRequest request)
            => HeadlessRenderer.OpenFilePickResponse is { } respond
                ? Task.FromResult (respond (request) ?? Array.Empty<PickedFile> ())
                : Task.FromResult ((HeadlessRenderer.OpenFileResponse?.Invoke (request) ?? Array.Empty<string> ()).Select (PickedFile.FromPath).ToArray ());

        public Task<string?> ShowSaveFileDialog (SaveFileRequest request)
            => Task.FromResult (HeadlessRenderer.SaveFileResponse?.Invoke (request));

        public Task<SavedFile?> ShowSaveFilePicker (SaveFileRequest request)
            => HeadlessRenderer.SaveFilePickResponse is { } respond
                ? Task.FromResult (respond (request))
                : Task.FromResult (HeadlessRenderer.SaveFileResponse?.Invoke (request) is { } path ? SavedFile.FromPath (path) : null);
        public Task<string?> ShowOpenFolderDialog (FolderDialogRequest request)
            => Task.FromResult (HeadlessRenderer.OpenFolderResponse?.Invoke (request));

        /// <summary>Renders the current frame into a fresh offscreen buffer (BGRA, premultiplied) and returns it.</summary>
        internal Majorsilence.Forms.Drawing.Rendering.RenderBuffer Render ()
        {
            var scaling = Scaling;
            var physW = Math.Max (1, (int) (_size.Width * scaling));
            var physH = Math.Max (1, (int) (_size.Height * scaling));

            var buffer = new Majorsilence.Forms.Drawing.Rendering.RenderBuffer (physW, physH, Majorsilence.Forms.Drawing.Rendering.RenderPixelFormat.Bgra8888);

            using (var paint = buffer.Open (subpixelText: false))
                _owner.RenderFrame (paint.Render, physW, physH, scaling);

            return buffer;
        }

        /// <summary>Renders the current frame and encodes it as PNG bytes.</summary>
        internal byte[] CapturePng ()
        {
            using var buffer = Render ();
            return buffer.EncodePng ();
        }
    }
}
