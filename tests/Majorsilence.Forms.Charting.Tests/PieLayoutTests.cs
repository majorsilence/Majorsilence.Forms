using System.Drawing;
using System.Linq;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class PieLayoutTests
    {
        [Fact]
        public void Slices_are_in_proportion_and_make_a_full_circle ()
        {
            var slices = Charts.With (ChartSeriesType.Pie, 1, 2, 5).Arrange ().Slices ();

            Assert.Equal ([45f, 90f, 225f], slices.Select (s => s.SweepAngle));
            Assert.Equal (-90, slices[0].StartAngle);
            Assert.Equal (slices[0].StartAngle + slices[0].SweepAngle, slices[1].StartAngle, 3);
            Assert.Equal (slices[1].StartAngle + slices[1].SweepAngle, slices[2].StartAngle, 3);
        }

        [Fact]
        public void Values_that_are_not_positive_have_no_slice ()
        {
            var slices = Charts.With (ChartSeriesType.Pie, 5, 0, -3, null, 5).Arrange ().Slices ();

            Assert.Equal (["A", "E"], slices.Select (s => s.Point.Category));
            Assert.Equal (180, slices[0].SweepAngle, 3);
            Assert.Equal ("No data", Charts.With (ChartSeriesType.Pie, 0, -1).Arrange ().Message);
        }

        [Fact]
        public void One_slice_is_the_whole_circle ()
            => Assert.Equal (360, Charts.With (ChartSeriesType.Pie, 7).Arrange ().Slices ().Single ().SweepAngle);

        [Fact]
        public void The_hole_of_a_doughnut_is_not_part_of_a_slice ()
        {
            var layout = Charts.With (ChartSeriesType.Doughnut, 1, 1).Arrange ();
            var slice = layout.Slices ()[0];

            Assert.Null (layout.HitTest (slice.Center));
            Assert.Same (slice, layout.HitTest (slice.Anchor));
        }

        [Fact]
        public void Each_slice_is_found_where_it_is_drawn ()
        {
            var chart = Charts.With (ChartSeriesType.Pie, 3, 1, 4, 1, 5);
            chart.Series[0].StartAngle = 200;
            var layout = chart.Arrange ();

            Assert.All (layout.Slices (), s => Assert.Same (s, layout.HitTest (s.Anchor)));
            Assert.Null (layout.HitTest (new PointF (layout.PlotArea.Left + 1, layout.PlotArea.Top + 1)));
        }

        [Fact]
        public void The_legend_lists_the_slices_in_their_colours ()
        {
            var layout = Charts.With (ChartSeriesType.Pie, 1, 2, 3).Arrange ();

            Assert.Equal (["A", "B", "C"], layout.Legend.Select (l => l.Text));
            Assert.Equal (layout.Slices ().Select (s => s.Color), layout.Legend.Select (l => l.Color!.Value));
        }

        [Fact]
        public void A_legend_that_is_too_long_says_how_many_are_missing ()
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("First", ChartSeriesType.Pie);

            for (var i = 0; i < 100; i++)
                series.Points.Add ($"Category {i}", 1);

            var legend = chart.Arrange ().Legend;

            Assert.Equal ($"+{100 - (legend.Count - 1)}", legend[^1].Text);
        }

        [Fact]
        public void A_pie_with_another_series_is_explained ()
        {
            var chart = Charts.With (ChartSeriesType.Pie, 1);
            chart.AddSeries ("Second", ChartSeriesType.Line, 1);

            Assert.Contains ("pie", chart.Arrange ().Message);
        }
    }
}
