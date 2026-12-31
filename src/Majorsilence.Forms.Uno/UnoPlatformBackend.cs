using System;
using System.Threading;
using Microsoft.UI.Dispatching;
using Majorsilence.Forms.Backends;

namespace Majorsilence.Forms.Uno
{
    /// <summary>
    /// An <see cref="IPlatformBackend"/> that hosts Majorsilence.Forms on Uno Platform's Skia desktop
    /// target. Majorsilence.Forms does its own SkiaSharp drawing; this backend presents each window through
    /// an <c>SKXamlCanvas</c> and routes Uno pointer/keyboard events into the neutral input path.
    ///
    /// NOTE: Uno owns the application lifecycle — the *head* project (referencing the platform Skia
    /// runtime, e.g. Uno.WinUI.Runtime.Skia.X11/.MacOS/.Win32) calls
    /// <c>Microsoft.UI.Xaml.Application.Start(...)</c>. This backend runs inside that app and drives
    /// work through the <see cref="DispatcherQueue"/>. See docs/backends.md.
    /// </summary>
    public sealed class UnoPlatformBackend : IPlatformBackend, IWebViewFactory, IColorSchemeSource, IDisposable
    {
        private DispatcherQueue? _dispatcher;
        private readonly ManualResetEventSlim _stop = new (false);
        private string _clipboard = string.Empty;

        /// <inheritdoc/>
        public string Name => "Uno";

        private DispatcherQueue Dispatcher
            => _dispatcher ??= DispatcherQueue.GetForCurrentThread ()
               ?? throw new InvalidOperationException ("No Uno DispatcherQueue on this thread. The Uno app head must start the application before Majorsilence.Forms creates windows.");

        /// <inheritdoc/>
        public void Initialize () => _dispatcher ??= DispatcherQueue.GetForCurrentThread ();

        /// <inheritdoc/>
        public void RunMainLoop (CancellationToken token)
        {
            // The Uno head owns the real message loop (Application.Start). Block until cancelled.
            // The registration sets _stop on cancel, so we wait without forwarding the token —
            // CancellationToken.None makes that intent explicit (we return cleanly rather than throw).
            using var reg = token.Register (() => _stop.Set ());
            _stop.Wait (CancellationToken.None);
        }

        /// <inheritdoc/>
        public void Stop () => _stop.Set ();

        /// <inheritdoc/>
        public void Post (Action action) => Dispatcher.TryEnqueue (() => action ());

        /// <inheritdoc/>
        public void Invoke (Action action)
        {
            if (CheckAccess ()) {
                action ();
                return;
            }

            using var done = new ManualResetEventSlim (false);
            Exception? error = null;
            Dispatcher.TryEnqueue (() => {
                try { action (); }
                catch (Exception ex) { error = ex; }
                finally { done.Set (); }
            });
            done.Wait ();
            if (error is not null)
                throw error;
        }

        /// <inheritdoc/>
        public T Invoke<T> (Func<T> func)
        {
            T result = default!;
            Invoke (() => { result = func (); });
            return result;
        }

        /// <inheritdoc/>
        /// <remarks>True on Android, iOS and the browser, where Uno's <c>WebView2</c> is built in. A
        /// desktop application needs Uno's webview add-in (the <c>WebView</c> feature of
        /// <c>Uno.Sdk</c>); without it there is no engine and this is false.</remarks>
        public bool IsSupported => OperatingSystem.IsAndroid () || OperatingSystem.IsIOS () || OperatingSystem.IsBrowser ()
            || global::Uno.Foundation.Extensibility.ApiExtensibility.IsRegistered<global::Uno.Web.WebView2.Core.INativeWebViewProvider> ();

