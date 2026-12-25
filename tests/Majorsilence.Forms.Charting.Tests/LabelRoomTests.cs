using System.Drawing;
using Majorsilence.Forms.Drawing;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    // Labels are measured bare and drawn with padding on each side. A box that does not allow for it cuts text
    // that fits to an ellipsis.
    public class LabelRoomTests
    {
        [Theory]
        [InlineData (9f, "Series 0")]
        [InlineData (9f, "Quarterly readings")]
        [InlineData (24f, "Series 0")]
        public void A_label_in_the_box_it_was_measured_for_is_not_cut (float size, string text)
        {
            using var font = new Majorsilence.Forms.Drawing.Font ("Arial", size);
            using var fitted = Draw (text, font, roomy: true);
            using var unbounded = Draw (text, font, roomy: false);

            for (var x = 0; x < fitted.Width; x++)
                for (var y = 0; y < fitted.Height; y++)
                    Assert.True (fitted.GetPixel (x, y) == unbounded.GetPixel (x, y), $"differs at {x},{y}");
        }

        private static Bitmap Draw (string text, Majorsilence.Forms.Drawing.Font font, bool roomy)
        {
            var image = new Bitmap (600, 60);
            using var g = Graphics.FromImage (image);
            g.Clear (Color.White);

            using var typographic = StringFormat.GenericTypographic;
            var measured = g.MeasureString (text, font, PointF.Empty, typographic);
            var bounds = new RectangleF (10, 5, measured.Width, measured.Height);

            using var format = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using var brush = new SolidBrush (Color.Black);
            g.DrawString (text, font, brush, roomy ? ChartPainter.Roomy (bounds, font) : bounds with { Width = 500 }, format);
            return image;
        }
    }
}
