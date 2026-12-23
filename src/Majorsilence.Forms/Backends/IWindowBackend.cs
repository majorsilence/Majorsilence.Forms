using System.Drawing;

namespace Majorsilence.Forms.Backends
{
    /// <summary>
    /// Per-window abstraction provided by an <see cref="IPlatformBackend"/>. Owns the native window
    /// (geometry, lifecycle, decorations, present surface). This is the "pull" side — the operations
    /// <see cref="WindowBase"/> invokes on its window.
    ///
    /// The "push" side (native input → Majorsilence.Forms, and paint requests) is delivered by the backend
    /// calling the owning window's neutral methods directly: <c>WindowBase.HandlePointerPressed/…</c>,
    /// <c>HandleKeyDown/…</c>, <c>HandleTextInput</c>, <c>RenderFrame</c> and the <c>OnBackend…</c>
    /// lifecycle callbacks — none of which expose any platform types. So no events live on this seam.
    /// </summary>
    public interface IWindowBackend
    {
        // ── Geometry ─────────────────────────────────────────────────────────────
        /// <summary>Gets or sets the window's top-left position, in screen pixels.</summary>
        Point Location { get; set; }
        /// <summary>Gets or sets the window's size, in logical pixels.</summary>
        Size Size { get; set; }
        /// <summary>Gets the client size, in logical pixels.</summary>
        Size ClientSize { get; }
        /// <summary>Gets the device scale factor (e.g. 2.0 on Retina).</summary>
        double Scaling { get; }

        // ── Lifecycle ────────────────────────────────────────────────────────────
        /// <summary>Shows the window.</summary>
        void Show ();
        /// <summary>Shows the window modally over the given parent backend, blocking until closed.</summary>
        void ShowDialog (IWindowBackend? owner);
        /// <summary>Hides the window without destroying it.</summary>
        void Hide ();
        /// <summary>Closes (destroys) the window.</summary>
        void Close ();
        /// <summary>Brings the window to the front and activates it.</summary>
        void Activate ();
        /// <summary>
        /// Gets or sets whether <see cref="Show"/> also activates the window. Set false for an overlay
        /// that must appear without taking focus from the window the user is working in — a drag
        /// preview, a translucent highlight, a notification. Must be set before <see cref="Show"/>.
        /// </summary>
        bool ShowActivated { get; set; }

        // ── Appearance / behaviour ───────────────────────────────────────────────
        /// <summary>Sets the window title.</summary>
        string Title { set; }
        /// <summary>Gets or sets whether the window is always on top.</summary>
        bool Topmost { get; set; }
        /// <summary>Switches between native (system) decorations and borderless self-drawn chrome.</summary>
        void SetSystemDecorations (bool useSystemDecorations);
        /// <summary>Sets the mouse cursor (a backend-neutral <see cref="CursorType"/>), or the default when null.</summary>
        void SetCursor (CursorType cursor);
        /// <summary>
        /// Sets the mouse cursor to an image loaded from .cur/.ico data (<c>new Cursor (stream)</c>), with the
        /// pixel within it that tracks the pointer. The same <paramref name="image"/> instance comes back each
        /// time the same cursor is shown, so a backend can cache the native cursor it builds against it; the
        /// image must not be modified or disposed. A backend with no bitmap cursor shows the arrow.
        /// </summary>
#if NETSTANDARD2_0
        void SetCustomCursor (Majorsilence.Forms.Drawing.Bitmap image, Point hotSpot);
#else
        void SetCustomCursor (Majorsilence.Forms.Drawing.Bitmap image, Point hotSpot) => SetCursor (CursorType.Arrow);
#endif
        /// <summary>Sets the window icon from PNG bytes, or clears it when null.</summary>
        void SetIcon (byte[]? iconPng);
        /// <summary>Sets the minimum window size in logical pixels (empty = no minimum).</summary>
        Size MinimumSize { set; }
        /// <summary>Sets the maximum window size in logical pixels (empty = no maximum).</summary>
        Size MaximumSize { set; }
        /// <summary>Gets or sets whether the window can be resized by the user.</summary>
        bool CanResize { get; set; }
        /// <summary>Gets or sets whether the window appears in the taskbar.</summary>
        bool ShowInTaskbar { get; set; }
        /// <summary>Gets or sets the window opacity (0..1).</summary>
        double Opacity { get; set; }
        /// <summary>Gets or sets the window state (normal/minimized/maximized).</summary>
        FormWindowState WindowState { get; set; }
        /// <summary>Gets or sets whether the window accepts input (used to disable a modal dialog's parent).</summary>
        bool Enabled { get; set; }

