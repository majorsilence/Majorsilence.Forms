using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class ChartControlTests
    {
        private sealed class Row
        {
            public string? Name { get; set; }
            public decimal? Amount { get; set; }
            public DateTime Day { get; set; }
        }

        private static ChartSeries Bound (object? source, string value = "Amount", string category = "Name")
        {
            var chart = new Chart { DataSource = source };
            chart.Series.Add (new ChartSeries ("S") { CategoryMember = category, ValueMember = value });
            return chart.Series[0];
        }

        // Every other member is made of drawing calls that must go through Majorsilence.Forms.Drawing.
        [Fact]
        public void The_charting_assembly_does_not_use_SkiaSharp ()
            => Assert.DoesNotContain (typeof (Chart).Assembly.GetReferencedAssemblies (), a => a.Name!.Contains ("Skia", StringComparison.OrdinalIgnoreCase));

        [Fact]
        public void Points_are_read_from_a_list_and_carry_their_item ()
        {
            var rows = new List<Row> { new () { Name = "A", Amount = 3 }, new () { Name = "B", Amount = null } };
            var points = Bound (rows).Points;

            Assert.Equal (["A", "B"], points.Select (p => p.Category));
            Assert.Equal ([3.0, null], points.Select (p => p.Value));
            Assert.Same (rows[1], points[1].Tag);
        }

        [Fact]
        public void Points_are_read_from_a_table_and_follow_it ()
        {
            var table = new DataTable ();
            table.Columns.Add ("Name", typeof (string));
            table.Columns.Add ("Amount", typeof (double));
            var series = Bound (table);

            Assert.Empty (series.Points);

            table.Rows.Add ("A", 4.0);
            table.Rows.Add ("B", DBNull.Value);
            Assert.Equal ([4.0, null], series.Points.Select (p => p.Value));

            table.Rows[0]["Amount"] = 9.0;
            Assert.Equal (9, series.Points[0].Value);
        }

        [Fact]
        public void A_changed_list_updates_the_chart_until_it_is_replaced ()
        {
            var first = new BindingList<Row> { new () { Name = "A", Amount = 1 } };
            var series = Bound (new BindingSource { DataSource = first });

            first.Add (new Row { Name = "B", Amount = 2 });
            Assert.Equal (2, series.Points.Count);

            series.DataSource = new List<Row> { new () { Name = "C", Amount = 1 } };
            first.Add (new Row { Name = "D", Amount = 3 });
            Assert.Equal ("C", Assert.Single (series.Points).Category);
        }

        // Counts who is listening. A chart that stays subscribed is kept alive by a list that outlives it.
        private sealed class CountingList : BindingList<Row>, IBindingList
        {
            public int Listeners { get; private set; }

            event ListChangedEventHandler? IBindingList.ListChanged {
                add => Listeners++;
                remove => Listeners--;
            }
        }

        [Fact]
        public void A_list_is_listened_to_once_and_let_go_when_replaced_or_disposed ()
        {
            var first = new CountingList ();
            var second = new CountingList ();
            var chart = new Chart { DataSource = first };
            chart.Series.Add (new ChartSeries ("S") { ValueMember = "Amount" });
            chart.Series.Add (new ChartSeries ("T") { ValueMember = "Amount" });
            Assert.Equal (1, first.Listeners);

            chart.DataSource = second;
            Assert.Equal ((0, 1), (first.Listeners, second.Listeners));

            chart.Dispose ();
            Assert.Equal (0, second.Listeners);
        }

        [Fact]
        public void A_wrong_member_name_is_reported ()
            => Assert.Contains ("Amuont", Assert.Throws<InvalidOperationException> (() => Bound (new List<Row> { new () }, "Amuont")).Message);

        [Fact]
        public void Dates_use_the_category_axis_format ()
        {
            var series = Bound (new List<Row> { new () { Amount = 1, Day = new DateTime (2026, 3, 9) } }, category: "Day");
            var chart = new Chart ();
            chart.Series.Add (new ChartSeries ("S") { CategoryMember = "Day", ValueMember = "Amount", DataSource = new List<Row> { new () { Amount = 1, Day = new DateTime (2026, 3, 9) } } });
            chart.CategoryAxis.LabelFormat = "yyyy-MM";

            Assert.Equal (new DateTime (2026, 3, 9).ToString ("d"), series.Points[0].Category);
            Assert.Equal ("2026-03", chart.Series[0].Points[0].Category);
        }

        [Fact]
        public void Clicking_a_point_raises_PointClick_for_it ()
        {
            using var form = new Form { ClientSize = new Size (500, 400) };
            var chart = Charts.With (ChartSeriesType.Column, 10, 20, 30);
            chart.Dock = DockStyle.Fill;
            form.Controls.Add (chart);
            form.Show ();
            var clicked = new List<ChartPoint> ();
            chart.PointClick += (_, e) => clicked.Add (e.Point);

            foreach (var mark in chart.CurrentLayout ().Marks) {
                var at = form.PointToClient (chart.PointToScreen (Point.Round (mark.Anchor)));
                HeadlessRenderer.Click (form, at.X, at.Y);
            }

            var empty = form.PointToClient (chart.PointToScreen (new Point (1, 1)));
            HeadlessRenderer.Click (form, empty.X, empty.Y);

            Assert.Equal (chart.Series[0].Points, clicked);
        }

        [Fact]
        public void Changing_a_point_lays_the_chart_out_again ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 20);
            var before = chart.CurrentLayout ();

            Assert.Same (before, chart.CurrentLayout ());
            chart.Series[0].Points[0].Value = 20;

            var bars = chart.CurrentLayout ().Bars ();
            Assert.Equal (bars[1].Bounds.Height, bars[0].Bounds.Height, 0.01f);
        }

        [Fact]
        public void A_tool_tip_names_the_point_its_series_and_value ()
        {
            var column = Charts.With (ChartSeriesType.Column, 1234.5).Arrange ().Marks[0];
            var slice = Charts.With (ChartSeriesType.Pie, 1, 3).Arrange ().Marks[1];

            Assert.Equal ($"A\nFirst: {1234.5:#,0.##}", Chart.ToolTipText (column));
            Assert.Equal ($"B\n3 ({0.75:P0})", Chart.ToolTipText (slice));
        }

        [Theory]
        [InlineData (1f)]
        [InlineData (2f)]
        public void Every_mark_is_painted_in_its_colour_where_the_layout_says (float scale)
        {
            foreach (var type in Enum.GetValues<ChartSeriesType> ()) {
                var chart = Charts.With (type, 10, 25, 40, 15);
                using var bitmap = chart.ToBitmap (chart.Size, scale);

                foreach (var mark in chart.CurrentLayout ().Marks) {
                    // A treemap has names in the middle.
                    var at = type == ChartSeriesType.Treemap ? new PointF (mark.Bounds.X + 4, mark.Bounds.Y + 4) : mark.Anchor;
                    var pixel = bitmap.GetPixel ((int) (at.X * scale), (int) (at.Y * scale));
                    Assert.True (Distance (pixel, mark.Color) < 12, $"{type} at {scale}x: {pixel} is not {mark.Color}");
                }
            }
        }

        private static int Distance (Color a, Color b) => Math.Abs (a.R - b.R) + Math.Abs (a.G - b.G) + Math.Abs (a.B - b.B);

        [Fact]
        public void One_doughnut_slice_is_a_ring ()
        {
            var chart = Charts.With (ChartSeriesType.Doughnut, 7);
            using var bitmap = chart.ToBitmap (chart.Size);
            var slice = chart.CurrentLayout ().Slices ().Single ();
            var middle = (slice.InnerRadius + slice.OuterRadius) / 2;

            foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
                Assert.True (Distance (slice.Color, bitmap.GetPixel ((int) (slice.Center.X + dx * middle), (int) (slice.Center.Y + dy * middle))) < 12);

            Assert.True (Distance (slice.Color, bitmap.GetPixel ((int) slice.Center.X, (int) slice.Center.Y)) > 100);
        }

        [Fact]
        public void SavePng_writes_an_image_of_the_requested_size ()
        {
            using var stream = new MemoryStream ();
            Charts.With (ChartSeriesType.Line, 1, 2).SavePng (stream, new Size (200, 100), 2);
            stream.Position = 0;
            using var image = new Majorsilence.Forms.Drawing.Bitmap (stream);

            Assert.Equal (new Size (400, 200), image.Size);
        }

        [Fact]
        public void A_series_cannot_be_added_twice ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 1);

            Assert.Throws<ArgumentException> (() => chart.Series.Add (chart.Series[0]));
        }
    }
}
