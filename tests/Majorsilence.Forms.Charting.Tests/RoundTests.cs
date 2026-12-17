using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Drawing;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public sealed class RoundTests : IDisposable
    {
        private readonly ChartOnForm on = new ();

        public void Dispose () => on.Dispose ();

        private static void Near (PointF expected, PointF actual)
            => Assert.True (MarkerMark.Distance (expected, actual) < 0.05f, $"expected {expected}, was {actual}");

        // How far something is from the centre, as a part of the radius.
        private static float Out (RoundPlot round, PointF at) => MarkerMark.Distance (round.Center, at) / round.Radius;

        private static Chart Angles (ChartSeriesType type, params (double X, double? Value)[] points)
        {
            var chart = new Chart ();
            chart.AddPoints ("First", type, points);
            return chart;
        }

        [Fact]
        public void The_categories_of_a_radar_go_clockwise_from_the_top ()
        {
            var layout = Charts.With (ChartSeriesType.Radar, 10, 5, 10, 2.5).Arrange ();
            var round = layout.Round!;

            Assert.Equal (4, round.Sides);
            Near (new PointF (round.Center.X, round.Center.Y - round.Radius), layout.Markers ()[0].Center);
            Near (new PointF (round.Center.X + round.Radius / 2, round.Center.Y), layout.Markers ()[1].Center);
            Near (new PointF (round.Center.X, round.Center.Y + round.Radius), layout.Markers ()[2].Center);
            Near (new PointF (round.Center.X - round.Radius / 4, round.Center.Y), layout.Markers ()[3].Center);

            // Closed: it ends where it starts.
            var line = Assert.Single (layout.Lines);
            Assert.Equal (layout.Markers ().Select (m => m.Center).Append (layout.Markers ()[0].Center), line.Points);
        }

        [Fact]
        public void Two_categories_are_a_line_and_not_a_closed_shape ()
        {
            var layout = Charts.With (ChartSeriesType.RadarArea, 10, 5).Arrange ();
            Assert.Equal (0, layout.Round!.Sides);
            Assert.Equal (2, Assert.Single (layout.Lines).Points.Length);
        }

        [Fact]
        public void A_missing_value_opens_the_line_which_still_goes_past_the_top ()
        {
            var layout = Charts.With (ChartSeriesType.Radar, 1, 2, null, 4, null, 6).Arrange ();
            var marks = layout.Markers ();

            // F, A and B are joined. D has no neighbour, and so always a marker.
            Assert.Equal ([marks[3].Center, marks[0].Center, marks[1].Center], Assert.Single (layout.Lines).Points);
            Assert.Equal (["A", "B", "D", "F"], marks.Select (m => m.Point.Category));

            var bare = Charts.With (ChartSeriesType.Radar, 1, 2, null, 4, null, 6);
            bare.Series[0].ShowMarkers = false;
            Assert.Equal ([false, false, true, false], bare.Arrange ().Markers ().Select (m => m.Visible));
        }

        [Fact]
        public void An_open_area_is_filled_as_far_as_the_centre ()
        {
            Assert.Empty (Assert.Single (Charts.With (ChartSeriesType.RadarArea, 1, 2, 3).Arrange ().Areas).Lower);

            var open = Charts.With (ChartSeriesType.RadarArea, 1, 2, 3, null).Arrange ();
            Assert.Equal ([open.Round!.Center], Assert.Single (open.Areas).Lower);
            Assert.Equal (3, open.Areas[0].Upper.Length);
        }

        [Fact]
        public void Series_of_a_radar_line_up_by_category ()
        {
            using var chart = new Chart ();
            chart.AddSeries ("First", ChartSeriesType.Radar, 1, 2, 3);
            var other = chart.Series.Add ("Second", ChartSeriesType.RadarArea);

            foreach (var name in new[] { "C", "A", "B" })
                other.Points.Add (name, 3);

            var marks = chart.Arrange ().Markers ();
            Assert.Equal (["A", "B", "C"], marks[3..].Select (m => m.Point.Category));
            Assert.Equal (marks[..3].Select (m => m.Place), marks[3..].Select (m => m.Place));
        }

        [Fact]
        public void A_polar_angle_is_in_degrees_clockwise_from_the_top ()
        {
            var layout = Angles (ChartSeriesType.PolarLine, (0, 10), (90, 10), (180, 5), (-90, 10), (450, 5)).Arrange ();
            var round = layout.Round!;
            var marks = layout.Markers ();

            Assert.Equal (0, round.Sides);
            Near (round.At (-90, round.Radius), marks[0].Center);
            Near (new PointF (round.Center.X + round.Radius, round.Center.Y), marks[1].Center);
            Near (new PointF (round.Center.X, round.Center.Y + round.Radius / 2), marks[2].Center);
            Near (new PointF (round.Center.X - round.Radius, round.Center.Y), marks[3].Center);
            Near (new PointF (round.Center.X + round.Radius / 2, round.Center.Y), marks[4].Center);
            Assert.Equal (90, marks[4].Place, 0.01);
        }

        [Fact]
        public void A_polar_line_joins_its_points_in_their_order_and_does_not_close_itself ()
        {
            var layout = Angles (ChartSeriesType.PolarArea, (200, 1), (10, 2), (100, 3), (50, null), (60, 4), (70, 5)).Arrange ();
            var marks = layout.Markers ();

            Assert.Equal (2, layout.Lines.Count);
            Assert.Equal (marks[..3].Select (m => m.Center), layout.Lines[0].Points);
            Assert.Equal (marks[3..].Select (m => m.Center), layout.Lines[1].Points);
            Assert.All (layout.Areas, a => Assert.Equal ([layout.Round!.Center], a.Lower));
        }

        [Fact]
        public void The_limits_of_the_category_axis_are_one_time_round ()
        {
            var chart = Angles (ChartSeriesType.PolarPoint, (6, 10), (18, 10));
            chart.CategoryAxis.Maximum = 24;
            var layout = chart.Arrange (600, 500);

            Near (new PointF (layout.Round!.Center.X + layout.Round.Radius, layout.Round.Center.Y), layout.Markers ()[0].Center);
            Assert.Equal (["0", "2", "4", "6", "8", "10", "12", "14", "16", "18", "20", "22"], layout.CategoryLabels.Select (l => l.Text));   // 24 is where 0 is
            Assert.Equal (12, layout.Round.Spokes.Length);
            Assert.Empty (layout.Lines);

            (chart.CategoryAxis.Minimum, chart.CategoryAxis.Maximum) = (12, 0);   // the wrong way round, so it is ignored
            Assert.Equal (12, chart.Arrange (600, 500).CategoryLabels.Count);
            Assert.Equal (12 + 90, double.Parse (chart.Arrange (600, 500).CategoryLabels[3].Text.TrimEnd ('°'), CultureInfo.CurrentCulture));
        }

        [Theory]
        [InlineData (600, 30)]
        [InlineData (190, 45)]
        [InlineData (100, 90)]
        public void Degrees_are_labelled_as_closely_as_there_is_room_for (int size, int step)
        {
            var chart = Angles (ChartSeriesType.PolarPoint, (6, 10));
            chart.Legend.Visible = false;
            Assert.Equal (Enumerable.Range (0, 360 / step).Select (i => $"{i * step}°"), chart.Arrange (size, size).CategoryLabels.Select (l => l.Text));

            chart.CategoryAxis.LabelFormat = "000";
            Assert.Equal ("000", chart.Arrange (size, size).CategoryLabels[0].Text);
        }

        [Theory]
        [InlineData (ChartSeriesType.Radar, ChartSeriesType.Column, "Radar series cannot be combined with other types.")]
        [InlineData (ChartSeriesType.Bar, ChartSeriesType.RadarArea, "Radar series cannot be combined with other types.")]
        [InlineData (ChartSeriesType.PolarLine, ChartSeriesType.Line, "Polar series cannot be combined with other types.")]
        [InlineData (ChartSeriesType.Radar, ChartSeriesType.PolarLine, "Radar series cannot be combined with other types.")]
        public void Round_and_other_types_do_not_mix (ChartSeriesType first, ChartSeriesType second, string message)
        {
            using var chart = new Chart ();
            chart.AddSeries ("First", first, 1, 2, 3);
            chart.AddSeries ("Second", second, 1, 2, 3);
            Assert.Equal (message, chart.Arrange ().Message);
        }

        [Fact]
        public void What_a_round_chart_cannot_show_is_said ()
        {
            Assert.Equal ("A polar series needs points with an X, which is their angle.", Charts.With (ChartSeriesType.PolarLine, 1, 2).Arrange ().Message);

            var two = Charts.With (ChartSeriesType.Radar, 1, 2, 3);
            two.Series[0].UseSecondaryAxis = true;
            Assert.Equal ("A radar or polar chart has only one value axis.", two.Arrange ().Message);

            var log = Charts.With (ChartSeriesType.Radar, 0, -1, 0);
            log.ValueAxis.Logarithmic = true;
            Assert.Equal ("A logarithmic axis needs values greater than zero.", log.Arrange ().Message);

            log.Series[0].Points.Add ("D", 10);
            log.Series[0].Points.Add ("E", 1000);
            Assert.Equal (["D", "E"], log.Arrange ().Markers ().Select (m => m.Point.Category));
        }

        [Fact]
        public void A_filled_shape_has_zero_at_the_centre_and_a_line_need_not ()
        {
            foreach (var (type, zero) in new[] { (ChartSeriesType.Radar, false), (ChartSeriesType.RadarArea, true) }) {
                var chart = Charts.With (type, 100, 102, 101);
                chart.ValueAxis.IncludeZero = false;
                Assert.Equal (zero, chart.Arrange ().Scale!.Minimum == 0);
            }

            var polar = Angles (ChartSeriesType.PolarArea, (0, 100), (90, 110));
            polar.ValueAxis.IncludeZero = false;
            Assert.Equal (0, polar.Arrange ().Scale!.Minimum);
        }

        [Fact]
        public void Every_name_is_on_the_chart_and_outside_the_rings ()
        {
            using var chart = new Chart ();
            var series = chart.Series.Add ("", ChartSeriesType.Radar);

            foreach (var name in new[] { "North", "A long name here", "East", "Another long name", "South", "South west", "West", "The longest name of all" })
                series.Points.Add (name, 5);

            var layout = chart.Arrange (420, 300);
            Assert.Equal (8, layout.CategoryLabels.Count);

            foreach (var label in layout.CategoryLabels) {
                var box = new RectangleF (label.Location.X - label.Size.Width / 2, label.Location.Y - 7, label.Size.Width, 14);
                Assert.True (new RectangleF (0, 0, 420, 300).Contains (box), $"{label.Text} is at {box}");

                var nearest = new PointF (Math.Clamp (layout.Round!.Center.X, box.Left, box.Right), Math.Clamp (layout.Round.Center.Y, box.Top, box.Bottom));
                Assert.True (MarkerMark.Distance (nearest, layout.Round.Center) > layout.Round.Radius, label.Text);
            }

            // As large as that allows: one of them is at the edge.
            Assert.Contains (layout.CategoryLabels, l => Math.Min (l.Location.X - l.Size.Width / 2, l.Location.Y - 7) is > 7.5f and < 8.5f || Math.Max (l.Location.X + l.Size.Width / 2 - 412, l.Location.Y + 7 - 292) is > -0.5f and < 0.5f);
        }

        [Fact]
        public void Names_that_would_be_over_each_other_are_left_out ()
        {
            var layout = Charts.With (ChartSeriesType.Radar, Enumerable.Repeat<double?> (5, 80).ToArray ()).Arrange ();
            var boxes = layout.CategoryLabels.Concat (layout.ValueLabels.Select (l => l with { Location = l.Location with { X = l.Location.X - l.Size.Width / 2 } }))
                .Select (l => new RectangleF (l.Location.X - l.Size.Width / 2, l.Location.Y - l.Size.Height / 2, l.Size.Width, l.Size.Height)).ToList ();

            Assert.InRange (layout.CategoryLabels.Count, 10, 79);
            Assert.DoesNotContain (boxes, b => boxes.Exists (o => o != b && o.IntersectsWith (b)));
            Assert.Equal (80, layout.Marks.Count);
        }

        [Fact]
        public void A_value_past_the_limit_is_not_drawn_and_cannot_be_pointed_at ()
        {
            var chart = on.Chart;
            chart.Palette = [Color.Red];
            chart.AddSeries ("First", ChartSeriesType.Radar, 5, 40, 5, 5).ShowLabels = true;
            (chart.ValueAxis.Minimum, chart.ValueAxis.Maximum) = (0, 10);
            on.Show ();

            var far = on.Layout.Markers ()[1];
            var round = on.Layout.Round!;
            Assert.Equal (4, Out (round, far.Center), 0.01);
            Assert.Null (on.Layout.HitTest (far.Center));
            Assert.Equal (3, on.Layout.DataLabels.Count);
            Assert.NotNull (on.Layout.HitTest (on.Layout.Markers ()[0].Center));

            // The line to it stops at the rim.
            var start = on.Layout.Markers ()[0].Center;

            for (var part = 0.01f; part < 1; part += 0.01f) {
                var at = new PointF (start.X + (far.Center.X - start.X) * part, start.Y + (far.Center.Y - start.Y) * part);

                if (Out (round, at) > 1 + 8 / round.Radius && at.X < chart.Width - 1) {
                    Assert.Equal (chart.BackColor.ToArgb (), on.At (at).ToArgb ());
                    return;
                }
            }

            Assert.Fail ("The line does not leave the plot.");
        }

        [Fact]
        public void A_value_below_the_axis_is_at_the_centre_and_not_on_the_other_side ()
        {
            var chart = Charts.With (ChartSeriesType.Radar, 5, -40, 5, 5);
            (chart.ValueAxis.Minimum, chart.ValueAxis.Maximum) = (0, 10);
            var layout = chart.Arrange ();
            Near (layout.Round!.Center, layout.Markers ()[1].Center);
        }

        [Fact]
        public void A_crosshair_reads_every_series_on_the_nearest_spoke ()
        {
            using var chart = new Chart ();
            chart.AddSeries ("First", ChartSeriesType.Radar, 10, 8, 6, 4);
            chart.AddSeries ("Second", ChartSeriesType.Radar, 1, 2, 3, 4);
            var layout = chart.Arrange ();
            var round = layout.Round!;

            // 50 degrees to the left of the top is nearer to the last category than to the first, and 40 is not.
            Assert.Equal (["D", "D"], layout.MarksAlong (round.At (-90 - 50, round.Radius / 2)).Select (m => m.Point.Category));
            Assert.Equal (["A", "A"], layout.MarksAlong (round.At (-90 - 40, round.Radius / 2)).Select (m => m.Point.Category));
            Assert.Empty (layout.MarksAlong (round.At (-45, round.Radius + 8)));

            var points = Angles (ChartSeriesType.PolarPoint, (10, 2), (10, 9)).Arrange ();
            Assert.Equal (9, Assert.Single (points.MarksAlong (points.Markers ()[1].Center)).Value);
        }

        [Fact]
        public void The_arrow_keys_go_round_and_across ()
        {
            var chart = on.Chart;
            chart.AddSeries ("First", ChartSeriesType.Radar, 10, 8, 6, 4);
            chart.AddSeries ("Second", ChartSeriesType.Radar, 1, 2, 3, 4);
            on.Show ();

            string At () => $"{chart.FocusedMark!.Series.Name} {chart.FocusedMark.Point.Category}";
            on.Keys (Keys.Home);
            Assert.Equal ("First A", At ());
            on.Keys (Keys.Left);
            Assert.Equal ("First D", At ());
            on.Keys (Keys.Down);
            Assert.Equal ("Second D", At ());
            on.Keys (Keys.Right);
            Assert.Equal ("Second A", At ());
            on.Keys (Keys.Right, Keys.Up);
            Assert.Equal ("First B", At ());
        }

        [Fact]
        public void The_keyboard_takes_polar_points_in_their_order_and_the_nearest_angle_of_another_series ()
        {
            var chart = on.Chart;
            chart.AddPoints ("First", ChartSeriesType.PolarLine, (350, 1), (20, 2), (200, 3));
            chart.AddPoints ("Second", ChartSeriesType.PolarLine, (180, 1), (5, 2), (300, 3));
            on.Show ();

            on.Keys (Keys.Home);
            Assert.Equal (350, chart.FocusedMark!.Point.X);
            on.Keys (Keys.Down);
            Assert.Equal (5, chart.FocusedMark!.Point.X);   // 15 degrees on, past the top
        }

        [Fact]
        public void Lines_and_bands_are_rings_and_slices ()
        {
            var chart = Charts.With (ChartSeriesType.Radar, 10, 8, 6, 4);
            chart.ValueAxis.References.AddLine (5, "Goal");
            chart.ValueAxis.References.AddBand (8, 30, "Good");
            chart.ValueAxis.References.AddBand (20, 30, "Beyond the axis");
            chart.ValueAxis.References.AddBand (12, 11, "Also");
            chart.ValueAxis.References.AddLine (25, "Past the end");
            chart.CategoryAxis.References.AddLine (0.5, "Start");
            chart.CategoryAxis.References.AddBand (2, 1, "Second");
            chart.ValueAxis.Maximum = 10;
            var layout = chart.Arrange (600, 400);
            var radius = layout.Round!.Radius;

            Assert.Equal (4, layout.References.Count);
            Assert.Equal ((radius / 2, radius / 2), layout.References[0].Radii);
            Assert.Equal (0.8f * radius, layout.References[1].Radii!.Value.Inner, 0.01);
            Assert.Equal (radius, layout.References[1].Radii!.Value.Outer, 0.01);
            Assert.Equal ((-90f, 0f), layout.References[2].Arc);
            Assert.Equal ((-45f, 90f), layout.References[3].Arc);   // from halfway to the second category to halfway to the third
            Assert.Equal (["First", "Goal", "Good", "Start", "Second"], layout.Legend.Select (e => e.Text));
            Assert.Equal (["5", "A"], new[] { layout.DescribePlace (layout.References[0], 5), layout.DescribePlace (layout.References[2], 0.5) });
        }

        [Fact]
        public void A_band_can_be_given_from_its_outer_edge ()
        {
            var chart = Charts.With (ChartSeriesType.Radar, 10, 8, 6);
            chart.ValueAxis.Maximum = 10;
            chart.ValueAxis.References.AddBand (8, 2);
            var layout = chart.Arrange ();
            var (inner, outer) = Assert.Single (layout.References).Radii!.Value;
            Assert.Equal ((0.2 * layout.Round!.Radius, 0.8 * layout.Round.Radius), (inner, outer), (a, b) => Math.Abs (a.Item1 - b.Item1) < 0.01 && Math.Abs (a.Item2 - b.Item2) < 0.01);
        }

        [Fact]
        public void The_values_up_the_first_spoke_are_never_over_each_other ()
        {
            for (var size = 60; size < 260; size += 5) {
                var layout = Charts.With (ChartSeriesType.Radar, 10, 8, 6, 7).Arrange (size, size);
                var boxes = layout.ValueLabels.Select (l => new RectangleF (l.Location.X - l.Size.Width, l.Location.Y - l.Size.Height / 2, l.Size.Width, l.Size.Height)).ToList ();
                Assert.DoesNotContain (boxes, b => boxes.Exists (o => o != b && o.IntersectsWith (b)));
            }
        }

        [Fact]
        public void The_label_of_a_value_past_the_limit_is_left_out ()
        {
            var chart = Charts.With (ChartSeriesType.Radar, 5, 11, 5, 5);
            chart.Series[0].ShowLabels = true;
            (chart.ValueAxis.Minimum, chart.ValueAxis.Maximum) = (0, 10);
            Assert.Equal (["5", "5", "5"], chart.Arrange (600, 400).DataLabels.Select (l => l.Text));
        }

        [Fact]
        public void A_new_polar_point_appears_where_it_is ()
        {
            var chart = Angles (ChartSeriesType.PolarPoint, (10, 10), (90, 5));
            chart.ValueAxis.Maximum = 10;
            var before = chart.Arrange ();
            chart.Series[0].Points.Add (200, 8);
            var after = chart.Arrange ();
            Assert.Equal (after.Markers ()[2].Center, ChartTransition.Create (before, after)!.At (0).Markers ()[2].Center);
        }

        [Fact]
        public void A_line_makes_the_axis_long_enough_for_it ()
        {
            var chart = Charts.With (ChartSeriesType.Radar, 10, 8, 6);
            chart.ValueAxis.References.AddLine (35, "Goal");
            Assert.True (chart.Arrange ().Scale!.Maximum >= 35);
        }

        [Fact]
        public void A_note_can_be_at_a_place ()
        {
            var chart = Charts.With (ChartSeriesType.Radar, 10, 8, 6, 4);
            chart.Annotations.Add (1.5, 5, "Here");
            chart.Annotations.Add (chart.Series[0].Points[2], "There");
            var layout = chart.Arrange (600, 400);
            var round = layout.Round!;

            Near (new PointF (round.Center.X + round.Radius / 2, round.Center.Y), layout.Annotations[0].Target);
            Near (layout.Markers ()[2].Center, layout.Annotations[1].Target);
            Assert.Equal ("B, 5", layout.DescribePlace (chart.Annotations[0]));

            var polar = Angles (ChartSeriesType.PolarLine, (0, 10), (90, 10));
            polar.Annotations.Add (45, 5, "Here");
            Assert.Equal ("45, 5", polar.Arrange (600, 400).DescribePlace (polar.Annotations[0]));
        }

        [Fact]
        public void Labels_keep_clear_of_text_and_markers ()
        {
            using var chart = new Chart ();
            chart.AddSeries ("First", ChartSeriesType.Radar, 10, 8, 6, 4, 9).ShowLabels = true;
            chart.AddSeries ("Second", ChartSeriesType.Radar, 9, 9, 7, 5, 8);
            chart.ValueAxis.Maximum = 10;
            var layout = chart.Arrange (600, 400);

            Assert.Equal (5, layout.DataLabels.Count);

            foreach (var label in layout.DataLabels) {
                var box = new RectangleF (label.Location.X - label.Size.Width / 2, label.Location.Y - 7, label.Size.Width, 14);
                Assert.DoesNotContain (layout.Marks, m => m.Bounds.IntersectsWith (box));
                Assert.DoesNotContain (layout.CategoryLabels, l => new RectangleF (l.Location.X - l.Size.Width / 2, l.Location.Y - 7, l.Size.Width, 14).IntersectsWith (box));
            }
        }

        [Fact]
        public void It_is_drawn_where_the_layout_says ()
        {
            var chart = on.Chart;
            chart.Palette = [Color.FromArgb (0, 0, 255)];
            chart.AddSeries ("First", ChartSeriesType.RadarArea, 10, 10, 10, 10);
            chart.Series[0].LineWidth = 4;
            (chart.ValueAxis.Minimum, chart.ValueAxis.Maximum) = (0, 20);
            chart.ValueAxis.References.AddBand (14, 20).Color = Color.Red;
            chart.CategoryAxis.References.AddBand (2, 3).Color = Color.Lime;
            chart.CategoryAxis.References.AddLine (3.5).Color = Color.Magenta;
            ((ChartReferenceLine) chart.CategoryAxis.References[1]).LineWidth = 4;
            on.Show ();
            var round = on.Layout.Round!;

            // Between two spokes a ring of four sides is 0.71 of the radius from the centre, where a circle would be 1.
            Color Between (float part, int turn = -45) => on.At (round.At (turn, round.Radius * part));

            Assert.True (Between (0.2f) is { B: 255, R: > 150 and < 230 }, $"{Between (0.2f)}");
            Assert.True (Between (0.3536f) is { B: > 240, R: < 60 }, $"{Between (0.3536f)}");   // the line
            Assert.Equal (Color.White.ToArgb (), Between (0.45f).ToArgb ());
            Assert.True (Between (0.6f) is { R: 255, B: > 150 and < 240 }, $"{Between (0.6f)}");
            Assert.Equal (Color.White.ToArgb (), Between (0.8f).ToArgb ());   // within the circle, but past the ring
            Assert.True (Between (0.6f, 95) is { G: 255, R: < 240 }, $"{Between (0.6f, 95)}");   // in the slice
            Assert.Equal (Color.White.ToArgb (), Between (0.8f, 45 + 90 - 5).ToArgb ());
            Assert.True (Between (0.8f, 180) is { R: > 200, G: < 80, B: > 200 }, $"{Between (0.8f, 180)}");
        }

        [Fact]
        public void An_open_polar_area_is_filled_like_a_slice ()
        {
            var chart = on.Chart;
            chart.Palette = [Color.FromArgb (0, 0, 255)];
            chart.AddPoints ("First", ChartSeriesType.PolarArea, (0, 10), (45, 10), (90, 10));
            on.Show ();
            var round = on.Layout.Round!;
            bool Filled (float turn) => on.At (round.At (turn, round.Radius * 0.4f)) is { R: < 230, B: 255 };

            Assert.Equal ([true, true, false, false], new[] { Filled (-75), Filled (-20), Filled (20), Filled (-105) });
        }

        [Fact]
        public void The_crosshair_is_a_spoke ()
        {
            var chart = on.Chart;
            chart.AddSeries ("First", ChartSeriesType.Radar, 10, 10, 10, 10).ShowMarkers = false;
            chart.ShowCrosshair = true;
            chart.ShowToolTips = false;
            on.Show ();
            var at = on.Layout.Round!.At (0, on.Layout.Round.Radius * 0.63f);
            var before = on.At (at);
            on.MoveTo (on.Layout.Round.At (10, on.Layout.Round.Radius * 0.3f));
            Assert.True (on.At (at).R < before.R - 30, $"{before} {on.At (at)}");
        }

        [Fact]
        public void It_grows_from_the_centre ()
        {
            foreach (var chart in new[] { Charts.With (ChartSeriesType.RadarArea, 10, 8, 6), Charts.With (ChartSeriesType.RadarArea, 10, 8, 6, null), Angles (ChartSeriesType.PolarPoint, (10, 10), (90, 5)) }) {
                var layout = chart.Arrange ();
                var transition = ChartTransition.Create (null, layout)!;
                var (start, half) = (transition.At (0), transition.At (0.5f));
                var last = layout.Markers ().Length - 1;

                if (chart.Series[0].ChartType == ChartSeriesType.PolarPoint) {
                    Assert.Equal (layout.Markers ()[last].Center, start.Markers ()[last].Center);
                    Assert.Equal (0, start.Markers ()[last].Radius);
                    continue;
                }

                Assert.All (start.Areas[0].Upper, p => Near (layout.Round!.Center, p));
                Assert.Equal (Out (layout.Round!, layout.Markers ()[last].Center) / 2, Out (layout.Round!, half.Markers ()[last].Center), 0.001);
                Assert.Equal (half.Areas[0].Upper, half.Lines[0].Points);
                Assert.Equal (layout.Areas[0].Lower, half.Areas[0].Lower);
            }

            // Nothing in a column chart is where it would come from.
            var from = Charts.With (ChartSeriesType.Line, 10, 8, 6);
            var line = from.Arrange ();
            from.Series[0].ChartType = ChartSeriesType.Radar;
            var to = from.Arrange ();
            Near (to.Round!.Center, ChartTransition.Create (line, to)!.At (0).Markers ()[0].Center);
        }

        [Fact]
        public void Zooming_does_nothing ()
        {
            on.Chart.ZoomMode = ChartZoomMode.Both;
            on.Chart.AddSeries ("First", ChartSeriesType.Radar, 10, 8, 6);
            on.Show ();
            on.Wheel (on.Layout.Round!.Center, 120);
            Assert.False (on.Chart.IsZoomed);
        }

        [Fact]
        public void A_sparkline_is_only_the_shape ()
        {
            var chart = Charts.With (ChartSeriesType.RadarArea, 10, 8, 6);
            chart.Sparkline = true;
            var layout = chart.Arrange (60, 60);
            Assert.Empty (layout.CategoryLabels);
            Assert.Empty (layout.ValueLabels);
            Assert.Empty (layout.Legend);
            Assert.DoesNotContain (layout.Markers (), m => m.Visible);
            Assert.Equal (25, layout.Round!.Radius);
        }

        [Fact]
        public void A_screen_reader_has_the_series_and_their_points ()
        {
            using var chart = new Chart { Size = new Size (400, 300) };
            chart.AddSeries ("First", ChartSeriesType.Radar, 10, 8, 6);
            chart.AddSeries ("Second", ChartSeriesType.Radar, 1, 2, 3);
            var root = chart.AccessibilityObject;

            Assert.Equal (2, root.GetChildCount ());
            Assert.Equal ("Second", root.GetChild (1)!.Name);
            Assert.Equal ("B, Second: 2", root.GetChild (1)!.GetChild (1)!.Name);
        }

        [Fact]
        public void Markers_closer_than_they_are_wide_are_left_out ()
        {
            Chart Spiral (int count) => Angles (ChartSeriesType.PolarLine, Enumerable.Range (0, count).Select (i => (i * 720.0 / count, (double?) i)).ToArray ());

            Assert.All (Spiral (50).Arrange ().Markers (), m => Assert.True (m.Visible));
            Assert.All (Spiral (2000).Arrange ().Markers (), m => Assert.False (m.Visible));
        }
    }
}
