using Majorsilence.Forms.Backends;

namespace Majorsilence.Forms
{
    /// <summary>
    /// WinForms-shaped WebBrowser control. Internally composes a <see cref="WebViewHost"/> (a native
    /// webview — WebView2/WKWebView/WebKitGTK-WPE, depending on platform — hosted via the
    /// <see cref="NativeControlHost"/> airspace seam). When no platform webview is available (unsupported
    /// backend, missing runtime, or engine init failure), this control behaves exactly like the previous
    /// no-op stub: properties hold their last-set values and no rendering happens.
    ///
    /// The public API shape matches System.Windows.Forms.WebBrowser for drop-in compatibility, extended
    /// with <see cref="ExecuteScriptAsync"/> and <see cref="WebMessageReceived"/> so callers can drive a
    /// JS/host message bridge (e.g. a page calling <c>window.invokeCSharpAction(...)</c>) without composing
    /// <see cref="WebViewHost"/> directly.
    /// </summary>
    public partial class WebBrowser : Control
    {
        private readonly WebViewHost _host;
        private Uri? _url;
        private string _documentText = string.Empty;

        /// <summary>Initializes a new instance of the <see cref="WebBrowser"/> class.</summary>
        public WebBrowser () : this (WebViewSupport.TryCreate ())
        {
        }

        // Test seam: a browser over a given engine handle (see WebViewHost's matching constructor).
        internal WebBrowser (IWebViewHandle? engine)
        {
            _host = Controls.AddImplicitControl (new WebViewHost (engine) { Dock = DockStyle.Fill });

            if (_host.IsFunctional && _host.WebViewHandle is IWebViewHandle handle) {
                handle.NavigationCompleted += OnNavigationCompleted;
                handle.WebMessageReceived += OnWebMessageReceived;
            }

            if (_host.WebViewHandle is IWebViewBrowserHandle browser) {
                browser.NavigationStarting += OnEngineNavigationStarting;
                browser.StatusTextChanged += OnEngineStatusText;
            }
        }

        /// <summary>Gets whether a functional native webview backs this control (platform-dependent).</summary>
        public bool IsWebViewFunctional => _host.IsFunctional;

        /// <summary>Gets or sets the URL currently displayed in the browser.</summary>
        public Uri? Url {
            get => _url;
            set { _url = value; if (value != null) Navigate (value.ToString ()); }
        }

        /// <summary>
        /// Gets or sets the HTML content of the document. Setting this navigates the webview via
        /// <c>NavigateToString</c> (no network/file round-trip); the getter returns the last string that
        /// was set — it does not pull the live DOM (matching the plan's documented "no live DOM pull"
        /// contract, avoiding a synchronous script-execution round trip on every read).
        /// </summary>
        public string DocumentText {
            get => _documentText;
            set {
                _documentText = value ?? string.Empty;
                // The engine announces this load too; it is not one Navigating is raised for.
                _ownHtmlLoad = _host.WebViewHandle is IWebViewBrowserHandle;
                _announced = null;   // this load replaces any Navigate still on its way
                if (_host.IsFunctional && _host.WebViewHandle is IWebViewHandle handle)
                    handle.NavigateToString (_documentText);
            }
        }

        private string _documentTitle = string.Empty;

        /// <summary>Gets the title of the current document.</summary>
        /// <remarks>Read from the page's <c>document.title</c> through the engine's script bridge once
        /// each navigation completes, raising <see cref="DocumentTitleChanged"/> when it differs
        /// (SMP-57). The read is asynchronous, so the title arrives just after
        /// <see cref="DocumentCompleted"/>; empty with no functional webview.</remarks>
        public string DocumentTitle => _documentTitle;

        // SMP-57: the history is the sequence of completed navigations, kept here because the engine
        // seam reports completions but no back/forward stack. Completions are what the engine also
        // reports for a link the user clicks inside the page, so those are recorded too.
        private readonly List<Uri> _history = [];
        private int _historyIndex = -1;
        private int? _pendingTravel;

