using System.Drawing;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // A control with a border radius and no border width (CSS `border-radius: 6px` with no `border`)
    // has no border. Skia strokes a width of 0 as a hairline, so the rounded branch of DrawBorder drew a
    // one-pixel ring around it anyway: a themed button that asked only for rounded corners got a box,
    // and so did the caption buttons of a themed title bar.
    [Collection ("Headless")]
    public class RoundedBorderWidthTests
    {
        private static int PaintedPixels (ControlStyle style)
        {
            using var bitmap = new SKBitmap (40, 24, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas (bitmap);
            canvas.Clear (SKColors.Transparent);

            new Majorsilence.Forms.Drawing.Rendering.RenderCanvas (canvas).DrawBorder (new Rectangle (0, 0, 40, 24), style);

            var painted = 0;
            for (var y = 0; y < bitmap.Height; y++)
                for (var x = 0; x < bitmap.Width; x++)
                    if (bitmap.GetPixel (x, y).Alpha > 0)
                        painted++;
            return painted;
        }

        private static ControlStyle Rounded (int? width)
        {
            var style = new ControlStyle (null, _ => { });
            style.Border.Radius = 6;
            style.Border.Color = SKColors.Red.ToDrawingColor ();
            if (width is not null)
                style.Border.Width = width;
            return style;
        }

        [Fact]
        public void A_rounded_control_with_no_border_width_draws_no_border ()
        {
            Assert.Equal (0, PaintedPixels (Rounded (width: null)));
            Assert.Equal (0, PaintedPixels (Rounded (width: 0)));
        }

        [Fact]
        public void A_rounded_control_with_a_border_width_still_draws_its_border ()
        {
            Assert.True (PaintedPixels (Rounded (width: 1)) > 0);
            Assert.True (PaintedPixels (Rounded (width: 3)) > PaintedPixels (Rounded (width: 1)));
        }
    }
}