        /// <inheritdoc/>
        public IWebViewHandle? CreateWebView ()
        {
            try {
                return Invoke<IWebViewHandle> (() => {
                    var view = new Microsoft.UI.Xaml.Controls.WebView2 ();
                    var handle = new Majorsilence.Forms.Backends.Shell.WebView2Handle (this, view,
                        async () => await view.EnsureCoreWebView2Async (), () => view.CoreWebView2, view.Close,
                        canWaitForScripts: false);   // DoEvents cannot pump Uno's dispatcher
                    view.Loaded += (_, _) => handle.Initialize ();
                    return handle;
                });
            } catch {
                return null;
            }
        }

        // ── IColorSchemeSource ───────────────────────────────────────────────────────────────────────
        // UISettings and not Application.RequestedTheme, which an application can set for itself. Uno's Linux head reads
        // the desktop portal asynchronously, so there the first answer after startup can be light and the event follows.

        private Windows.UI.ViewManagement.UISettings? _uiSettings;   // kept: Uno holds its instances weakly
        private EventHandler? _prefersDarkColorSchemeChanged;
        private bool _prefersDark;

        private Windows.UI.ViewManagement.UISettings UISettings {
            get {
                if (_uiSettings is null) {
                    _uiSettings = new Windows.UI.ViewManagement.UISettings ();
                    _prefersDark = IsDark (_uiSettings);
                    _uiSettings.ColorValuesChanged += (_, _) => Post (OnColorValuesChanged);
                }

                return _uiSettings;
            }
        }

        // The system's background colour, by the luminance test Windows documents for telling dark mode: high contrast has
        // backgrounds that are neither black nor white.
        private static bool IsDark (Windows.UI.ViewManagement.UISettings settings)
        {
            var background = settings.GetColorValue (Windows.UI.ViewManagement.UIColorType.Background);
            return 5 * background.G + 2 * background.R + background.B <= 8 * 128;
        }

        // Also raised for the accent colour, which is not a change of scheme.
        private void OnColorValuesChanged ()
        {
            var dark = IsDark (UISettings);
            if (dark == _prefersDark)
                return;

            _prefersDark = dark;
            _prefersDarkColorSchemeChanged?.Invoke (this, EventArgs.Empty);
        }

        /// <inheritdoc/>
        public bool PrefersDarkColorScheme => Invoke (() => IsDark (UISettings));

        /// <inheritdoc/>
        public event EventHandler? PrefersDarkColorSchemeChanged {
            add {
                _prefersDarkColorSchemeChanged += value;
                Invoke (() => { _ = UISettings; });
            }
            remove => _prefersDarkColorSchemeChanged -= value;
        }

        /// <inheritdoc/>
        public bool CheckAccess () => _dispatcher is null || _dispatcher.HasThreadAccess;

        /// <inheritdoc/>
        public void DoEvents ()
        {
            // Uno has no synchronous "pump pending work" primitive; the dispatcher drains on its own.
        }

        private IUnoHostSurface? _mainHost;

        /// <summary>
        /// Registers the surface that popups (combo dropdowns, menus, tooltips) should attach their
        /// overlay to. Called by <see cref="MajorsilenceFormsPresenter"/> when Majorsilence.Forms is embedded
        /// in an existing Uno app (where no top-level Majorsilence window is created).
        /// </summary>
        internal void RegisterHostSurface (IUnoHostSurface host) => _mainHost = host;

        /// <inheritdoc/>
        public IWindowBackend CreateWindow (WindowBase owner, bool isPopup)
        {
            // Popups render as in-window overlays parented to the main surface's XamlRoot.
            var host = new UnoWindowHost (owner, isPopup, isPopup ? _mainHost : null);
            if (!isPopup)
                _mainHost = host;
            return host;
        }

        /// <inheritdoc/>
        public IPlatformTimer CreateTimer () => new UnoTimer ();

        // ── Clipboard (best-effort via WinUI clipboard, falling back to an in-process value) ──
        /// <inheritdoc/>
        public string GetClipboardText ()
        {
            try {
                var content = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent ();
                if (content is not null && content.Contains (Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text)) {
                    // Read off the UI thread: blocking on the async result directly on the UI thread
                    // would deadlock (the continuation needs that same thread).
                    var text = System.Threading.Tasks.Task.Run (() => content.GetTextAsync ().AsTask ()).GetAwaiter ().GetResult ();
                    return text ?? _clipboard;
                }
            } catch { }
            return _clipboard;
        }

