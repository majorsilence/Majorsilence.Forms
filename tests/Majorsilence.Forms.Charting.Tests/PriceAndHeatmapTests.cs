using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    // Candlesticks, OHLC and heatmaps.
    public class PriceAndHeatmapTests
    {
        private const float Close = 0.05f;

        private static Chart Prices (ChartSeriesType type = ChartSeriesType.Candlestick)
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("Price", type);
            series.Points.AddPrices ("A", 100, 120, 90, 110);
            series.Points.AddPrices ("B", 110, 115, 95, 100);
            return chart;
        }

        private static Chart Heat (params double?[][] rows)
        {
            var chart = new Chart ();

            for (var i = 0; i < rows.Length; i++)
                chart.AddSeries ("Row " + (i + 1).ToString (CultureInfo.InvariantCulture), ChartSeriesType.Heatmap, rows[i]);

            return chart;
        }

        private static TrapezoidMark[] Cells (ChartLayout layout) => layout.Marks.Cast<TrapezoidMark> ().ToArray ();

        [Fact]
        public void A_candle_has_its_four_prices_where_they_are_and_says_which_way_it_went ()
        {
            var chart = Prices ();
            (chart.ValueAxis.Minimum, chart.ValueAxis.Maximum) = (80, 130);
            var layout = chart.Arrange ();
            var bars = layout.Bars ();
            float At (double value) => layout.PlotArea.Bottom - (float) (value - 80) / 50 * layout.PlotArea.Height;

            Assert.Equal ((At (120), At (90)), (bars[0].Bounds.Top, bars[0].Bounds.Bottom), (a, b) => Math.Abs (a.Item1 - b.Item1) < Close && Math.Abs (a.Item2 - b.Item2) < Close);
            Assert.Equal (At (110), bars[0].PlaceOf (bars[0].Box!.Top), Close);
            Assert.Equal (At (100), bars[0].PlaceOf (bars[0].Box!.Bottom), Close);
            Assert.True (bars[0].Box!.Rose);
            Assert.False (bars[1].Box!.Rose);
            Assert.NotEqual (bars[0].Color, bars[1].Color);
            Assert.Equal ("A, Price: 110 (open 100, high 120, low 90)", Chart.Describe (bars[0]));

            chart.Series[0].DecreaseColor = Color.Maroon;
            Assert.Equal (Color.Maroon, chart.Arrange ().Bars ()[1].Color);
        }

        [Fact]
        public void Prices_do_not_bring_zero_in_unless_something_else_does ()
        {
            var chart = Prices ();
            Assert.True (chart.Arrange ().Scale!.Minimum >= 80);
            chart.AddSeries ("Sold", ChartSeriesType.Column, 5, 8);
            Assert.Equal (0, chart.Arrange ().Scale!.Minimum);
        }

        [Fact]
        public void Dates_are_side_by_side_without_gaps ()
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("", ChartSeriesType.Candlestick);
            foreach (var day in new[] { 5, 6, 9, 10 })   // a weekend between them
                series.Points.AddPrices (new DateTime (2026, 3, day), 1, 3, 1, 2);
            var bars = chart.Arrange ().Bars ();

            Assert.Equal (bars[1].Place - bars[0].Place, bars[2].Place - bars[1].Place, Close);
            chart.CategoryAxis.Kind = ChartAxisKind.DateTime;
            bars = chart.Arrange ().Bars ();
            Assert.Equal (3 * (bars[1].Place - bars[0].Place), bars[2].Place - bars[1].Place, 0.1f);
        }

        [Fact]
        public void A_point_without_all_four_prices_is_left_out ()
        {
            var chart = Prices ();
            chart.Series[0].Points.AddPrices ("C", null, 5, 1, 2);
            Assert.Equal (2, chart.Arrange ().Marks.Count);
        }

        private sealed record Day (string Name, double First, double Top, double Bottom, double Last, double Doubt);

        [Fact]
        public void Prices_and_errors_can_be_bound ()
        {
            using var chart = new Chart { Size = new Size (400, 300), DataSource = new[] { new Day ("A", 4, 9, 2, 7, 1.5) } };
            chart.Series.Add (new ChartSeries ("", ChartSeriesType.Ohlc) { CategoryMember = "Name", ValueMember = "Last", OpenMember = "First", HighMember = "Top", LowMember = "Bottom", ErrorMember = "Doubt" });
            chart.CurrentLayout ();
            var point = chart.Series[0].Points[0];

            Assert.Equal ((4, 9, 2, 7), (point.Open, point.High, point.Low, point.Value));
            Assert.Equal ((1.5, 1.5), (point.ErrorBelow, point.ErrorAbove));
        }

        [Fact]
        public void A_rising_candle_is_hollow_and_a_falling_one_filled ()
        {
            using var chart = Prices ();
            (chart.Size, chart.BackColor, chart.ForeColor) = (new Size (400, 300), Color.White, Color.Black);
            chart.ValueAxis.ShowGridLines = false;
            (chart.Series[0].Color, chart.Series[0].DecreaseColor) = (Color.Blue, Color.Red);
            var bars = chart.CurrentLayout ().Bars ();
            using var candles = chart.ToBitmap (chart.Size);
            Color Beside (Drawing.Bitmap image, BarMark bar) => image.GetPixel ((int) bar.Anchor.X + 5, (int) ((bar.PlaceOf (bar.Box!.Top) + bar.PlaceOf (bar.Box.Bottom)) / 2));

            Assert.Equal (Color.White.ToArgb (), Beside (candles, bars[0]).ToArgb ());
            Assert.Equal (Color.Red.ToArgb (), Beside (candles, bars[1]).ToArgb ());

            // The ticks of the other type: the open on the left, the close on the right.
            chart.Series[0].ChartType = ChartSeriesType.Ohlc;
            var first = chart.CurrentLayout ().Bars ()[0];
            using var ticks = chart.ToBitmap (chart.Size);
            bool Ink (float x, float y) => Enumerable.Range (-1, 3).Any (d => ticks.GetPixel ((int) x, (int) y + d).R < 128);
            var (close, open) = (first.PlaceOf (first.Box!.Top), first.PlaceOf (first.Box.Bottom));
            Assert.True (Ink (first.Anchor.X - 6, open) && Ink (first.Anchor.X + 6, close));
            Assert.False (Ink (first.Anchor.X + 6, open) || Ink (first.Anchor.X - 6, close));
        }

        // ── Heatmap ────────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void Cells_fill_the_plot_in_rows_from_the_top ()
        {
            var layout = Heat ([1, 2, 3], [4, null, 6]).Arrange ();
            var cells = Cells (layout);
            var plot = layout.PlotArea;

            Assert.Equal (5, cells.Length);
            Assert.Equal (plot.X, cells[0].Bounds.X, Close);
            Assert.Equal (plot.Y, cells[0].Bounds.Y, Close);
            Assert.Equal (plot.Width / 3, cells[0].Bounds.Width, Close);
            Assert.Equal (plot.Height / 2, cells[0].Bounds.Height, Close);
            Assert.Equal (plot.Bottom, cells[^1].Bounds.Bottom, Close);
            Assert.Equal (plot.Right, cells[^1].Bounds.Right, Close);
            Assert.Equal (["Row 1", "Row 2"], layout.ValueLabels.Select (l => l.Text));
            Assert.Equal (["A", "B", "C"], layout.CategoryLabels.Select (l => l.Text));
            Assert.Equal (cells[0].Anchor.Y, layout.ValueLabels[0].Location.Y, Close);
            Assert.All (layout.ValueLabels, l => Assert.True (l.Location.X - l.Size.Width >= 0));
            Assert.Equal ("C, Row 2: 6", Chart.Describe (cells[^1]));
        }

        [Fact]
        public void The_colour_goes_from_low_to_high_and_stops_at_fixed_ends ()
        {
            var chart = Heat ([0, 50, 100, 400]);
            (chart.ColorScale.LowColor, chart.ColorScale.HighColor, chart.ColorScale.Maximum) = (Color.Black, Color.White, 100);
            var cells = Cells (chart.Arrange ());

            Assert.Equal ([0, 127, 255, 255], cells.Select (c => (int) c.Color.R));
            chart.Series[0].Points[0].Color = Color.Red;
            Assert.Equal (Color.Red, chart.Arrange ().Marks[0].Color);
        }

        [Fact]
        public void With_a_middle_the_same_distance_is_the_same_strength_either_way ()
        {
            var chart = Heat ([-10, 0, 10, 100]);
            (chart.ColorScale.LowColor, chart.ColorScale.MiddleColor, chart.ColorScale.HighColor, chart.ColorScale.Middle) = (Color.FromArgb (200, 0, 0), Color.Black, Color.FromArgb (0, 0, 200), 0);
            var cells = Cells (chart.Arrange ());

            Assert.Equal (cells[0].Color.R, cells[2].Color.B);
            Assert.InRange (cells[0].Color.R, 15, 25);
            Assert.Equal (Color.Black.ToArgb (), cells[1].Color.ToArgb ());
            Assert.Equal (200, cells[3].Color.B);
        }

        [Theory]
        [InlineData (ChartLegendPosition.Bottom)]
        [InlineData (ChartLegendPosition.Top)]
        [InlineData (ChartLegendPosition.Left)]
        [InlineData (ChartLegendPosition.Right)]
        public void The_legend_says_what_the_colours_mean (ChartLegendPosition position)
        {
            var chart = Heat ([0, 20, 80]);
            chart.Legend.Position = position;
            var layout = chart.Arrange ();
            var bar = layout.ColorBar!;

            Assert.Empty (layout.Legend);
            Assert.Equal (("0", "80"), (bar.Labels[0].Text, bar.Labels[^1].Text));
            Assert.Equal (layout.Marks[0].Color, bar.Colors[0]);
            Assert.Equal (layout.Marks[2].Color, bar.Colors[^1]);
            Assert.False (bar.Bounds.IntersectsWith (layout.PlotArea));
            Assert.All (bar.Labels, l => Assert.False (layout.PlotArea.Contains (l.Location)));
            Assert.True (bar.Vertical ? bar.Labels[0].Location.Y > bar.Labels[^1].Location.Y : bar.Labels[0].Location.X < bar.Labels[^1].Location.X);

            chart.Legend.Visible = false;
            Assert.Null (chart.Arrange ().ColorBar);
        }

        [Fact]
        public void A_value_is_written_where_it_fits_in_black_or_white ()
        {
            var chart = Heat ([0, 100]);
            chart.Series[0].ShowLabels = true;
            (chart.ColorScale.LowColor, chart.ColorScale.HighColor) = (Color.White, Color.Black);
            Assert.Equal ([Color.Black, Color.White], chart.Arrange ().DataLabels.Select (l => l.Color!.Value));
            // There is still room for one digit, but not for three.
            Assert.Equal (["0"], chart.Arrange (60, 300).DataLabels.Select (l => l.Text));

            // Between two others it would run into them.
            chart = Heat ([1, 1000000, 1]);
            chart.Series[0].ShowLabels = true;
            Assert.Equal (["1", "1"], chart.Arrange (120, 300).DataLabels.Select (l => l.Text));
        }

        [Fact]
        public void The_arrow_keys_move_over_the_grid ()
        {
            using var on = new ChartOnForm ();
            on.Chart.AddSeries ("Top", ChartSeriesType.Heatmap, 1, 2, 3);
            on.Chart.AddSeries ("Bottom", ChartSeriesType.Heatmap, 4, 5, 6);
            on.Show ();
            on.Keys (Keys.Right, Keys.Right, Keys.Down);   // the first goes to the first cell

            Assert.Equal (5, on.Chart.FocusedMark!.Value);
        }

        [Fact]
        public void Each_row_is_a_group_to_a_screen_reader ()
        {
            using var chart = Heat ([1, 2], [3, 4]);
            chart.Size = new Size (400, 300);
            var rows = Enumerable.Range (0, chart.AccessibilityObject.GetChildCount ()).Select (i => chart.AccessibilityObject.GetChild (i)!).ToArray ();

            Assert.Equal (["Row 1", "Row 2"], rows.Select (r => r.Name));
            Assert.Equal ("B, Row 1: 2", rows[0].GetChild (1)!.Name);
        }

        [Fact]
        public void What_a_heatmap_cannot_do_is_explained ()
        {
            var chart = Heat ([1, 2]);
            chart.AddSeries ("Line", ChartSeriesType.Line, 1, 2);
            Assert.Contains ("cannot be combined", chart.Arrange ().Message, StringComparison.Ordinal);

            chart = new Chart ();
            chart.AddPoints ("", ChartSeriesType.Heatmap, (1, 2));
            chart.CategoryAxis.Kind = ChartAxisKind.Number;
            Assert.Contains ("category axis", chart.Arrange ().Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Odd_heatmaps_can_be_drawn ()
        {
            foreach (var chart in new[] { Heat ([5]), Heat ([0, 0]), Heat ([double.NaN, 3]), Heat ([.. Enumerable.Range (0, 300).Select (i => (double?) i)], [1]) }) {
                foreach (var size in new[] { new Size (400, 300), new Size (40, 30), new Size (3, 3) })
                    chart.ToBitmap (size).Dispose ();

                chart.Sparkline = true;
                chart.ColorScale.Middle = 2;
                chart.ToBitmap (new Size (100, 40)).Dispose ();
            }
        }

        private static Chart Boxes ()
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("", ChartSeriesType.BoxPlot);
            series.Points.AddBox ("A", [1, 2, 3, 4, 20]);
            series.Points.AddBox ("B", [2, 3, 5, 6, 7]);
            return chart;
        }

        private static Chart Bins ()
        {
            var chart = new Chart ();
            chart.Series.Add ("", ChartSeriesType.Histogram).Points.AddBinsOfWidth ([0.5, 1.5, 1.6], 1);
            return chart;
        }

        [Fact]
        public void New_types_can_be_zoomed ()
        {
            foreach (var chart in new[] { Prices (), Prices (ChartSeriesType.Ohlc), Heat ([1, 2], [3, 4]), Boxes (), Bins () }) {
                var whole = chart.Arrange ();
                chart.CategoryAxis.Zoom (1, 2);
                var zoomed = chart.Arrange ();
                var type = chart.Series[0].ChartType;

                // The second of two fills the plot, so it is twice as far from the first, which is out of view.
                var (before, after) = (whole.Marks[1].Place - whole.Marks[0].Place, zoomed.Marks[1].Place - zoomed.Marks[0].Place);
                Assert.True (Math.Abs (after / before - 2) < 0.1, $"{type}: {before} {after}");
                Assert.Equal (zoomed.PlotArea.X + zoomed.PlotArea.Width / 2, zoomed.Marks[1].Place, 0.5f);
                Assert.Null (zoomed.HitTest (new PointF (zoomed.Marks[0].Place, zoomed.Marks[0].Anchor.Y)));
                chart.ToBitmap (new Size (300, 200)).Dispose ();
            }
        }

        [Fact]
        public void New_types_print_in_light_colours ()
        {
            foreach (var chart in new[] { Prices (), Prices (ChartSeriesType.Ohlc), Heat ([1, 2], [3, 100]), Boxes (), Bins () }) {
                (chart.BackColor, chart.ForeColor, chart.Legend.Visible) = (Color.Black, Color.White, false);
                chart.ToBitmap (new Size (400, 300)).Dispose ();
                using var page = new Drawing.Bitmap (400, 300);

                using (var g = Drawing.Graphics.FromImage (page)) {
                    g.Clear (Color.White);
                    chart.DrawForPrint (g, new RectangleF (0, 0, 400, 300));
                }

                var dark = 0;
                var ink = 0;

                for (var y = 0; y < page.Height; y += 2)
                    for (var x = 0; x < page.Width; x += 2) {
                        var c = page.GetPixel (x, y);
                        ink += c.ToArgb () != Color.White.ToArgb () ? 1 : 0;
                        dark += c.GetBrightness () < 0.2f ? 1 : 0;
                    }

                Assert.True (ink > 300 && dark < 1500, $"{chart.Series[0].ChartType}: {ink} {dark}");
            }
        }

        [Fact]
        public void New_types_are_whole_halfway_through_an_animation ()
        {
            foreach (var chart in new[] { Prices (), Heat ([1, 2], [3, 4]) }) {
                var to = chart.Arrange ();
                var half = ChartTransition.Create (null, to)!.At (0.5f);
                Assert.Equal (to.Marks.Count, half.Marks.Count);

                // The parts are as far along the shorter bar as they will be along the whole one.
                if (half.Marks[0] is BarMark { Box: { } box } bar && to.Marks[0] is BarMark whole) {
                    Assert.True (bar.Bounds.Height < whole.Bounds.Height);
                    Assert.Equal ((whole.PlaceOf (box.Bottom) - whole.Bounds.Y) / whole.Bounds.Height, (bar.PlaceOf (box.Bottom) - bar.Bounds.Y) / bar.Bounds.Height, 0.001f);
                }
            }
        }
    }
}
