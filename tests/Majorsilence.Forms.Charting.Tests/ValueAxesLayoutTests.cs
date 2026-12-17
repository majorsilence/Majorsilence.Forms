using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class ValueAxesLayoutTests
    {
        private const float Close = 0.05f;

        private static Chart TwoAxes (ChartSeriesType first, ChartSeriesType second)
        {
            var chart = new Chart ();
            chart.AddSeries ("Visits", first, 1000, 4000);
            chart.AddSeries ("Spend", second, 2, 8).UseSecondaryAxis = true;
            return chart;
        }

        [Fact]
        public void Each_axis_has_the_range_of_its_own_series ()
        {
            var chart = TwoAxes (ChartSeriesType.Column, ChartSeriesType.Line);
            var layout = chart.Arrange ();

            Assert.True (layout.Scale!.Maximum >= 4000);
            Assert.InRange (layout.SecondaryScale!.Maximum, 8, 20);
            Assert.True (layout.Markers ()[1].Center.Y < layout.PlotArea.Top + layout.PlotArea.Height / 2);
        }

        [Fact]
        public void The_second_axis_is_labelled_on_the_right_and_only_when_used ()
        {
            var chart = TwoAxes (ChartSeriesType.Column, ChartSeriesType.Line);
            chart.SecondaryValueAxis.Title = "Dollars";
            var layout = chart.Arrange ();

            Assert.Contains (layout.ValueLabels, l => l.Location.X > layout.PlotArea.Right);
            Assert.True (layout.SecondaryTitle!.Location.X > layout.ValueLabels.Where (l => l.Anchor == TextAnchor.MiddleLeft).Max (l => l.Location.X + l.Size.Width));
            Assert.True (layout.SecondaryTitle.Location.X + 7 <= 400);

            chart.Series[1].UseSecondaryAxis = false;
            layout = chart.Arrange ();
            Assert.Null (layout.SecondaryScale);
            Assert.Null (layout.SecondaryTitle);
            Assert.All (layout.ValueLabels, l => Assert.True (l.Location.X < layout.PlotArea.Left));
        }

        [Fact]
        public void The_second_axis_of_bars_is_above_them ()
        {
            var chart = TwoAxes (ChartSeriesType.Bar, ChartSeriesType.Bar);
            chart.SecondaryValueAxis.Title = "Dollars";
            var layout = chart.Arrange ();
            var above = layout.ValueLabels.Where (l => l.Location.Y < layout.PlotArea.Top).ToList ();

            Assert.NotEmpty (above);
            Assert.All (above, l => Assert.True (l.Location.Y + 14 <= layout.PlotArea.Top && l.Location.Y >= layout.SecondaryTitle!.Location.Y + 7));
        }

        [Fact]
        public void All_series_can_be_on_the_second_axis ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 20);
            chart.Series[0].UseSecondaryAxis = true;
            var layout = chart.Arrange ();

            Assert.Null (layout.Scale);
            Assert.Equal (layout.ZeroLine!.Value, layout.Bars ()[0].Bounds.Bottom, Close);
        }

        [Theory]
        [InlineData (ChartSeriesType.Line)]
        [InlineData (ChartSeriesType.SplineArea)]
        [InlineData (ChartSeriesType.StepLine)]
        [InlineData (ChartSeriesType.Scatter)]
        [InlineData (ChartSeriesType.Column)]
        [InlineData (ChartSeriesType.BoxPlot)]
        [InlineData (ChartSeriesType.Candlestick)]
        public void A_series_with_nothing_to_show_can_have_an_axis_to_itself (ChartSeriesType type)
        {
            foreach (var values in new double?[][] { [], [null, null], [-1, 0] }) {
                var chart = Charts.With (ChartSeriesType.Line, 10, 20);
                var empty = chart.AddSeries ("Empty", type, values);
                (empty.UseSecondaryAxis, chart.SecondaryValueAxis.Logarithmic) = (true, true);
                empty.Trend = new ChartTrend (ChartTrendType.Linear, "Trend");
                chart.SecondaryValueAxis.References.AddLine (5, "Goal");
                var layout = chart.Arrange ();

                if (layout.Message is null)
                    Assert.Equal (2, layout.Marks.Count);
            }
        }

        [Fact]
        public void Stacks_on_different_axes_are_side_by_side ()
        {
            var chart = new Chart { Stacking = ChartStacking.Stacked };
            chart.AddSeries ("A", ChartSeriesType.Column, 10);
            chart.AddSeries ("B", ChartSeriesType.Column, 10);
            chart.AddSeries ("C", ChartSeriesType.Column, 500).UseSecondaryAxis = true;
            var layout = chart.Arrange ();
            var bars = layout.Bars ();

            Assert.Equal (bars[0].Bounds.X, bars[1].Bounds.X, Close);
            Assert.Equal (bars[0].Bounds.Right, bars[2].Bounds.Left, Close);
            Assert.Equal (layout.PlotArea.Bottom, bars[2].Bounds.Bottom, Close);
            Assert.InRange (layout.Scale!.Maximum, 20, 40);
        }

        [Fact]
        public void Equal_ratios_are_equal_heights_on_a_logarithmic_axis ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 1, 10, 100, 1000);
            chart.ValueAxis.Logarithmic = true;
            var y = chart.Arrange ().Markers ().Select (m => m.Center.Y).ToArray ();

            Assert.Equal (y[0] - y[1], y[1] - y[2], Close);
            Assert.Equal (y[1] - y[2], y[2] - y[3], Close);
        }

        [Fact]
        public void Columns_on_a_logarithmic_axis_start_at_the_bottom ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 5, 500);
            chart.ValueAxis.Logarithmic = true;
            var layout = chart.Arrange ();

            Assert.All (layout.Bars (), b => Assert.Equal (layout.PlotArea.Bottom, b.Bounds.Bottom, Close));
            Assert.Null (layout.ZeroLine);
        }

        [Fact]
        public void A_logarithmic_axis_leaves_out_zero_and_below ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 10, 100, 0, 10, -5);
            chart.ValueAxis.Logarithmic = true;
            var layout = chart.Arrange ();

            Assert.Equal (3, layout.Marks.Count);
            Assert.Single (layout.Lines);
        }

        [Fact]
        public void A_logarithmic_axis_explains_what_it_cannot_show ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 0, -5);
            chart.ValueAxis.Logarithmic = true;
            Assert.Contains ("greater than zero", chart.Arrange ().Message);

            chart.Series[0].Points[0].Value = 10;
            Assert.Null (chart.Arrange ().Message);

            chart.Stacking = ChartStacking.Percent;
            Assert.Contains ("percentages", chart.Arrange ().Message);
        }
    }
}