        /// <summary>Gets whether there is a previous page in the navigation history.</summary>
        /// <remarks>Tracked from the navigations this control has seen complete; see
        /// <see cref="GoBack"/>. Always false with no functional webview.</remarks>
        public bool CanGoBack => _historyIndex > 0;

        /// <summary>Gets whether there is a next page in the navigation history.</summary>
        /// <remarks>See <see cref="CanGoBack"/>.</remarks>
        public bool CanGoForward => _historyIndex >= 0 && _historyIndex < _history.Count - 1;

        /// <summary>
        /// Gets the ready state of the browser. <see cref="WebBrowserReadyState.Complete"/> once the last
        /// navigation's <see cref="IWebViewHandle.NavigationCompleted"/> has fired (or always, on the
        /// no-webview stub path — matching the previous stub's behavior).
        /// </summary>
        public WebBrowserReadyState ReadyState { get; private set; } = WebBrowserReadyState.Complete;

        /// <summary>Gets or sets whether script errors are suppressed. Stored only: none of the engines
        /// shows a script error dialog, so errors are never surfaced either way.</summary>
        public bool ScriptErrorsSuppressed { get; set; } = true;

        private bool _scrollBarsEnabled = true;
        private bool _contextMenuEnabled = true;

        /// <summary>Gets or sets whether scroll bars are visible.</summary>
        /// <remarks>Applied to the loaded page by script, and again after each navigation.</remarks>
        public bool ScrollBarsEnabled {
            get => _scrollBarsEnabled;
            set { _scrollBarsEnabled = value; ApplyPageSettings (); }
        }

        /// <summary>Gets or sets whether the context menu is allowed.</summary>
        /// <remarks>Applied to the loaded page by script, and again after each navigation.</remarks>
        public bool IsWebBrowserContextMenuEnabled {
            get => _contextMenuEnabled;
            set { _contextMenuEnabled = value; ApplyPageSettings (); }
        }

        /// <summary>Gets or sets whether the keyboard shortcuts for the browser are enabled. Stored only.</summary>
        public bool WebBrowserShortcutsEnabled { get; set; } = true;

        /// <summary>Navigates to the specified URL.</summary>
        /// <remarks>Raises <see cref="Navigating"/> first, as upstream does, and does nothing further
        /// when a handler cancels it -- the standard "open this link in the OS browser instead"
        /// pattern. A link the user clicks inside the page raises it too, when the engine handle is an
        /// <see cref="IWebViewBrowserHandle"/>.</remarks>
        public void Navigate (string urlString)
        {
            var url = new Uri (urlString, UriKind.RelativeOrAbsolute);

            var navigating = new WebBrowserNavigatingEventArgs (url, string.Empty);
            OnNavigating (navigating);

            if (navigating.Cancel) {
                _pendingTravel = null;
                return;
            }

            _url = url;
            ReadyState = WebBrowserReadyState.Loading;

            if (_host.IsFunctional && _host.WebViewHandle is IWebViewHandle handle && _url.IsAbsoluteUri) {
                if (handle is IWebViewBrowserHandle)
                    _announced = _url;

                handle.Navigate (_url);
            }
        }

        /// <summary>Navigates to the specified URL.</summary>
        public void Navigate (Uri url) => Navigate (url.ToString ());

        /// <summary>Navigates to the previous page in the history, if there is one.</summary>
        public void GoBack ()
        {
            if (CanGoBack)
                Travel (_historyIndex - 1);
        }

        /// <summary>Navigates to the next page in the history, if there is one.</summary>
        public void GoForward ()
        {
            if (CanGoForward)
                Travel (_historyIndex + 1);
        }

        // A move through the history is an ordinary navigation (upstream's engine raises Navigating for
        // it too) whose completion moves the index instead of appending.
        private void Travel (int index)
        {
            _pendingTravel = index;
            Navigate (_history[index]);
        }

        /// <summary>Raises the <see cref="Navigating"/> event.</summary>
        protected virtual void OnNavigating (WebBrowserNavigatingEventArgs e) => Navigating?.Invoke (this, e);

