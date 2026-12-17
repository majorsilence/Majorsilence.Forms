using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Drawing.Drawing2D;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public sealed class ManyPointsTests
    {
        private static Chart Wave (ChartSeriesType type, int count, int series = 1)
        {
            var random = new Random (5);
            var chart = new Chart ();
            chart.CategoryAxis.Kind = ChartAxisKind.Number;

            for (var s = 0; s < series; s++)
                chart.Series.Add ("Series " + s, type).Points.AddRange (Enumerable.Range (0, count).Select (i => new ChartPoint (i, 20 + Math.Sin (i * 12.0 / count) * 10 + random.NextDouble () * 4)));

            return chart;
        }

        [Fact]
        public void In_each_column_of_pixels_the_ends_and_extremes_are_kept ()
        {
            // Ten points in each half unit, of which the fourth is the lowest and the seventh the highest.
            var points = Enumerable.Range (0, 10000).Select (i => new PointF (i * 0.05f + 0.02f, (i % 10) switch { 3 => 0, 6 => 9, _ => 5 })).ToArray ();
            var kept = ChartLayout.Thin (points, null, 0, 500)!;
            Assert.Equal ([0, 3, 6, 9, 10, 13, 16, 19], kept[..8]);
            Assert.Equal (4000, kept.Length);

            // The lower edge has its own.
            var lower = points.Select ((_, i) => i % 10 == 4 ? -1f : i % 10 == 8 ? 20f : 3f).ToArray ();
            Assert.Equal ([0, 3, 4, 6, 8, 9], ChartLayout.Thin (points, lower, 0, 500)![..6]);
        }

        [Fact]
        public void A_line_with_room_for_all_of_its_points_has_all_of_them ()
        {
            var points = Enumerable.Range (0, 800).Select (i => new PointF (i / 8f, i % 7)).ToArray ();
            Assert.Null (ChartLayout.Thin (points, null, 0, 100));
            Assert.NotNull (ChartLayout.Thin (Enumerable.Range (0, 1600).Select (i => new PointF (i / 16f, i % 7)).ToArray (), null, 0, 100));
        }

        [Fact]
        public void Out_of_view_the_two_nearest_on_each_side_are_kept ()
        {
            var points = Enumerable.Range (0, 10000).Select (i => new PointF (i - 5000, i % 3)).ToArray ();
            Assert.Equal (Enumerable.Range (4998, 14), ChartLayout.Thin (points, null, -0.5f, 9.5f)!);
        }

        [Theory]
        [InlineData (ChartSeriesType.Line)]
        [InlineData (ChartSeriesType.StepLine)]
        [InlineData (ChartSeriesType.Spline)]
        public void Fewer_points_draw_the_same_line (ChartSeriesType type)
        {
            var layout = Wave (type, 30000).Arrange ();
            var line = Assert.Single (layout.Lines);
            var all = layout.Markers ().Select (m => m.Center).ToArray ();
            Assert.True (line.Points.Length < all.Length / 4, $"{line.Points.Length}");

            using var pen = new Pen (Color.Black, 2) { LineJoin = LineJoin.Round };
            using var expected = Draw (g => g.DrawLines (pen, type == ChartSeriesType.StepLine ? ChartLayout.Steps (all) : all));
            using var actual = Draw (g => {
                if (line.Beziers is { } curves)
                    g.DrawBeziers (pen, curves);
                else
                    g.DrawLines (pen, line.Points);
            });

            // As many points at equal distances miss most of the peaks.
            using var plain = Draw (g => g.DrawLines (pen, all.Where ((_, i) => i % (all.Length / line.Points.Length) == 0).ToArray ()));
            var (thinned, spaced) = (Different (actual), Different (plain));
            Assert.True (thinned < 0.04 && thinned < spaced / 3, $"{thinned:P1} of the pixels differ, and {spaced:P1} with points at equal distances");

            double Different (Bitmap image)
            {
                var (ink, different) = (0, 0);

                for (var y = 0; y < expected.Height; y++) {
                    for (var x = 0; x < expected.Width; x++) {
                        var (a, b) = (expected.GetPixel (x, y).A, image.GetPixel (x, y).A);
                        ink += a > 0 ? 1 : 0;
                        different += Math.Abs (a - b) > 40 ? 1 : 0;
                    }
                }

                return (double) different / ink;
            }

            static Bitmap Draw (Action<Graphics> draw)
            {
                var bitmap = new Bitmap (800, 600);
                using var g = Graphics.FromImage (bitmap);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform (2, 2);
                draw (g);
                return bitmap;
            }
        }

        [Fact]
        public void Every_point_can_still_be_pointed_at_and_read ()
        {
            var chart = Wave (ChartSeriesType.Line, 20000);
            chart.Series[0].Points[7777].Value = 90;
            var layout = chart.Arrange ();
            Assert.Equal (20000, layout.Marks.Count);
            Assert.Same (chart.Series[0].Points[7777], layout.HitTest (layout.Marks[7777].Anchor)!.Point);
            Assert.Contains (layout.Marks[7777].Anchor, layout.Lines[0].Points);
        }

        [Fact]
        public void Markers_that_would_run_together_are_shown_once_there_is_room ()
        {
            var chart = Wave (ChartSeriesType.Line, 2000);
            Assert.DoesNotContain (chart.Arrange ().Markers (), m => m.Visible);

            chart.CategoryAxis.Zoom (1000, 1040);
            Assert.All (chart.Arrange ().Markers (), m => Assert.True (m.Visible));
            Assert.All (Wave (ChartSeriesType.Line, 60).Arrange ().Markers (), m => Assert.True (m.Visible));
        }

        [Fact]
        public void Zoomed_in_a_curve_is_that_of_all_of_the_points ()
        {
            var chart = Wave (ChartSeriesType.Spline, 20000);
            chart.CategoryAxis.Zoom (10000, 10020);
            var layout = chart.Arrange ();
            var line = Assert.Single (layout.Lines);
            var all = MonotoneCurve.ToBeziers (layout.Markers ().Select (m => m.Center).ToArray ());

            Assert.InRange (line.Points.Length, 21, 30);
            var seen = line.Beziers!.Where (p => p.X >= layout.PlotArea.Left && p.X <= layout.PlotArea.Right).ToList ();
            Assert.True (seen.Count > 55);
            Assert.All (seen, p => Assert.Contains (p, all));
        }

        [Fact]
        public void A_range_and_stacked_areas_keep_both_edges ()
        {
            var range = Wave (ChartSeriesType.RangeArea, 20000);

            foreach (var point in range.Series[0].Points)
                point.Low = point.Value - 5;

            range.Series[0].Points[4321].Low = -50;
            var layout = range.Arrange ();
            var area = Assert.Single (layout.Areas);
            Assert.InRange (area.Upper.Length, 1000, 9000);
            Assert.Equal (area.Upper.Length, area.Lower.Length);
            Assert.Contains (((MarkerMark) layout.Marks[4321]).LowCenter, area.Lower);

            var stacked = Wave (ChartSeriesType.Area, 20000, series: 2);
            stacked.Stacking = ChartStacking.Stacked;
            (stacked.Series[0].Points[4321].Value, stacked.Series[1].Points[4321].Value) = (50, 4);   // the sum is like its neighbours
            var areas = stacked.Arrange ().Areas;
            Assert.All (areas, a => Assert.InRange (a.Upper.Length, 1000, 9000));
            Assert.Equal (areas[0].Upper.Min (p => p.Y), areas[1].Lower.Min (p => p.Y));
        }

        [Fact]
        public void Of_columns_thinner_than_a_pixel_the_longest_are_drawn ()
        {
            var chart = Wave (ChartSeriesType.Column, 20000);
            var points = chart.Series[0].Points;
            points[500].Value = 99;
            points[501].Value = -40;
            points[502].Value = 1;
            points[503].Value = 0.5;
            points[503].Color = Color.Red;
            var bars = chart.Arrange ().Bars ();

            Assert.Equal ([false, false, true, false], bars[500..504].Select (b => b.Hidden));
            Assert.InRange (bars.Count (b => !b.Hidden), 600, 900);

            Assert.DoesNotContain (Wave (ChartSeriesType.Column, 5000).Arrange ().Bars (), b => b.Hidden);
            chart.Stacking = ChartStacking.Stacked;   // each is on top of another
            Assert.DoesNotContain (chart.Arrange ().Bars (), b => b.Hidden);
        }

        [Fact]
        public void Columns_wide_enough_to_see_are_all_drawn ()
        {
            var chart = Wave (ChartSeriesType.Column, 20000);
            chart.CategoryAxis.Zoom (400, 500);
            Assert.DoesNotContain (chart.Arrange ().Bars (), b => b.Hidden);
        }

        [Fact]
        public void A_hidden_marker_is_under_others_of_its_own_or_a_later_series ()
        {
            var random = new Random (3);
            var chart = new Chart ();

            foreach (var name in new[] { "First", "Second" })
                chart.Series.Add (name, ChartSeriesType.Scatter).Points.AddRange (Enumerable.Range (0, 8000).Select (_ => new ChartPoint (random.NextDouble (), random.NextDouble ())));

            chart.Series[1].Points[0].X = -3;   // on its own
            var markers = chart.Arrange ().Markers ();
            var shown = markers.Where (m => !m.Hidden).ToList ();

            Assert.InRange (shown.Count, 1000, 8000);
            Assert.Contains (shown, m => m.Point == chart.Series[1].Points[0]);

            foreach (var hidden in markers.Where (m => m.Hidden)) {
                var over = hidden.Series == chart.Series[1] ? shown.Where (m => m.Series == chart.Series[1]) : shown;
                Assert.Contains (over, m => MarkerMark.Distance (m.Center, hidden.Center) < m.Radius + 2.25f);
            }
        }

        [Fact]
        public void Markers_in_order_along_a_line_do_not_each_show_a_sliver ()
        {
            var chart = new Chart ();
            chart.Series.Add ("First", ChartSeriesType.Scatter).Points.AddRange (Enumerable.Range (0, 20000).Select (i => new ChartPoint (i, (double?) i)));
            Assert.InRange (chart.Arrange ().Markers ().Count (m => !m.Hidden), 100, 2000);
        }

        [Fact]
        public void A_hidden_column_is_not_painted ()
        {
            using var chart = new Chart { BackColor = Color.White, Size = new Size (400, 300), Palette = [Color.Red] };
            chart.AddSeries ("First", ChartSeriesType.Column, 5, 5);
            var layout = chart.CurrentLayout ();
            layout.Marks[0].Hidden = true;
            using var bitmap = new Bitmap (400, 300);
            using var g = Graphics.FromImage (bitmap);
            g.Clear (Color.White);
            ChartPainter.Paint (g, layout, chart.Font, chart.Font, ChartColors.For (Color.White, Color.Black), chart, ChartOverlay.None);

            Assert.Equal ([false, true], layout.Bars ().Select (b => {
                var pixel = bitmap.GetPixel ((int) (b.Bounds.X + b.Bounds.Width / 2), (int) (b.Bounds.Y + b.Bounds.Height * 0.55f));
                return pixel is { R: 255, G: 0, B: 0 };
            }));
        }

        [Fact]
        public void A_few_thousand_markers_are_all_drawn ()
        {
            var chart = new Chart ();
            chart.Series.Add ("First", ChartSeriesType.Scatter).Points.AddRange (Enumerable.Range (0, 5000).Select (i => new ChartPoint (i % 3, (double?) (i % 5))));
            Assert.DoesNotContain (chart.Arrange ().Markers (), m => m.Hidden);
        }

        [Fact]
        public void What_is_hidden_is_not_painted ()
        {
            using var chart = new Chart { BackColor = Color.White, Size = new Size (400, 300), Palette = [Color.Red] };
            chart.Series.Add ("First", ChartSeriesType.Scatter).Points.AddRange (Enumerable.Range (0, 5001).Select (i => new ChartPoint (i % 2, i % 2)));
            var layout = chart.CurrentLayout ();
            Assert.Equal (2, layout.Markers ().Count (m => !m.Hidden));

            // Were the others drawn too, the edge of the marker would be as solid as its middle.
            foreach (var marker in layout.Markers ())
                marker.Hidden = true;

            using var bitmap = new Bitmap (400, 300);
            using var g = Graphics.FromImage (bitmap);
            g.Clear (Color.White);
            ChartPainter.Paint (g, layout, chart.Font, chart.Font, ChartColors.For (Color.White, Color.Black), chart, ChartOverlay.None);
            var at = layout.Markers ()[1].Center;
            Assert.NotEqual (Color.Red.ToArgb (), bitmap.GetPixel ((int) at.X, (int) at.Y).ToArgb ());
        }

        [Fact]
        public void Of_a_great_many_names_only_those_that_could_be_labels_are_measured ()
        {
            var chart = new Chart ();
            chart.Series.Add ("First", ChartSeriesType.Line).Points.AddRange (Enumerable.Range (0, 20000).Select (i => new ChartPoint ("Item " + i, i % 9)));
            var measured = new List<string> ();

            ChartLayout Arrange () => ChartLayout.Create (chart, new SizeF (400, 300), chart.Font, chart.Font, (text, _) => {
                measured.Add (text);
                return new SizeF (text.Length * 7, 14);
            });

            var labels = Arrange ().CategoryLabels;
            Assert.True (measured.Count < 100, $"{measured.Count}");
            Assert.InRange (labels.Count, 5, 30);
            Assert.All (labels, l => Assert.True (l.Size.Width > 0));

            // Zoomed in there is room for every one.
            chart.CategoryAxis.Zoom (7000, 7004);
            measured.Clear ();
            Assert.Equal (["Item 7000", "Item 7001", "Item 7002", "Item 7003"], Arrange ().CategoryLabels.Select (l => l.Text));
            Assert.True (measured.Count < 100, $"{measured.Count}");
        }

        [Fact]
        public void Names_down_the_side_are_spaced_by_their_height ()
        {
            var chart = new Chart ();
            chart.Series.Add ("First", ChartSeriesType.Bar).Points.AddRange (Enumerable.Range (0, 1000).Select (i => new ChartPoint ("Item " + i, i % 9)));
            var labels = chart.Arrange ().CategoryLabels;
            Assert.True (labels.Count > 8);
            Assert.All (labels.Zip (labels.Skip (1)), p => Assert.True (p.Second.Location.Y - p.First.Location.Y >= 14));
        }

        [Fact]
        public void A_chart_with_very_many_shapes_is_not_animated ()
        {
            var few = Wave (ChartSeriesType.Line, 5000).Arrange ();
            var many = Wave (ChartSeriesType.Line, 5001).Arrange ();
            Assert.NotNull (ChartTransition.Create (null, few));
            Assert.Null (ChartTransition.Create (null, many));
            Assert.Null (ChartTransition.Create (many, few));
        }

        [Fact]
        public void A_thinned_line_can_be_animated ()
        {
            var layout = Wave (ChartSeriesType.Line, 4900).Arrange (200, 200);
            Assert.True (layout.Lines[0].Points.Length < 4900);
            Assert.Equal (layout.Lines[0].Points.Length, ChartTransition.Create (null, layout)!.At (0.5f).Lines[0].Points.Length);
        }
    }
}
