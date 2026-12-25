using System.Drawing;
using Majorsilence.Forms.Drawing;
using Xunit;

namespace Majorsilence.Forms.Drawing.Common.Tests
{
    // This project references Drawing.Common alone, so these compiling at all is half the point: Graphics ships
    // beside the Bitmap it draws on.
    public class GraphicsFromImageTests
    {
        [Fact]
        public void Draws_into_a_bitmap_without_the_forms_assembly ()
        {
            using var source = new Bitmap (2, 2);
            using (var g = Graphics.FromImage (source))
                g.Clear (Color.Red);

            using var target = new Bitmap (6, 6);
            using (var g = Graphics.FromImage (target)) {
                g.Clear (Color.Black);
                g.DrawImage (source, new Rectangle (2, 2, 2, 2));
            }

            Assert.Equal (Color.Black.ToArgb (), target.GetPixel (0, 0).ToArgb ());
            Assert.Equal (Color.Red.ToArgb (), target.GetPixel (3, 3).ToArgb ());
        }

        [Fact]
        public void Measures_text_without_the_forms_assembly ()
        {
            using var bitmap = new Bitmap (1, 1);
            using var g = Graphics.FromImage (bitmap);
            using var font = new Font ("Arial", 12);

            var one = g.MeasureString ("m", font);
            var four = g.MeasureString ("mmmm", font);

            Assert.True (four.Width > one.Width);
        }
    }
}
