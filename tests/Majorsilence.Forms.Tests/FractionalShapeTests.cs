using System;
using System.Drawing;
using Xunit;
using Brushes = Majorsilence.Forms.Drawing.Brushes;
using Pen = Majorsilence.Forms.Drawing.Pen;

namespace Majorsilence.Forms.Tests
{
    // Found by Majorsilence.Forms.Charting, whose markers sat up to a unit up and left of the line they were on. The
    // float overloads of these shapes cut their coordinates to whole units, where GDI+ draws them as given. Each test
    // draws at 10x, so a lost half unit is five pixels and does not depend on antialiasing.
    public class FractionalShapeTests
    {
        private const int Scale = 10;

        // The bounds of the ink, in units.
        private static RectangleF Ink (Action<Graphics> draw)
        {
            using var bitmap = new Bitmap (200, 200);

            using (var g = Graphics.FromImage (bitmap)) {
                g.Clear (Color.White);
                g.ScaleTransform (Scale, Scale);
                draw (g);
            }

            int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;

            for (var y = 0; y < bitmap.Height; y++) {
                for (var x = 0; x < bitmap.Width; x++) {
                    if (bitmap.GetPixel (x, y).R > 127)
                        continue;

                    left = Math.Min (left, x);
                    top = Math.Min (top, y);
                    right = Math.Max (right, x + 1);
                    bottom = Math.Max (bottom, y + 1);
                }
            }

            Assert.True (right > left, "Nothing was drawn.");
            return RectangleF.FromLTRB (left / (float) Scale, top / (float) Scale, right / (float) Scale, bottom / (float) Scale);
        }

        private static void AssertInk (RectangleF expected, Action<Graphics> draw)
        {
            var ink = Ink (draw);

            Assert.Equal (expected.Left, ink.Left, 0.15f);
            Assert.Equal (expected.Top, ink.Top, 0.15f);
            Assert.Equal (expected.Right, ink.Right, 0.15f);
            Assert.Equal (expected.Bottom, ink.Bottom, 0.15f);
        }

        private static readonly RectangleF shape = new (3.6f, 4.7f, 9.5f, 7.8f);

        // A 0.2 wide pen reaches 0.1 outside the shape.
        private static RectangleF Outline => RectangleF.Inflate (shape, 0.1f, 0.1f);

        [Fact]
        public void FillEllipse_keeps_fractions ()
        {
            AssertInk (shape, g => g.FillEllipse (Brushes.Black, shape));
            AssertInk (shape, g => g.FillEllipse (Brushes.Black, shape.X, shape.Y, shape.Width, shape.Height));
        }

        [Fact]
        public void DrawEllipse_keeps_fractions ()
        {
            using var pen = new Pen (Color.Black, 0.2f);
            AssertInk (Outline, g => g.DrawEllipse (pen, shape));
            AssertInk (Outline, g => g.DrawEllipse (pen, shape.X, shape.Y, shape.Width, shape.Height));
        }

        [Fact]
        public void DrawRectangle_keeps_fractions ()
        {
            using var pen = new Pen (Color.Black, 0.2f);
            AssertInk (Outline, g => g.DrawRectangle (pen, shape));
            AssertInk (Outline, g => g.DrawRectangle (pen, shape.X, shape.Y, shape.Width, shape.Height));
            AssertInk (Outline, g => g.DrawRectangles (pen, new[] { shape }));
        }

        [Fact]
        public void DrawArc_keeps_fractions ()
        {
            using var pen = new Pen (Color.Black, 0.2f);
            AssertInk (Outline, g => g.DrawArc (pen, shape, 0, 359));
            AssertInk (Outline, g => g.DrawArc (pen, shape.X, shape.Y, shape.Width, shape.Height, 0, 359));
        }

        // The overload with no tension joined the points with straight lines. GDI+ documents it as a tension of 0.5.
        [Fact]
        public void DrawCurve_without_a_tension_is_a_curve_with_tension_one_half ()
        {
            using var pen = new Pen (Color.Black, 0.2f);
            PointF[] points = [new (2, 15), new (7, 5), new (12, 5), new (17, 15)];
            Point[] whole = Array.ConvertAll (points, Point.Round);

            var straight = Ink (g => g.DrawLines (pen, points));
            var curve = Ink (g => g.DrawCurve (pen, points, 0.5f));

            Assert.True (curve.Top < straight.Top - 0.5f, "The curve should rise above its points.");
            Assert.Equal (curve, Ink (g => g.DrawCurve (pen, points)));
            Assert.Equal (curve, Ink (g => g.DrawCurve (pen, whole)));
        }
    }

    public class AmbientFontTests
    {
        // Also found by charting, which caches by font: an unset Font was a new object on every read, so nothing keyed on
        // it ever matched, and each paint built a typeface lookup again. Upstream falls back to one shared default.
        [Fact]
        public void An_unset_Font_is_the_same_object_each_time ()
        {
            using var control = new Control ();
            using var other = new Label ();

            Assert.Same (control.Font, control.Font);
            Assert.Same (control.Font, other.Font);
            Assert.Same (Control.DefaultFont, control.Font);
        }

        [Fact]
        public void An_unset_Font_follows_the_applications_default ()
        {
            using var control = new Control ();
            using var chosen = new Font ("Arial", 12);
            var original = control.Font;

            try {
                Application.SetDefaultFont (chosen);
                Assert.Same (chosen, control.Font);
                Assert.Same (chosen, Control.DefaultFont);
            } finally {
                SystemFonts.SetDefaultFont (null);
            }

            Assert.Same (original, control.Font);
        }

        // SystemFonts hands out a font the caller owns and may dispose, so it must not be the shared one.
        [Fact]
        public void SystemFonts_DefaultFont_is_not_the_shared_font ()
        {
            using var control = new Control ();
            Assert.NotSame (control.Font, SystemFonts.DefaultFont);
        }
    }
}