        /// <summary>Raises the <see cref="Navigated"/> event.</summary>
        protected virtual void OnNavigated (WebBrowserNavigatedEventArgs e) => Navigated?.Invoke (this, e);

        /// <summary>Raises the <see cref="DocumentCompleted"/> event.</summary>
        protected virtual void OnDocumentCompleted (WebBrowserDocumentCompletedEventArgs e) => DocumentCompleted?.Invoke (this, e);

        /// <summary>Raises the <see cref="CanGoBackChanged"/> event.</summary>
        protected virtual void OnCanGoBackChanged (EventArgs e) => CanGoBackChanged?.Invoke (this, e);

        /// <summary>Raises the <see cref="CanGoForwardChanged"/> event.</summary>
        protected virtual void OnCanGoForwardChanged (EventArgs e) => CanGoForwardChanged?.Invoke (this, e);

        /// <summary>Raises the <see cref="DocumentTitleChanged"/> event.</summary>
        protected virtual void OnDocumentTitleChanged (EventArgs e) => DocumentTitleChanged?.Invoke (this, e);

        // The URL Navigate() has already raised Navigating for, and whether a DocumentText load is
        // pending: the engine announces both, and neither may raise the event a second time.
        private Uri? _announced;
        private bool _ownHtmlLoad;

        private void OnEngineNavigationStarting (object? sender, WebViewNavigationStartingEventArgs e)
        {
            // A DocumentText load is announced as about:blank or a data: URL. Matching on that leaves a
            // link, or a Navigate that replaced the load, to raise the event as usual.
            if (_ownHtmlLoad && (e.Url is null || e.Url.IsAbsoluteUri && e.Url.Scheme is "about" or "data")) {
                _ownHtmlLoad = false;
                return;
            }

            if (_announced is not null && _announced == e.Url) {
                _announced = null;
                _ownHtmlLoad = false;   // and with it any DocumentText load it replaced
                return;
            }

            var navigating = new WebBrowserNavigatingEventArgs (e.Url, string.Empty);
            OnNavigating (navigating);

            if (navigating.Cancel) {
                e.Cancel = true;
                _pendingTravel = null;
                ReadyState = WebBrowserReadyState.Complete;
                return;
            }

            ReadyState = WebBrowserReadyState.Loading;
        }

        private string _statusText = string.Empty;

        /// <summary>Gets the status text, usually the address of the link under the pointer.</summary>
        /// <remarks>Empty on an engine that reports none (Avalonia's, and Uno's on some targets).</remarks>
        public virtual string StatusText => _statusText;

        /// <summary>Raises the <see cref="StatusTextChanged"/> event.</summary>
        protected virtual void OnStatusTextChanged (EventArgs e) => StatusTextChanged?.Invoke (this, e);

        private void OnEngineStatusText (object? sender, WebViewStatusTextEventArgs e)
        {
            if (e.Text == _statusText)
                return;

            _statusText = e.Text;
            OnStatusTextChanged (EventArgs.Empty);
        }

        /// <summary>Navigates to the home page.</summary>
        /// <remarks>The engines have no configured home page, so this is <c>about:blank</c>.</remarks>
        public void GoHome ()
        {
            // With no engine nothing would ever complete, and ReadyState would stay Loading.
            if (_host.IsFunctional)
                Navigate ("about:blank");
        }

        /// <summary>Stops the current navigation.</summary>
        public void Stop ()
        {
            if (_host.WebViewHandle is not IWebViewBrowserHandle browser)
                return;

            browser.Stop ();
            _announced = null;
            _ownHtmlLoad = false;
            _pendingTravel = null;
            ReadyState = WebBrowserReadyState.Complete;
        }

        /// <summary>Prints the current document.</summary>
        /// <remarks>Some engines can only print through their dialog.</remarks>
        public void Print () => (_host.WebViewHandle as IWebViewBrowserHandle)?.Print ();

        /// <summary>Prints the current document with a dialog.</summary>
        public void ShowPrintDialog () => (_host.WebViewHandle as IWebViewBrowserHandle)?.ShowPrintDialog ();

