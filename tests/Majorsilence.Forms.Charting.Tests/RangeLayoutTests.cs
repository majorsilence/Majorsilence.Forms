using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class RangeLayoutTests
    {
        private const float Close = 0.05f;

        private static Chart Ranges (ChartSeriesType type, params (double? Low, double? High)[] ranges)
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("Range", type);

            for (var i = 0; i < ranges.Length; i++)
                series.Points.Add (((char) ('A' + i)).ToString (), ranges[i].Low, ranges[i].High);

            return chart;
        }

        // Where a value is on the axis, worked out from the labels of the layout and not by its own code.
        private static float At (ChartLayout layout, double value)
        {
            var part = (float) ((value - layout.Scale!.Minimum) / (layout.Scale.Maximum - layout.Scale.Minimum));
            return layout.Horizontal ? layout.PlotArea.Left + part * layout.PlotArea.Width : layout.PlotArea.Bottom - part * layout.PlotArea.Height;
        }

        [Fact]
        public void A_range_column_goes_from_low_to_high_and_not_from_zero ()
        {
            var layout = Ranges (ChartSeriesType.RangeColumn, (10, 30), (20, 25)).Arrange ();
            var bars = layout.Bars ();

            Assert.Equal (At (layout, 30), bars[0].Bounds.Top, Close);
            Assert.Equal (At (layout, 10), bars[0].Bounds.Bottom, Close);
            Assert.Equal (4, bars[0].Bounds.Height / bars[1].Bounds.Height, 2);
            Assert.True (bars[0].Bounds.Bottom < layout.ZeroLine!.Value - 5);
        }

        [Fact]
        public void A_range_bar_runs_across ()
        {
            var layout = Ranges (ChartSeriesType.RangeBar, (10, 30), (20, 25)).Arrange ();
            var bars = layout.Bars ();

            Assert.True (layout.Horizontal);
            Assert.Equal (At (layout, 10), bars[0].Bounds.Left, Close);
            Assert.Equal (At (layout, 30), bars[0].Bounds.Right, Close);
        }

        [Fact]
        public void The_axis_includes_the_low_end_and_zero_only_when_asked ()
        {
            var chart = Ranges (ChartSeriesType.RangeColumn, (-12, 30), (50, 60));
            Assert.True (chart.Arrange ().Scale!.Minimum <= -12);

            chart = Ranges (ChartSeriesType.RangeColumn, (40, 50), (45, 60));
            Assert.Equal (0, chart.Arrange ().Scale!.Minimum);
            chart.ValueAxis.IncludeZero = false;
            Assert.Equal (40, chart.Arrange ().Scale!.Minimum);
        }

        [Fact]
        public void A_range_given_the_wrong_way_round_is_the_same_shape ()
        {
            var right = Ranges (ChartSeriesType.RangeColumn, (10, 30)).Arrange ().Bars ()[0];
            var wrong = Ranges (ChartSeriesType.RangeColumn, (30, 10)).Arrange ().Bars ()[0];

            Assert.Equal (right.Bounds, wrong.Bounds);
            Assert.True (right.Rises);
            Assert.False (wrong.Rises);
        }

        [Theory]
        [InlineData (ChartSeriesType.RangeColumn)]
        [InlineData (ChartSeriesType.RangeBar)]
        [InlineData (ChartSeriesType.RangeArea)]
        [InlineData (ChartSeriesType.Dumbbell)]
        public void A_point_without_both_ends_is_left_out (ChartSeriesType type)
        {
            var layout = Ranges (type, (1, 2), (null, 3), (double.NaN, 4), (4, null), (5, 6)).Arrange ();

            Assert.Equal (["A", "E"], layout.Marks.Select (m => m.Point.Category));
        }

        [Fact]
        public void A_range_series_with_no_low_values_says_what_is_missing ()
        {
            var layout = Charts.With (ChartSeriesType.RangeColumn, 1, 2).Arrange ();

            Assert.Contains ("Low", layout.Message, StringComparison.Ordinal);
            Assert.Empty (layout.Marks);
        }

        [Fact]
        public void Nothing_is_stacked_on_a_range ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10);
            chart.AddSeries ("Second", ChartSeriesType.Column, 20);
            chart.Series.Add ("Range", ChartSeriesType.RangeColumn).Points.Add ("A", 5, 15);
            chart.Stacking = ChartStacking.Stacked;
            var layout = chart.Arrange ();
            var bars = layout.Bars ();

            Assert.Equal (bars[0].Bounds.Top, bars[1].Bounds.Bottom, Close);      // the columns are
            Assert.Equal (At (layout, 5), bars[2].Bounds.Bottom, Close);          // the range is where it says
            Assert.Equal (bars[0].Bounds.Right, bars[2].Bounds.Left, Close);      // and beside them
            Assert.Null (bars[2].Share);
        }

        [Fact]
        public void A_range_area_lies_between_its_two_edges ()
        {
            var layout = Ranges (ChartSeriesType.RangeArea, (10, 30), (5, 40), (20, 25)).Arrange ();
            var area = Assert.Single (layout.Areas);

            Assert.Equal ([At (layout, 30), At (layout, 40), At (layout, 25)], area.Upper.Select (p => p.Y), (a, b) => Math.Abs (a - b) < Close);
            Assert.Equal ([At (layout, 10), At (layout, 5), At (layout, 20)], area.Lower.Select (p => p.Y), (a, b) => Math.Abs (a - b) < Close);
            Assert.False (area.Stacked);
        }

        [Fact]
        public void Both_ends_of_a_range_area_can_be_pointed_at ()
        {
            var layout = Ranges (ChartSeriesType.RangeArea, (10, 30), (5, 40)).Arrange ();
            var mark = layout.Markers ()[1];

            Assert.Same (mark, layout.HitTest (mark.Center));
            Assert.Same (mark, layout.HitTest (new PointF (mark.Center.X, At (layout, 5))));
            Assert.Null (layout.HitTest (new PointF (mark.Center.X, At (layout, 20))));
        }

        [Fact]
        public void The_dots_of_a_dumbbell_are_centred_on_its_values ()
        {
            var layout = Ranges (ChartSeriesType.Dumbbell, (10, 30), (20, 20)).Arrange ();
            var bars = layout.Bars ();
            var radius = bars[0].Bounds.Height / 2;

            Assert.True (layout.Horizontal);
            Assert.Equal (At (layout, 10), bars[0].Bounds.Left + radius, Close);
            Assert.Equal (At (layout, 30), bars[0].Bounds.Right - radius, Close);
            Assert.Equal (2 * radius, bars[1].Bounds.Width, Close);   // no change: one dot
        }

        [Fact]
        public void The_label_of_a_dumbbell_at_the_edge_goes_past_its_other_end ()
        {
            var chart = Ranges (ChartSeriesType.Dumbbell, (50, 100), (0, 100));
            chart.Series[0].ShowLabels = true;
            chart.ValueAxis.Maximum = 101;
            var layout = chart.Arrange ();
            var label = Assert.Single (layout.DataLabels);   // the second has no room at either end

            Assert.True (label.Location.X + label.Size.Width / 2 < layout.Bars ()[0].Bounds.Left);
        }

        [Fact]
        public void A_label_is_past_the_value_end_even_below_zero ()
        {
            var chart = Ranges (ChartSeriesType.RangeColumn, (-60, -40), (60, 40));
            chart.Series[0].ShowLabels = true;
            var layout = chart.Arrange ();
            var bars = layout.Bars ();

            Assert.True (layout.DataLabels[0].Location.Y < bars[0].Bounds.Top);      // goes up to -40
            Assert.True (layout.DataLabels[1].Location.Y > bars[1].Bounds.Bottom);   // goes down to 40
        }

        [Fact]
        public void A_range_is_described_by_both_ends ()
        {
            var chart = Ranges (ChartSeriesType.RangeColumn, (1000, 3000.5));
            chart.Series[0].LabelFormat = "0.0";

            Assert.Equal ("1000.0 – 3000.5".Replace (".", System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, StringComparison.Ordinal),
                ChartLayout.FormatValue (chart.Arrange ().Marks[0]));
        }

        [Fact]
        public void A_low_end_of_zero_has_no_place_on_a_logarithmic_axis ()
        {
            var chart = Ranges (ChartSeriesType.RangeColumn, (0, 10), (1, 100));
            chart.ValueAxis.Logarithmic = true;

            Assert.Equal (["B"], chart.Arrange ().Marks.Select (m => m.Point.Category));
        }

        [Theory]
        [InlineData (ChartSeriesType.RangeBar)]
        [InlineData (ChartSeriesType.Dumbbell)]
        [InlineData (ChartSeriesType.Bullet)]
        [InlineData (ChartSeriesType.Bar)]
        public void Horizontal_types_do_not_mix_with_vertical_ones_but_do_with_each_other (ChartSeriesType type)
        {
            var chart = Ranges (type, (1, 2));
            chart.AddSeries ("Other", ChartSeriesType.Column, 3);
            Assert.NotNull (chart.Arrange ().Message);

            chart.Series[1].ChartType = ChartSeriesType.Bar;
            Assert.Null (chart.Arrange ().Message);
            Assert.Equal (2, chart.Arrange ().Marks.Count);
        }

        [Fact]
        public void A_dumbbell_has_a_ring_at_the_low_end_and_a_filled_dot_at_the_value ()
        {
            using var chart = Ranges (ChartSeriesType.Dumbbell, (10, 30), (30, 10));
            chart.Size = new Size (400, 300);
            chart.ValueAxis.ShowGridLines = false;
            var bars = chart.CurrentLayout ().Bars ();
            using var image = chart.ToBitmap (chart.Size);

            bool Filled (BarMark bar, bool left)
            {
                var radius = bar.Bounds.Height / 2;
                var color = image.GetPixel ((int) (left ? bar.Bounds.Left + radius : bar.Bounds.Right - radius), (int) (bar.Bounds.Y + radius));
                return color.ToArgb () == bar.Color.ToArgb ();
            }

            Assert.Equal ([false, true], new[] { Filled (bars[0], left: true), Filled (bars[0], left: false) });
            Assert.Equal ([true, false], new[] { Filled (bars[1], left: true), Filled (bars[1], left: false) });
        }

        [Fact]
        public void Both_edges_of_a_range_area_have_a_line_and_markers ()
        {
            using var chart = Ranges (ChartSeriesType.RangeArea, (10, 30), (10, 30));
            chart.Size = new Size (400, 300);
            chart.ValueAxis.ShowGridLines = false;
            var layout = chart.CurrentLayout ();
            var (a, b) = (layout.Markers ()[0], layout.Markers ()[1]);
            using var image = chart.ToBitmap (chart.Size);

            Color At (float x, float y) => image.GetPixel ((int) x, (int) y);

            foreach (var y in new[] { a.Center.Y, a.Floor }) {
                Assert.Equal (a.Color.ToArgb (), At ((a.Center.X + b.Center.X) / 2, y).ToArgb ());
                // Thicker than the line: two pixels out is past the line and still a whole row inside the marker.
                // Half a pixel further can be the marker's last row, whose edge is antialiased; SkiaSharp 3 rounded
                // that row to the full colour under the marker's centre and SkiaSharp 4 does not.
                Assert.Equal (a.Color.ToArgb (), At (a.Center.X, y + 2f).ToArgb ());
            }

            Assert.NotEqual (a.Color.ToArgb (), At ((a.Center.X + b.Center.X) / 2, (a.Center.Y + a.Floor) / 2).ToArgb ());
        }

        [Fact]
        public void The_shades_behind_a_bullet_and_its_target_are_painted ()
        {
            using var chart = Charts.With (ChartSeriesType.Bullet, 30);
            chart.Size = new Size (400, 300);
            chart.ValueAxis.ShowGridLines = false;
            chart.Series[0].BulletRanges = [50, 100];
            chart.Series[0].Points[0].Target = 80;
            var bar = chart.CurrentLayout ().Bars ()[0];
            using var image = chart.ToBitmap (chart.Size);

            Color At (double value) => image.GetPixel ((int) (bar.Bounds.X + bar.Bounds.Width * value / 30), (int) bar.Anchor.Y);

            Assert.Equal (bar.Color.ToArgb (), At (15).ToArgb ());
            Assert.True (At (40).GetBrightness () < At (70).GetBrightness ());
            Assert.True (At (70).GetBrightness () < image.GetPixel (1, 1).GetBrightness ());
            Assert.True (At (80).GetBrightness () < 0.2f);
        }
    }
}
