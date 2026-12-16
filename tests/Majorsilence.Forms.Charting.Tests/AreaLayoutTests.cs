using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class AreaLayoutTests
    {
        private const float Close = 0.05f;

        private static Chart Stack (ChartStacking stacking, ChartSeriesType type, params double?[][] values)
        {
            var chart = new Chart { Stacking = stacking };

            for (var i = 0; i < values.Length; i++)
                chart.AddSeries ("S" + i, type, values[i]);

            return chart;
        }

        [Fact]
        public void An_area_goes_down_to_zero_and_has_a_line_along_its_top ()
        {
            var layout = Charts.With (ChartSeriesType.Area, 10, 30, 20).Arrange ();
            var area = Assert.Single (layout.Areas);
            var line = Assert.Single (layout.Lines);

            Assert.Equal (line.Points, area.Upper);
            Assert.All (area.Lower, p => Assert.Equal (layout.ZeroLine!.Value, p.Y, Close));
            Assert.Equal (area.Upper.Select (p => p.X), area.Lower.Select (p => p.X));
        }

        [Fact]
        public void An_area_always_includes_zero ()
        {
            var chart = Charts.With (ChartSeriesType.Area, 110, 120);
            chart.ValueAxis.IncludeZero = false;
            Assert.Equal (0, chart.Arrange ().Scale!.Minimum);
        }

        // With the axis cut off above zero there is no zero to go down to, so the edge of the plot stands in.
        [Fact]
        public void An_area_stops_at_the_plot_when_zero_is_outside_it ()
        {
            var chart = Charts.With (ChartSeriesType.Area, 110, 120);
            chart.ValueAxis.Minimum = 100;
            var layout = chart.Arrange ();
            Assert.All (layout.Areas[0].Lower, p => Assert.Equal (layout.PlotArea.Bottom, p.Y, Close));
        }

        [Fact]
        public void A_missing_value_divides_an_area ()
            => Assert.Equal ([2, 2], Charts.With (ChartSeriesType.Area, 1, 2, null, 3, 4).Arrange ().Areas.Select (a => a.Upper.Length));

        [Fact]
        public void Stacked_areas_stand_on_each_other ()
        {
            var layout = Stack (ChartStacking.Stacked, ChartSeriesType.Area, [10, 20], [30, 10]).Arrange ();

            Assert.Equal (layout.Areas[0].Upper, layout.Areas[1].Lower);
            Assert.True (layout.Scale!.Maximum >= 40);
            Assert.Equal (layout.PlotArea.Bottom - 40 / layout.Scale.Maximum * layout.PlotArea.Height, layout.Areas[1].Upper[0].Y, 1);
            Assert.Empty (layout.Lines);
        }

        [Fact]
        public void Percent_areas_fill_the_plot ()
        {
            var layout = Stack (ChartStacking.Percent, ChartSeriesType.Area, [1, 300], [3, 100]).Arrange ();

            Assert.All (layout.Areas[1].Upper, p => Assert.Equal (layout.PlotArea.Top, p.Y, Close));
            Assert.Equal (0.25, layout.Markers ()[0].Share!.Value, 6);
        }

        // The area on top has a gap. A curve of its own through the remaining points would not follow the one it lies on.
        [Fact]
        public void A_curved_area_is_followed_exactly_by_the_one_on_it_even_beside_a_gap ()
        {
            var layout = Stack (ChartStacking.Stacked, ChartSeriesType.SplineArea, [10, 80, 20, 90, 15], [10, 10, 10, null, 10]).Arrange ();
            var below = layout.Areas[0].UpperBeziers!;
            var above = layout.Areas[1].LowerBeziers!;

            Assert.Equal (7, above.Length);
            Assert.Equal (below[..7], above);
        }

        [Fact]
        public void A_straight_area_under_a_curved_one_keeps_its_straight_edge ()
        {
            var chart = Stack (ChartStacking.Stacked, ChartSeriesType.Area, [10, 80, 20]);
            chart.AddSeries ("Curved", ChartSeriesType.SplineArea, 10, 10, 10);
            chart.AddSeries ("Top", ChartSeriesType.Area, 10, 10, 10);
            var layout = chart.Arrange ();

            Assert.Null (layout.Areas[1].LowerBeziers);
            Assert.Equal (layout.Areas[1].UpperBeziers, layout.Areas[2].LowerBeziers);
        }

        // All zeros, so its straight edge joins the same points as the curve it covers.
        [Fact]
        public void An_area_lies_on_the_one_directly_under_it ()
        {
            var chart = Stack (ChartStacking.Stacked, ChartSeriesType.SplineArea, [10, 80, 20]);
            chart.AddSeries ("Straight", ChartSeriesType.Area, 0, 0, 0);
            chart.AddSeries ("Top", ChartSeriesType.Area, 10, 10, 10);

            Assert.Null (chart.Arrange ().Areas[2].LowerBeziers);
        }

        // Joined across B, the second area would cut through the first one's peak there.
        [Theory]
        [InlineData (true)]
        [InlineData (false)]
        public void A_stacked_area_is_not_joined_across_a_place_it_has_no_point_for (bool missingValue)
        {
            var chart = Stack (ChartStacking.Stacked, ChartSeriesType.Area, [10, 90, 10, 10]);
            var second = chart.Series.Add ("Second", ChartSeriesType.Area);
            second.Points.Add ("A", 5);

            if (missingValue)
                second.Points.Add ("B", null);

            second.Points.Add ("C", 5);
            second.Points.Add ("D", 5);
            var areas = chart.Arrange ().Areas.Where (a => a.Series == second).ToList ();

            Assert.Equal (2, Assert.Single (areas).Upper.Length);
        }

        [Fact]
        public void Columns_and_areas_do_not_stack_on_each_other ()
        {
            var chart = Stack (ChartStacking.Stacked, ChartSeriesType.Column, [10, 10]);
            chart.AddSeries ("Area", ChartSeriesType.Area, 10, 10);
            var layout = chart.Arrange ();

            Assert.Equal (layout.Bars ()[0].Bounds.Top, layout.Areas[0].Upper[0].Y, Close);
        }

        [Fact]
        public void Labels_of_stacked_areas_are_inside_their_own_area ()
        {
            var chart = Stack (ChartStacking.Stacked, ChartSeriesType.Area, [100, 400, 100], [100, 1, 100]);

            foreach (var series in chart.Series)
                series.ShowLabels = true;

            var layout = chart.Arrange ();

            // The second area is a line's width thick at B, so that point has no label.
            Assert.Equal (5, layout.DataLabels.Count);

            foreach (var label in layout.DataLabels) {
                var area = layout.Areas[0].Upper;
                var left = label.Location.X - label.Size.Width / 2;
                Assert.True (left >= area[0].X && left + label.Size.Width <= area[^1].X);
            }
        }
    }
}