        // ScrollBarsEnabled and IsWebBrowserContextMenuEnabled, done in the page because no engine
        // offers both as settings. Each call states the current values, so it can turn them back on.
        private async void ApplyPageSettings ()
        {
            if (_host.WebViewHandle is not IWebViewHandle handle)
                return;

            var script = "(function(){"
                + "if(!window.__mfMenu){window.__mfMenu=function(e){if(window.__mfNoMenu)e.preventDefault();};"
                + "document.addEventListener('contextmenu',window.__mfMenu,true);}"
                + "window.__mfNoMenu=" + (_contextMenuEnabled ? "false" : "true") + ";"
                + "var d=document.documentElement;if(d){" + (_scrollBarsEnabled
                    // Only undo our own override: the page may hide its scroll bars itself.
                    ? "if(window.__mfOverflow!==undefined){d.style.overflow=window.__mfOverflow;window.__mfOverflow=undefined;}"
                    : "if(window.__mfOverflow===undefined)window.__mfOverflow=d.style.overflow;d.style.overflow='hidden';")
                + "}"
                + "})()";

            try {
                await handle.ExecuteScriptAsync (script);
            } catch {
                // A page that will not run script keeps its menu and scroll bars.
            }
        }

        /// <summary>How long <see cref="InvokeScript(string)"/> waits for the engine.</summary>
        internal static TimeSpan ScriptTimeout { get; set; } = TimeSpan.FromSeconds (10);

        /// <summary>Invokes a script function in the page and returns its result.</summary>
        /// <remarks>Synchronous, as WinForms' is, so the engine's answer is waited for by pumping
        /// messages (<see cref="Application.DoEvents"/>): other events can run before this returns.
        /// Strings, booleans and numbers come back as such, an object as its JSON text. Returns null
        /// with no functional webview, on a script error, or after ten seconds without an answer.
        /// Where the engine's answer cannot be waited for (Uno), the script is started and this returns
        /// null. <see cref="ExecuteScriptAsync"/> avoids the pumping.</remarks>
        public object? InvokeScript (string scriptName) => InvokeScript (scriptName, []);

        /// <summary>Invokes a script function with arguments and returns its result.</summary>
        /// <remarks>See <see cref="InvokeScript(string)"/>.</remarks>
        public object? InvokeScript (string scriptName, object[] args)
        {
            if (_host.WebViewHandle is not IWebViewHandle handle || string.IsNullOrEmpty (scriptName))
                return null;

            var arguments = string.Join (",", (args ?? []).Select (ToScriptLiteral));

            // The marker survives both result styles (see DecodeScriptString), so a returned string
            // cannot be mistaken for the JSON of a number or a boolean.
            var task = handle.ExecuteScriptAsync (
                "'mf:'+JSON.stringify(window[" + ToScriptLiteral (scriptName) + "](" + arguments + "))");

            if (!task.IsCompleted && handle is IWebViewBrowserHandle { CanWaitForScripts: false })
                return null;

            var waited = System.Diagnostics.Stopwatch.StartNew ();

            while (!task.IsCompleted && waited.Elapsed < ScriptTimeout) {
                Application.DoEvents ();
                Thread.Sleep (1);
            }

            return task.Status == TaskStatus.RanToCompletion ? FromScriptResult (DecodeScriptString (task.Result)) : null;
        }

