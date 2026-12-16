using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public sealed class ChartAnimationTests : IDisposable
    {
        private readonly ChartOnForm on = new ();

        public ChartAnimationTests () => HeadlessRenderer.AnimationClock.Reset ();

        public void Dispose ()
        {
            on.Dispose ();
            HeadlessRenderer.PrefersReducedMotion = false;
            HeadlessRenderer.AnimationClock.Reset ();
        }

        private static ChartLayout Halfway (Chart chart, Action change)
        {
            var from = chart.Arrange ();
            change ();
            return ChartTransition.Create (from, chart.Arrange ())!.At (0.5f);
        }

        // ── Shapes ─────────────────────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData (ChartSeriesType.Column)]
        [InlineData (ChartSeriesType.Bar)]
        [InlineData (ChartSeriesType.Line)]
        [InlineData (ChartSeriesType.Spline)]
        [InlineData (ChartSeriesType.StepLine)]
        [InlineData (ChartSeriesType.Area)]
        [InlineData (ChartSeriesType.SplineArea)]
        [InlineData (ChartSeriesType.Pie)]
        [InlineData (ChartSeriesType.Funnel)]
        [InlineData (ChartSeriesType.Pyramid)]
        [InlineData (ChartSeriesType.RadialGauge)]
        [InlineData (ChartSeriesType.LinearGauge)]
        public void Every_shape_is_halfway_at_half_time (ChartSeriesType type)
        {
            var chart = Charts.With (type, 10, 40, 30);
            var from = chart.Arrange ();
            chart.Series[0].Points[0].Value = 35;
            chart.Series[0].ShowLabels = true;
            var to = chart.Arrange ();
            var transition = ChartTransition.Create (from, to)!;
            var half = transition.At (0.5f);

            Assert.Same (to, transition.At (1));
            Assert.Equal (type != ChartSeriesType.RadialGauge, to.DataLabels.Count > 0);   // its value is in the middle or the legend
            Assert.Empty (half.DataLabels);
            Assert.Equal (to.Marks.Select (m => m.Point), half.Marks.Select (m => m.Point));

            for (var i = 0; i < to.Marks.Count; i++) {
                if (to.Marks[i] is SliceMark slice)
                    Assert.Equal ((((SliceMark) from.Marks[i]).SweepAngle + slice.SweepAngle) / 2, ((SliceMark) half.Marks[i]).SweepAngle, 0.01f);
                else
                    Near (Middle (from.Marks[i].Anchor, to.Marks[i].Anchor), half.Marks[i].Anchor);
            }

            // The line goes through the markers all the way.
            foreach (var line in half.Lines) {
                foreach (var marker in half.Markers ())
                    Assert.Contains (line.Beziers ?? line.Points, p => MarkerMark.Distance (p, marker.Center) < 0.01f);
            }
        }

        [Fact]
        public void New_stages_widen_from_the_middle ()
        {
            var to = Charts.With (ChartSeriesType.Funnel, 10, 5).Arrange ();
            var transition = ChartTransition.Create (null, to)!;
            var final = (TrapezoidMark) to.Marks[0];
            var half = (TrapezoidMark) transition.At (0.5f).Marks[0];

            Assert.Equal (0, transition.At (0).Marks[0].Bounds.Width);
            Assert.Equal ((final.TopWidth / 2, final.BottomWidth / 2), (half.TopWidth, half.BottomWidth));
            Near (final.Anchor, half.Anchor);
        }

        private static PointF Middle (PointF a, PointF b) => new ((a.X + b.X) / 2, (a.Y + b.Y) / 2);

        private static void Near (PointF a, PointF b) => Assert.True (MarkerMark.Distance (a, b) < 0.01f, $"{a} and {b}");

        [Fact]
        public void Without_a_start_columns_grow_from_zero ()
        {
            var to = Charts.With (ChartSeriesType.Column, 10, -10).Arrange ();
            var start = ChartTransition.Create (null, to)!.At (0).Bars ();

            Assert.Equal ([0f, 0f], start.Select (b => b.Bounds.Height));
            Assert.Equal (to.Bars ()[0].Bounds.Bottom, start[0].Bounds.Y, 0.01f);
            Assert.Equal (to.Bars ()[1].Bounds.Y, start[1].Bounds.Y, 0.01f);
        }

        [Theory]
        [InlineData (ChartSeriesType.RangeColumn)]
        [InlineData (ChartSeriesType.RangeBar)]
        [InlineData (ChartSeriesType.RangeArea)]
        [InlineData (ChartSeriesType.Dumbbell)]
        public void A_range_grows_from_its_low_end_and_not_from_zero (ChartSeriesType type)
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("Range", type);
            series.Points.Add ("A", 20, 40);
            series.Points.Add ("B", 50, 30);
            var to = chart.Arrange ();
            var transition = ChartTransition.Create (null, to)!;
            var (start, half) = (transition.At (0), transition.At (0.5f));

            if (type == ChartSeriesType.RangeArea) {
                Near (to.Markers ()[0].LowCenter, start.Markers ()[0].Center);
                Assert.Equal (to.Markers ()[0].Floor, half.Markers ()[0].Floor, 0.01f);
                Near (Middle (to.Markers ()[0].LowCenter, to.Markers ()[0].Center), half.Markers ()[0].Center);
                return;
            }

            for (var i = 0; i < 2; i++) {
                var (final, first, middle) = (to.Bars ()[i].Bounds, start.Bars ()[i].Bounds, half.Bars ()[i].Bounds);
                var least = type == ChartSeriesType.Dumbbell ? final.Height : 0;   // both dots in one place
                var rises = i == 0;

                if (type == ChartSeriesType.RangeColumn) {
                    Assert.Equal (0, first.Height, 0.01f);
                    Assert.Equal (rises ? final.Bottom : final.Top, first.Y, 0.01f);
                    Assert.Equal (final.Height / 2, middle.Height, 0.01f);
                } else {
                    Assert.Equal (least, first.Width, 0.01f);
                    Assert.Equal (rises ? final.Left : final.Right, rises ? first.Left : first.Right, 0.01f);
                    Assert.Equal ((final.Width + least) / 2, middle.Width, 0.01f);
                }
            }

            Assert.Equal (to.Marks.Select (m => m.Low), half.Marks.Select (m => m.Low));
        }

        [Fact]
        public void A_bullet_keeps_its_target_and_ranges_while_it_grows ()
        {
            var chart = Charts.With (ChartSeriesType.Bullet, 60);
            chart.Series[0].Points[0].Target = 80;
            chart.Series[0].BulletRanges = [100];
            var to = chart.Arrange ();
            var half = ChartTransition.Create (null, to)!.At (0.5f).Bars ()[0];

            Assert.Equal (to.Bars ()[0].Bounds.Width / 2, half.Bounds.Width, 0.01f);
            Assert.Same (to.Bars ()[0].Bullet, half.Bullet);
        }

        [Theory]
        [InlineData (ChartSeriesType.Column)]
        [InlineData (ChartSeriesType.Bar)]
        [InlineData (ChartSeriesType.Area)]
        public void A_stack_has_no_gaps_while_it_grows (ChartSeriesType type)
        {
            var chart = Charts.With (type, 10, 20);
            chart.AddSeries ("Second", type, 30, 40);
            chart.Stacking = ChartStacking.Stacked;
            var first = ChartTransition.Create (null, chart.Arrange ())!.At (0.4f);

            // And when one is shown again under another.
            chart.Series[0].Visible = false;
            var second = Halfway (chart, () => chart.Series[0].Visible = true);

            foreach (var layout in new[] { first, second }) {
                for (var i = 0; i < 2; i++) {
                    if (type == ChartSeriesType.Area)
                        Near (layout.Markers ()[i].Center, new PointF (layout.Markers ()[i + 2].Center.X, layout.Markers ()[i + 2].Floor));
                    else if (type == ChartSeriesType.Bar)
                        Assert.Equal (layout.Bars ()[i].Bounds.Right, layout.Bars ()[i + 2].Bounds.X, 0.01f);
                    else
                        Assert.Equal (layout.Bars ()[i].Bounds.Y, layout.Bars ()[i + 2].Bounds.Bottom, 0.01f);
                }
            }
        }

        [Fact]
        public void A_line_gets_longer_from_its_end ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 10, 20);
            var from = chart.Arrange ();
            chart.Series[0].Points.Add ("C", 15);

            Near (from.Markers ()[1].Center, ChartTransition.Create (from, chart.Arrange ())!.At (0).Markers ()[2].Center);
        }

        [Fact]
        public void Stacked_areas_stay_on_each_other ()
        {
            var chart = Charts.With (ChartSeriesType.SplineArea, 10, 40, 20);
            chart.AddSeries ("Second", ChartSeriesType.SplineArea, 20, 10, 30);
            chart.Stacking = ChartStacking.Stacked;
            var half = Halfway (chart, () => chart.Series[0].Points[1].Value = 5);

            Assert.Equal (half.Areas[0].UpperBeziers, half.Areas[1].LowerBeziers);
        }

        [Fact]
        public void Nothing_moves_when_only_a_colour_changes ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 20);
            var from = chart.Arrange ();
            chart.Series[0].Color = Color.Red;

            Assert.Null (ChartTransition.Create (from, chart.Arrange ()));
        }

        [Fact]
        public void A_change_of_type_and_of_everything_is_survived ()
        {
            foreach (var first in Enum.GetValues<ChartSeriesType> ()) {
                foreach (var second in Enum.GetValues<ChartSeriesType> ()) {
                    var chart = Charts.With (first, 10, null, 20, 5);
                    var from = chart.Arrange ();
                    chart.Series[0].ChartType = second;
                    chart.Series[0].Points.RemoveAt (0);
                    chart.Series[0].Points.Add ("New", 12);
                    using var image = chart.ToBitmap (new Size (200, 150));

                    foreach (var mark in (ChartTransition.Create (from, chart.Arrange ())?.At (0.3f) ?? from).Marks)
                        Assert.False (float.IsNaN (mark.Anchor.X + mark.Anchor.Y), $"{first} to {second}");
                }
            }
        }

        // ── On screen ──────────────────────────────────────────────────────────────────────────────

        private static void Step (int milliseconds) => HeadlessRenderer.AnimationClock.Step (1, TimeSpan.FromMilliseconds (milliseconds));

        // Whether the column is drawn up to near its full height.
        private bool IsTall => on.At (new PointF (on.Layout.Bars ()[0].Anchor.X, on.Layout.Bars ()[0].Bounds.Y + 4)) != Background;

        private static Color Background => Color.FromArgb (255, 255, 255, 255);

        private ChartOnForm.Probe Show (TimeSpan duration)
        {
            on.Chart.ValueAxis.ShowGridLines = false;
            on.Chart.ValueAxis.Maximum = 100;
            on.Chart.AddSeries ("A", ChartSeriesType.Column, 10);
            on.Show ();
            on.Chart.AnimationDuration = duration;
            return on.Chart;
        }

        [Fact]
        public void A_change_is_drawn_over_time_but_is_there_at_once ()
        {
            var chart = Show (TimeSpan.FromMilliseconds (300));
            chart.Series[0].Points[0].Value = 90;

            Assert.False (IsTall);
            Assert.Same (chart.Series[0].Points[0], chart.HitTest (Point.Round (on.Layout.Bars ()[0].Anchor))!.Point);
            Step (16);
            Step (20);
            Assert.False (IsTall);
            Step (300);
            Assert.True (IsTall);
            Assert.Equal (0, HeadlessRenderer.AnimationClock.PendingCount);
        }

        [Fact]
        public void A_second_change_starts_from_where_the_first_had_got_to ()
        {
            var chart = Show (TimeSpan.FromMilliseconds (300));
            chart.Series[0].Points[0].Value = 90;
            using (on.Paint ()) {
            }

            Step (16);
            Step (40);

            using (on.Paint ()) {
            }

            chart.Series[0].Points[0].Value = 95;
            var at = on.Layout.Bars ()[0];

            // About a third of the way up: neither back at the bottom nor where the first was going.
            Assert.NotEqual (Background, on.At (new PointF (at.Anchor.X, at.Bounds.Y + at.Bounds.Height * 0.75f)));
            Assert.Equal (Background, on.At (new PointF (at.Anchor.X, at.Bounds.Y + at.Bounds.Height * 0.4f)));
        }

        [Theory]
        [InlineData (false, 0)]
        [InlineData (true, 300)]
        public void It_is_off_by_default_and_for_people_who_prefer_less_motion (bool reduced, int duration)
        {
            HeadlessRenderer.PrefersReducedMotion = reduced;
            var chart = Show (TimeSpan.FromMilliseconds (duration));
            chart.Series[0].Points[0].Value = 90;

            Assert.True (IsTall);
            Assert.Equal (0, HeadlessRenderer.AnimationClock.PendingCount);
        }

        [Fact]
        public void Zooming_and_resizing_are_not_animated ()
        {
            var chart = Show (TimeSpan.FromMilliseconds (300));
            chart.ValueAxis.Zoom (0, 20);
            Assert.True (IsTall);
            chart.Series[0].Points[0].Value = 15;
            chart.Size = new Size (450, 300);
            Assert.True (IsTall);
            Assert.Equal (0, HeadlessRenderer.AnimationClock.PendingCount);
        }
    }
}
