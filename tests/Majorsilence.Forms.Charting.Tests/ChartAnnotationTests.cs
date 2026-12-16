using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class ChartAnnotationTests
    {
        private const float Close = 0.05f;

        private static RectangleF Box (ChartText label)
            => new (label.Location.X - label.Size.Width / 2, label.Location.Y - label.Size.Height / 2, label.Size.Width, label.Size.Height);

        [Fact]
        public void A_note_about_a_column_points_at_its_end ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, -5);
            chart.Annotations.Add (chart.Series[0].Points[0], "Up");
            chart.Annotations.Add (chart.Series[0].Points[1], "Down");
            var layout = chart.Arrange ();
            var bars = layout.Bars ();

            Assert.Equal (bars[0].Bounds.Top, layout.Annotations[0].Target.Y, Close);
            Assert.Equal (bars[1].Bounds.Bottom, layout.Annotations[1].Target.Y, Close);
            Assert.Equal (bars[1].Bounds.X + bars[1].Bounds.Width / 2, layout.Annotations[1].Target.X, Close);
        }

        [Fact]
        public void A_note_about_a_bar_points_at_its_right_end ()
        {
            var chart = Charts.With (ChartSeriesType.Bar, 10, 20);
            chart.Annotations.Add (chart.Series[0].Points[0], "Up");
            var layout = chart.Arrange ();
            var bar = layout.Bars ()[0].Bounds;

            Assert.Equal (new PointF (bar.Right, bar.Y + bar.Height / 2), layout.Annotations[0].Target);
        }

        [Theory]
        [InlineData (ChartSeriesType.Column)]
        [InlineData (ChartSeriesType.Bar)]
        public void A_note_about_a_place_is_on_both_axes (ChartSeriesType type)
        {
            var chart = Charts.With (type, 100, 100);
            chart.Annotations.Add (0.5, 50, "Here");
            var layout = chart.Arrange ();
            var (bar, target) = (layout.Bars ()[0].Bounds, layout.Annotations[0].Target);

            Assert.Equal (bar.X + bar.Width / 2, target.X, 0.5f);
            Assert.Equal (bar.Y + bar.Height / 2, target.Y, 0.5f);
        }

        [Fact]
        public void The_axes_reach_a_place_beyond_the_data ()
        {
            var chart = new Chart ();
            chart.AddPoints ("First", ChartSeriesType.Scatter, (1, 10), (2, 20));
            chart.Annotations.Add (9, 95, "There");
            var layout = chart.Arrange ();

            Assert.True (layout.XScale!.Maximum >= 9);
            Assert.True (layout.Scale!.Maximum >= 95);
            Assert.Single (layout.Annotations);

            (chart.ValueAxis.Maximum, chart.CategoryAxis.Maximum) = (30, 3);
            Assert.Empty (chart.Arrange ().Annotations);   // fixed limits leave it out
        }

        [Fact]
        public void A_place_can_be_on_the_second_axis ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 100, 100);
            chart.AddSeries ("Second", ChartSeriesType.Line, 1, 1).UseSecondaryAxis = true;
            chart.Annotations.Add (0.5, 1, "Here").UseSecondaryAxis = true;
            var layout = chart.Arrange ();

            Assert.Equal (layout.Markers ()[0].Center.Y, layout.Annotations[0].Target.Y, Close);
        }

        [Fact]
        public void A_note_is_not_shown_without_what_it_is_about ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 20);
            chart.AddSeries ("Second", ChartSeriesType.Line, 10, null);
            chart.Annotations.Add (chart.Series[1].Points[0], "On a line");
            chart.Annotations.Add (chart.Series[1].Points[1], "On nothing");
            chart.Annotations.Add (new ChartPoint ("X", 1), "Elsewhere");
            chart.Annotations.Add (chart.Series[0].Points[0], "");
            Assert.Equal ("On a line", Assert.Single (chart.Arrange ().Annotations).Annotation.Text);

            chart.Series[1].Visible = false;
            Assert.Empty (chart.Arrange ().Annotations);

            chart.Series[1].Visible = true;
            chart.Sparkline = true;
            Assert.Empty (chart.Arrange ().Annotations);
        }

        [Fact]
        public void A_chart_without_axes_shows_notes_about_points_only ()
        {
            var chart = Charts.With (ChartSeriesType.Pie, 60, 40);
            chart.Series[0].ShowLabels = true;
            chart.Annotations.Add (chart.Series[0].Points[0], "Most");
            chart.Annotations.Add (0.5, 20, "Nowhere");
            var layout = chart.Arrange ();
            var note = Assert.Single (layout.Annotations);

            Assert.True (layout.Slices ()[0].Contains (note.Target, 0));
            Assert.DoesNotContain (layout.DataLabels, l => Box (l).Contains (note.Target));
        }

        [Fact]
        public void A_note_on_a_funnel_stage_does_not_point_into_its_label ()
        {
            var chart = Charts.With (ChartSeriesType.Funnel, 60, 40);
            chart.Series[0].ShowLabels = true;
            chart.Annotations.Add (chart.Series[0].Points[0], "Most");
            var layout = chart.Arrange ();
            var target = layout.Annotations[0].Target;

            Assert.True (layout.Marks[0].Contains (target, 0));
            Assert.DoesNotContain (layout.DataLabels, l => Box (l).Contains (target));
        }

        [Fact]
        public void Notes_keep_clear_of_labels_each_other_and_what_others_are_about ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 30, 35, 32, 38, 34, 36);
            chart.Series[0].ShowLabels = true;

            foreach (var point in chart.Series[0].Points)
                chart.Annotations.Add (point, "Note " + point.Category);

            var layout = chart.Arrange (600, 400);
            var boxes = layout.Annotations.Select (a => a.Box).ToArray ();
            Assert.Equal (6, boxes.Length);

            for (var i = 0; i < boxes.Length; i++) {
                Assert.DoesNotContain (boxes.Skip (i + 1), b => b.IntersectsWith (boxes[i]));
                Assert.DoesNotContain (layout.DataLabels, l => Box (l).IntersectsWith (boxes[i]));
                Assert.DoesNotContain (layout.Annotations, a => boxes[i].Contains (a.Target));
                Assert.True (layout.PlotArea.Contains (boxes[i]));
            }
        }

        [Fact]
        public void A_note_does_not_cover_the_place_a_later_one_is_about ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 50, 50, 50, 50);
            chart.Annotations.Add (1.5, 70, "First");
            var alone = chart.Arrange ().Annotations[0].Box;
            var layout = chart.Arrange ();

            // Where the first would go if it were the only one.
            var x = (alone.X + alone.Width / 2 - layout.PlotArea.X) / layout.PlotArea.Width * 4;
            var y = (layout.PlotArea.Bottom - alone.Y - alone.Height / 2) / layout.PlotArea.Height * layout.Scale!.Maximum;
            chart.Annotations.Add (x, y, "Second");
            layout = chart.Arrange ();

            Assert.True (alone.Contains (layout.Annotations[1].Target));
            Assert.False (layout.Annotations[0].Box.Contains (layout.Annotations[1].Target));
        }

        [Fact]
        public void An_offset_places_it_exactly ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 20);
            chart.Annotations.Add (chart.Series[0].Points[0], "Here").Offset = new Size (40, -30);
            var note = chart.Arrange ().Annotations[0];

            Assert.Equal (note.Target.X + 40, note.Box.X + note.Box.Width / 2, Close);
            Assert.Equal (note.Target.Y - 30, note.Box.Y + note.Box.Height / 2, Close);
            Assert.Equal (note.Box.Bottom, note.Start.Y, Close);
        }

        [Fact]
        public void Each_line_of_the_text_is_below_the_last ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 20);
            chart.Annotations.Add (chart.Series[0].Points[0], "One\r\nand two");
            var note = chart.Arrange ().Annotations[0];

            Assert.Equal (["One", "and two"], note.Lines.Select (l => l.Text));
            Assert.Equal (14, note.Lines[1].Location.Y - note.Lines[0].Location.Y, Close);
            Assert.All (note.Lines, l => Assert.True (note.Box.Contains (Box (l))));
        }

        [Fact]
        public void A_zoomed_chart_hides_a_note_that_is_out_of_view ()
        {
            using var chart = Charts.With (ChartSeriesType.Column, 10, 20, 30, 40);
            chart.Size = new Size (400, 300);
            chart.Annotations.Add (chart.Series[0].Points[0], "First");
            chart.Annotations.Add (chart.Series[0].Points[3], "Last");
            chart.CategoryAxis.Zoom (2, 4);

            Assert.Equal ("Last", Assert.Single (chart.CurrentLayout ().Annotations).Annotation.Text);
        }

        [Fact]
        public void Changing_one_repaints_the_chart ()
        {
            using var chart = Charts.With (ChartSeriesType.Column, 10, 20);
            chart.Size = new Size (400, 300);
            var note = chart.Annotations.Add (0.5, 5, "Here");
            var before = chart.CurrentLayout ().Annotations[0].Target.Y;
            note.Y = 15;
            Assert.True (chart.CurrentLayout ().Annotations[0].Target.Y < before);
            chart.Annotations.Remove (note);
            Assert.Empty (chart.CurrentLayout ().Annotations);

            Assert.Throws<ArgumentOutOfRangeException> (() => note.X = double.NaN);
        }

        private sealed record Row (string Name, double Amount);

        [Fact]
        public void On_a_bound_chart_it_follows_the_item ()
        {
            var rows = new BindingList<Row> { new ("A", 10), new ("B", 20) };
            using var chart = new Chart { DataSource = rows, Size = new Size (400, 300) };
            var series = chart.Series.Add ("Amount", ChartSeriesType.Column);
            (series.CategoryMember, series.ValueMember) = (nameof (Row.Name), nameof (Row.Amount));
            chart.CurrentLayout ();
            chart.Annotations.Add (series.Points[1], "About B");
            rows.Insert (0, new Row ("Z", 5));
            var note = Assert.Single (chart.CurrentLayout ().Annotations);

            Assert.Equal ("B", note.Mark!.Point.Category);
            Assert.Contains (note.Mark.Point, series.Points);
        }

        [Fact]
        public void A_screen_reader_is_told_what_it_says_and_about_what ()
        {
            using var chart = Charts.With (ChartSeriesType.Column, 10, 100);
            chart.Size = new Size (400, 300);
            chart.Annotations.Add (chart.Series[0].Points[1], "A\nrecord");
            chart.Annotations.Add (0.5, 62.5, "Fair");
            var names = Enumerable.Range (0, chart.AccessibilityObject.GetChildCount ()).Select (i => chart.AccessibilityObject.GetChild (i)!)
                .Where (c => c.Role == AccessibleRole.StaticText).Select (c => c.Name!).ToArray ();

            Assert.Equal (2, names.Length);
            Assert.StartsWith ("A record: ", names[0], StringComparison.Ordinal);
            Assert.Contains ("100", names[0], StringComparison.Ordinal);
            Assert.Equal ($"Fair: A, {62.5.ToString (CultureInfo.CurrentCulture)}", names[1]);
        }
    }
}