        // ── Native interop / accessibility ───────────────────────────────────────
        /// <summary>
        /// Gets the native OS window handle (HWND on Windows), or <see cref="System.IntPtr.Zero"/> when the
        /// backend has none or it is unavailable. Used by platform accessibility bridges (e.g. the Windows
        /// UI Automation bridge) to attach to the host window. Backend-neutral callers must treat
        /// <see cref="System.IntPtr.Zero"/> as "unsupported" and no-op. Defaults to Zero so backends that
        /// can't expose a handle (headless) need not implement it.
        /// </summary>
#if NETSTANDARD2_0
        // Default interface members aren't supported on the netstandard2.0 runtime (.NET Framework
        // consumers). The net48 rows of Majorsilence.Forms.WinForms and Majorsilence.Forms.Wpf consume
        // that core build, and both implement these five members explicitly (as would any other
        // downlevel backend); the Avalonia/Uno/Headless backends are net8.0+ only and get the defaults.
        System.IntPtr TryGetPlatformHandle ();
#else
        System.IntPtr TryGetPlatformHandle () => System.IntPtr.Zero;
#endif

        /// <summary>
        /// Lets the pointer through this window to whatever is beneath it, as a native tool tip does
        /// (upstream's TTF_TRANSPARENT). Returns whether the host can; false leaves the window taking
        /// the pointer, and the caller keeps it out from under the cursor.
        /// </summary>
#if NETSTANDARD2_0
        bool TrySetPointerTransparent ();
#else
        bool TrySetPointerTransparent () => false;
#endif

        // ── Coordinate conversion ────────────────────────────────────────────────
        /// <summary>Converts a screen point to client coordinates.</summary>
        Point PointToClient (Point screen);
        /// <summary>Converts a client point to screen coordinates.</summary>
        Point PointToScreen (Point client);

        // ── Drag operations (custom chrome) ──────────────────────────────────────
        /// <summary>Begins an interactive window move drag.</summary>
        void BeginMoveDrag ();
        /// <summary>Begins an interactive window resize drag from the given edge.</summary>
        void BeginResizeDrag (WindowEdge edge);

        /// <summary>
        /// Declares the window's draggable caption (title-bar) regions in logical, window-relative
        /// pixels — the declarative alternative to <see cref="BeginMoveDrag"/> for backends that can't
        /// start a drag from code (e.g. WinUI/Uno: the OS handles dragging and Snap Layouts over these
        /// regions). An empty list clears them. Backends that use the interactive
        /// <see cref="BeginMoveDrag"/> path ignore this. Re-declared by the Form on layout/resize.
        /// </summary>
#if NETSTANDARD2_0
        void SetCaptionRegions (System.Collections.Generic.IReadOnlyList<Rectangle> captionRects);
#else
        void SetCaptionRegions (System.Collections.Generic.IReadOnlyList<Rectangle> captionRects) { }
#endif

        /// <summary>
        /// Declares that the window is SHAPED — clipped to a <see cref="Majorsilence.Forms.Drawing.Region"/>
        /// — so the backend must stop filling the window with an opaque backdrop and let whatever the
        /// scene does not paint show through. Cleared when the region is removed.
        /// </summary>
#if NETSTANDARD2_0
        void SetShaped (bool shaped);
#else
        void SetShaped (bool shaped) { }
#endif

