using System;
using System.Linq;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // A theme applied while a window is open reaches the parts of the window that are not in Form.Controls:
    // the caption the framework draws and the buttons on it, which keep back buffers of their own and so have
    // to be told. The colours are ones nothing else in the window paints.
    [Collection ("Headless")]
    public class ThemeChangeChromeTests : IDisposable
    {
        private static readonly SKColor before = new (255, 0, 0);
        private static readonly SKColor after = new (0, 0, 255);

        public ThemeChangeChromeTests ()
        {
            HeadlessRenderer.Use ();
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        public void Dispose ()
        {
            GC.SuppressFinalize (this);
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        [Theory]
        [InlineData ("FormTitleBar {{ background-color: {0}; }}")]            // the caption
        [InlineData (":root {{ --foreground-color-on-accent: {0}; }}")]       // the glyphs of the caption buttons
        [InlineData (":root {{ --background-color: {0}; }}")]                 // the client area: a guard, this one was always repainted
        public void ThemeChange_RepaintsWhatTheWindowDrawsForItself (string css)
        {
            Theme.LoadFromCss (string.Format (System.Globalization.CultureInfo.InvariantCulture, css, "#ff0000"));

            using var form = new Form { Size = new System.Drawing.Size (300, 200), Text = string.Empty, UseSystemDecorations = false };
            form.Show ();

            Assert.True (Count (form, before) > 0, "the first theme's colour should be on the window, or the test proves nothing");

            Theme.LoadFromCss (string.Format (System.Globalization.CultureInfo.InvariantCulture, css, "#0000ff"));

            var (old, now) = (0, 0);
            using (var bitmap = Capture (form)) {
                old = bitmap.Pixels.Count (p => p == before);
                now = bitmap.Pixels.Count (p => p == after);
            }

            Assert.Equal (0, old);
            Assert.True (now > 0, "the second theme's colour should be on the window");
        }

        private static SKBitmap Capture (Form form) => SKBitmap.Decode (HeadlessRenderer.CapturePng (form));

        private static int Count (Form form, SKColor color)
        {
            using var bitmap = Capture (form);
            return bitmap.Pixels.Count (p => p == color);
        }
    }
}
