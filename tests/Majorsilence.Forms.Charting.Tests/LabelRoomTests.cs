using System;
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
        [InlineData (1f, "Series 0", GraphicsUnit.Inch)]
        [InlineData (9f, "Quarterly readings", GraphicsUnit.Point, 600f)]
        [InlineData (9f, "Series 0", GraphicsUnit.Point, 96f, StringAlignment.Center)]
        [InlineData (9f, "Series 0", GraphicsUnit.Point, 96f, StringAlignment.Far)]
        public void A_label_in_the_box_it_was_measured_for_is_not_cut (float size, string text, GraphicsUnit unit = GraphicsUnit.Point,
            float dpi = 96f, StringAlignment alignment = StringAlignment.Near)
        {
            using var font = new Majorsilence.Forms.Drawing.Font ("Arial", size, Majorsilence.Forms.Drawing.FontStyle.Regular, unit);
            using var fitted = Draw (text, font, dpi, alignment, roomy: true);
            using var unbounded = Draw (text, font, dpi, alignment, roomy: false);

            for (var x = 0; x < fitted.Width; x++)
                for (var y = 0; y < fitted.Height; y++)
                    Assert.True (fitted.GetPixel (x, y) == unbounded.GetPixel (x, y), $"differs at {x},{y}");
        }

        private static Bitmap Draw (string text, Majorsilence.Forms.Drawing.Font font, float dpi, StringAlignment alignment, bool roomy)
        {
            var image = new Bitmap (1200, 200);
            image.SetResolution (dpi, dpi);
            using var g = Graphics.FromImage (image);
            g.Clear (Color.White);

            using var typographic = StringFormat.GenericTypographic;
            var measured = g.MeasureString (text, font, PointF.Empty, typographic);
            var bounds = new RectangleF (400, 5, measured.Width, measured.Height);

            // The same anchor with room to spare: its left edge, middle or right edge stays where the label's is.
            var wide = alignment switch {
                StringAlignment.Center => RectangleF.Inflate (bounds, 200, 0),
                StringAlignment.Far => new RectangleF (bounds.X - 400, bounds.Y, bounds.Width + 400, bounds.Height),
                _ => bounds with { Width = 700 }
            };

            using var format = new StringFormat { Alignment = alignment, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using var brush = new SolidBrush (Color.Black);
            g.DrawString (text, font, brush, roomy ? ChartPainter.Roomy (g, bounds, font, alignment) : wide, format);
            return image;
        }
    }
}