        /// <summary>
        /// Notifies the backend that text editing has started or stopped in the window — a
        /// <see cref="Majorsilence.Forms.TextBoxBase"/> gained or lost focus. Single-view backends
        /// (browser / Android / iOS) use this to raise or dismiss the platform's on-screen keyboard and
        /// to pick a keyboard layout from <paramref name="kind"/>. Default no-op: a desktop backend has a
        /// hardware keyboard and nothing to show.
        /// </summary>
#if NETSTANDARD2_0
        void SetTextInputActive (bool active, TextInputKind kind);
#else
        void SetTextInputActive (bool active, TextInputKind kind) { }
#endif

        /// <summary>
        /// On platforms with a native title bar (macOS), extends the client/content area up into the
        /// title bar so the application can paint into it while the OS keeps drawing the native caption
        /// buttons (traffic lights), rounded corners and window shadow — Avalonia 12's
        /// WindowDecorations.Full + ExtendClientAreaToDecorationsHint. <paramref name="titleBarHeight"/>
        /// is the logical height of the title-bar strip to reserve (0 = system default). No-op where
        /// unsupported.
        /// </summary>
#if NETSTANDARD2_0
        void SetExtendClientIntoTitleBar (bool extend, int titleBarHeight);
#else
        void SetExtendClientIntoTitleBar (bool extend, int titleBarHeight) { }
#endif

        /// <summary>
        /// True when this backend hosts the whole application in a single embedded view with no OS
        /// window manager -- Avalonia's browser / Android / iOS single-view host. A <see cref="Form"/>
        /// drops its own title bar in that case (there is no window to caption, move or close; a dialog drawn
        /// over the view keeps one) and
        /// fills the safe area instead. False for every real-window backend.
        /// </summary>
#if NETSTANDARD2_0
        bool IsSingleView { get; }
#else
        bool IsSingleView => false;
#endif

        // ── Rendering ────────────────────────────────────────────────────────────
        /// <summary>Marks the window as needing a repaint.</summary>
        void Invalidate ();

        /// <summary>
        /// Puts the window's current scene on screen before returning, instead of on the next frame --
        /// what <see cref="Control.Update"/> and <see cref="Control.Refresh"/> need so a UI thread that
        /// stays busy afterwards (the <c>label.Text = …; label.Refresh ();</c> progress loop) still shows
        /// the new pixels. Called on the UI thread, after the control has painted into its surface.
        /// </summary>
        /// <remarks>
        /// Implemented where the toolkit can present synchronously: the WinForms host refreshes its
        /// surface control (a synchronous WM_PAINT), WPF renders into its bitmap and runs a dispatcher
        /// pass at Render priority so the frame reaches the composition thread. Avalonia, GTK 4 and Uno
        /// render from their own frame loop, which a blocked UI thread cannot drive, so they leave the
        /// default no-op and the pixels appear on the next frame. Headless records the call.
        /// </remarks>
#if NETSTANDARD2_0
        void PresentNow ();
#else
        void PresentNow () { }
#endif

        // ── File/folder pickers (owned by this window) ───────────────────────────
        /// <summary>Shows an open-file picker; returns the chosen full paths (empty if cancelled).</summary>
        System.Threading.Tasks.Task<string[]> ShowOpenFileDialog (OpenFileRequest request);
        /// <summary>Shows a save-file picker; returns the chosen full path, or null if cancelled.</summary>
        System.Threading.Tasks.Task<string?> ShowSaveFileDialog (SaveFileRequest request);
        /// <summary>Shows a folder picker; returns the chosen full path, or null if cancelled.</summary>
        System.Threading.Tasks.Task<string?> ShowOpenFolderDialog (FolderDialogRequest request);
    }

    /// <summary>Identifies a window edge/corner for an interactive resize drag. Backend-neutral.</summary>
    public enum WindowEdge
    {
        /// <summary>The north (top) edge.</summary>
        North,
        /// <summary>The north-east corner.</summary>
        NorthEast,
        /// <summary>The east (right) edge.</summary>
        East,
        /// <summary>The south-east corner.</summary>
        SouthEast,
        /// <summary>The south (bottom) edge.</summary>
        South,
        /// <summary>The south-west corner.</summary>
        SouthWest,
        /// <summary>The west (left) edge.</summary>
        West,
        /// <summary>The north-west corner.</summary>
        NorthWest
    }
}
