using System.Drawing;
using Majorsilence.Forms.Drawing;
using Xunit;
using StringTrimming = Majorsilence.Forms.Drawing.StringTrimming;

namespace Majorsilence.Forms.Tests
{
    public class PathEllipsisDrawStringTests
    {
        // A box too narrow for even "...\\name" ends that in dots too, rather than clipping the name.
        [Theory]
        [InlineData (@"C:\data\a-very-long-report-file-name-indeed.txt", @"...\a-very-long-report-file-name-indeed.txt")]
        [InlineData ("a-very-long-report-file-name-indeed.txt", "a-very-long-report-file-name-indeed.txt")]
        public void A_name_that_does_not_fit_is_cut_at_its_end (string text, string shortest)
        {
            using var path = Draw (text, StringTrimming.EllipsisPath);
            using var end = Draw (shortest, StringTrimming.EllipsisCharacter);

            for (var x = 0; x < path.Width; x++)
                for (var y = 0; y < path.Height; y++)
                    Assert.True (path.GetPixel (x, y) == end.GetPixel (x, y), $"differs at {x},{y}");
        }

        private static Majorsilence.Forms.Drawing.Bitmap Draw (string text, StringTrimming trimming)
        {
            var image = new Majorsilence.Forms.Drawing.Bitmap (200, 40);
            using var g = Majorsilence.Forms.Drawing.Graphics.FromImage (image);
            g.Clear (Color.White);

            using var font = new Majorsilence.Forms.Drawing.Font ("Arial", 9f);
            using var brush = new Majorsilence.Forms.Drawing.SolidBrush (Color.Black);
            using var format = new Majorsilence.Forms.Drawing.StringFormat { Trimming = trimming, FormatFlags = Majorsilence.Forms.Drawing.StringFormatFlags.NoWrap };
            g.DrawString (text, font, brush, new RectangleF (5, 5, 100, 20), format);
            return image;
        }
    }
}
