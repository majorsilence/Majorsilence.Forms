using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    // Labels beside a pie, which move apart where they would overlap.
    public class PieLabelTests
    {
        private static Chart Pie (ChartLabelContent content, params double?[] values)
        {
            var chart = Charts.With (ChartSeriesType.Pie, values);
            (chart.Series[0].ShowLabels, chart.Series[0].LabelContent, chart.Legend.Visible) = (true, content, false);

            foreach (var point in chart.Series[0].Points)
                point.Category = "Name " + point.Category;

            return chart;
        }

        private static RectangleF Box (ChartText label)
            => new (label.Location.X - label.Size.Width / 2, label.Location.Y - label.Size.Height / 2, label.Size.Width, label.Size.Height);

        private static float Distance (PointF a, PointF b) => MathF.Sqrt ((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private static float Turn (PointF a, PointF b, PointF c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

        private static bool Cross (PointF a, PointF b, PointF c, PointF d)
            => Turn (a, b, c) * Turn (a, b, d) < 0 && Turn (c, d, a) * Turn (c, d, b) < 0;

        private static IEnumerable<(PointF A, PointF B)> Pieces (PointF[] line) => line.Zip (line.Skip (1));

        [Fact]
        public void Labels_with_room_stay_beside_their_slices_without_lines ()
        {
            var layout = Pie (ChartLabelContent.Category, 50, 2, 46, 2).Arrange ();

            Assert.Equal (4, layout.DataLabels.Count);
            Assert.Empty (layout.Connectors);
        }

        [Fact]
        public void Every_small_slice_keeps_its_label_with_a_line_to_it ()
        {
            var layout = Pie (ChartLabelContent.Category, 100, 1, 1, 1, 1, 1, 1).Arrange ();
            var small = layout.Slices ().Skip (1).ToArray ();

            Assert.Equal (["A", "B", "C", "D", "E", "F", "G"], layout.DataLabels.Select (l => l.Text[^1..]).Order ());
            Assert.Equal (6, layout.Connectors.Count);

            foreach (var slice in small) {
                var label = layout.DataLabels.Single (l => l.Text == slice.Point.Category);
                var line = layout.Connectors.Single (c => Distance (c[0], slice.At (slice.OuterRadius)) < 0.1f);
                Assert.True (RectangleF.Inflate (Box (label), 1.5f, 0).Contains (line[^1]), $"{label} {line[^1]}");
            }
        }

        [Fact]
        public void Small_slices_before_the_top_share_the_room_on_both_sides_of_it ()
        {
            var chart = Pie (ChartLabelContent.Category, 412, 230, 96, 14, 11, 9, 8, 6, 5, 4);
            var layout = chart.Arrange (480, 320);
            var middle = layout.Slices ()[0].Center.X;

            Assert.Equal (10, layout.DataLabels.Count);
            Assert.True (layout.DataLabels.Single (l => l.Text == "Name J").Location.X > middle);
            Assert.True (layout.DataLabels.Single (l => l.Text == "Name D").Location.X < middle);
        }

        [Theory]
        [InlineData (400, 300)]
        [InlineData (260, 400)]
        [InlineData (700, 200)]
        public void Nothing_overlaps_or_crosses_wherever_the_small_slices_are (int width, int height)
        {
            var random = new Random (7);
            var (slices, labels) = (0, 0);

            for (var round = 0; round < 1000; round++) {
                var values = Enumerable.Range (0, random.Next (3, 13)).Select (_ => (double?) (random.Next (3) == 0 ? random.Next (20, 60) : random.Next (1, 4))).ToArray ();

                // Half of them as people usually make them: from the top, the largest first.
                if (round % 4 >= 2)
                    Array.Sort (values, (a, b) => b!.Value.CompareTo (a!.Value));

                var chart = Pie (round % 2 == 0 ? ChartLabelContent.Category : ChartLabelContent.Value, values);
                chart.Series[0].StartAngle = round % 4 < 2 ? random.Next (360) : 0;
                var layout = chart.Arrange (width, height);
                var where = $"round {round}: {string.Join (' ', values)} from {chart.Series[0].StartAngle}";
                var boxes = layout.DataLabels.Select (l => RectangleF.Inflate (Box (l), -0.1f, -0.1f)).ToArray ();
                var pie = layout.Slices ()[0];
                (slices, labels) = (slices + values.Length, labels + boxes.Length);

                for (var i = 0; i < boxes.Length; i++) {
                    Assert.True (new RectangleF (0, 0, width, height).Contains (boxes[i]), where);
                    Assert.True (!boxes.Skip (i + 1).Any (b => b.IntersectsWith (boxes[i])), where);
                }

                for (var i = 0; i < layout.Connectors.Count; i++) {
                    foreach (var (a, b) in Pieces (layout.Connectors[i])) {
                        for (var t = 0.05f; t < 1; t += 0.05f)
                            Assert.True (Distance (new PointF (a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t), pie.Center) > pie.OuterRadius - 0.1f, where + " through the pie");

                        // Its own label starts just past the end of it.
                        for (var t = 0f; t < 0.99f; t += 0.02f)
                            Assert.False (boxes.Any (r => r.Contains (a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t)), where + " through a label");

                        foreach (var (c, d) in layout.Connectors.Skip (i + 1).SelectMany (Pieces))
                            Assert.False (Cross (a, b, c, d), where + " lines cross");
                    }
                }
            }

            // One is left out only where there is no clear way to it.
            Assert.True (labels > slices * 0.99, $"{labels} of {slices}");
        }

        [Fact]
        public void The_smallest_go_without_when_there_is_no_room_for_all ()
        {
            double?[] values = [1000, .. Enumerable.Range (1, 30).Select (i => (double?) i)];
            var chart = Pie (ChartLabelContent.Value, values);
            var layout = chart.Arrange (400, 140);
            var shown = layout.DataLabels.Select (l => double.Parse (l.Text)).ToHashSet ();

            Assert.InRange (shown.Count, 5, 25);
            Assert.Contains (30, shown);
            Assert.DoesNotContain (1, shown);
        }

        [Fact]
        public void Long_names_make_the_pie_smaller_and_then_are_cut_but_numbers_are_not ()
        {
            var chart = Pie (ChartLabelContent.Category, 60, 1, 1, 1);
            chart.Series[0].StartAngle = 110;   // the small ones at the side
            var before = chart.Arrange ().Slices ()[0].OuterRadius;
            chart.Series[0].Points[2].Category = "Long name for";
            var layout = chart.Arrange ();

            Assert.True (layout.Slices ()[0].OuterRadius < before);
            Assert.Equal ("Long name for".Length * 7, layout.DataLabels.Single (l => l.Text.StartsWith ('L')).Size.Width);

            chart.Series[0].Points[2].Category = new string ('x', 60);
            layout = chart.Arrange ();
            var cut = layout.DataLabels.Single (l => l.Text.StartsWith ('x'));
            Assert.True (cut.Size.Width < 60 * 7);
            Assert.True (Box (cut).Left > -0.1f && Box (cut).Right < 400.1f);

            chart.Series[0].LabelContent = ChartLabelContent.Value;
            chart.Series[0].LabelFormat = "'" + new string ('9', 60) + "'0";
            Assert.Empty (chart.Arrange ().DataLabels);
        }

        [Fact]
        public void Apart_moves_as_little_as_it_can ()
        {
            Assert.Equal ([10, 30, 50], ChartLayout.Apart ([10, 30, 50], 10, 0, 100));
            Assert.Equal ([15, 25, 60], ChartLayout.Apart ([20, 20, 60], 10, 0, 100));
            Assert.Equal ([0, 10, 20], ChartLayout.Apart ([-5, 1, 2], 10, 0, 100));
            Assert.Equal ([70, 80, 90], ChartLayout.Apart ([95, 95, 95], 10, 0, 100));
        }
    }
}