        private static string ToScriptLiteral (object? value) => value switch {
            null => "null",
            bool b => b ? "true" : "false",
            byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal =>
                ((IFormattable)value).ToString (null, System.Globalization.CultureInfo.InvariantCulture),
            _ => "\"" + System.Text.Json.JsonEncodedText.Encode (Convert.ToString (value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty) + "\""
        };

        private static object? FromScriptResult (string result)
        {
            if (!result.StartsWith ("mf:", StringComparison.Ordinal))
                return null;

            try {
                using var json = System.Text.Json.JsonDocument.Parse (result.Substring (3));
                var root = json.RootElement;

                return root.ValueKind switch {
                    System.Text.Json.JsonValueKind.String => root.GetString (),
                    System.Text.Json.JsonValueKind.True => true,
                    System.Text.Json.JsonValueKind.False => false,
                    System.Text.Json.JsonValueKind.Number => root.TryGetInt32 (out var i) ? (object)i : root.GetDouble (),
                    System.Text.Json.JsonValueKind.Null => null,
                    _ => root.GetRawText ()
                };
            } catch (System.Text.Json.JsonException) {
                return null;
            }
        }

        /// <summary>
        /// Runs the given script in the webview and returns its result asynchronously. Unlike
        /// <see cref="InvokeScript(string)"/> this is a real, non-stubbed call into the underlying
        /// <see cref="IWebViewHandle.ExecuteScriptAsync"/> — safe to await from the UI thread since it
        /// does not block on the engine's own message pump. Returns <c>null</c> when no functional
        /// webview backs this control.
        /// </summary>
        public Task<string?> ExecuteScriptAsync (string script) =>
            _host.IsFunctional && _host.WebViewHandle is IWebViewHandle handle
                ? handle.ExecuteScriptAsync (script)
                : Task.FromResult<string?> (null);

        /// <summary>Raised when the document has finished loading.</summary>
        public event EventHandler<WebBrowserDocumentCompletedEventArgs>? DocumentCompleted;

        /// <summary>Raised when the page posts a message back to the host (e.g. via <c>window.invokeCSharpAction</c>).</summary>
        public event EventHandler<WebViewMessageEventArgs>? WebMessageReceived;

        /// <summary>Raised when a navigation has completed, before <see cref="DocumentCompleted"/>.</summary>
        public event EventHandler<WebBrowserNavigatedEventArgs>? Navigated;

        /// <summary>Raised before a navigation; set <c>Cancel</c> to stop it.</summary>
        public event EventHandler<WebBrowserNavigatingEventArgs>? Navigating;

        /// <summary>Raised when the <see cref="CanGoBack"/> property changes.</summary>
        public event EventHandler? CanGoBackChanged;

        /// <summary>Raised when the <see cref="CanGoForward"/> property changes.</summary>
        public event EventHandler? CanGoForwardChanged;

        /// <summary>Raised when the <see cref="DocumentTitle"/> property changes.</summary>
        public event EventHandler? DocumentTitleChanged;

        /// <summary>Raised when the <see cref="StatusText"/> property changes.</summary>
        public event EventHandler? StatusTextChanged;

        // Upstream's order on a completed navigation: Navigated, then DocumentCompleted.
        private void OnNavigationCompleted (object? sender, WebViewNavigationCompletedEventArgs e)
        {
            var url = e.Url ?? _url;

            if (e.Url is not null)
                _url = e.Url;

            if (e.IsSuccess && url is not null)
                RecordHistory (url);

            _pendingTravel = null;
            _announced = null;
            _ownHtmlLoad = false;

            ReadyState = WebBrowserReadyState.Complete;
            OnNavigated (new WebBrowserNavigatedEventArgs (url));
            OnDocumentCompleted (new WebBrowserDocumentCompletedEventArgs (url));
            RefreshDocumentTitle ();

            if (!_scrollBarsEnabled || !_contextMenuEnabled)
                ApplyPageSettings ();
        }

        private void RecordHistory (Uri url)
        {
            var could_go_back = CanGoBack;
            var could_go_forward = CanGoForward;

            if (_pendingTravel is { } travel && travel >= 0 && travel < _history.Count) {
                _historyIndex = travel;
            } else if (_historyIndex < 0 || _history[_historyIndex] != url) {
                // A new page drops the forward history, as every browser's does. A completion for the
                // page already current (a reload) is not a new entry.
                _history.RemoveRange (_historyIndex + 1, _history.Count - _historyIndex - 1);
                _history.Add (url);
                _historyIndex = _history.Count - 1;
            }

            if (could_go_back != CanGoBack)
                OnCanGoBackChanged (EventArgs.Empty);

            if (could_go_forward != CanGoForward)
                OnCanGoForwardChanged (EventArgs.Empty);
        }

        private async void RefreshDocumentTitle ()
        {
            if (!_host.IsFunctional || _host.WebViewHandle is not IWebViewHandle handle)
                return;

            string title;

            try {
                title = DecodeScriptString (await handle.ExecuteScriptAsync ("document.title"));
            } catch {
                // A page that will not run script, or an engine torn down mid-read, leaves the title
                // as it was rather than faulting an async void.
                return;
            }

            if (title == _documentTitle)
                return;

            _documentTitle = title;
            OnDocumentTitleChanged (EventArgs.Empty);
        }

        // Engines differ: WebView2 hands back the result JSON-encoded ("\"Title\""), WKWebView and
        // WebKitGTK the bare string. A JSON string literal is decoded; anything else is taken as is.
        internal static string DecodeScriptString (string? result)
        {
            if (result is null || result == "null")
                return string.Empty;

            if (result.Length >= 2 && result[0] == '"' && result[result.Length - 1] == '"') {
                try {
                    using var json = System.Text.Json.JsonDocument.Parse (result);
                    return json.RootElement.GetString () ?? string.Empty;
                } catch (System.Text.Json.JsonException) {
                }
            }

            return result;
        }

        private void OnWebMessageReceived (object? sender, WebViewMessageEventArgs e) =>
            WebMessageReceived?.Invoke (this, e);

        /// <inheritdoc/>
        protected override void Dispose (bool disposing)
        {
            if (disposing && _host.IsFunctional && _host.WebViewHandle is IWebViewHandle handle) {
                handle.NavigationCompleted -= OnNavigationCompleted;
                handle.WebMessageReceived -= OnWebMessageReceived;
            }

            if (disposing && _host.WebViewHandle is IWebViewBrowserHandle browser) {
                browser.NavigationStarting -= OnEngineNavigationStarting;
                browser.StatusTextChanged -= OnEngineStatusText;
            }

            base.Dispose (disposing);
        }
    }

