using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    // Selecting points, the crosshair and the switches of the legend.
    public sealed class ChartInteractionTests : IDisposable
    {
        private readonly ChartOnForm on = new ();

        private Chart Chart => on.Chart;

        public void Dispose ()
        {
            on.Dispose ();
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        private static string Names (IEnumerable<ChartPoint> points) => string.Concat (points.Select (p => p.Category));

        private PointF Empty => new (on.Layout.PlotArea.X + 2, on.Layout.PlotArea.Y + 2);

        // ── Selection ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void Clicking_selects_one_point_and_clicking_nothing_clears_it ()
        {
            Chart.SelectionMode = ChartSelectionMode.One;
            Chart.AddSeries ("A", ChartSeriesType.Column, 10, 20, 30);
            on.Show ();
            var log = new List<string> ();
            Chart.SelectionChanged += (_, _) => log.Add (Names (Chart.SelectedPoints));
            Chart.PointClick += (_, _) => log.Add ("click");

            on.Click (on.Layout.Bars ()[0].Anchor);
            on.Chart.ClickWith (on.Layout.Bars ()[2].Anchor, Keys.Control);
            on.Chart.ClickWith (on.Layout.Bars ()[2].Anchor, Keys.Control);
            on.Click (Empty);

            Assert.Equal (["A", "click", "C", "click", "click", ""], log);
        }

        [Fact]
        public void Control_and_a_click_adds_and_removes ()
        {
            Chart.SelectionMode = ChartSelectionMode.Multiple;
            Chart.AddSeries ("A", ChartSeriesType.Column, 10, 20, 30);
            on.Show ();

            foreach (var i in new[] { 2, 0, 1, 0 })
                on.Chart.ClickWith (on.Layout.Bars ()[i].Anchor, Keys.Control);

            on.Chart.ClickWith (Empty, Keys.Control);
            Assert.Equal ("CB", Names (Chart.SelectedPoints));

            Chart.SelectionMode = ChartSelectionMode.One;
            Assert.Equal ("C", Names (Chart.SelectedPoints));
            on.Click (on.Layout.Bars ()[1].Anchor);
            Assert.Equal ("B", Names (Chart.SelectedPoints));
            Chart.SelectionMode = ChartSelectionMode.None;
            on.Click (on.Layout.Bars ()[1].Anchor);
            Assert.Empty (Chart.SelectedPoints);
        }

        [Fact]
        public void The_keyboard_selects ()
        {
            Chart.SelectionMode = ChartSelectionMode.Multiple;
            Chart.AddSeries ("A", ChartSeriesType.Column, 10, 20, 30);
            on.Show ();

            on.Keys (Keys.Right, Keys.Enter, Keys.Right, Keys.Control | Keys.Space);
            Assert.Equal ("AB", Names (Chart.SelectedPoints));
            on.Keys (Keys.Enter);
            Assert.Equal ("B", Names (Chart.SelectedPoints));
        }

        [Fact]
        public void Code_selects_only_points_of_the_chart ()
        {
            var chart = Charts.With (ChartSeriesType.Pie, 1, 2, 3);
            var points = chart.Series[0].Points;
            chart.SetSelected (points[0], true);
            chart.SetSelected (points[1], true);
            Assert.Equal ("B", Names (chart.SelectedPoints));
            chart.SetSelected (points[0], false);
            Assert.Equal ("B", Names (chart.SelectedPoints));
            chart.SetSelected (points[1], false);
            Assert.Empty (chart.SelectedPoints);
            Assert.Throws<ArgumentException> (() => chart.SetSelected (new ChartPoint ("X", 1), true));
        }

        [Fact]
        public void A_removed_point_is_no_longer_selected ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 1, 2, 3);
            chart.SelectionMode = ChartSelectionMode.Multiple;
            chart.SetSelected (chart.Series[0].Points[0], true);
            chart.SetSelected (chart.Series[0].Points[1], true);
            var changes = 0;
            chart.SelectionChanged += (_, _) => changes++;
            chart.Series[0].Points.RemoveAt (0);

            Assert.Equal ("B", Names (chart.SelectedPoints));
            chart.Series.Clear ();
            Assert.Empty (chart.SelectedPoints);
            Assert.Equal (2, changes);
        }

        private sealed record Row (string Name, double Amount);

        [Fact]
        public void A_bound_selection_stays_with_its_item ()
        {
            var rows = new BindingList<Row> { new ("A", 1), new ("B", 2), new ("B", 2) };
            var chart = new Chart { DataSource = rows };
            chart.Series.Add (new ChartSeries ("S") { CategoryMember = "Name", ValueMember = "Amount" });
            chart.SetSelected (chart.Series[0].Points[2], true);
            var changes = 0;
            chart.SelectionChanged += (_, _) => changes++;

            rows.Insert (0, new Row ("Z", 5));
            Assert.Same (chart.Series[0].Points[3], Assert.Single (chart.SelectedPoints));

            rows.RemoveAt (3);
            rows.RemoveAt (2);
            Assert.Empty (chart.SelectedPoints);
        }

        [Fact]
        public void The_rest_is_faded_and_its_labels_stay_readable ()
        {
            Chart.Palette = [Color.FromArgb (0, 0, 160)];
            Chart.Stacking = ChartStacking.Stacked;
            Chart.AddSeries ("A", ChartSeriesType.Column, 30, 30);
            on.Show ();
            PointF Inside (int i) => new (on.Layout.Bars ()[i].Bounds.X + 6, on.Layout.Bars ()[i].Bounds.Y + 12);
            var full = on.At (Inside (1));
            Chart.SetSelected (Chart.Series[0].Points[0], true);

            Assert.Equal (full, on.At (Inside (0)));
            var faded = on.At (Inside (1));
            Assert.True (faded.R > 120 && faded.B > faded.R, $"{faded}");

            // White on the full colour, so black on the faded one.
            Chart.Series[0].ShowLabels = true;
            var label = on.Layout.DataLabels[1];
            using var image = on.Paint ();
            var scale = image.Width / (float) on.Form.Size.Width;
            var lightest = 0;

            for (var x = label.Location.X - label.Size.Width / 2; x < label.Location.X + label.Size.Width / 2; x += 0.5f) {
                var at = on.OnForm (label.Location);
                var pixel = image.GetPixel ((int) ((at.X + x - label.Location.X) * scale), (int) (at.Y * scale));
                lightest = Math.Max (lightest, pixel.R);
            }

            Assert.True (lightest < 230, "The label on a faded column is still white.");
        }

        // ── Crosshair ──────────────────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData (ChartSeriesType.Column)]
        [InlineData (ChartSeriesType.Bar)]
        [InlineData (ChartSeriesType.Line)]
        public void The_crosshair_reads_every_series_at_the_nearest_category (ChartSeriesType type)
        {
            var chart = Charts.With (type, 10, 20, 30);
            chart.AddSeries ("Second", type, 5, null, 25);
            var layout = chart.Arrange ();
            var plot = layout.PlotArea;
            PointF At (float part) => layout.Horizontal ? new PointF (plot.X + 5, plot.Y + plot.Height * part) : new PointF (plot.X + plot.Width * part, plot.Y + 5);

            Assert.Equal ("First A, Second A", string.Join (", ", layout.MarksAlong (At (0.3f)).Select (m => m.Series.Name + " " + m.Point.Category)));
            Assert.Equal ("First B", string.Join (", ", layout.MarksAlong (At (0.36f)).Select (m => m.Series.Name + " " + m.Point.Category)));
            Assert.Equal ("A\nFirst: 10\nSecond: 5", Charting.Chart.ToolTipText (layout.MarksAlong (At (0.1f))));
            Assert.Empty (layout.MarksAlong (new PointF (plot.X - 2, plot.Y - 2)));
        }

        [Fact]
        public void In_a_scatter_chart_it_reads_the_nearest_point ()
        {
            var chart = new Chart ();
            chart.AddPoints ("P", ChartSeriesType.Scatter, (0, 0), (5, 10), (5, 1));
            var layout = chart.Arrange ();
            var near = layout.Markers ()[2].Center;

            Assert.Same (chart.Series[0].Points[2], Assert.Single (layout.MarksAlong (new PointF (near.X - 12, near.Y - 12))).Point);
        }

        [Fact]
        public void Its_line_follows_the_pointer_and_the_keys_in_the_colour_of_the_theme ()
        {
            Theme.ApplyStyleSheet (ThemeStyleSheet.Parse ("Chart::crosshair { color: #ff0000; }"));
            Chart.ShowCrosshair = true;
            Chart.ValueAxis.ShowGridLines = false;
            Chart.AddSeries ("A", ChartSeriesType.Line, 10, 20, 30);
            on.Show ();
            bool Line (int i) => on.At (new PointF (on.Layout.Markers ()[i].Place, on.Layout.PlotArea.Y + 3)) is { R: > 240, G: < 60 };

            Assert.False (Line (0));
            on.MoveTo (new PointF (on.Layout.Markers ()[0].Place + 20, on.Layout.PlotArea.Y + 40));
            Assert.True (Line (0));
            on.MoveTo (new PointF (2, 2));
            Assert.False (Line (0));
            on.Keys (Keys.Home, Keys.Right);
            Assert.True (Line (1));
            Chart.ShowCrosshair = false;
            Assert.False (Line (1));
        }

        // ── The legend ─────────────────────────────────────────────────────────────────────────────

        private PointF Entry (int i)
        {
            var bounds = on.Layout.Legend[i].Bounds;
            return new PointF (bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        }

        private ChartOnForm.Probe WithLegend (bool toggle = true)
        {
            Chart.Legend.AllowToggle = toggle;
            Chart.AddSeries ("First", ChartSeriesType.Column, 10, 20);
            Chart.AddSeries ("Second", ChartSeriesType.Column, 50, 60);
            return on.Show ();
        }

        [Fact]
        public void Clicking_a_name_hides_its_series_and_clicking_it_again_shows_it ()
        {
            var chart = WithLegend ();
            var color = on.Layout.Bars ()[2].Color;

            on.Click (Entry (0));
            Assert.False (chart.Series[0].Visible);
            Assert.Equal (["First", "Second"], on.Layout.Legend.Select (e => e.Text));
            Assert.Equal ([true, false], on.Layout.Legend.Select (e => e.IsOff));
            Assert.Equal (color, on.Layout.Bars ()[0].Color);

            // At once, which makes a double-click of the two.
            on.Click (Entry (0));
            Assert.True (chart.Series[0].Visible);
        }

        [Fact]
        public void With_everything_hidden_the_names_are_still_there ()
        {
            var chart = WithLegend ();
            on.Click (Entry (0));
            on.Click (Entry (1));
            Assert.NotNull (on.Layout.Message);
            Assert.True (on.Layout.PlotArea.Bottom <= on.Layout.Legend[0].Bounds.Top);

            on.Click (Entry (1));
            Assert.True (chart.Series[1].Visible);
            Assert.Null (on.Layout.Message);
        }

        [Fact]
        public void The_legend_does_nothing_unless_asked_to ()
        {
            var chart = WithLegend (toggle: false);
            on.Click (Entry (0));
            on.Keys (Keys.D1);
            Assert.True (chart.Series[0].Visible);

            chart.Series[0].Visible = false;
            Assert.Equal ("Second", Assert.Single (on.Layout.Legend).Text);
        }

        [Fact]
        public void Number_keys_and_screen_readers_can_do_it_too ()
        {
            var chart = WithLegend ();
            on.Keys (Keys.D2);
            Assert.False (chart.Series[1].Visible);
            on.Keys (Keys.D3);

            var root = chart.AccessibilityObject;
            var last = root.GetChild (root.GetChildCount () - 1)!;
            Assert.Equal ((AccessibleRole.CheckButton, "Second", AccessibleStates.None), (last.Role, last.Name, last.State));
            last.DoDefaultAction ();
            Assert.True (chart.Series[1].Visible);
            Assert.Equal (AccessibleStates.Checked, last.State);
            Assert.True (last.Bounds.Width > 10);
        }

        [Fact]
        public void A_screen_reader_is_told_what_is_selected_and_what_is_out_of_view ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 1, 2, 3, 4);
            chart.SelectionMode = ChartSelectionMode.One;
            chart.SetSelected (chart.Series[0].Points[1], true);
            chart.CategoryAxis.Zoom (0, 2);
            var points = chart.AccessibilityObject.GetChild (0)!;

            Assert.Equal ([false, true, false, false], Enumerable.Range (0, 4).Select (i => points.GetChild (i)!.State.HasFlag (AccessibleStates.Selected)));
            Assert.Equal ([false, false, true, true], Enumerable.Range (0, 4).Select (i => points.GetChild (i)!.State.HasFlag (AccessibleStates.Offscreen)));
        }
    }
}