        /// <inheritdoc/>
        public void SetClipboardText (string text)
        {
            _clipboard = text ?? string.Empty;
            try {
                var package = new Windows.ApplicationModel.DataTransfer.DataPackage ();
                package.SetText (_clipboard);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent (package);
            } catch { }
        }

        /// <inheritdoc/>
        public void ClearClipboard ()
        {
            _clipboard = string.Empty;
            try { Windows.ApplicationModel.DataTransfer.Clipboard.Clear (); } catch { }
        }

        /// <inheritdoc/>
        public ScreenInfo[] GetScreens ()
        {
            // A single logical desktop; refined per-display/multi-monitor info could come from
            // Microsoft.UI.Windowing.DisplayArea, but that API throws NotImplementedException on this
            // Uno version's X11 Skia head (verified at runtime), so query the real X11 screen size
            // directly instead of returning a hardcoded placeholder. Falls back to a fixed guess only
            // if libX11 genuinely isn't available (non-Linux heads, or Xlib missing).
            var size = OperatingSystem.IsLinux () ? TryGetX11ScreenSize () : null;
            var bounds = new System.Drawing.Rectangle (0, 0, size?.Width ?? 1920, size?.Height ?? 1080);
            return new[] {
                new ScreenInfo ("Uno", bounds, bounds, isPrimary: true)
            };
        }

        private static (int Width, int Height)? TryGetX11ScreenSize ()
        {
            try {
                var display = XOpenDisplay (IntPtr.Zero);
                if (display == IntPtr.Zero)
                    return null;
                try {
                    var screen = XDefaultScreen (display);
                    var width = XDisplayWidth (display, screen);
                    var height = XDisplayHeight (display, screen);
                    return width > 0 && height > 0 ? (width, height) : null;
                } finally {
                    _ = XCloseDisplay (display);
                }
            } catch {
                return null;
            }
        }

        [System.Runtime.InteropServices.DllImport ("libX11.so.6")] private static extern IntPtr XOpenDisplay (IntPtr display);
        [System.Runtime.InteropServices.DllImport ("libX11.so.6")] private static extern int XCloseDisplay (IntPtr display);
        [System.Runtime.InteropServices.DllImport ("libX11.so.6")] private static extern int XDefaultScreen (IntPtr display);
        [System.Runtime.InteropServices.DllImport ("libX11.so.6")] private static extern int XDisplayWidth (IntPtr display, int screenNumber);
        [System.Runtime.InteropServices.DllImport ("libX11.so.6")] private static extern int XDisplayHeight (IntPtr display, int screenNumber);

        /// <inheritdoc/>
        public void RunModalLoop (System.Threading.Tasks.Task completed)
        {
            // Uno has no nested-message-loop primitive exposed; spin the dispatcher cooperatively.
            while (!completed.IsCompleted) {
                if (CheckAccess ())
                    System.Threading.Thread.Sleep (1);
                else
                    completed.Wait (1);
            }
        }

        /// <summary>Releases the wait handle that backs <see cref="RunMainLoop"/>.</summary>
        public void Dispose () => _stop.Dispose ();

        private sealed class UnoTimer : IPlatformTimer
        {
            private readonly Microsoft.UI.Xaml.DispatcherTimer _timer = new ();

            public UnoTimer () => _timer.Tick += (_, _) => Tick?.Invoke ();

            public double IntervalMilliseconds {
                get => _timer.Interval.TotalMilliseconds;
                set => _timer.Interval = TimeSpan.FromMilliseconds (value);
            }

            public event Action? Tick;

            public void Start () => _timer.Start ();
            public void Stop () => _timer.Stop ();
            public void Dispose () => _timer.Stop ();
        }
    }
}
