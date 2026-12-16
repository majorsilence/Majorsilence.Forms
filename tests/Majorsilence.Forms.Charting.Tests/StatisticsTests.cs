using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    // Histograms, box plots, error bars and trends.
    public class StatisticsTests
    {
        private const float Close = 0.05f;

        private static (double, double, double)[] Bins (IEnumerable<double> values, int? about = null)
        {
            var series = new ChartSeries ("", ChartSeriesType.Histogram);
            series.Points.AddBins (values, about);
            return series.Points.Select (p => (p.X!.Value, p.XEnd!.Value, p.Value!.Value)).ToArray ();
        }

        private static string[] StaticTexts (Chart chart) => Enumerable.Range (0, chart.AccessibilityObject.GetChildCount ()).Select (i => chart.AccessibilityObject.GetChild (i)!)
            .Where (c => c.Role == AccessibleRole.StaticText).Select (c => c.Name!).ToArray ();

        // ── Histogram ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void A_value_on_an_edge_is_counted_in_the_bin_that_starts_there_and_the_highest_in_the_last ()
        {
            Assert.Equal ([(0, 1, 1), (1, 2, 2), (2, 3, 0), (3, 4, 2)], Bins ([0, 1, 1.5, 3, 4], 4));
        }

        [Fact]
        public void Edges_are_round_even_when_a_fraction_cannot_be_written_exactly ()
        {
            var bins = Bins ([0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7], 6);

            Assert.Equal ([1, 1, 1, 1, 1, 2], bins.Select (b => b.Item3));
            Assert.Equal (0.3, bins[2].Item1, 1e-12);
        }

        [Fact]
        public void The_number_of_bins_is_chosen_from_the_spread_and_not_by_far_values ()
        {
            var random = new Random (3);
            var values = Enumerable.Range (0, 500).Select (_ => random.NextDouble () + random.NextDouble ()).ToList ();
            var usual = Bins (values);
            values.Add (6);
            var with_far = Bins (values);

            Assert.InRange (usual.Length, 8, 25);
            Assert.Equal (usual[1].Item2 - usual[1].Item1, with_far[1].Item2 - with_far[1].Item1, 1e-9);
            Assert.Equal (501, with_far.Sum (b => b.Item3));
        }

        [Fact]
        public void Odd_sets_of_values_have_bins_too ()
        {
            Assert.Empty (Bins ([]));
            Assert.Empty (Bins ([double.NaN, double.PositiveInfinity]));
            Assert.Equal (3, Assert.Single (Bins ([5, 5, 5])).Item3);
            Assert.Equal (2, Assert.Single (Bins ([0, 0])).Item3);
            Assert.Equal (4, Bins ([-3, -2, -1, -1]).Sum (b => b.Item3));
            Assert.InRange (Bins ([1, 1, 1, 1, 1, 1, 1, 1e12]).Length, 1, 100);
            Assert.InRange (Bins ([1, 2, 3, 4, 5, 6, 7, 1e9]).Length, 1, 150);
            Assert.Throws<ArgumentOutOfRangeException> (() => Bins ([1], 0));
        }

        [Fact]
        public void Bins_of_the_same_width_line_up_between_series ()
        {
            var (one, two) = (new ChartSeries (""), new ChartSeries (""));
            one.Points.AddBinsOfWidth ([3, 14, 25], 10);
            two.Points.AddBinsOfWidth ([17, 41], 10);

            Assert.Equal ([0, 10, 20], one.Points.Select (p => p.X!.Value));
            Assert.Equal ([10, 20, 30, 40], two.Points.Select (p => p.X!.Value));
            Assert.Equal ([1, 0, 0, 1], two.Points.Select (p => p.Value!.Value));
            Assert.Equal (50, two.Points[^1].XEnd);

            two.Points.Clear ();
            two.Points.AddBinsOfWidth ([], 10);
            Assert.Empty (two.Points);
            Assert.Throws<ArgumentOutOfRangeException> (() => two.Points.AddBinsOfWidth ([1], 0));
            Assert.Throws<ArgumentOutOfRangeException> (() => two.Points.AddBinsOfWidth ([0, 1e9], 1));
        }

        [Fact]
        public void One_histogram_shows_through_another_but_is_solid_alone ()
        {
            using var chart = new Chart { Size = new Size (400, 300), BackColor = Color.White, ForeColor = Color.Black };
            chart.ValueAxis.ShowGridLines = false;

            foreach (var color in new[] { Color.Red, Color.Blue }) {
                var series = chart.Series.Add ("", ChartSeriesType.Histogram);
                series.Color = color;
                series.Points.AddBinsOfWidth ([5, 5, 5], 10);
            }

            Color Middle ()
            {
                using var image = chart.ToBitmap (chart.Size);
                var at = chart.CurrentLayout ().Bars ()[0].Anchor;
                var bounds = chart.CurrentLayout ().Bars ()[0].Bounds;
                return image.GetPixel ((int) at.X, (int) (bounds.Y + bounds.Height / 2));
            }

            var both = Middle ();
            Assert.True (both.R > 60 && both.B > both.R, both.ToString ());
            chart.Series[1].Visible = false;
            Assert.Equal (Color.Red.ToArgb (), Middle ().ToArgb ());
        }

        [Fact]
        public void Bars_fill_their_bins_on_a_number_axis_and_stand_on_zero ()
        {
            var chart = new Chart ();
            chart.Series.Add ("", ChartSeriesType.Histogram).Points.AddBins ([1, 2, 2, 3, 3, 3, 5], 5);
            chart.ValueAxis.IncludeZero = false;
            var layout = chart.Arrange ();
            var bars = layout.Bars ();

            Assert.Equal (1, layout.XScale!.Minimum);
            Assert.Equal (5, layout.XScale.Maximum);
            Assert.Equal (layout.PlotArea.Left, bars[0].Bounds.Left, Close);
            Assert.Equal (layout.PlotArea.Right, bars[^1].Bounds.Right, Close);
            Assert.Equal (bars[0].Bounds.Right, bars[1].Bounds.Left, Close);
            Assert.Equal (3, bars[2].Bounds.Height / bars[0].Bounds.Height, 0.01);
            Assert.Equal (0, layout.Scale!.Minimum);
            Assert.Equal (bars[1].Bounds.X + bars[1].Bounds.Width / 2, bars[1].Place, Close);
        }

        [Fact]
        public void A_bin_is_called_by_its_two_ends ()
        {
            var chart = new Chart ();
            chart.Series.Add ("", ChartSeriesType.Histogram).Points.AddBins ([10, 15, 30], 2);

            Assert.Equal ("10 – 20, 2", Chart.Describe (chart.Arrange ().Marks[0]));
        }

        [Fact]
        public void A_bin_can_be_a_span_of_dates ()
        {
            var chart = new Chart ();
            chart.Series.Add ("", ChartSeriesType.Histogram).Points.Add (new ChartPoint (new DateTime (2026, 3, 1), 4) { XEnd = new DateTime (2026, 4, 1).ToOADate () });

            Assert.IsType<DateScale> (chart.Arrange ().XScale);
        }

        // ── Box plot ───────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void A_box_is_worked_out_as_a_spreadsheet_does ()
        {
            var box = ChartBox.FromValues ([7, 1, 3, 5, 4, 2, 6, 8, 30])!;

            Assert.Equal ((1, 3, 5, 7, 8), (box.Lower, box.FirstQuartile, box.Median, box.ThirdQuartile, box.Upper));
            Assert.Equal ([30], box.Outliers);
            Assert.Equal (1.75, ChartBox.FromValues ([1, 2, 3, 4])!.FirstQuartile);
            Assert.Null (ChartBox.FromValues ([double.NaN]));
            Assert.Equal (4, ChartBox.FromValues ([4])!.Upper);
        }

        [Fact]
        public void A_whisker_never_ends_inside_the_box ()
        {
            var random = new Random (11);

            for (var i = 0; i < 2000; i++)
                Assert.NotNull (ChartBox.FromValues (Enumerable.Range (0, random.Next (1, 9)).Select (_ => Math.Pow (random.NextDouble (), 6) * 100)));
        }

        [Fact]
        public void The_numbers_of_a_box_must_be_in_order ()
        {
            Assert.Throws<ArgumentException> (() => new ChartBox (1, 2, 5, 4, 6));
            Assert.Throws<ArgumentException> (() => new ChartBox (3, 2, 5, 6, 7));
            Assert.Throws<ArgumentException> (() => new ChartBox (double.NaN, 2, 3, 4, 6));
        }

        [Fact]
        public void Each_part_of_a_box_is_level_with_its_number ()
        {
            var chart = new Chart ();
            (chart.ValueAxis.Minimum, chart.ValueAxis.Maximum) = (0, 100);
            chart.Series.Add ("", ChartSeriesType.BoxPlot).Points.Add (new ChartPoint ("A", null) { Box = new ChartBox (20, 40, 50, 70, 80, [95, 5]) });
            var layout = chart.Arrange ();
            var bar = layout.Bars ()[0];
            float At (double value) => layout.PlotArea.Bottom - (float) value / 100 * layout.PlotArea.Height;

            Assert.Equal (At (80), bar.Bounds.Top, Close);
            Assert.Equal (At (20), bar.Bounds.Bottom, Close);
            Assert.Equal (At (70), bar.PlaceOf (bar.Box!.Top), Close);
            Assert.Equal (At (40), bar.PlaceOf (bar.Box.Bottom), Close);
            Assert.Equal (At (50), bar.PlaceOf (bar.Box.Middle!.Value), Close);
            Assert.Equal ([At (95), At (5)], bar.Box.Outliers.Select (bar.PlaceOf), (a, b) => Math.Abs (a - b) < Close);
            Assert.Same (bar, layout.HitTest (new PointF (bar.Anchor.X, At (95))));
            Assert.Equal (50, bar.Value);
        }

        [Fact]
        public void The_axis_reaches_the_outliers_and_need_not_have_zero ()
        {
            var chart = new Chart ();
            chart.ValueAxis.IncludeZero = false;
            chart.Series.Add ("", ChartSeriesType.BoxPlot).Points.Add (new ChartPoint ("A", null) { Box = new ChartBox (120, 140, 150, 170, 180, [295]) });
            var scale = chart.Arrange ().Scale!;

            Assert.True (scale.Minimum >= 100 && scale.Maximum >= 295, $"{scale.Minimum} {scale.Maximum}");
        }

        [Fact]
        public void A_label_is_past_the_outliers ()
        {
            var chart = new Chart ();
            chart.ValueAxis.Maximum = 200;
            var series = chart.Series.Add ("", ChartSeriesType.BoxPlot);
            series.ShowLabels = true;
            series.Points.Add (new ChartPoint ("A", null) { Box = new ChartBox (20, 40, 50, 70, 80, [120]) });
            var layout = chart.Arrange ();
            var label = Assert.Single (layout.DataLabels);

            Assert.Equal ("50", label.Text);
            Assert.True (label.Location.Y + 7 < layout.Bars ()[0].Reach.Top);
        }

        [Fact]
        public void A_label_is_above_a_box_below_zero_and_under_one_that_fills_the_axis ()
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("", ChartSeriesType.BoxPlot);
            series.ShowLabels = true;
            series.Points.Add (new ChartPoint ("A", null) { Box = new ChartBox (-80, -70, -50, -40, -30) });
            (chart.ValueAxis.Minimum, chart.ValueAxis.Maximum) = (-100, 0);
            var layout = chart.Arrange ();
            Assert.True (Assert.Single (layout.DataLabels).Location.Y < layout.Bars ()[0].Bounds.Top);

            chart.ValueAxis.Maximum = -30;
            layout = chart.Arrange ();
            Assert.True (Assert.Single (layout.DataLabels).Location.Y > layout.Bars ()[0].Bounds.Bottom);
        }

        [Fact]
        public void A_box_is_described_in_words ()
        {
            var chart = new Chart ();
            chart.Series.Add ("Gate", ChartSeriesType.BoxPlot).Points.Add (new ChartPoint ("A", null) { Box = new ChartBox (2, 4, 5, 7, 8, [12]) });

            Assert.Equal ("A, Gate: median 5, middle half 4 – 7, whiskers 2 – 8, outliers 12", Chart.Describe (chart.Arrange ().Marks[0]));
        }

        // ── Error bars ─────────────────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData (ChartSeriesType.Column)]
        [InlineData (ChartSeriesType.Bar)]
        [InlineData (ChartSeriesType.Line)]
        [InlineData (ChartSeriesType.Scatter)]
        public void An_error_bar_goes_as_far_as_it_says_and_the_axis_with_it (ChartSeriesType type)
        {
            var chart = Charts.With (type, 100, 100);
            (chart.Series[0].Points[0].ErrorBelow, chart.Series[0].Points[0].ErrorAbove) = (50, 150);
            var layout = chart.Arrange ();
            var error = layout.Marks[0].Error!.Value;
            var full = layout.Horizontal ? layout.PlotArea.Width : layout.PlotArea.Height;

            Assert.True (layout.Scale!.Maximum >= 250);
            Assert.Equal (200 / layout.Scale.Maximum * full, Math.Abs (error.High - error.Low), 0.1);
            Assert.Null (layout.Marks[1].Error);
            Assert.Contains ("100 (+150, −50)", Chart.Describe (layout.Marks[0]), StringComparison.Ordinal);

            chart.Series[0].Points[0].SetError (5);
            Assert.Contains ("100 ± 5", Chart.Describe (chart.Arrange ().Marks[0]), StringComparison.Ordinal);
        }

        [Theory]
        [InlineData (ChartSeriesType.Column)]
        [InlineData (ChartSeriesType.Line)]
        public void A_label_is_past_the_error_bar (ChartSeriesType type)
        {
            var chart = Charts.With (type, 50, 100);
            chart.Series[0].ShowLabels = true;
            chart.Series[0].Points[0].SetError (30);
            var layout = chart.Arrange ();

            Assert.True (layout.DataLabels[0].Location.Y + 7 <= layout.Marks[0].Error!.Value.High);
        }

        [Fact]
        public void Stacked_series_have_no_error_bars_or_trends ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 20, 30);
            chart.Series[0].Points[0].SetError (500);
            chart.Series[0].Trend = new ChartTrend (name: "Trend");
            chart.Stacking = ChartStacking.Stacked;
            var layout = chart.Arrange ();

            Assert.Null (layout.Marks[0].Error);
            Assert.True (layout.Scale!.Maximum < 100);
            Assert.Empty (layout.Trends);
            Assert.DoesNotContain (layout.Legend, e => e.Text == "Trend");
        }

        [Fact]
        public void On_a_logarithmic_axis_an_error_bar_past_zero_goes_to_the_end ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 10, 100);
            chart.ValueAxis.Logarithmic = true;
            chart.Series[0].Points[0].SetError (20);
            var layout = chart.Arrange ();

            Assert.Equal (layout.PlotArea.Bottom, layout.Marks[0].Error!.Value.Low, Close);
        }

        // ── Trends ─────────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void A_straight_trend_is_the_least_squares_line ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 1, 3, 2, 5, 4);
            chart.Series[0].Trend = new ChartTrend ();
            var layout = chart.Arrange ();
            var trend = Assert.Single (layout.Trends);

            // By hand: the mean is 3 and the slope 8 / 10.
            Assert.Equal (1.4, trend.First, 1e-9);
            Assert.Equal (4.6, trend.Last, 1e-9);
            Assert.Equal (2, trend.Points.Length);
            Assert.Equal (layout.Markers ()[0].Center.X, trend.Points[0].X, Close);
            Assert.Equal (layout.Markers ()[^1].Center.X, trend.Points[1].X, Close);
        }

        [Fact]
        public void Points_of_a_line_are_on_its_own_trend ()
        {
            var chart = Charts.With (ChartSeriesType.Bar, 10, 20, 30);
            chart.Series[0].Trend = new ChartTrend ();
            var layout = chart.Arrange ();
            var bars = layout.Bars ();

            Assert.Equal (bars[0].Bounds.Right, layout.Trends[0].Points[0].X, Close);
            Assert.Equal (bars[0].Anchor.Y, layout.Trends[0].Points[0].Y, Close);
            Assert.Equal (bars[2].Bounds.Right, layout.Trends[0].Points[1].X, Close);
        }

        [Fact]
        public void Dates_keep_their_precision ()
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("", ChartSeriesType.Scatter);

            for (var minute = 0; minute < 60; minute++)
                series.Points.Add (new DateTime (2026, 6, 1, 12, minute, 0), 5 + minute);

            series.Trend = new ChartTrend ();
            var trend = chart.Arrange ().Trends[0];

            Assert.Equal (5, trend.First, 1e-4);
            Assert.Equal (64, trend.Last, 1e-4);
        }

        [Fact]
        public void Steady_growth_is_found_exactly_and_leaves_out_zero ()
        {
            var chart = new Chart ();
            chart.AddPoints ("", ChartSeriesType.Scatter, (0, 3), (1, 6), (2, 12), (3, 0), (4, 48)).Trend = new ChartTrend (ChartTrendType.Exponential);
            var trend = chart.Arrange ().Trends[0];

            Assert.Equal (3, trend.First, 1e-9);
            Assert.Equal (48, trend.Last, 1e-9);
            Assert.True (trend.Points.Length > 10);
        }

        [Fact]
        public void A_moving_average_starts_where_it_has_enough_points ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 3, 6, 9, 0, 3);
            chart.Series[0].Trend = new ChartTrend (ChartTrendType.MovingAverage) { Period = 3 };
            var layout = chart.Arrange ();
            var trend = layout.Trends[0];

            Assert.Equal (3, trend.Points.Length);
            Assert.Equal (layout.Bars ()[2].Anchor.X, trend.Points[0].X, Close);
            Assert.Equal ((6, 4), (trend.First, trend.Last));
            Assert.Throws<ArgumentOutOfRangeException> (() => chart.Series[0].Trend!.Period = 1);
        }

        [Fact]
        public void There_is_no_trend_in_too_few_points ()
        {
            foreach (var type in Enum.GetValues<ChartTrendType> ()) {
                var chart = Charts.With (ChartSeriesType.Line, 5, null);
                chart.Series[0].Trend = new ChartTrend (type);
                Assert.Empty (chart.Arrange ().Trends);
            }

            var above = new Chart ();
            above.AddPoints ("", ChartSeriesType.Scatter, (2, 1), (2, 5)).Trend = new ChartTrend ();
            Assert.Empty (above.Arrange ().Trends);
        }

        [Fact]
        public void The_axis_reaches_the_ends_of_a_trend ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 0, 0, 0, 98, 98, 98);
            chart.Series[0].Trend = new ChartTrend ();
            var layout = chart.Arrange ();

            Assert.True (layout.Trends[0].First < 0 && layout.Trends[0].Last > 100);
            Assert.All (layout.Trends[0].Points, p => Assert.True (layout.IsInView (p)));
        }

        [Fact]
        public void A_named_trend_is_in_the_legend_and_is_read_out ()
        {
            using var chart = Charts.With (ChartSeriesType.Line, 10, 20, 30);
            chart.Size = new Size (400, 300);
            chart.Series[0].Trend = new ChartTrend ();
            Assert.Equal (["First trend: from 10 to 30"], StaticTexts (chart));
            Assert.Single (chart.CurrentLayout ().Legend);

            chart.Series[0].Trend!.Name = "Direction";
            Assert.Equal (["Direction: from 10 to 30"], StaticTexts (chart));
            Assert.Same (chart.Series[0].Trend, chart.CurrentLayout ().Legend[1].Trend);

            var old = chart.Series[0].Trend!;
            chart.Series[0].Trend = null;
            var without = chart.CurrentLayout ();
            Assert.Empty (without.Trends);
            old.Name = "Gone";
            Assert.Same (without, chart.CurrentLayout ());
        }

        [Fact]
        public void The_new_shapes_are_painted ()
        {
            using var chart = new Chart { Size = new Size (400, 300), BackColor = Color.White, ForeColor = Color.Black };
            chart.Legend.Visible = false;
            chart.ValueAxis.ShowGridLines = false;
            var boxes = chart.Series.Add ("", ChartSeriesType.BoxPlot);
            boxes.Color = Color.Red;
            boxes.Points.Add (new ChartPoint ("A", null) { Box = new ChartBox (20, 40, 50, 70, 80, [95]) });
            var bar = chart.CurrentLayout ().Bars ()[0];
            using var image = chart.ToBitmap (chart.Size);
            Color At (float x, float y) => image.GetPixel ((int) x, (int) y);

            Assert.Equal (Color.Red.ToArgb (), At (bar.Anchor.X + 8, bar.PlaceOf (bar.Box!.Middle!.Value)).ToArgb ());
            var inside = At (bar.Anchor.X + 8, bar.PlaceOf (bar.Box.Middle.Value) - 10);
            Assert.True (inside.R == 255 && inside.G is > 120 and < 230, inside.ToString ());
            Assert.Equal (Color.White.ToArgb (), At (bar.Anchor.X + 12, bar.PlaceOf (bar.Box.Top) - 5).ToArgb ());
            Assert.Contains (Enumerable.Range (-4, 9), d => At (bar.Anchor.X + d, bar.PlaceOf (bar.Box.Outliers[0])).G < 128);

            var columns = Charts.With (ChartSeriesType.Column, 50, 50);
            (columns.Size, columns.Legend.Visible, columns.BackColor, columns.ForeColor) = (chart.Size, false, Color.White, Color.Black);
            columns.Series[0].Color = Color.Yellow;
            columns.Series[0].Points[0].SetError (20);
            columns.Series[0].Trend = new ChartTrend { Color = Color.Blue, Dashed = false, LineWidth = 3 };
            var layout = columns.CurrentLayout ();
            using var second = columns.ToBitmap (columns.Size);
            var (first, error) = (layout.Bars ()[0], layout.Marks[0].Error!.Value);
            Assert.True (second.GetPixel ((int) first.Anchor.X, (int) (error.Low - 8)).R < 120);
            var between = (layout.Trends[0].Points[0].X + layout.Trends[0].Points[1].X) / 2;
            Assert.Equal (Color.Blue.ToArgb (), second.GetPixel ((int) between, (int) layout.Trends[0].Points[0].Y).ToArgb ());
            columns.Dispose ();
        }

        [Theory]
        [InlineData (ChartSeriesType.Histogram, "AddBins")]
        [InlineData (ChartSeriesType.BoxPlot, "AddBox")]
        [InlineData (ChartSeriesType.Candlestick, "Open")]
        [InlineData (ChartSeriesType.Ohlc, "Open")]
        public void Points_of_the_wrong_kind_are_explained (ChartSeriesType type, string hint)
            => Assert.Contains (hint, Charts.With (type, 1, 2).Arrange ().Message, StringComparison.Ordinal);

        [Fact]
        public void A_histogram_on_a_category_axis_is_explained ()
        {
            var chart = new Chart ();
            chart.Series.Add ("", ChartSeriesType.Histogram).Points.AddBins ([1, 2, 3]);
            chart.CategoryAxis.Kind = ChartAxisKind.Category;
            Assert.Contains ("number or date axis", chart.Arrange ().Message, StringComparison.Ordinal);
        }
    }
}
