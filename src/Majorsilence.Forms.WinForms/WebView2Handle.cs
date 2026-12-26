using System;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace Majorsilence.Forms.Backends.Shell
{
    // IWebViewHandle over a WebView2 control, shared by the WinForms, WPF and Uno backends (linked into
    // the last two, as ShellTrayIcon is into WPF): their controls differ, CoreWebView2 does not. Uno
    // implements it engine by engine, so anything beyond loading and scripting may be missing there.
    //
    // CoreWebView2 only exists once the control is in a window and EnsureCoreWebView2Async has finished,
    // while IWebViewHandle callers navigate straight after construction, so calls made before then are
    // held and run when it is ready.
    internal sealed class WebView2Handle : IWebViewBrowserHandle
    {
        // Upstream's page-to-host call is chrome.webview.postMessage; this library's pages use the
        // name Avalonia's webview gives it, so both work.
        private const string MessageShim =
            "if(window.chrome&&window.chrome.webview){window.invokeCSharpAction=function(m){window.chrome.webview.postMessage(m);};}";

        private readonly IPlatformBackend _backend;
        private readonly Func<Task> _ensure;
        private readonly Func<CoreWebView2?> _core;
        private readonly Action _disposeControl;
        private readonly TaskCompletionSource<CoreWebView2?> _ready = new ();
        private Action<CoreWebView2>? _pendingLoad;
        private bool _initializing;
        private bool _disposed;

        public WebView2Handle (IPlatformBackend backend, object control, Func<Task> ensure, Func<CoreWebView2?> core, Action disposeControl, bool canWaitForScripts = true)
        {
            _backend = backend;
            NativeControl = control;
            _ensure = ensure;
            _core = core;
            _disposeControl = disposeControl;
            CanWaitForScripts = canWaitForScripts;
        }

        public bool CanWaitForScripts { get; }

        public event EventHandler? InitializationFailed;

        // WebView2's default is a folder beside the executable, which a standard user cannot create
        // under Program Files. Controls sharing a folder share cookies, so two programs that happen to
        // have one name are told apart by where they are installed.
        public static string UserDataFolder => System.IO.Path.Combine (
            Environment.GetFolderPath (Environment.SpecialFolder.LocalApplicationData),
            AppDomain.CurrentDomain.FriendlyName + "-" + InstallHash (AppDomain.CurrentDomain.BaseDirectory), "WebView2");

        private static string InstallHash (string directory)
        {
            // FNV-1a: the same on every run, unlike string.GetHashCode. Windows paths do not differ by case.
            var hash = 14695981039346656037UL;

            foreach (var c in directory.ToUpperInvariant ())
                hash = unchecked ((hash ^ c) * 1099511628211UL);

            return hash.ToString ("x16", System.Globalization.CultureInfo.InvariantCulture);
        }

        private void Fail ()
        {
            _pendingLoad = null;
            _ready.TrySetResult (null);

            if (!_disposed)
                InitializationFailed?.Invoke (this, EventArgs.Empty);
        }

        public object NativeControl { get; }

        public event EventHandler<WebViewNavigationCompletedEventArgs>? NavigationCompleted;
        public event EventHandler<WebViewMessageEventArgs>? WebMessageReceived;
        public event EventHandler<WebViewNavigationStartingEventArgs>? NavigationStarting;
        public event EventHandler<WebViewStatusTextEventArgs>? StatusTextChanged;

        // Called by the backend once the control is hosted; safe to call again after a re-parent.
        public async void Initialize ()
        {
            if (_initializing || _disposed)
                return;

            _initializing = true;

            try {
                await _ensure ();
                var core = _core ();

                if (core is null || _disposed) {
                    Fail ();
                    return;
                }

                core.NavigationStarting += (_, e) => {
                    var args = new WebViewNavigationStartingEventArgs (TryUri (e.Uri));
                    NavigationStarting?.Invoke (this, args);
                    if (args.Cancel)
                        e.Cancel = true;
                };
                core.NavigationCompleted += (_, e) =>
                    NavigationCompleted?.Invoke (this, new WebViewNavigationCompletedEventArgs (TryUri (core.Source), e.IsSuccess));
                core.WebMessageReceived += (_, e) => {
                    string body;
                    try { body = e.TryGetWebMessageAsString (); }
                    catch (ArgumentException) { body = e.WebMessageAsJson; }   // the page posted an object
                    WebMessageReceived?.Invoke (this, new WebViewMessageEventArgs (body ?? string.Empty));
                };
                // Optional: an engine without these still loads and runs script.
                try {
                    core.StatusBarTextChanged += (_, _) =>
                        StatusTextChanged?.Invoke (this, new WebViewStatusTextEventArgs (core.StatusBarText ?? string.Empty));
                } catch (Exception ex) when (ex is NotImplementedException or NotSupportedException) {
                }

                try {
                    await core.AddScriptToExecuteOnDocumentCreatedAsync (MessageShim);
                } catch (Exception ex) when (ex is NotImplementedException or NotSupportedException) {
                }

                _pendingLoad?.Invoke (core);
                _pendingLoad = null;
                _ready.TrySetResult (core);
            } catch {
                // No engine after all: scripts answer null and the host is told to fall back.
                Fail ();
            }
        }

        public void Navigate (Uri url) => Load (core => core.Navigate (url.AbsoluteUri));

        public void NavigateToString (string html) => Load (core => core.NavigateToString (html ?? string.Empty));

        public async Task<string?> ExecuteScriptAsync (string script)
        {
            var core = await _ready.Task.ConfigureAwait (false);

            if (core is null || string.IsNullOrEmpty (script))
                return null;

            // Started on the UI thread; the task it returns completes there too.
            return await _backend.Invoke (() => RunScript (core, script)).ConfigureAwait (false);
        }

        // Awaited rather than returned: the call gives a Task on Windows and an IAsyncOperation on Uno.
        private static async Task<string?> RunScript (CoreWebView2 core, string script) => await core.ExecuteScriptAsync (script);

        public void Stop () => Run (core => core.Stop (), () => _pendingLoad = null);

        public void Print () => Run (core => _ = core.ExecuteScriptAsync ("window.print()"));

        public void ShowPrintDialog () => Run (core => core.ShowPrintUI (CoreWebView2PrintDialogKind.Browser));

        // A load replaces whatever load was waiting.
        private void Load (Action<CoreWebView2> load) => Run (load, () => _pendingLoad = load);

        private void Run (Action<CoreWebView2> action, Action? notReady = null) => _backend.Invoke (() => {
            if (_disposed)
                return;

            if (_ready.Task.Status == TaskStatus.RanToCompletion && _ready.Task.Result is { } core)
                action (core);
            else
                notReady?.Invoke ();
        });

        private static Uri? TryUri (string? url)
            => !string.IsNullOrEmpty (url) && Uri.TryCreate (url, UriKind.Absolute, out var uri) ? uri : null;

        public void Dispose ()
        {
            if (_disposed)
                return;

            _disposed = true;
            _pendingLoad = null;
            _ready.TrySetResult (null);
            _backend.Invoke (_disposeControl);
        }
    }
}
