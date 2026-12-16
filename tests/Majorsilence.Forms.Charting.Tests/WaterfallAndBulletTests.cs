using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class WaterfallAndBulletTests
    {
        private const float Close = 0.05f;

        private static Chart Waterfall ()
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("Change", ChartSeriesType.Waterfall);
            series.Points.AddTotal ("Opening", 100);
            series.Points.Add ("Sold", 40);
            series.Points.Add ("Returned", -60);
            series.Points.AddTotal ("Closing");
            return chart;
        }

        [Fact]
        public void Each_change_starts_where_the_one_before_ended ()
        {
            var layout = Waterfall ().Arrange ();
            var bars = layout.Bars ();
            var unit = bars[0].Bounds.Height / 100;

            Assert.Equal (layout.ZeroLine!.Value, bars[0].Bounds.Bottom, Close);
            Assert.Equal (bars[0].Bounds.Top, bars[1].Bounds.Bottom, Close);
            Assert.Equal (bars[1].Bounds.Top, bars[2].Bounds.Top, Close);
            Assert.Equal ([40, 60, 80], bars.Skip (1).Select (b => b.Bounds.Height / unit), (a, b) => Math.Abs (a - b) < 0.1);
            Assert.Equal (layout.ZeroLine!.Value, bars[3].Bounds.Bottom, Close);
            Assert.Equal (bars[2].Bounds.Bottom, bars[3].Bounds.Top, Close);
        }

        [Fact]
        public void The_axis_covers_the_running_total_and_not_only_the_changes ()
        {
            var layout = Charts.With (ChartSeriesType.Waterfall, 60, 70, -200).Arrange ();

            Assert.True (layout.Scale!.Maximum >= 130);
            Assert.True (layout.Scale.Minimum <= -70);
        }

        [Fact]
        public void A_total_is_the_sum_so_far_and_its_value_is_the_running_total ()
        {
            var bars = Waterfall ().Arrange ().Bars ();

            Assert.Equal ([100, 40, -60, 80], bars.Select (b => b.Value));
            Assert.Equal (["100", CultureInfo.CurrentCulture.NumberFormat.PositiveSign + "40", (-60).ToString (CultureInfo.CurrentCulture), "80"], bars.Select (ChartLayout.FormatValue));
        }

        [Fact]
        public void A_missing_change_is_left_out_and_changes_nothing ()
        {
            var layout = Charts.With (ChartSeriesType.Waterfall, 10, null, 5).Arrange ();
            var bars = layout.Bars ();

            Assert.Equal (2, bars.Length);
            Assert.Equal (bars[0].Bounds.Top, bars[1].Bounds.Bottom, Close);
            Assert.Equal (3, layout.CategoryLabels.Count);
        }

        [Fact]
        public void Changes_add_up_in_the_order_of_the_axis ()
        {
            var chart = new Chart ();
            chart.AddSeries ("Order", ChartSeriesType.Line, 0, 0, 0);
            var series = chart.Series.Add ("Change", ChartSeriesType.Waterfall);
            series.Points.Add ("C", 5);
            series.Points.Add ("A", 10);
            series.Points.Add ("B", 20);
            var bars = chart.Arrange ().Bars ();

            Assert.Equal (["A", "B", "C"], bars.Select (b => b.Point.Category));
            Assert.Equal (bars[0].Bounds.Top, bars[1].Bounds.Bottom, Close);
            Assert.Equal (bars[1].Bounds.Top, bars[2].Bounds.Bottom, Close);
        }

        [Fact]
        public void Increases_decreases_and_totals_have_their_own_colours ()
        {
            var chart = Waterfall ();
            chart.Palette = [Color.Red, Color.Lime, Color.Blue];
            var colors = chart.Arrange ().Bars ().Select (b => b.Color).ToArray ();

            Assert.Equal ([Color.Red, Color.Lime], colors[1..3]);
            Assert.Equal (colors[0], colors[3]);
            Assert.DoesNotContain (colors[0], chart.Palette);

            chart.Series[0].DecreaseColor = Color.Brown;
            chart.Series[0].TotalColor = Color.Navy;
            chart.Series[0].Points[1].Color = Color.Gold;
            Assert.Equal ([Color.Navy, Color.Gold, Color.Brown, Color.Navy], chart.Arrange ().Bars ().Select (b => b.Color));
        }

        [Fact]
        public void A_waterfall_on_a_logarithmic_axis_says_it_cannot_be ()
        {
            var chart = Waterfall ();
            chart.ValueAxis.Logarithmic = true;

            Assert.Contains ("waterfall", chart.Arrange ().Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Waterfall_bars_are_joined_where_one_ends_and_the_next_starts ()
        {
            using var chart = Waterfall ();
            chart.Size = new Size (400, 300);
            chart.ValueAxis.ShowGridLines = false;
            var bars = chart.CurrentLayout ().Bars ();
            using var image = chart.ToBitmap (chart.Size);
            var background = image.GetPixel (1, 1);

            for (var i = 0; i + 1 < bars.Length; i++) {
                var end = bars[i].Value >= 0 ? bars[i].Bounds.Top : bars[i].Bounds.Bottom;
                var x = (int) ((bars[i].Bounds.Right + bars[i + 1].Bounds.Left) / 2);

                Assert.NotEqual (background, image.GetPixel (x, (int) end));
                Assert.Equal (background, image.GetPixel (x, (int) end - 4));
            }
        }

        private static Chart Bullet (double? target = 80, params double[] ranges)
        {
            var chart = Charts.With (ChartSeriesType.Bullet, 60);
            chart.Series[0].Points[0].Target = target;
            chart.Series[0].BulletRanges = ranges;
            return chart;
        }

        [Fact]
        public void A_bullet_has_its_target_and_ranges_in_proportion ()
        {
            var layout = Bullet (80, 50, 100).Arrange ();
            var bar = layout.Bars ()[0];
            var parts = bar.Bullet!;
            var unit = bar.Bounds.Width / 60;

            Assert.Equal (80, (parts.Target!.Value.X + parts.Target.Value.Width / 2 - bar.Bounds.X) / unit, 1);
            Assert.Equal ([100, 50], parts.Ranges.Select (r => r.Width / unit), (a, b) => Math.Abs (a - b) < 0.1);   // the widest first, or it would hide the other
            Assert.All (parts.Ranges, r => Assert.True (r.Top < bar.Bounds.Top && r.Bottom > bar.Bounds.Bottom));
            Assert.True (parts.Target.Value.Height > bar.Bounds.Height);
        }

        [Fact]
        public void The_axis_reaches_the_target_and_the_last_range ()
        {
            Assert.True (Bullet (250).Arrange ().Scale!.Maximum >= 250);
            Assert.True (Bullet (80, 50, 400).Arrange ().Scale!.Maximum >= 400);
            Assert.True (Bullet (null).Arrange ().Scale!.Maximum < 100);
        }

        [Fact]
        public void A_points_own_ranges_replace_those_of_the_series ()
        {
            var chart = Bullet (80, 50, 100);
            chart.Series[0].Points[0].BulletRanges = [70, double.NaN, -5];

            Assert.Single (chart.Arrange ().Bars ()[0].Bullet!.Ranges);
        }

        [Fact]
        public void Pointing_at_the_target_or_a_range_finds_the_bullet ()
        {
            var layout = Bullet (80, 50, 100).Arrange ();
            var bar = layout.Bars ()[0];
            var range = bar.Bullet!.Ranges[0];

            Assert.Same (bar, layout.HitTest (new PointF (range.Right - 2, range.Top + 2)));
            Assert.Null (layout.HitTest (new PointF (range.Right - 2, range.Top - 8)));
        }

        [Fact]
        public void A_bullets_tooltip_gives_the_target_under_a_name_that_can_be_changed ()
        {
            var chart = Bullet ();
            Assert.Equal ("A\nFirst: 60 (Target: 80)", Chart.ToolTipText (chart.Arrange ().Marks[0]));

            chart.Series[0].TargetName = "Ziel";
            Assert.Equal ("A\nFirst: 60 (Ziel: 80)", Chart.ToolTipText (chart.Arrange ().Marks[0]));

            chart.Series[0].Points[0].Target = null;
            Assert.Equal ("A\nFirst: 60", Chart.ToolTipText (chart.Arrange ().Marks[0]));
        }

        private sealed record Row (string Name, double Value, double? Low, double? Goal, bool? Sum);

        [Fact]
        public void Low_target_and_total_are_read_from_bound_items ()
        {
            using var chart = new Chart { DataSource = new List<Row> { new ("A", 5, 2, 7, null), new ("B", 6, null, null, true) } };
            chart.Series.Add (new ChartSeries ("Bound") { CategoryMember = "Name", ValueMember = "Value", LowMember = "Low", TargetMember = "Goal", TotalMember = "Sum" });
            var points = chart.Series[0].Points;

            Assert.Equal ([2, null], points.Select (p => p.Low));
            Assert.Equal ([7, null], points.Select (p => p.Target));
            Assert.Equal ([false, true], points.Select (p => p.IsTotal));

            var error = Assert.Throws<InvalidOperationException> (() => chart.Series[0].TotalMember = "Name");
            Assert.Contains ("'Name'", error.Message, StringComparison.Ordinal);
        }
    }
}