    /// <summary>Specifies the ready state of a WebBrowser control.</summary>
    public enum WebBrowserReadyState
    {
        /// <summary>No document is loaded.</summary>
        Uninitialized,
        /// <summary>The document is loading.</summary>
        Loading,
        /// <summary>The document has been loaded but not all resources are done.</summary>
        Loaded,
        /// <summary>The document is interactive.</summary>
        Interactive,
        /// <summary>The document is fully loaded.</summary>
        Complete
    }

    /// <summary>Provides data for the WebBrowser.DocumentCompleted event.</summary>
    public class WebBrowserDocumentCompletedEventArgs : EventArgs
    {
        /// <summary>Initializes a new instance of WebBrowserDocumentCompletedEventArgs.</summary>
        public WebBrowserDocumentCompletedEventArgs (Uri? url) { Url = url; }

        /// <summary>Gets the URL of the document that was loaded.</summary>
        public Uri? Url { get; }
    }

    /// <summary>Provides data for the WebBrowser.Navigated event.</summary>
    public class WebBrowserNavigatedEventArgs : EventArgs
    {
        /// <summary>Initializes a new instance of WebBrowserNavigatedEventArgs.</summary>
        public WebBrowserNavigatedEventArgs (Uri? url) { Url = url; }

        /// <summary>Gets the URL that was navigated to.</summary>
        public Uri? Url { get; }
    }

    /// <summary>Provides data for the WebBrowser.Navigating event.</summary>
    public class WebBrowserNavigatingEventArgs : System.ComponentModel.CancelEventArgs
    {
        /// <summary>Initializes a new instance of WebBrowserNavigatingEventArgs.</summary>
        public WebBrowserNavigatingEventArgs (Uri? url, string targetFrameName)
        {
            Url = url;
            TargetFrameName = targetFrameName;
        }

        /// <summary>Gets the URL to which the browser is navigating.</summary>
        public Uri? Url { get; }

        /// <summary>Gets the name of the target frame.</summary>
        public string TargetFrameName { get; }
    }
}
