using System;
using System.Collections.Generic;
using System.Drawing;
using Xunit;
using Brushes = Majorsilence.Forms.Drawing.Brushes;
using HotkeyPrefix = Majorsilence.Forms.Drawing.Text.HotkeyPrefix;
using StringAlignment = Majorsilence.Forms.Drawing.StringAlignment;
using StringFormat = Majorsilence.Forms.Drawing.StringFormat;
using StringFormatFlags = Majorsilence.Forms.Drawing.StringFormatFlags;

namespace Majorsilence.Forms.Tests
{
    // #793: DrawString and the DrawImage overloads without a source rectangle moved fractional positions to whole units,
    // where GDI+ draws at the position given. Half a unit at 2x is one device pixel, so there the same drawing must come
    // out moved by exactly one pixel, whatever the font or antialiasing.
    public class FractionalTextAndImageTests
    {
        private const string Words = "Wrap these words over lines";

        private static Color[,] Render (float scale, Action<Graphics> draw)
        {
            using var bitmap = new Bitmap (260, 200);

            using (var g = Graphics.FromImage (bitmap)) {
                g.Clear (Color.White);
                g.ScaleTransform (scale, scale);
                draw (g);
            }

            var pixels = new Color[bitmap.Width, bitmap.Height];

            for (var x = 0; x < bitmap.Width; x++)
                for (var y = 0; y < bitmap.Height; y++)
                    pixels[x, y] = bitmap.GetPixel (x, y);

            return pixels;
        }

        private static void AssertMoved (Color[,] from, Color[,] to, int dx, int dy, string name = "")
        {
            var ink = 0;
            var different = 0;

            for (var x = 2; x < from.GetLength (0) - 2; x++) {
                for (var y = 2; y < from.GetLength (1) - 2; y++) {
                    if (from[x, y].R < 128)
                        ink++;
                    if (from[x, y] != to[x + dx, y + dy])
                        different++;
                }
            }

            Assert.True (ink > 20, $"Nothing was drawn. {name}");
            Assert.True (different == 0, $"{different} pixels differ. {name}");
        }

        // Where the ink is on average across the image.
        private static double CentreX (Color[,] pixels)
        {
            double weight = 0, sum = 0;

            for (var x = 0; x < pixels.GetLength (0); x++) {
                for (var y = 0; y < pixels.GetLength (1); y++) {
                    var dark = 255 - pixels[x, y].G;
                    weight += dark;
                    sum += dark * (double) x;
                }
            }

            Assert.True (weight > 0, "Nothing was drawn.");
            return sum / weight;
        }

        private static StringFormat Format (StringAlignment horizontal, StringAlignment vertical, StringFormatFlags flags = 0)
            => new () { Alignment = horizontal, LineAlignment = vertical, FormatFlags = flags };

        // Every overload, as a drawing at a position.
        private static IEnumerable<(string Name, Action<Graphics, PointF> Draw)> TextOverloads (Font font)
        {
            var size = new SizeF (60, 50);

            yield return ("x, y", (g, p) => g.DrawString ("Quick fox", font, Brushes.Black, p.X, p.Y));
            yield return ("point", (g, p) => g.DrawString ("Quick fox", font, Brushes.Black, p));
            yield return ("rectangle", (g, p) => g.DrawString (Words, font, Brushes.Black, new RectangleF (p, size)));

            foreach (var alignment in Enum.GetValues<StringAlignment> ()) {
                var format = Format (alignment, alignment);
                var vertical = Format (alignment, alignment, StringFormatFlags.DirectionVertical);
                var hotkey = Format (alignment, alignment);
                hotkey.HotkeyPrefix = HotkeyPrefix.Show;
                var clipped = Format (alignment, alignment, StringFormatFlags.NoWrap);

                yield return ($"point, {alignment}", (g, p) => g.DrawString ("Fox", font, Brushes.Black, p + new Size (30, 30), format));
                yield return ($"one line, {alignment}", (g, p) => g.DrawString ("Fox", font, Brushes.Black, new RectangleF (p, size), format));
                yield return ($"clipped, {alignment}", (g, p) => g.DrawString (Words, font, Brushes.Black, new RectangleF (p, size), clipped));
                yield return ($"wrapped, {alignment}", (g, p) => g.DrawString (Words, font, Brushes.Black, new RectangleF (p, size), format));
                yield return ($"vertical, {alignment}", (g, p) => g.DrawString ("Fox", font, Brushes.Black, new RectangleF (p, size), vertical));
                yield return ($"clipped vertical, {alignment}", (g, p) => g.DrawString (Words, font, Brushes.Black, new RectangleF (p, size), vertical));
                yield return ($"hotkey, {alignment}", (g, p) => g.DrawString ("&Fox", font, Brushes.Black, new RectangleF (p, size), hotkey));
            }
        }

        private static void WithPixelGrid (bool grid, Action<Font> test)
        {
            using var font = new Font ("Arial", 8.25f);

            try {
                if (grid)
                    Application.SetDefaultFont (font);

                test (font);
            } finally {
                if (grid)
                    SystemFonts.SetDefaultFont (null);
            }
        }

