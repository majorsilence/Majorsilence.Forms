using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class XAxisLayoutTests
    {
        private const float Close = 0.05f;

        private static Chart Scatter (params (double X, double? Value)[] points)
        {
            var chart = new Chart ();
            chart.AddPoints ("First", ChartSeriesType.Scatter, points);
            return chart;
        }

        private static Chart Dates (ChartSeriesType type, params (string Date, double? Value)[] points)
        {
            var chart = new Chart ();
            chart.CategoryAxis.Kind = ChartAxisKind.DateTime;
            var series = chart.Series.Add ("First", type);

            foreach (var (date, value) in points)
                series.Points.Add (DateTime.Parse (date, CultureInfo.InvariantCulture), value);

            return chart;
        }

        [Fact]
        public void Scatter_points_are_placed_in_proportion_to_x ()
        {
            var layout = Scatter ((0, 1), (10, 2), (40, 3)).Arrange ();
            var markers = layout.Markers ();

            Assert.IsType<LinearScale> (layout.XScale);
            Assert.Equal (4, (markers[2].Center.X - markers[0].Center.X) / (markers[1].Center.X - markers[0].Center.X), 2);
            Assert.Empty (layout.Lines);
            Assert.All (markers, m => Assert.True (m.Visible));
        }

        [Fact]
        public void The_automatic_axis_is_of_numbers_only_when_every_series_is_placed_by_x ()
        {
            var chart = Scatter ((5, 1), (10, 2));
            Assert.NotNull (chart.Arrange ().XScale);

            chart.AddSeries ("Columns", ChartSeriesType.Column, 1, 2);
            var layout = chart.Arrange ();
            Assert.Null (layout.XScale);
            Assert.Equal (["5", "10", "A", "B"], layout.CategoryLabels.Select (l => l.Text));
        }

        [Fact]
        public void Dates_make_the_automatic_axis_one_of_dates ()
        {
            var chart = new Chart ();
            chart.Series.Add ("First", ChartSeriesType.Scatter).Points.Add (new DateTime (2026, 3, 1), 4);
            Assert.IsType<DateScale> (chart.Arrange ().XScale);
        }

        [Fact]
        public void Days_are_spaced_by_the_calendar_and_drawn_in_order ()
        {
            var layout = Dates (ChartSeriesType.Line, ("2026-01-11", 3), ("2026-01-01", 1), ("2026-01-02", 2)).Arrange ();
            var x = Assert.Single (layout.Lines).Points.Select (p => p.X).ToArray ();

            Assert.True (x[0] < x[1] && x[1] < x[2]);
            Assert.Equal (10, (x[2] - x[0]) / (x[1] - x[0]), 2);
        }

        [Fact]
        public void Columns_on_a_date_axis_are_as_wide_as_the_closest_two_allow_and_inside_the_plot ()
        {
            var layout = Dates (ChartSeriesType.Column, ("2026-01-01", 1), ("2026-01-03", 2), ("2026-01-04", 3), ("2026-01-10", 4)).Arrange ();
            var bars = layout.Bars ();

            Assert.True (bars[1].Bounds.Right < bars[2].Bounds.Left);
            Assert.True (bars[0].Bounds.Left >= layout.PlotArea.Left - Close && bars[3].Bounds.Right <= layout.PlotArea.Right + Close);
            Assert.True (bars[0].Bounds.Width > 10);
        }

        [Fact]
        public void One_column_on_a_number_axis_is_drawn ()
        {
            var chart = new Chart ();
            chart.CategoryAxis.Kind = ChartAxisKind.Number;
            chart.AddPoints ("First", ChartSeriesType.Column, (5, 10));
            var bar = Assert.Single (chart.Arrange ().Bars ());
            Assert.True (bar.Bounds.Width > 5 && bar.Bounds.Height > 50);
        }

        [Fact]
        public void Bars_can_be_on_a_date_axis ()
        {
            var layout = Dates (ChartSeriesType.Bar, ("2026-01-01", 1), ("2026-01-02", 2), ("2026-01-05", 3)).Arrange ();
            var bars = layout.Bars ();

            Assert.True (bars[0].Bounds.Bottom < bars[1].Bounds.Top);
            Assert.Equal (4, (bars[2].Anchor.Y - bars[0].Anchor.Y) / (bars[1].Anchor.Y - bars[0].Anchor.Y), 2);
        }

        [Theory]
        [InlineData (200)]
        [InlineData (400)]
        [InlineData (900)]
        public void Labels_do_not_overlap_or_leave_the_chart (int width)
        {
            foreach (var chart in new[] { Scatter ((-1234, 1), (98765, 2)), Dates (ChartSeriesType.Line, ("2024-01-15", 1), ("2026-11-20", 2)), Dates (ChartSeriesType.Line, ("2026-01-01", 1), ("2026-01-09", 2)) }) {
                var layout = chart.Arrange (width);
                var labels = layout.CategoryLabels;
                Assert.NotEmpty (labels);
                Assert.Equal (layout.XScale!.Ticks.Count, labels.Count);   // no gridline without a label
                Assert.True (labels[0].Location.X - labels[0].Size.Width / 2 >= 0);
                Assert.True (labels[^1].Location.X + labels[^1].Size.Width / 2 <= width);

                for (var i = 1; i < labels.Count; i++)
                    Assert.True (labels[i].Location.X - labels[i].Size.Width / 2 > labels[i - 1].Location.X + labels[i - 1].Size.Width / 2);
            }
        }

        [Fact]
        public void Fixed_x_limits_set_the_range_and_points_outside_cannot_be_hit ()
        {
            var chart = Scatter ((0, 5), (50, 5), (100, 5));
            chart.CategoryAxis.Minimum = 40;
            chart.CategoryAxis.Maximum = 60;
            chart.Series[0].ShowLabels = true;
            var layout = chart.Arrange ();
            var markers = layout.Markers ();

            Assert.Equal ((40, 60), (layout.XScale!.Minimum, layout.XScale.Maximum));
            Assert.Equal (layout.PlotArea.X + layout.PlotArea.Width / 2, markers[1].Center.X, Close);
            Assert.Same (markers[1], layout.HitTest (markers[1].Center));
            Assert.Null (layout.HitTest (markers[0].Center));
            Assert.Single (layout.DataLabels);
        }

        [Fact]
        public void Two_points_at_the_same_x_do_not_break_a_smooth_line ()
        {
            var chart = new Chart ();
            chart.CategoryAxis.Kind = ChartAxisKind.Number;
            chart.AddPoints ("First", ChartSeriesType.Spline, (1, 1), (2, 5), (2, 9), (3, 1));
            var line = Assert.Single (chart.Arrange ().Lines);

            Assert.Null (line.Beziers);
            Assert.Equal (4, line.Points.Length);
        }

        [Fact]
        public void The_area_of_a_bubble_is_in_proportion_to_its_size ()
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("Towns", ChartSeriesType.Bubble);
            series.Points.Add (1, 1, 100);
            series.Points.Add (2, 2, 400);
            series.Points.Add (3, 3, 0);
            series.Points.Add (4, 4);
            var markers = chart.Arrange ().Markers ();

            Assert.Equal (2, markers.Length);   // no size, no bubble
            Assert.Equal (2, markers[1].Radius / markers[0].Radius, 3);
        }

        [Fact]
        public void Bubbles_fit_inside_the_plot_at_both_ends ()
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("Towns", ChartSeriesType.Bubble);
            series.Points.Add (10, 50, 100);
            series.Points.Add (20, 50, 100);
            var layout = chart.Arrange ();
            Assert.All (layout.Markers (), m => Assert.True (m.Bounds.Left >= layout.PlotArea.Left && m.Bounds.Right <= layout.PlotArea.Right));
        }

        [Fact]
        public void Room_for_bubbles_does_not_add_a_whole_step_to_the_axis ()
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("Towns", ChartSeriesType.Bubble);
            series.Points.Add (4, 11, 5200);
            series.Points.Add (61, 38, 900);
            Assert.Equal (0, chart.Arrange ().XScale!.Ticks[0]);
        }

        [Fact]
        public void An_axis_that_cannot_show_the_data_says_so ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 1, 2);
            chart.CategoryAxis.Kind = ChartAxisKind.Number;
            Assert.Contains ("X value", chart.Arrange ().Message);

            chart.CategoryAxis.Kind = ChartAxisKind.DateTime;
            Assert.Contains ("date", chart.Arrange ().Message);
        }

        private sealed record Reading (DateTime When, int Distance, double Level, int Weight);

        [Fact]
        public void Bound_dates_numbers_and_sizes_are_read ()
        {
            var chart = new Chart { DataSource = new List<Reading> { new (new DateTime (2026, 5, 1), 7, 2.5, 30) } };
            chart.Series.Add (new ChartSeries ("By date") { CategoryMember = "When", ValueMember = "Level" });
            chart.Series.Add (new ChartSeries ("By distance", ChartSeriesType.Bubble) { CategoryMember = "Distance", ValueMember = "Level", SizeMember = "Weight" });
            chart.DataBind ();

            Assert.Equal (new DateTime (2026, 5, 1), chart.Series[0].Points[0].XDate);
            Assert.Equal ((7.0, 30.0), (chart.Series[1].Points[0].X, chart.Series[1].Points[0].Size));
            Assert.Null (chart.Series[1].Points[0].XDate);
        }

        [Fact]
        public void Tooltips_name_a_point_by_its_x_value ()
        {
            var chart = new Chart ();
            chart.Series.Add ("Towns", ChartSeriesType.Bubble).Points.Add (12.5, 40, 900);
            var expected = $"{12.5.ToString (CultureInfo.CurrentCulture)}\nTowns: 40 (900)";
            Assert.Equal (expected, Chart.ToolTipText (chart.Arrange ().Marks[0]));
        }
    }
}
