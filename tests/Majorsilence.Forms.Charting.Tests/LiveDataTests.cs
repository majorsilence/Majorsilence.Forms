using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public sealed class LiveDataTests : IDisposable
    {
        private readonly ChartOnForm on = new ();

        public void Dispose () => on.Dispose ();

        private static IEnumerable<double?> Values (ChartSeries series) => series.Points.Select (p => p.Value);

        // ── Adding and keeping points ──────────────────────────────────────────────────────────────

        [Fact]
        public void Several_points_are_one_change ()
        {
            var series = new ChartSeries ();
            var changes = 0;
            series.Changed += () => changes++;

            series.Points.AddRange ([new ("A", 1), new ("B", 2), new ("C", 3)]);
            Assert.Equal ([1, 2, 3], Values (series));
            Assert.Equal (1, changes);

            series.Points[1].Value = 5;
            Assert.Equal (2, changes);
            Assert.Throws<ArgumentNullException> (() => series.Points.AddRange (null!));
        }

        [Fact]
        public void What_was_added_before_a_failure_is_shown ()
        {
            var series = new ChartSeries ();
            var changes = 0;
            series.Changed += () => changes++;

            Assert.Throws<ArgumentNullException> (() => series.Points.AddRange ([new ("A", 1), null!]));
            Assert.Equal (1, changes);
            series.Points.Add ("B", 2);
            Assert.Equal (2, changes);
        }

        [Fact]
        public void With_a_limit_the_first_points_go ()
        {
            var series = new ChartSeries ();
            var first = series.Points.Add ("A", 1);
            series.Points.Add ("B", 2);
            series.Points.Add ("C", 3);
            var changes = 0;
            series.Changed += () => changes++;

            series.Points.Limit = 3;
            Assert.Equal (0, changes);
            series.Points.Add ("D", 4);
            Assert.Equal ([2, 3, 4], Values (series));
            Assert.Equal (1, changes);

            first.Value = 9;   // no longer part of the chart
            Assert.Equal (1, changes);

            series.Points.AddRange (Enumerable.Range (5, 10).Select (i => new ChartPoint ("E", i)));
            Assert.Equal ([12, 13, 14], Values (series));
            Assert.Equal (2, changes);

            series.Points.Limit = 2;
            Assert.Equal ([13, 14], Values (series));
            Assert.Equal (3, changes);

            series.Points.Limit = null;
            series.Points.Add ("F", 15);
            Assert.Equal (3, series.Points.Count);
            Assert.Throws<ArgumentOutOfRangeException> (() => series.Points.Limit = 0);
        }

        [Fact]
        public void A_selected_point_that_goes_is_no_longer_selected ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 1, 2);
            chart.SetSelected (chart.Series[0].Points[0], true);
            chart.Series[0].Points.Limit = 2;
            chart.Series[0].Points.Add ("C", 3);
            Assert.Empty (chart.SelectedPoints);
        }

        // ── Bound lists ────────────────────────────────────────────────────────────────────────────

        private sealed class Row (string name, double amount)
        {
            public static int Reads { get; set; }

            public string Name { get; } = name;

            public double Amount { get { Reads++; return amount; } }
        }

        private static Chart Bound (object source)
        {
            var chart = new Chart { DataSource = source };
            chart.Series.Add (new ChartSeries ("First") { CategoryMember = "Name", ValueMember = "Amount" });
            chart.Series.Add (new ChartSeries ("Second") { CategoryMember = "Name", ValueMember = "Amount" });
            return chart;
        }

        private static void Follows (Chart chart, int reads, params double?[] expected)
        {
            Assert.Equal (reads, Row.Reads);
            Assert.All (chart.Series, s => Assert.Equal (expected, Values (s)));
            Row.Reads = 0;
        }

        [Fact]
        public void Only_what_is_new_in_a_list_is_read ()
        {
            var rows = new ObservableCollection<Row> { new ("A", 1), new ("B", 2), new ("C", 3) };
            using var chart = Bound (rows);
            var kept = chart.Series[0].Points[1];
            Row.Reads = 0;

            rows.Add (new Row ("D", 4));
            Follows (chart, 2, 1, 2, 3, 4);
            rows.Insert (0, new Row ("E", 5));
            Follows (chart, 2, 5, 1, 2, 3, 4);
            rows.Insert (2, new Row ("F", 6));
            Follows (chart, 2, 5, 1, 6, 2, 3, 4);
            rows.RemoveAt (0);
            Follows (chart, 0, 1, 6, 2, 3, 4);
            rows.RemoveAt (4);
            Follows (chart, 0, 1, 6, 2, 3);
            Assert.Same (kept, chart.Series[0].Points[2]);

            // Everything again for other changes.
            rows[0] = new Row ("G", 7);
            Follows (chart, 8, 7, 6, 2, 3);
            rows.Move (0, 3);
            Follows (chart, 8, 6, 2, 3, 7);
            rows.Clear ();
            Follows (chart, 0);
            rows.Add (new Row ("H", 8));
            Follows (chart, 2, 8);
        }

        [Fact]
        public void A_binding_list_is_followed_in_the_same_way ()
        {
            var rows = new BindingList<Row> { new ("A", 1), new ("B", 2) };
            using var chart = Bound (new BindingSource { DataSource = rows });
            Row.Reads = 0;

            rows.Add (new Row ("C", 3));
            Assert.All (chart.Series, s => Assert.Equal ([1, 2, 3], Values (s)));
            rows.RemoveAt (0);
            Assert.All (chart.Series, s => Assert.Equal ([2, 3], Values (s)));
            Assert.Equal (["B", "C"], chart.Series[1].Points.Select (p => p.Category));
            Assert.InRange (Row.Reads, 0, 2);
        }

        private sealed class Several : ObservableCollection<Row>
        {
            public void AddAll (params Row[] rows)
            {
                var start = Count;

                foreach (var row in rows)
                    Items.Add (row);

                OnCollectionChanged (new (System.Collections.Specialized.NotifyCollectionChangedAction.Add, rows, start));
            }

            public void RemoveAll (int index, int count)
            {
                var gone = this.Skip (index).Take (count).ToList ();

                for (var i = 0; i < count; i++)
                    Items.RemoveAt (index);

                OnCollectionChanged (new (System.Collections.Specialized.NotifyCollectionChangedAction.Remove, gone, index));
            }

            // Two changes, of which only the first has been said when the chart hears of it.
            public void AddAndReplace (Row added, int index, Row replacement)
            {
                Items.Add (added);
                Items[index] = replacement;
                OnCollectionChanged (new (System.Collections.Specialized.NotifyCollectionChangedAction.Add, added, Count - 1));
            }
        }

        [Fact]
        public void Several_items_at_once_are_one_change ()
        {
            var rows = new Several { new ("A", 1) };
            using var chart = Bound (rows);
            var changes = 0;
            chart.Series[0].Changed += () => changes++;
            Row.Reads = 0;

            rows.AddAll (new ("B", 2), new ("C", 3), new ("D", 4));
            Follows (chart, 6, 1, 2, 3, 4);
            Assert.Equal (1, changes);
            rows.RemoveAll (1, 2);
            Follows (chart, 0, 1, 4);
            Assert.Equal (2, changes);
        }

        [Fact]
        public void A_list_that_has_changed_again_is_read_again ()
        {
            var rows = new Several { new ("A", 1), new ("B", 2) };
            using var chart = Bound (rows);
            Row.Reads = 0;
            rows.AddAndReplace (new Row ("C", 3), 1, new Row ("D", 4));
            Follows (chart, 6, 1, 4, 3);
        }

        [Fact]
        public void Points_that_are_not_those_of_the_list_are_read_again ()
        {
            var rows = new ObservableCollection<Row?> { new ("A", 1), null, new ("B", 2) };
            using var chart = Bound (rows);
            Row.Reads = 0;
            rows.Add (new Row ("C", 3));
            Follows (chart, 6, 1, 2, 3);

            rows.RemoveAt (1);
            Follows (chart, 6, 1, 2, 3);
            rows.Add (null);
            Follows (chart, 6, 1, 2, 3);
            rows.RemoveAt (3);
            Row.Reads = 0;

            // The application has added one of its own, which reading the list has always taken out.
            chart.Series[0].Points.Add ("Z", 9);
            rows.Add (new Row ("D", 4));
            Follows (chart, 8, 1, 2, 3, 4);

            chart.Series[0].Points.Limit = chart.Series[1].Points.Limit = 2;
            Row.Reads = 0;
            rows.Add (new Row ("E", 5));
            Follows (chart, 10, 4, 5);
        }

        [Fact]
        public void Only_the_series_on_a_list_follow_it ()
        {
            var (rows, others) = (new ObservableCollection<Row> { new ("A", 1) }, new ObservableCollection<Row> { new ("A", 10) });
            using var chart = Bound (rows);
            chart.Series[1].DataSource = others;

            rows.Add (new Row ("B", 2));
            Assert.Equal ([10], Values (chart.Series[1]));
            others.RemoveAt (0);
            Assert.Equal ([1, 2], Values (chart.Series[0]));
            Assert.Empty (chart.Series[1].Points);
        }

        [Fact]
        public void The_rows_of_a_sorted_view_are_followed ()
        {
            using var table = new DataTable ();
            table.Columns.Add ("Name", typeof (string));
            table.Columns.Add ("Amount", typeof (double));
            table.Rows.Add ("B", 2);
            table.Rows.Add ("D", 4);
            using var chart = Bound (new DataView (table) { Sort = "Name" });

            table.Rows.Add ("C", 3);
            table.Rows.Add ("A", 1);
            Assert.All (chart.Series, s => Assert.Equal ([1, 2, 3, 4], Values (s)));
            table.Rows[0].Delete ();
            Assert.All (chart.Series, s => Assert.Equal ([1, 3, 4], Values (s)));
            table.Rows[1]["Name"] = "Z";
            Assert.All (chart.Series, s => Assert.Equal ([1, 4, 3], Values (s)));
            Assert.Equal (["A", "D", "Z"], chart.Series[0].Points.Select (p => p.Category));
        }

        [Fact]
        public void A_disposed_chart_does_not_follow_its_list ()
        {
            var rows = new ObservableCollection<Row> { new ("A", 1) };
            var chart = Bound (rows);
            chart.Dispose ();
            rows.Add (new Row ("B", 2));
            Assert.Single (chart.Series[0].Points);
        }

        [Fact]
        public void A_chart_disposed_of_by_an_earlier_listener_does_not_read_the_list ()
        {
            var rows = new ObservableCollection<Row> { new ("A", 1) };
            Chart? chart = null;
            rows.CollectionChanged += (_, _) => chart!.Dispose ();
            chart = Bound (rows);
            rows.Add (new Row ("B", 2));
            Assert.Single (chart.Series[0].Points);
        }

        // ── The tooltip ────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void A_tooltip_follows_the_data_under_the_pointer ()
        {
            var chart = on.Chart;
            chart.ValueAxis.Maximum = 10;
            chart.AddSeries ("First", ChartSeriesType.Column, 8, 8);
            on.Show ();
            var bar = on.Layout.Bars ()[0].Bounds;
            on.MoveTo (new PointF (bar.X + bar.Width / 2, bar.Bottom - 10));
            Assert.Equal ("A\nFirst: 8", chart.ShownTip);

            chart.Series[0].Points[0].Value = 6;
            chart.Series[0].Points[0].Value = 5;
            Assert.Equal ("A\nFirst: 8", chart.ShownTip);   // once, after all of the changes
            Application.DoEvents ();
            Assert.Equal ("A\nFirst: 5", chart.ShownTip);

            chart.Series[0].Points[0].Value = null;
            Application.DoEvents ();
            Assert.Null (chart.ShownTip);

            chart.Series[0].Points[0].Value = 7;
            Application.DoEvents ();
            Assert.Equal ("A\nFirst: 7", chart.ShownTip);

            on.MoveTo (new PointF (-15, -15));
            chart.Series[0].Points[0].Value = 4;
            Application.DoEvents ();
            Assert.Null (chart.ShownTip);
        }

        [Fact]
        public void So_does_the_one_of_the_point_the_keyboard_is_at ()
        {
            var chart = on.Chart;
            chart.AddSeries ("First", ChartSeriesType.Line, 8, 9, 3);
            on.Show ();
            on.Keys (Keys.Home, Keys.Right);
            Assert.Equal ("B\nFirst: 9", chart.ShownTip);

            chart.Series[0].Points[1].Value = 6;
            Application.DoEvents ();
            Assert.Equal ("B\nFirst: 6", chart.ShownTip);

            chart.Series[0].Points.Limit = 1;
            Application.DoEvents ();
            Assert.Null (chart.ShownTip);
        }

        [Fact]
        public void So_does_the_crosshair ()
        {
            var chart = on.Chart;
            chart.ShowCrosshair = true;
            chart.AddSeries ("First", ChartSeriesType.Line, 8, 9, 3);
            on.Show ();
            on.MoveTo (on.Layout.Markers ()[1].Center + new SizeF (0, 20));
            Assert.Equal ("B\nFirst: 9", chart.ShownTip);
            chart.AddSeries ("Second", ChartSeriesType.Line, 1, 2, 3);
            Application.DoEvents ();
            Assert.Equal ("B\nFirst: 9\nSecond: 2", chart.ShownTip);
        }

        [Fact]
        public void A_chart_disposed_of_before_it_looks_again_does_nothing ()
        {
            var chart = on.Chart;
            chart.AddSeries ("First", ChartSeriesType.Column, 8, 8);
            on.Show ();
            on.MoveTo (on.Layout.Bars ()[0].Anchor);
            chart.Series[0].Points[0].Value = 6;
            chart.Dispose ();
            Application.DoEvents ();
        }
    }
}