        [Theory]
        [InlineData (false)]
        [InlineData (true)]
        public void Text_at_half_a_unit_is_one_pixel_over_at_2x (bool grid) => WithPixelGrid (grid, font => {
            foreach (var (name, draw) in TextOverloads (font)) {
                var whole = Render (2, g => draw (g, new PointF (12, 14)));
                AssertMoved (whole, Render (2, g => draw (g, new PointF (12.5f, 14.5f))), 1, 1, name);
            }
        });

        // The box's far edge is what right-aligned text hangs off, so a fraction of its width counts too.
        [Fact]
        public void Far_text_follows_the_far_edge_of_its_box ()
        {
            using var font = new Font ("Arial", 8.25f);

            foreach (var flags in new[] { (StringFormatFlags) 0, StringFormatFlags.NoWrap }) {
                var far = Format (StringAlignment.Far, StringAlignment.Far, flags);
                var whole = Render (2, g => g.DrawString ("Fox", font, Brushes.Black, new RectangleF (12, 14, 60, 50), far));
                var wider = Render (2, g => g.DrawString ("Fox", font, Brushes.Black, new RectangleF (12, 14, 60.5f, 50.5f), far));
                AssertMoved (whole, wider, 1, 1);
            }
        }

        [Fact]
        public void Text_at_1x_is_drawn_between_pixels ()
        {
            using var font = new Font ("Arial", 8.25f);
            double At (float x) => CentreX (Render (1, g => g.DrawString ("Quick fox", font, Brushes.Black, x, 14)));

            Assert.Equal (0.5, At (12.5f) - At (12), 0.2);
            Assert.Equal (1.0, At (13) - At (12), 0.01);
        }

        // A ported app's text is on GDI's pixel grid, where half a pixel would blur every stem: the nearest pixel instead.
        [Fact]
        public void Text_on_the_pixel_grid_goes_to_the_nearest_pixel () => WithPixelGrid (true, font => {
            Color[,] At (float x, float y) => Render (1, g => g.DrawString ("Quick fox", font, Brushes.Black, x, y));

            AssertMoved (At (12, 14), At (12.4f, 14.4f), 0, 0);
            AssertMoved (At (12, 14), At (12.6f, 14.6f), 1, 1);
        });

        // The padding of 8.25pt text is 1.83 units. Only its whole part is used, so text at whole coordinates is on whole
        // pixels and drew there before #793; the caller's fraction must not bring the rest of it back.
        [Fact]
        public void The_leading_padding_stays_a_whole_number_of_units ()
        {
            using var font = new Font ("Arial", 8.25f);
            var padded = Render (1, g => g.DrawString ("Quick fox", font, Brushes.Black, 12, 14));
            var typographic = Render (1, g => g.DrawString ("Quick fox", font, Brushes.Black, 13, 14, StringFormat.GenericTypographic));

            AssertMoved (padded, typographic, 0, 0);
        }

        [Fact]
        public void The_canvas_is_left_where_it_was ()
        {
            using var font = new Font ("Arial", 8.25f);
            using var bitmap = new Bitmap (260, 200);
            using var g = Graphics.FromImage (bitmap);

            foreach (var (name, draw) in TextOverloads (font)) {
                draw (g, new PointF (12.5f, 14.5f));
                Assert.True (g.Transform.IsIdentity, name);
            }
        }

        private static Bitmap Block ()
        {
            var image = new Bitmap (16, 12);
            using var g = Graphics.FromImage (image);
            g.Clear (Color.Black);
            return image;
        }

        [Fact]
        public void Images_at_half_a_unit_are_one_pixel_over_at_2x ()
        {
            using var image = Block ();
            var whole = Render (2, g => g.DrawImage (image, 12, 14));

            AssertMoved (whole, Render (2, g => g.DrawImage (image, 12.5f, 14.5f)), 1, 1);
            AssertMoved (whole, Render (2, g => g.DrawImage (image, new PointF (12.5f, 14.5f))), 1, 1);
            AssertMoved (whole, Render (2, g => g.DrawImage (image, 12.5f, 14.5f, 16f, 12f)), 1, 1);
            AssertMoved (whole, Render (2, g => g.DrawImage (image, new RectangleF (12.5f, 14.5f, 16, 12))), 1, 1);
        }

        [Fact]
        public void Images_keep_a_fraction_of_their_size ()
        {
            using var image = Block ();
            var expected = Render (2, g => g.FillRectangle (Brushes.Black, new RectangleF (12, 14, 20.5f, 8.5f)));

            AssertMoved (expected, Render (2, g => g.DrawImage (image, 12f, 14f, 20.5f, 8.5f)), 0, 0);
            AssertMoved (expected, Render (2, g => g.DrawImage (image, new RectangleF (12, 14, 20.5f, 8.5f))), 0, 0);
        }
    }
}
