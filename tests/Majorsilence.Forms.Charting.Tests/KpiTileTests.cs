using System;
using System.Drawing;
using System.IO;
using System.Linq;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public sealed class KpiTileTests : IDisposable
    {
        private static readonly Color green = Color.FromArgb (0x2C, 0x7D, 0x1E), red = Color.FromArgb (0xCC, 0x30, 0x38);

        private readonly Form form = new () { ClientSize = new Size (400, 300) };

        private readonly KpiTile tile = new () { Title = "Visitors", Location = new Point (10, 10), BackColor = Color.White };

        public KpiTileTests () => form.Controls.Add (tile);

        public void Dispose ()
        {
            form.Dispose ();
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        // A tolerance counts the antialiased pixels of thin text, which in some fonts has none of the exact colour.
        private int Count (Color color, int tolerance = 0)
        {
            form.Show ();
            using var stream = new MemoryStream (HeadlessRenderer.CapturePng (form));
            using var image = new Bitmap (stream);
            return Enumerable.Range (0, image.Width * image.Height).Count (i => {
                var pixel = image.GetPixel (i % image.Width, i / image.Width);
                return Math.Abs (pixel.R - color.R) <= tolerance && Math.Abs (pixel.G - color.G) <= tolerance && Math.Abs (pixel.B - color.B) <= tolerance;
            });
        }

        [Theory]
        [InlineData (120.0, 100.0, 0.2, 1)]
        [InlineData (75.0, 100.0, -0.25, -1)]
        [InlineData (-50.0, -100.0, 0.5, 1)]
        [InlineData (100.0, 100.0, 0.0, 0)]
        [InlineData (100.00001, 100.0, 0.0, 0)]   // as far as the text shows
        public void The_change_is_a_share_of_the_size_of_the_earlier_value (double value, double before, double part, int direction)
        {
            (tile.Value, tile.PreviousValue) = (value, before);
            Assert.Equal (((part > 0 ? "+" : "") + part.ToString ("0.#%"), direction), tile.Change);
        }

        [Fact]
        public void From_zero_the_change_is_an_amount_and_without_both_values_there_is_none ()
        {
            (tile.Value, tile.PreviousValue, tile.ValueFormat) = (12, 0, "0.0");
            Assert.Equal (("+" + 12.ToString ("0.0"), 1), tile.Change);

            tile.PreviousValue = null;
            Assert.Null (tile.Change);
            (tile.Value, tile.PreviousValue) = (null, 5);
            Assert.Null (tile.Change);
            Assert.Equal ("–", tile.ValueText);
        }

        [Theory]
        [InlineData (120, true, true)]
        [InlineData (80, true, false)]
        [InlineData (120, false, false)]
        [InlineData (80, false, true)]
        public void The_arrow_is_green_for_a_change_for_the_better (double value, bool higher, bool good)
        {
            (tile.Value, tile.PreviousValue, tile.HigherIsBetter) = (value, 100, higher);
            Assert.Equal ((good, !good), (Count (green) > 5, Count (red) > 5));
        }

        [Fact]
        public void No_change_has_no_arrow ()
        {
            (tile.Value, tile.PreviousValue) = (100, 100);
            Assert.Equal ((0, 0), (Count (green), Count (red)));
        }

        [Fact]
        public void A_long_number_is_made_smaller_and_not_cut ()
        {
            tile.Value = 1;

            // The columns of the tile that have ink, at the height of the number.
            (int First, int Last) Ink ()
            {
                form.Show ();
                using var stream = new MemoryStream (HeadlessRenderer.CapturePng (form));
                using var image = new Bitmap (stream);
                var scale = image.Width / (float) form.Size.Width;
                var line = (int) Math.Ceiling (tile.Font.GetHeight ());
                var at = form.PointToClient (tile.PointToScreen (Point.Empty));
                var columns = Enumerable.Range (1, tile.Width - 2).Where (x => Enumerable.Range (10 + line * 3 / 2, line).Any (y =>
                    image.GetPixel ((int) ((at.X + x) * scale), (int) ((at.Y + y) * scale)).GetBrightness () < 0.5f)).ToArray ();
                return (columns[0], columns[^1]);
            }

            tile.Value = 88888888888888888;
            tile.ValueFormat = "0";
            var (first, last) = Ink ();
            Assert.InRange (first, 8, 20);
            Assert.InRange (last, tile.Width - 40, tile.Width - 8);
        }

        [Fact]
        public void The_trend_is_a_sparkline_with_the_values_and_their_format ()
        {
            tile.ValueFormat = "0.0";
            tile.Trend = [1, 2, 3];
            var chart = tile.TrendView;

            Assert.True (chart.Sparkline && chart.Visible);
            Assert.Equal ([1, 2, 3], chart.CurrentLayout ().Marks.Select (m => m.Value));
            Assert.Equal (2.ToString ("0.0"), Chart.ToolTipText (chart.CurrentLayout ().Marks[1]));
            Assert.True (new Rectangle (Point.Empty, tile.Size).Contains (chart.Bounds));
            Assert.False (chart.ValueAxis.IncludeZero);

            tile.TrendType = ChartSeriesType.Column;
            Assert.True (chart.ValueAxis.IncludeZero);
            Assert.Throws<ArgumentOutOfRangeException> (() => tile.TrendType = ChartSeriesType.Pie);

            tile.Trend = [];
            Assert.False (chart.Visible);
        }

        [Fact]
        public void A_tile_too_low_for_a_trend_leaves_it_out_until_there_is_room ()
        {
            tile.Trend = [1, 2, 3];
            tile.Height = 70;
            Assert.False (tile.TrendView.Visible);
            tile.Height = 150;
            Assert.True (tile.TrendView.Visible);
        }

        [Fact]
        public void A_screen_reader_is_told_the_number_and_the_change ()
        {
            (tile.Value, tile.PreviousValue, tile.ComparisonText) = (1200, 1000, "since May");
            var accessible = tile.AccessibilityObject;

            Assert.Equal ((AccessibleRole.StaticText, "Visitors"), (accessible.Role, accessible.Name));
            Assert.Equal ($"{1200:#,0}, +{0.2:0.#%} since May", accessible.Value);
        }

        [Theory]
        [InlineData ("title", "color")]
        [InlineData ("value", "color")]
        [InlineData ("good", "color")]
        [InlineData ("bad", "color")]
        public void Each_part_is_painted (string part, string property)
        {
            (tile.Value, tile.PreviousValue) = (part == "bad" ? 80 : 120, 100);
            var color = Color.FromArgb (0xff, 0x00, 0xfe);
            Assert.Equal (0, Count (color, 64));

            var sheet = ThemeStyleSheet.Parse ($"KpiTile::{part} {{ {property}: #ff00fe; }}");
            Assert.Empty (sheet.Diagnostics);
            Theme.ApplyStyleSheet (sheet);
            Assert.NotEqual (0, Count (color, 64));
        }

        [Fact]
        public void The_selector_finds_the_tile_and_its_trend_keeps_the_tiles_background ()
        {
            var type = typeof (ThemeCssSelector).GetProperty ("ControlType", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            Assert.Equal (typeof (KpiTile), type.GetValue (ThemeCssReference.FindSelector ("KpiTile")!));

            tile.Trend = [1, 2, 3];
            Theme.ApplyStyleSheet (ThemeStyleSheet.Parse ("Chart { background-color: #ff00fe; }"));
            Assert.Equal (0, Count (Color.FromArgb (0xff, 0x00, 0xfe)));
            Assert.Equal (tile.BackColor.ToArgb (), tile.TrendView.BackColor.ToArgb ());
        }
    }
}
