using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Majorsilence.Forms.Backends;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // SMP-57, the engine half: what IWebViewBrowserHandle lets WebBrowser do.
    public class WebBrowserEngineGapTests
    {
        private sealed class FakeBrowserEngine : IWebViewBrowserHandle
        {
            public readonly List<string> Calls = [];
            public readonly List<string> Scripts = [];
            public string? ScriptResult;

            public object NativeControl { get; } = new object ();

            // As a real engine does, announce a load before following it.
            public void Navigate (Uri url)
            {
                if (!Start (url))
                    Calls.Add ("navigate " + url);
            }

            public void NavigateToString (string html) => Start (new Uri ("about:blank"));

            public bool Start (Uri url)
            {
                var e = new WebViewNavigationStartingEventArgs (url);
                NavigationStarting?.Invoke (this, e);
                return e.Cancel;
            }

            public void Status (string text) => StatusTextChanged?.Invoke (this, new WebViewStatusTextEventArgs (text));

            public void Complete (string url) =>
                NavigationCompleted?.Invoke (this, new WebViewNavigationCompletedEventArgs (new Uri (url), true));

            public Task<string?> ExecuteScriptAsync (string script)
            {
                Scripts.Add (script);
                return Task.FromResult (ScriptResult);
            }

            public void Stop () => Calls.Add ("stop");
            public void Print () => Calls.Add ("print");
            public void ShowPrintDialog () => Calls.Add ("print-dialog");
            public bool CanWaitForScripts => true;
            public event EventHandler? InitializationFailed { add { } remove { } }

            public event EventHandler<WebViewNavigationCompletedEventArgs>? NavigationCompleted;
            public event EventHandler<WebViewMessageEventArgs>? WebMessageReceived { add { } remove { } }
            public event EventHandler<WebViewNavigationStartingEventArgs>? NavigationStarting;
            public event EventHandler<WebViewStatusTextEventArgs>? StatusTextChanged;

            public void Dispose () { }
        }

        private static (WebBrowser, FakeBrowserEngine, List<string>) Create ()
        {
            var engine = new FakeBrowserEngine ();
            var browser = new WebBrowser (engine);
            var raised = new List<string> ();
            browser.Navigating += (_, e) => raised.Add (e.Url!.ToString ());
            return (browser, engine, raised);
        }

        [Fact]
        public void A_link_clicked_in_the_page_raises_Navigating_and_can_be_cancelled ()
        {
            var (browser, engine, raised) = Create ();
            browser.Navigating += (_, e) => e.Cancel = true;

            Assert.True (engine.Start (new Uri ("https://example.com/clicked")));
            Assert.Equal (["https://example.com/clicked"], raised);
            Assert.Equal (WebBrowserReadyState.Complete, browser.ReadyState);
        }

        [Fact]
        public void A_navigation_from_code_raises_Navigating_once ()
        {
            var (browser, engine, raised) = Create ();

            browser.Navigate ("https://example.com/");
            browser.DocumentText = "<p>x</p>";

            Assert.Equal (["https://example.com/"], raised);
            Assert.Equal (["navigate https://example.com/"], engine.Calls);
        }

        [Fact]
        public void Stop_print_and_home_reach_the_engine ()
        {
            var (browser, engine, _) = Create ();

            browser.Navigate ("https://example.com/");
            browser.Stop ();
            Assert.Equal (WebBrowserReadyState.Complete, browser.ReadyState);
            browser.Print ();
            browser.ShowPrintDialog ();
            browser.GoHome ();

            Assert.Equal (["navigate https://example.com/", "stop", "print", "print-dialog", "navigate about:blank"], engine.Calls);
        }

        [Fact]
        public void StatusText_follows_the_engine ()
        {
            var (browser, engine, _) = Create ();
            var changes = 0;
            browser.StatusTextChanged += (_, _) => changes++;

            engine.Status ("https://example.com/hover");
            engine.Status ("https://example.com/hover");

            Assert.Equal ("https://example.com/hover", browser.StatusText);
            Assert.Equal (1, changes);
        }

        [Theory]
        [InlineData ("mf:\"5\"", "5")]
        [InlineData ("\"mf:\\\"5\\\"\"", "5")]   // WebView2 hands back the result JSON-encoded
        [InlineData ("mf:5", 5)]
        [InlineData ("mf:true", true)]
        [InlineData ("mf:{\"a\":1}", "{\"a\":1}")]
        public void InvokeScript_returns_the_functions_result (string fromEngine, object expected)
        {
            var (browser, engine, _) = Create ();
            engine.ScriptResult = fromEngine;

            Assert.Equal (expected, browser.InvokeScript ("greet", ["a\"b", 2.5, true]));
            Assert.Equal ("'mf:'+JSON.stringify(window[\"greet\"](\"a\\u0022b\",2.5,true))", engine.Scripts[^1]);
        }

        [Fact]
        public void Page_settings_are_applied_and_re_applied_after_a_navigation ()
        {
            var (browser, engine, _) = Create ();

            browser.IsWebBrowserContextMenuEnabled = false;
            browser.ScrollBarsEnabled = false;
            Assert.Contains ("__mfNoMenu=true", engine.Scripts[^1]);
            Assert.Contains ("overflow='hidden'", engine.Scripts[^1]);

            engine.Scripts.Clear ();
            engine.Complete ("https://example.com/next");

            Assert.Contains (engine.Scripts, s => s.Contains ("__mfNoMenu=true"));
        }
    }
}
