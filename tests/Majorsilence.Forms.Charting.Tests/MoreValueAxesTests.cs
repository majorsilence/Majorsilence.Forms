using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Drawing;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public sealed class MoreValueAxesTests : IDisposable
    {
        private const float Close = 0.05f;

        private readonly ChartOnForm on = new ();

        public void Dispose () => on.Dispose ();

        // Visits on the first axis, spending on the second, rain and wind on two more.
        private static Chart Fill (Chart chart, ChartAxisSide third = ChartAxisSide.Far, ChartAxisSide fourth = ChartAxisSide.Far, ChartSeriesType type = ChartSeriesType.Line)
        {
            chart.Legend.Visible = false;
            (chart.ValueAxis.Title, chart.SecondaryValueAxis.Title) = ("Visits", "Dollars");
            chart.AddSeries ("Visits", type, 1000, 4000, 2000);
            chart.AddSeries ("Spend", type, 2, 8, 4).UseSecondaryAxis = true;
            chart.AddSeries ("Rain", type, 70, 20, 50).ValueAxis = chart.MoreValueAxes.Add ("Rain (mm)", third);
            chart.AddSeries ("Wind", type, 0.1, 0.5, 0.3).ValueAxis = chart.MoreValueAxes.Add ("Wind (m/s)", fourth);
            return chart;
        }

        private static Chart Four (ChartAxisSide third = ChartAxisSide.Far, ChartAxisSide fourth = ChartAxisSide.Far, ChartSeriesType type = ChartSeriesType.Line) => Fill (new Chart (), third, fourth, type);

        private static RectangleF Box (ChartText text)
        {
            var size = text.Angle is 90 or -90 ? new SizeF (text.Size.Height, text.Size.Width) : text.Size;

            // A rotated title is given all of the length of its axis, and its text is in the middle of it.
            return text.Anchor switch {
                TextAnchor.MiddleLeft => new RectangleF (text.Location.X, text.Location.Y - size.Height / 2, size.Width, size.Height),
                TextAnchor.MiddleRight => new RectangleF (text.Location.X - size.Width, text.Location.Y - size.Height / 2, size.Width, size.Height),
                TextAnchor.TopCenter => new RectangleF (text.Location.X - size.Width / 2, text.Location.Y, size.Width, size.Height),
                _ when text.Angle != 0 => new RectangleF (text.Location.X - 7, text.Location.Y - size.Width / 2, 14, size.Width),
                _ => new RectangleF (text.Location.X - size.Width / 2, text.Location.Y - size.Height / 2, size.Width, size.Height),
            };
        }

        private static void NothingOverlaps (ChartLayout layout, SizeF size)
        {
            var titles = new[] { layout.ValueTitle, layout.SecondaryTitle, layout.CategoryTitle }.OfType<ChartText> ().Concat (layout.MoreTitles).ToList ();
            var boxes = layout.ValueLabels.Concat (layout.CategoryLabels).Concat (titles).Select (t => (t.Text, Box: Box (t))).ToList ();

            foreach (var (text, box) in boxes) {
                Assert.True (new RectangleF (0, 0, size.Width, size.Height).Contains (box), $"{text} at {box} is not all in the chart");
                Assert.False (RectangleF.Inflate (layout.PlotArea, -1, -1).IntersectsWith (box), $"{text} is over the plot");
                Assert.DoesNotContain (boxes, o => (o.Text, o.Box) != (text, box) && o.Box.IntersectsWith (box));
            }
        }

        [Fact]
        public void Each_axis_has_the_range_of_its_own_series ()
        {
            var chart = Four ();
            var layout = chart.Arrange (600, 400);
            var marks = layout.Markers ();

            // The highest of every series is near the top, whatever its unit.
            foreach (var series in chart.Series) {
                var highest = marks.Where (m => m.Series == series).Min (m => m.Center.Y);
                Assert.InRange (highest, layout.PlotArea.Top, layout.PlotArea.Top + layout.PlotArea.Height * 0.3f);
            }

            Assert.Equal (4, layout.Windows.Count (w => w.Axis is ChartValueAxis));
        }

        [Fact]
        public void The_labels_of_an_axis_are_where_its_values_are ()
        {
            var chart = Four ();
            var layout = chart.Arrange (600, 400);
            var line = layout.MoreAxes[0];
            var rain = layout.Markers ().Where (m => m.Series.Name == "Rain").ToArray ();
            var labels = layout.ValueLabels.Where (l => l.Location.X > line.From.X && l.Location.X < line.From.X + 10).ToDictionary (l => double.Parse (l.Text), l => l.Location.Y);

            var each = (labels[60] - labels[20]) / 40;
            Assert.Equal (labels[20], rain[1].Center.Y, Close);
            Assert.Equal (labels[20] + 50 * each, rain[0].Center.Y, Close);
        }

        [Theory]
        [InlineData (ChartAxisSide.Far, ChartAxisSide.Far, ChartSeriesType.Line)]
        [InlineData (ChartAxisSide.Near, ChartAxisSide.Far, ChartSeriesType.Line)]
        [InlineData (ChartAxisSide.Near, ChartAxisSide.Near, ChartSeriesType.Line)]
        [InlineData (ChartAxisSide.Far, ChartAxisSide.Far, ChartSeriesType.Bar)]
        [InlineData (ChartAxisSide.Near, ChartAxisSide.Far, ChartSeriesType.Bar)]
        [InlineData (ChartAxisSide.Near, ChartAxisSide.Near, ChartSeriesType.Bar)]
        public void Every_label_and_title_has_room (ChartAxisSide third, ChartAxisSide fourth, ChartSeriesType type)
        {
            var chart = Four (third, fourth, type);
            chart.CategoryAxis.Title = "Month";
            var layout = chart.Arrange (700, 500);
            Assert.Equal (2, layout.MoreTitles.Count);
            NothingOverlaps (layout, new SizeF (700, 500));

            foreach (var axis in chart.MoreValueAxes)
                axis.Title = string.Empty;

            chart.SecondaryValueAxis.Title = string.Empty;
            var bare = chart.Arrange (700, 500);
            Assert.Empty (bare.MoreTitles);
            Assert.True (bare.PlotArea.Width * bare.PlotArea.Height > layout.PlotArea.Width * layout.PlotArea.Height);
            NothingOverlaps (bare, new SizeF (700, 500));
        }

        [Fact]
        public void With_a_legend_and_sloping_names_there_is_still_room ()
        {
            var chart = Four (ChartAxisSide.Near);
            (chart.Legend.Visible, chart.CategoryAxis.LabelAngle, chart.Title) = (true, 45, "Four");
            var layout = chart.Arrange (600, 400);
            var boxes = layout.ValueLabels.Select (Box).ToList ();
            Assert.DoesNotContain (boxes, b => boxes.Exists (o => o != b && o.IntersectsWith (b)));
            Assert.All (layout.Legend, e => Assert.True (e.Bounds.Top > layout.PlotArea.Bottom));

            var bars = Four (ChartAxisSide.Near, ChartAxisSide.Near, ChartSeriesType.Bar);
            bars.Legend.Visible = true;
            var below = bars.Arrange (600, 400);
            var lowest = below.MoreTitles.Append (below.ValueTitle!).Max (t => Box (t).Bottom);
            Assert.All (below.Legend, e => Assert.True (e.Bounds.Top >= lowest, $"{e.Bounds} {lowest}"));
        }

        [Fact]
        public void The_one_added_last_is_outermost ()
        {
            foreach (var (side, sign) in new[] { (ChartAxisSide.Far, 1), (ChartAxisSide.Near, -1) }) {
                var layout = Four (side, side).Arrange (600, 400);
                var own = side == ChartAxisSide.Far ? layout.SecondaryTitle! : layout.ValueTitle!;
                float[] order = [own.Location.X, layout.MoreAxes[0].From.X, layout.MoreTitles[0].Location.X, layout.MoreAxes[1].From.X, layout.MoreTitles[1].Location.X];
                Assert.Equal (order.OrderBy (x => x * sign), order);
                Assert.Equal (["Rain (mm)", "Wind (m/s)"], layout.MoreTitles.Select (t => t.Text));
            }
        }

        [Theory]
        [InlineData (ChartAxisSide.Far, ChartSeriesType.Line)]
        [InlineData (ChartAxisSide.Near, ChartSeriesType.Line)]
        [InlineData (ChartAxisSide.Far, ChartSeriesType.Bar)]
        [InlineData (ChartAxisSide.Near, ChartSeriesType.Bar)]
        public void There_is_a_gap_on_both_sides_of_its_line_and_before_its_title (ChartAxisSide side, ChartSeriesType type)
        {
            var layout = Four (side, side, type).Arrange (700, 500);
            var far = side == ChartAxisSide.Far;

            // Distances outwards from the plot, for either side and direction.
            float Out (PointF p) => type == ChartSeriesType.Line ? (far ? p.X : -p.X) : (far ? -p.Y : p.Y);
            (float From, float To) Reach (RectangleF r) => (Math.Min (Out (r.Location), Out (new PointF (r.Right, r.Bottom))), Math.Max (Out (r.Location), Out (new PointF (r.Right, r.Bottom))));

            var first = Out (layout.MoreAxes[0].From);
            var second = Out (layout.MoreAxes[1].From);
            var own = (far ? layout.SecondaryTitle : layout.ValueTitle)!;
            var labels = layout.ValueLabels.Select (l => Reach (Box (l))).Where (r => r.From > first && r.To < second).ToList ();

            Assert.Equal (6, first - Reach (Box (own)).To, Close);
            Assert.Equal (6, labels.Min (r => r.From) - first, Close);
            Assert.Equal (6, Reach (Box (layout.MoreTitles[0])).From - labels.Max (r => r.To), Close);
            Assert.Equal (6, second - Reach (Box (layout.MoreTitles[0])).To, Close);
        }

        [Fact]
        public void A_title_reads_towards_the_plot_from_its_side ()
        {
            Assert.Equal ([-90, 90], Four (ChartAxisSide.Near).Arrange (600, 400).MoreTitles.Select (t => (int) t.Angle));
            Assert.Equal ([0, 0], Four (ChartAxisSide.Near, type: ChartSeriesType.Bar).Arrange (600, 400).MoreTitles.Select (t => (int) t.Angle));
        }

        [Fact]
        public void The_last_label_of_the_axis_with_the_longest_has_room ()
        {
            var chart = Four (type: ChartSeriesType.Bar);
            chart.MoreValueAxes[1].LabelFormat = "0.0 \"metres every second\"";
            var layout = chart.Arrange (700, 400);
            Assert.All (layout.ValueLabels, l => Assert.True (Box (l).Right <= 700, l.Text));
        }

        [Fact]
        public void Its_title_is_drawn ()
        {
            var chart = Fill (on.Chart);
            on.Show ();
            var at = on.Layout.MoreTitles[1].Location;
            var ink = 0;

            for (var y = -30; y <= 30; y++) {
                for (var x = -7; x <= 6; x++)
                    ink += on.At (new PointF (at.X + x, at.Y + y)).GetBrightness () < chart.BackColor.GetBrightness () - 0.4f ? 1 : 0;
            }

            Assert.True (ink > 40, $"{ink}");
        }

        [Fact]
        public void An_axis_that_is_not_used_or_not_visible_takes_no_room ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 1, 2, 3);
            var alone = chart.Arrange ().PlotArea;
            var axis = chart.MoreValueAxes.Add ("Rain");
            Assert.Equal (alone, chart.Arrange ().PlotArea);

            var rain = chart.AddSeries ("Rain", ChartSeriesType.Line, 70, 20, 50);
            chart.Legend.Visible = false;
            rain.ValueAxis = axis;
            var shown = chart.Arrange ();
            Assert.True (shown.PlotArea.Width < alone.Width);
            Assert.Single (shown.MoreAxes);

            axis.Visible = false;
            var hidden = chart.Arrange ();
            Assert.Equal (alone.Width, hidden.PlotArea.Width);
            Assert.Empty (hidden.MoreAxes);
            Assert.InRange (hidden.Markers ()[3].Center.Y, hidden.PlotArea.Top, hidden.PlotArea.Top + hidden.PlotArea.Height / 3);   // still on its own scale

            chart.Sparkline = axis.Visible = true;
            Assert.Empty (chart.Arrange ().MoreAxes);
        }

        [Fact]
        public void A_chart_can_use_only_an_extra_axis ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 20);
            chart.Series[0].ValueAxis = chart.MoreValueAxes.Add ("Only");
            var layout = chart.Arrange ();
            Assert.Null (layout.Scale);
            Assert.Null (layout.SecondaryScale);
            Assert.Equal (layout.ZeroLine!.Value, layout.Bars ()[0].Bounds.Bottom, Close);
        }

        [Fact]
        public void The_first_two_can_be_chosen_in_the_same_way ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 20);
            chart.Series[0].ValueAxis = chart.SecondaryValueAxis;
            Assert.NotNull (chart.Arrange ().SecondaryScale);

            // It goes before UseSecondaryAxis.
            (chart.Series[0].ValueAxis, chart.Series[0].UseSecondaryAxis) = (chart.ValueAxis, true);
            Assert.NotNull (chart.Arrange ().Scale);
            Assert.Null (chart.Arrange ().SecondaryScale);
            chart.Series[0].ValueAxis = null;
            Assert.NotNull (chart.Arrange ().SecondaryScale);
        }

        [Fact]
        public void A_series_on_an_axis_of_another_chart_is_explained ()
        {
            var chart = Four ();
            const string message = "A series is on a value axis that is not in this chart.";
            chart.Series[2].ValueAxis = new Chart ().ValueAxis;
            Assert.Equal (message, chart.Arrange ().Message);

            chart.Series[2].ValueAxis = chart.MoreValueAxes[0];
            Assert.Null (chart.Arrange ().Message);
            Assert.True (chart.MoreValueAxes.Remove (chart.MoreValueAxes[0]));
            Assert.Equal (message, chart.Arrange ().Message);
            Assert.False (chart.MoreValueAxes.Remove (chart.Series[2].ValueAxis!));

            chart.Series[2].Visible = false;
            Assert.Null (chart.Arrange ().Message);

            var pie = Charts.With (ChartSeriesType.Pie, 1, 2);
            pie.Series[0].ValueAxis = new Chart ().ValueAxis;   // has none, so it does not matter
            Assert.Null (pie.Arrange ().Message);
        }

        [Fact]
        public void A_radar_has_no_room_for_another_axis ()
        {
            var chart = Charts.With (ChartSeriesType.Radar, 1, 2, 3);
            chart.Series[0].ValueAxis = chart.MoreValueAxes.Add ("More");
            Assert.Equal ("A radar or polar chart has only one value axis.", chart.Arrange ().Message);
        }

        [Fact]
        public void Stacks_on_each_axis_are_side_by_side ()
        {
            var chart = new Chart { Stacking = ChartStacking.Stacked };
            chart.AddSeries ("A", ChartSeriesType.Column, 10);
            chart.AddSeries ("B", ChartSeriesType.Column, 10);
            var axis = chart.MoreValueAxes.Add ("More");
            chart.AddSeries ("C", ChartSeriesType.Column, 500).ValueAxis = axis;
            chart.AddSeries ("D", ChartSeriesType.Column, 300).ValueAxis = axis;
            chart.AddSeries ("E", ChartSeriesType.Column, 3).UseSecondaryAxis = true;
            var bars = chart.Arrange ().Bars ();

            Assert.Equal (bars[2].Bounds.X, bars[3].Bounds.X, Close);
            Assert.Equal (bars[2].Bounds.Top, bars[3].Bounds.Bottom, Close);
            Assert.Equal (bars[0].Bounds.Right, bars[4].Bounds.Left, Close);
            Assert.Equal (bars[4].Bounds.Right, bars[2].Bounds.Left, Close);
        }

        [Fact]
        public void Settings_references_and_notes_work_on_it ()
        {
            var chart = Four ();
            var rain = chart.MoreValueAxes[0];
            rain.LabelFormat = "0 mm";
            rain.References.AddLine (90, "Flood");
            chart.Annotations.Add (1.5, 20, "Dry").ValueAxis = rain;
            chart.Annotations.Add (1.5, 20, "Elsewhere").ValueAxis = new Chart ().ValueAxis;
            var layout = chart.Arrange (600, 400);

            Assert.Contains (layout.ValueLabels, l => l.Text == "80 mm");
            var shape = Assert.Single (layout.References);
            Assert.Equal ("90 mm", layout.DescribePlace (shape, 90));
            Assert.InRange (shape.Bounds.Y, layout.PlotArea.Top, layout.Markers ().Where (m => m.Series.Name == "Rain").Min (m => m.Center.Y));

            var note = Assert.Single (layout.Annotations);
            Assert.Equal (layout.Markers ().Single (m => m.Series.Name == "Rain" && m.Value == 20).Center.Y, note.Target.Y, Close);
            Assert.Equal ("B, 20 mm", layout.DescribePlace (chart.Annotations[0]));

            rain.Logarithmic = true;
            Assert.Contains (chart.Arrange (600, 400).ValueLabels, l => l.Text == "10 mm");
            chart.Series[2].Points[0].Value = chart.Series[2].Points[1].Value = chart.Series[2].Points[2].Value = -1;
            Assert.Equal (6 + 3, chart.Arrange (600, 400).Marks.Count);
        }

        [Fact]
        public void A_note_makes_only_its_own_axis_longer ()
        {
            var chart = Four ();
            chart.Annotations.Add (1.5, 300, "Record").ValueAxis = chart.MoreValueAxes[0];
            var layout = chart.Arrange (600, 400);
            Assert.True (layout.Windows.Single (w => w.Axis == chart.MoreValueAxes[0]).Full.Maximum >= 300);
            Assert.True (layout.SecondaryScale!.Maximum < 20);
            Assert.True (layout.Windows.Single (w => w.Axis == chart.MoreValueAxes[1]).Full.Maximum < 2);
        }

        [Fact]
        public void Its_gridlines_are_drawn_when_asked_for ()
        {
            var chart = Four ();
            chart.ValueAxis.ShowGridLines = false;
            Assert.Empty (chart.Arrange (600, 400).GridLines);
            chart.MoreValueAxes[1].ShowGridLines = true;
            var layout = chart.Arrange (600, 400);
            var labels = layout.ValueLabels.Where (l => l.Location.X > layout.MoreAxes[1].From.X).Select (l => l.Location.Y);
            Assert.Equal (labels, layout.GridLines);
        }

        [Fact]
        public void It_is_redrawn_when_the_axis_changes_until_it_is_taken_off ()
        {
            var chart = Fill (on.Chart);
            on.Show ();
            var axis = chart.MoreValueAxes[0];
            var before = on.Layout;
            axis.Maximum = 500;
            Assert.NotSame (before, on.Layout);

            chart.Series[2].ValueAxis = null;
            chart.MoreValueAxes.Remove (axis);
            before = on.Layout;
            axis.Maximum = 100;
            axis.Zoom (1, 2);
            Assert.Same (before, on.Layout);
        }

        [Fact]
        public void Zooming_moves_all_of_the_axes_together ()
        {
            var chart = Fill (on.Chart);
            chart.ZoomMode = ChartZoomMode.Value;
            on.Show ();
            var changes = 0;
            chart.ZoomChanged += (_, _) => changes++;
            on.Wheel (new PointF (on.Layout.PlotArea.X + 20, on.Layout.PlotArea.Y + on.Layout.PlotArea.Height / 2), 120);

            Assert.Equal (1, changes);
            Assert.All (on.Layout.Windows.Where (w => w.Axis is ChartValueAxis), w => Assert.Equal (0.8, (w.Shown.Maximum - w.Shown.Minimum) / (w.Full.Maximum - w.Full.Minimum), 0.01));

            chart.ResetZoom ();
            Assert.False (chart.IsZoomed);
            Assert.Null (chart.MoreValueAxes[1].ViewMinimum);
            Assert.Equal (2, changes);

            chart.MoreValueAxes[0].Zoom (30, 40);
            Assert.True (chart.IsZoomed);
            Assert.Equal (3, changes);
        }

        [Fact]
        public void Its_line_is_drawn ()
        {
            foreach (var type in new[] { ChartSeriesType.Line, ChartSeriesType.Bar }) {
                using var shown = new ChartOnForm ();
                Fill (shown.Chart, type: type);
                shown.Show ();
                var (from, to) = shown.Layout.MoreAxes[0];
                var middle = new PointF ((from.X + to.X) / 2 + 3, (from.Y + to.Y) / 2 + 3);
                var line = type == ChartSeriesType.Line ? new PointF (MathF.Floor (from.X) + 0.5f, middle.Y) : new PointF (middle.X, MathF.Floor (from.Y) + 0.5f);
                Assert.True (shown.At (line).GetBrightness () < shown.Chart.BackColor.GetBrightness () - 0.2f, $"{shown.At (line)}");
            }
        }

        [Fact]
        public void The_list_gives_what_was_added ()
        {
            var chart = new Chart ();
            var axis = chart.MoreValueAxes.Add ("Left", ChartAxisSide.Near);
            Assert.Equal (("Left", ChartAxisSide.Near), (axis.Title, axis.Side));
            Assert.Equal (ChartAxisSide.Far, chart.MoreValueAxes.Add ("Right").Side);
            Assert.Equal ((ChartAxisSide.Near, ChartAxisSide.Far), (chart.ValueAxis.Side, chart.SecondaryValueAxis.Side));
            Assert.Equal (["Left", "Right"], chart.MoreValueAxes.Select (a => a.Title));
            Assert.Equal (2, chart.MoreValueAxes.Count);
            Assert.False (axis.ShowGridLines);
        }
    }
}
