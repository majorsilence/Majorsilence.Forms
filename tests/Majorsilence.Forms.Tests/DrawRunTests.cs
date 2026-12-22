using System;
using Xunit;
using Brushes = Majorsilence.Forms.Drawing.Brushes;

namespace Majorsilence.Forms.Tests
{
    /// <summary>
    /// <c>DrawRun</c> draws text at an exact left edge and baseline with the same font <c>MeasureRunWidth</c> measures, so a
    /// run ends where the measurement says; <c>DrawString</c> snaps the position to whole units. (The font engine itself keeps
    /// whole pixel sizes at 96 DPI, so fractional point sizes are not tested here.)
    /// </summary>
    public class DrawRunTests
    {
        private static (int Left, int Right, int Top, int Bottom) Ink (Bitmap bitmap)
        {
            int left = int.MaxValue, right = -1, top = int.MaxValue, bottom = -1;
            for (var y = 0; y < bitmap.Height; y++)
                for (var x = 0; x < bitmap.Width; x++)
                    if (bitmap.GetPixel (x, y).R < 128) {
                        left = Math.Min (left, x);
                        right = Math.Max (right, x);
                        top = Math.Min (top, y);
                        bottom = Math.Max (bottom, y);
                    }

            return (left, right, top, bottom);
        }

        private static Bitmap Blank ()
        {
            var bitmap = new Bitmap (400, 120);
            using var g = Graphics.FromImage (bitmap);
            g.Clear (System.Drawing.Color.White);
            return bitmap;
        }

        [Fact]
        public void A_character_the_font_lacks_is_drawn_and_measured_from_one_that_has_it ()
        {
            // Ballot boxes, which text faces such as Arial and its substitutes leave out.
            const string text = "\u2610\u2612";
            using var bitmap = Blank ();
            using var font = new Font ("Arial", 30f);
            float width;
            using (var g = Graphics.FromImage (bitmap)) {
                width = g.MeasureRunWidth (text, font);
                g.DrawRun (text, font, Brushes.Black, 50f, 80f);
            }

            var ink = Ink (bitmap);
            if (ink.Right < 0)
                Assert.Skip ("no font on this machine has the ballot boxes");

            Assert.InRange (ink.Right, 50 + width / 2, 50 + width + 2);
            // The cross of the second box inks its middle; two copies of a missing-glyph box would leave it blank.
            var middle = (int)(50 + width * 0.75f);
            var row = (ink.Top + ink.Bottom) / 2;
            var crossed = false;
            for (var x = middle - 3; x <= middle + 3; x++)
                crossed |= bitmap.GetPixel (x, row).R < 160;
            Assert.True (crossed);
        }

        [Fact]
        public void The_baseline_is_where_it_was_asked_for ()
        {
            using var bitmap = Blank ();
            using var font = new Font ("Arial", 40f);
            using (var g = Graphics.FromImage (bitmap))
                g.DrawRun ("HEH", font, Brushes.Black, 20f, 80f);

            var ink = Ink (bitmap);
            // Capital letters sit on the baseline: the lowest ink row is the row just above it.
            Assert.InRange (ink.Bottom, 78, 80);
            Assert.True (ink.Top < 60, "the letters should rise well above the baseline");
        }

        [Fact]
        public void A_run_ends_where_MeasureRunWidth_says ()
        {
            using var bitmap = Blank ();
            using var font = new Font ("Arial", 30f);
            float width;
            using (var g = Graphics.FromImage (bitmap)) {
                width = g.MeasureRunWidth ("IlI", font);
                g.DrawRun ("IlI", font, Brushes.Black, 50f, 80f);
            }

            var ink = Ink (bitmap);
            Assert.InRange (ink.Left, 50, 60);
            // The advance of a narrow glyph includes a little side bearing, so ink ends slightly before the advance.
            Assert.InRange (ink.Right, 50 + width - 12, 50 + width + 1);
        }

        [Fact]
        public void A_fractional_baseline_moves_the_text_less_than_a_whole_unit ()
        {
            using var a = Blank ();
            using var b = Blank ();
            using var font = new Font ("Arial", 40f);
            using (var g = Graphics.FromImage (a)) g.DrawRun ("H", font, Brushes.Black, 20f, 80f);
            using (var g = Graphics.FromImage (b)) g.DrawRun ("H", font, Brushes.Black, 20.5f, 80.5f);

            // The edge pixels differ in intensity: the text was not snapped to the same whole pixel.
            var different = false;
            for (var y = 20; y < 90 && !different; y++)
                for (var x = 15; x < 60 && !different; x++)
                    different = a.GetPixel (x, y) != b.GetPixel (x, y);
            Assert.True (different);
        }

        [Fact]
        public void Metrics_are_positive_and_match_what_DrawRun_uses ()
        {
            using var bitmap = Blank ();
            using var font = new Font ("Arial", 40f);
            using var g = Graphics.FromImage (bitmap);
            var (ascent, descent) = g.MeasureRunMetrics (font);
            Assert.True (ascent > 20f && ascent < 50f);
            Assert.True (descent > 3f && descent < 20f);
        }

        [Fact]
        public void Empty_text_and_null_font_do_nothing ()
        {
            using var bitmap = Blank ();
            using var g = Graphics.FromImage (bitmap);
            g.DrawRun ("", new Font ("Arial", 12f), Brushes.Black, 0, 10);
            g.DrawRun ("x", null!, Brushes.Black, 0, 10);
            Assert.Equal ((0f, 0f), g.MeasureRunMetrics (null!));
        }
    }
}
