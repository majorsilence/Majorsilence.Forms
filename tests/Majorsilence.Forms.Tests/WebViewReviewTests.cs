using System;
using System.Threading.Tasks;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Telerik;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // Review findings on the webview work (#869).
    public class WebViewReviewTests
    {
        private sealed class Engine : IWebViewBrowserHandle
        {
            public string LastScript = string.Empty;
            public TaskCompletionSource<string?> Script = new ();

            public object NativeControl { get; } = new object ();
            public bool CanWaitForScripts { get; set; } = true;
            public void Navigate (Uri url) { }
            public void NavigateToString (string html) { }
            public Task<string?> ExecuteScriptAsync (string script) { LastScript = script; return Script.Task; }
            public void Stop () { }
            public void Print () { }
            public void ShowPrintDialog () { }
            public void Fail () => InitializationFailed?.Invoke (this, EventArgs.Empty);
            public bool Start (string url)
            {
                var e = new WebViewNavigationStartingEventArgs (new Uri (url));
                NavigationStarting?.Invoke (this, e);
                return e.Cancel;
            }
            public void Dispose () { }

            public event EventHandler? InitializationFailed;
            public event EventHandler<WebViewNavigationCompletedEventArgs>? NavigationCompleted { add { } remove { } }
            public event EventHandler<WebViewMessageEventArgs>? WebMessageReceived { add { } remove { } }
            public event EventHandler<WebViewNavigationStartingEventArgs>? NavigationStarting;
            public event EventHandler<WebViewStatusTextEventArgs>? StatusTextChanged { add { } remove { } }
        }

        [Fact]
        public void An_engine_that_fails_to_start_leaves_the_browser_not_functional ()
        {
            var engine = new Engine ();
            var browser = new WebBrowser (engine);

            engine.Fail ();

            Assert.False (browser.IsWebViewFunctional);
        }

        [Fact]
        public void An_engine_that_fails_to_start_gives_the_editor_its_fallback_with_the_document ()
        {
            var engine = new Engine ();
            var editor = new RadRichTextEditor (engine) { IsReadOnly = true };
            editor.Document = new RadDocument { Html = "<p>kept</p>" };

            engine.Fail ();

            Assert.NotNull (editor.FallbackTextBox);
            Assert.Equal ("<p>kept</p>", editor.FallbackTextBox!.Text);
            Assert.True (editor.FallbackTextBox.ReadOnly);
        }

        [Fact]
        public void InvokeScript_does_not_wait_where_waiting_cannot_work ()
        {
            var engine = new Engine { CanWaitForScripts = false };
            var waited = System.Diagnostics.Stopwatch.StartNew ();

            Assert.Null (new WebBrowser (engine).InvokeScript ("f"));
            Assert.True (waited.Elapsed < TimeSpan.FromSeconds (5));
        }

        [Fact]
        public void A_replaced_or_stopped_DocumentText_load_does_not_swallow_a_link ()
        {
            var engine = new Engine ();
            var browser = new WebBrowser (engine);
            var raised = 0;
            browser.Navigating += (_, _) => raised++;

            browser.DocumentText = "<p>never announced</p>";
            engine.Start ("https://example.com/link");
            browser.DocumentText = "<p>never announced</p>";
            browser.Stop ();
            engine.Start ("about:blank");

            Assert.Equal (2, raised);
        }

        [Fact]
        public void A_DocumentText_load_replaced_by_Navigate_does_not_swallow_the_next_page ()
        {
            var engine = new Engine ();
            var browser = new WebBrowser (engine);
            var raised = 0;
            browser.Navigating += (_, _) => raised++;

            browser.DocumentText = "<p>replaced</p>";
            browser.Navigate ("https://example.com/");
            engine.Start ("https://example.com/");
            engine.Start ("about:blank");

            Assert.Equal (2, raised);
        }

        [Fact]
        public void A_viewer_that_cannot_be_launched_after_the_engine_fails_does_not_throw ()
        {
            var engine = new Engine ();
            var launches = 0;
            using var viewer = new RadPdfViewer (engine, _ => { launches++; throw new InvalidOperationException ("no viewer"); });
            viewer.LoadDocument (System.IO.Path.GetFullPath ("missing.pdf"));

            engine.Fail ();

            Assert.Equal (1, launches);
        }

        [Fact]
        public void Disposing_the_editor_detaches_the_fallback_spell_checker ()
        {
            var editor = new RadRichTextEditor (null) { IsSpellCheckingEnabled = true };
            var box = editor.FallbackTextBox!;

            editor.Dispose ();

            Assert.Null (Majorsilence.Forms.SpellCheck.TextBoxSpellCheck.GetSpellChecker (box));
        }

        [Fact]
        public void GoHome_with_no_engine_stays_complete ()
        {
            var browser = new WebBrowser (null);

            browser.GoHome ();

            Assert.Equal (WebBrowserReadyState.Complete, browser.ReadyState);
        }

        [Fact]
        public void Changing_the_context_menu_leaves_the_pages_overflow_alone ()
        {
            var engine = new Engine ();
            var browser = new WebBrowser (engine);

            browser.IsWebBrowserContextMenuEnabled = false;

            Assert.DoesNotContain ("overflow='", engine.LastScript);
        }
    }
}
