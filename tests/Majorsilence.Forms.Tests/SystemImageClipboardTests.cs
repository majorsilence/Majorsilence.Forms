using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // The image clipboard was a field in Clipboard, so a picture could not be copied to or from another
    // application. A backend that implements IImageClipboardBackend is now the source of truth; the
    // headless one behaves as a system clipboard does, one thing on it at a time.
    [Collection ("Headless")]
    public sealed class SystemImageClipboardTests : System.IDisposable
    {
        public SystemImageClipboardTests ()
        {
            HeadlessRenderer.Use ();
            Clipboard.Clear ();
        }

        public void Dispose () => Clipboard.Clear ();

        private static IImageClipboardBackend System => (IImageClipboardBackend)Platform.Backend;

        private static SKBitmap Picture (SKColor color)
        {
            var bitmap = new SKBitmap (3, 2);
            bitmap.Erase (color);
            return bitmap;
        }

        private static SKColor FirstPixel (Image image)
        {
            using var bitmap = image.ToSKBitmap ()!;
            return bitmap.GetSKBitmap ()!.GetPixel (0, 0);
        }

        [Fact]
        public void SetImage_ReachesTheSystemClipboard ()
        {
            Clipboard.SetImage (new Bitmap (Picture (SKColors.Red)));

            Assert.True (System.TryGetImage (out var onSystem));
            Assert.Equal (SKColors.Red, onSystem!.GetSKBitmap ()!.GetPixel (0, 0));
        }

        [Fact]
        public void APicturePutThereByAnotherApplication_IsPasted ()
        {
            Assert.True (System.TrySetImage (Majorsilence.Forms.Drawing.Bitmap.Own (Picture (SKColors.Lime))));

            Assert.True (Clipboard.ContainsImage ());
            Assert.Equal (SKColors.Lime, FirstPixel (Clipboard.GetImage ()!));
        }

        [Fact]
        public void ALaterCopyElsewhere_BeatsTheOneWeMade ()
        {
            Clipboard.SetImage (new Bitmap (Picture (SKColors.Red)));
            System.TrySetImage (Majorsilence.Forms.Drawing.Bitmap.Own (Picture (SKColors.Blue)));

            Assert.Equal (SKColors.Blue, FirstPixel (Clipboard.GetImage ()!));

            // And text copied elsewhere leaves no picture at all.
            Platform.Backend.SetClipboardText ("from another application");

            Assert.False (Clipboard.ContainsImage ());
            Assert.Null (Clipboard.GetImage ());
        }

        [Fact]
        public void GetImage_HandsBackTheObjectThatWasSet_WhileItIsStillOnTheClipboard ()
        {
            var image = new Bitmap (Picture (SKColors.Red));
            Clipboard.SetImage (image);

            Assert.Same (image, Clipboard.GetImage ());
        }

        [Theory]
        [InlineData (true)]
        [InlineData (false)]
        public void ADataObjectWithTextAndPicture_KeepsBoth (bool textFirst)
        {
            var image = new Bitmap (Picture (SKColors.Red));

            if (textFirst) {
                Clipboard.SetData (DataFormats.Text.Name, "words");
                Clipboard.SetData (DataFormats.Bitmap.Name, image);
            } else {
                Clipboard.SetData (DataFormats.Bitmap.Name, image);
                Clipboard.SetData (DataFormats.Text.Name, "words");
            }

            Assert.Equal ("words", Clipboard.GetText ());
            Assert.Same (image, Clipboard.GetImage ());
        }

        // Seen on Android: setting a bitmap raises nothing, and the clipboard then reports no picture. Believing
        // it greyed out Paste straight after Copy, which had worked while pictures stayed in the application.
        [Theory]
        [InlineData (false)]
        [InlineData (true)]
        public void APictureTheClipboardDidNotKeep_CanStillBePasted (bool olderPictureThere)
        {
            var backend = (HeadlessPlatformBackend)Platform.Backend;

            if (olderPictureThere)
                System.TrySetImage (Majorsilence.Forms.Drawing.Bitmap.Own (Picture (SKColors.Blue)));

            backend.DropsClipboardImages = true;

            try {
                var image = new Bitmap (Picture (SKColors.Red));
                Clipboard.SetImage (image);

                Assert.True (Clipboard.ContainsImage ());
                Assert.Same (image, Clipboard.GetImage ());
            } finally {
                backend.DropsClipboardImages = false;
            }
        }

        [Fact]
        public async global::System.Threading.Tasks.Task GetImageAsync_ReadsTheSystemClipboard ()
        {
            System.TrySetImage (Majorsilence.Forms.Drawing.Bitmap.Own (Picture (SKColors.Lime)));

            var image = await Clipboard.GetImageAsync ();

            Assert.Equal (SKColors.Lime, FirstPixel (image!));
        }
    }
}
