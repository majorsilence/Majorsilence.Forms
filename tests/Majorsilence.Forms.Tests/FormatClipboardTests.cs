using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // Rich Text Format, HTML and CSV text were kept within the application: a copy from a word processor
    // could not reach another one. A backend that implements IFormatClipboardBackend now holds them on the
    // system clipboard together with the plain text, as the headless one does here.
    [Collection ("Headless")]
    public sealed class FormatClipboardTests : System.IDisposable
    {
        public FormatClipboardTests ()
        {
            HeadlessRenderer.Use ();
            Clipboard.Clear ();
        }

        public void Dispose () => Clipboard.Clear ();

        private static IFormatClipboardBackend System => (IFormatClipboardBackend)Platform.Backend;

        [Fact]
        public void SetText_InAnRichFormat_ReachesTheSystemClipboard ()
        {
            Clipboard.SetText ("{\\rtf1 hi}", TextDataFormat.Rtf);

            Assert.True (System.TryGetTextFormat (TextDataFormat.Rtf, out var text));
            Assert.Equal ("{\\rtf1 hi}", text);
        }

        [Fact]
        public void TextCopiedByAnotherApplication_IsWhatIsRead_NotTheStaleFormatKeptHere ()
        {
            Clipboard.SetText ("<b>mine</b>", TextDataFormat.Html);
            Assert.True (System.TrySetTextFormats ([new (TextDataFormat.UnicodeText, "theirs")]));

            Assert.False (Clipboard.ContainsText (TextDataFormat.Html));
            Assert.Equal (string.Empty, Clipboard.GetText (TextDataFormat.Html));
            Assert.Null (Clipboard.GetData (DataFormats.Html.Name));
            Assert.Equal ("theirs", Clipboard.GetText ());
        }

        [Fact]
        public void PlainTextAndRichFormats_SetOneAfterTheOther_StayTogether ()
        {
            Clipboard.SetData (DataFormats.Rtf.Name, "{\\rtf1 x}");
            Clipboard.SetData (DataFormats.Text.Name, "x");
            Clipboard.SetData (DataFormats.Html.Name, "<i>x</i>");

            Assert.Equal ("x", Clipboard.GetText ());
            Assert.Equal ("{\\rtf1 x}", Clipboard.GetText (TextDataFormat.Rtf));
            Assert.Equal ("<i>x</i>", Clipboard.GetText (TextDataFormat.Html));
            Assert.True (Clipboard.ContainsData (DataFormats.Html.Name));
        }

        [Fact]
        public void SetDataObject_WithTextAndHtml_PutsBothOnTheSystemClipboard ()
        {
            var data = new DataObject ();
            data.SetData (DataFormats.Text.Name, "plain");
            data.SetData (DataFormats.Html.Name, "<p>plain</p>");
            Clipboard.SetDataObject (data, true);

            Assert.True (System.TryGetTextFormat (TextDataFormat.UnicodeText, out var plain));
            Assert.Equal ("plain", plain);
            Assert.True (System.TryGetTextFormat (TextDataFormat.Html, out var html));
            Assert.Equal ("<p>plain</p>", html);
        }

        [Fact]
        public void SetText_PlainText_DropsTheRichFormats ()
        {
            Clipboard.SetText ("<u>old</u>", TextDataFormat.Html);
            Clipboard.SetText ("new");

            Assert.Equal (string.Empty, Clipboard.GetText (TextDataFormat.Html));
            Assert.Equal ("new", Clipboard.GetText ());
        }

        [Fact]
        public void Clear_RemovesEveryFormat ()
        {
            Clipboard.SetData (DataFormats.Text.Name, "t");
            Clipboard.SetData (DataFormats.Rtf.Name, "{\\rtf1}");
            Clipboard.Clear ();

            Assert.False (Clipboard.ContainsText ());
            Assert.False (Clipboard.ContainsText (TextDataFormat.Rtf));
        }
    }
}
