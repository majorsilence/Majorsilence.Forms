using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public sealed class ChartZoomTests : IDisposable
    {
        private readonly ChartOnForm on = new ();

        private Chart Chart => on.Chart;

        public void Dispose () => on.Dispose ();

        private static PointF Middle (RectangleF r) => new (r.X + r.Width / 2, r.Y + r.Height / 2);

        private ChartLayout Show (ChartZoomMode mode, ChartSeriesType type = ChartSeriesType.Column, int count = 10)
        {
            Chart.ZoomMode = mode;
            Chart.AddSeries ("First", type, Enumerable.Range (1, count).Select (i => (double?) i).ToArray ());
            on.Show ();
            return on.Layout;
        }

        private static string[] Labels (ChartLayout layout) => layout.CategoryLabels.Select (l => l.Text).ToArray ();

        // ── Layout ─────────────────────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData (ChartSeriesType.Column)]
        [InlineData (ChartSeriesType.Bar)]
        public void A_part_of_the_categories_fills_the_plot (ChartSeriesType type)
        {
            var chart = Charts.With (type, 1, 2, 3, 4, 5, 6, 7, 8);
            var all = chart.Arrange ();
            chart.CategoryAxis.Zoom (2, 6);
            var part = chart.Arrange ();

            Assert.Equal (["C", "D", "E", "F"], Labels (part));
            float Along (BarMark b) => part.Horizontal ? b.Anchor.Y : b.Anchor.X;
            var (start, length) = part.Horizontal ? (part.PlotArea.Y, part.PlotArea.Height) : (part.PlotArea.X, part.PlotArea.Width);
            Assert.Equal (start + length / 8, Along (part.Bars ()[2]), 0.01f);
            Assert.Equal (start + length * 7 / 8, Along (part.Bars ()[5]), 0.01f);
            Assert.Equal (all.ValueTicks.Count, part.ValueTicks.Count);
        }

        [Fact]
        public void A_part_of_a_number_axis_has_its_own_ticks ()
        {
            var chart = new Chart ();
            chart.AddPoints ("P", ChartSeriesType.Scatter, (0, 1), (50, 5), (100, 9));
            chart.CategoryAxis.Zoom (40, 60);
            chart.ValueAxis.Zoom (4, 6);
            var layout = chart.Arrange ();

            Assert.Equal ((40, 60), (layout.XScale!.Minimum, layout.XScale.Maximum));
            Assert.Equal (Middle (layout.PlotArea).X, layout.Markers ()[1].Center.X, 0.01f);
            Assert.Equal (Middle (layout.PlotArea).Y, layout.Markers ()[1].Center.Y, 0.01f);
            Assert.InRange (layout.XScale.Ticks.Count, 3, 12);
        }

        // Held near the plot instead, the line would come into view at another slope.
        [Fact]
        public void A_line_keeps_its_slope_when_its_ends_are_far_out_of_view ()
        {
            var chart = new Chart ();
            chart.CategoryAxis.Kind = ChartAxisKind.Number;
            chart.AddPoints ("L", ChartSeriesType.Line, (0, 0), (1000, 500));
            chart.CategoryAxis.Zoom (200, 201);
            chart.ValueAxis.Zoom (100, 101);
            var layout = chart.Arrange ();
            var (a, b) = (layout.Markers ()[0].Center, layout.Markers ()[1].Center);
            var plot = layout.PlotArea;

            Assert.Equal (plot.Bottom, a.Y + (b.Y - a.Y) * (plot.X - a.X) / (b.X - a.X), 0.5f);
            Assert.Equal (plot.Y + plot.Height / 2, a.Y + (b.Y - a.Y) * (plot.Right - a.X) / (b.X - a.X), 0.5f);
        }

        [Theory]
        [InlineData (-5, 3, 0, 8)]
        [InlineData (7, 12, 5, 10)]
        public void A_part_past_the_end_is_moved_inside (double from, double to, double start, double end)
        {
            var chart = Charts.With (ChartSeriesType.Column, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10);
            chart.CategoryAxis.Zoom (from, to);
            var window = chart.Arrange ().Windows.Single (w => w.Axis == chart.CategoryAxis);

            Assert.Equal ((start, end), (Math.Round (window.Shown.Minimum, 6), Math.Round (window.Shown.Maximum, 6)));
        }

        [Fact]
        public void A_part_with_everything_in_it_is_not_zoomed ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 1, 2);
            chart.CategoryAxis.Zoom (-10, 10);

            Assert.False (chart.Arrange ().IsZoomed);
            Assert.Throws<ArgumentOutOfRangeException> (() => chart.CategoryAxis.Zoom (3, 3));
            Assert.Throws<ArgumentOutOfRangeException> (() => chart.CategoryAxis.Zoom (double.NaN, 3));
        }

        [Fact]
        public void A_logarithmic_axis_zooms_by_ratio_and_still_has_ticks ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 1, 100, 10000);
            chart.ValueAxis.Logarithmic = true;
            var window = chart.Arrange ().Windows.Single (w => w.Axis == chart.ValueAxis);
            var (from, to) = window.Part (0.25, 0.75)!.Value;
            Assert.Equal ((10.0, 1000.0), (Math.Round (from, 6), Math.Round (to, 6)));

            chart.ValueAxis.Zoom (12, 18);
            Assert.InRange (chart.Arrange ().ValueTicks.Count, 2, 10);
        }

        [Fact]
        public void Nothing_out_of_view_is_pointed_at_or_labelled ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 5, 5, 5, 5);
            chart.Series[0].ShowLabels = true;
            chart.CategoryAxis.Zoom (1, 3);
            var layout = chart.Arrange ();

            Assert.Equal (2, layout.DataLabels.Count);
            Assert.Null (layout.HitTest (new PointF (layout.PlotArea.X - 3, layout.PlotArea.Bottom - 5)));
            Assert.Same (chart.Series[0].Points[1], layout.HitTest (layout.Bars ()[1].Anchor)!.Point);

            var line = Charts.With (ChartSeriesType.Line, 1, 5, 1);
            line.Series[0].ShowLabels = true;
            line.ValueAxis.Zoom (3, 6);
            Assert.Equal ("5", Assert.Single (line.Arrange ().DataLabels).Text);
        }

        // ── Mouse, touch and keyboard ──────────────────────────────────────────────────────────────

        [Fact]
        public void The_wheel_zooms_about_the_pointer_and_back_out ()
        {
            var before = Show (ChartZoomMode.Both);
            var changes = 0;
            Chart.ZoomChanged += (_, _) => changes++;
            var at = new PointF (before.PlotArea.X + before.PlotArea.Width / 4, before.PlotArea.Y + before.PlotArea.Height / 2);
            on.Wheel (at, 120);

            foreach (var window in on.Layout.Windows) {
                var length = window.Full.Fraction (window.Shown.Maximum) - window.Full.Fraction (window.Shown.Minimum);
                Assert.Equal (0.8, length, 3);
            }

            // A quarter of the way along the plot there is still what was there: 2.5 of 10 categories.
            var category = on.Layout.Windows.Single (w => w.Axis == Chart.CategoryAxis).Shown;
            Assert.Equal (2.5, category.ValueAt (0.25), 1);
            Assert.Equal (1, changes);

            on.Wheel (at, -120);
            on.Wheel (at, -120);
            Assert.False (Chart.IsZoomed);
            Assert.Null (Chart.CategoryAxis.ViewMinimum);
        }

        [Fact]
        public void Each_mode_zooms_its_own_axes ()
        {
            foreach (var (mode, category, value) in new[] { (ChartZoomMode.None, false, false), (ChartZoomMode.Category, true, false), (ChartZoomMode.Value, false, true) }) {
                using var other = new ChartOnForm ();
                other.Chart.ZoomMode = mode;
                other.Chart.AddSeries ("A", ChartSeriesType.Bar, 1, 2, 3, 4);
                other.Show ();
                other.Wheel (Middle (other.Layout.PlotArea), 120);

                Assert.Equal ((mode, category, value), (mode, other.Chart.CategoryAxis.ViewMinimum is not null, other.Chart.ValueAxis.ViewMinimum is not null));
            }
        }

        [Fact]
        public void The_closest_view_is_one_category_and_turning_further_does_not_move_it ()
        {
            var at = Middle (Show (ChartZoomMode.Category).PlotArea);

            for (var i = 0; i < 30; i++)
                on.Wheel (at, 120);

            var view = (Chart.CategoryAxis.ViewMinimum, Chart.CategoryAxis.ViewMaximum);
            Assert.Equal (1, view.ViewMaximum!.Value - view.ViewMinimum!.Value, 6);
            on.Wheel (new PointF (at.X + 100, at.Y), 120);
            Assert.Equal (view, (Chart.CategoryAxis.ViewMinimum, Chart.CategoryAxis.ViewMaximum));
        }

        [Fact]
        public void A_wheel_that_zooms_does_not_also_scroll_the_panel ()
        {
            var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            panel.Controls.Add (new Label { Location = new Point (0, 1500), Text = "below" });
            on.Form.Controls.Add (panel);
            Chart.ZoomMode = ChartZoomMode.Category;
            Chart.AddSeries ("A", ChartSeriesType.Column, 1, 2, 3, 4);
            on.Show (panel);
            var at = Middle (on.Layout.PlotArea);

            on.Wheel (at, 120);
            on.Wheel (at, -120);
            Assert.Equal (0, panel.AutoScrollPosition.Y);

            // All of it is shown, so there is nothing left for the chart to do.
            on.Wheel (at, -120);
            Assert.True (panel.AutoScrollPosition.Y < 0);
        }

        [Theory]
        [InlineData (ChartSeriesType.Column)]
        [InlineData (ChartSeriesType.Bar)]
        public void Dragging_moves_the_data_with_the_pointer_and_is_not_a_click (ChartSeriesType type)
        {
            Show (ChartZoomMode.Both, type);
            var clicks = 0;
            Chart.PointClick += (_, _) => clicks++;
            Chart.CategoryAxis.Zoom (3, 7);
            Chart.ValueAxis.Zoom (2, 6);
            var mark = on.Layout.Bars ()[4];
            var tick = on.Layout.ValueTicks[1];
            var value = on.Layout.Scale!.Ticks[1];
            var start = Middle (RectangleF.Intersect (mark.Bounds, on.Layout.PlotArea));
            on.Press (start);
            on.DragTo (new PointF (start.X + 10, start.Y - 2));
            on.DragTo (new PointF (start.X + 20, start.Y + 10));
            on.Release (new PointF (start.X + 20, start.Y + 10));

            var after = on.Layout.Bars ()[4];
            var (along, up) = on.Layout.Horizontal ? (after.Place - mark.Place, 20) : (after.Place - mark.Place, 10);
            Assert.Equal (on.Layout.Horizontal ? 10 : 20, along, 1f);
            var index = on.Layout.Scale!.Ticks.ToList ().FindIndex (t => Math.Abs (t - value) < 1e-9);
            Assert.Equal (tick + up, on.Layout.ValueTicks[index], 1.5f);
            Assert.Equal (0, clicks);

            on.Click (Middle (RectangleF.Intersect (after.Bounds, on.Layout.PlotArea)));
            Assert.Equal (1, clicks);
        }

        [Fact]
        public void A_drag_back_from_past_the_end_follows_the_pointer_at_once ()
        {
            var plot = Show (ChartZoomMode.Category).PlotArea;
            Chart.CategoryAxis.Zoom (1, 5);
            var start = Middle (plot);
            on.Press (start);
            on.DragTo (new PointF (start.X + 200, start.Y));
            Assert.Equal (0, Chart.CategoryAxis.ViewMinimum!.Value, 6);
            on.DragTo (start);

            Assert.Equal (1, Chart.CategoryAxis.ViewMinimum!.Value, 6);
        }

        [Fact]
        public void Dragging_with_Shift_zooms_to_the_rectangle ()
        {
            var plot = Show (ChartZoomMode.Category).PlotArea;
            on.Chart.PressWith (new PointF (plot.X + plot.Width * 0.2f, plot.Y + 40), Keys.Shift);
            on.Chart.MoveWith (new PointF (plot.X + plot.Width * 0.5f, plot.Y + 60), Keys.Shift);
            Assert.False (Chart.IsZoomed);
            on.Chart.ReleaseWith (new PointF (plot.X + plot.Width * 0.5f, plot.Y + 60), Keys.Shift);

            Assert.Equal (2, Chart.CategoryAxis.ViewMinimum!.Value, 0.05);
            Assert.Equal (5, Chart.CategoryAxis.ViewMaximum!.Value, 0.05);
            Assert.Null (Chart.ValueAxis.ViewMinimum);
        }

        [Fact]
        public void A_double_click_away_from_the_data_shows_everything ()
        {
            Show (ChartZoomMode.Both);
            Chart.CategoryAxis.Zoom (0, 4);
            var plot = on.Layout.PlotArea;
            var empty = new PointF (plot.X + 5, plot.Y + 5);
            on.Click (empty);
            on.Click (empty);

            Assert.False (Chart.IsZoomed);
        }

        [Fact]
        public void A_pinch_zooms_by_what_it_changed_and_a_new_one_starts_over ()
        {
            var at = on.OnForm (Middle (Show (ChartZoomMode.Category).PlotArea));
            double Shown () => (Chart.CategoryAxis.ViewMaximum - Chart.CategoryAxis.ViewMinimum) ?? 10;

            foreach (var scale in new[] { 1.1, 1.5, 2.0 })
                HeadlessRenderer.Pinch (on.Form, at.X, at.Y, scale);

            Assert.Equal (5, Shown (), 0.01);
            HeadlessRenderer.Pinch (on.Form, at.X, at.Y, 1.25);
            Assert.Equal (4, Shown (), 0.01);
        }

        [Fact]
        public void A_touch_drag_moves_the_view ()
        {
            var plot = Show (ChartZoomMode.Category).PlotArea;
            Chart.CategoryAxis.Zoom (2, 7);
            var place = on.Layout.Bars ()[4].Place;
            var at = on.OnForm (Middle (plot));
            HeadlessRenderer.ScrollGesture (on.Form, at.X, at.Y, 30, 0);

            Assert.Equal (place + 30, on.Layout.Bars ()[4].Place, 0.5f);
        }

        [Fact]
        public void The_keyboard_zooms_moves_and_resets ()
        {
            Show (ChartZoomMode.Category);
            on.Keys (Keys.Add);
            var from = Chart.CategoryAxis.ViewMinimum!.Value;
            Assert.Equal (10 / 1.5, Chart.CategoryAxis.ViewMaximum!.Value - from, 3);
            on.Keys (Keys.Control | Keys.Right);
            Assert.Equal (from + 1 / 1.5, Chart.CategoryAxis.ViewMinimum!.Value, 3);
            on.Keys (Keys.Control | Keys.Left);
            Assert.Equal (from, Chart.CategoryAxis.ViewMinimum!.Value, 3);
            on.Keys (Keys.D0);
            Assert.False (Chart.IsZoomed);
            on.Keys (Keys.Oemplus | Keys.Shift, Keys.OemMinus);
            Assert.False (Chart.IsZoomed);
        }

        [Fact]
        public void Moving_to_a_point_out_of_view_brings_it_in ()
        {
            Show (ChartZoomMode.Category);
            Chart.CategoryAxis.Zoom (0, 3);
            on.Keys (Keys.End);

            Assert.Same (Chart.Series[0].Points[9], Chart.FocusedMark!.Point);
            Assert.True (on.Layout.PlotArea.Contains (Chart.FocusedMark.Anchor));
            Assert.Equal (3, Chart.CategoryAxis.ViewMaximum!.Value - Chart.CategoryAxis.ViewMinimum!.Value, 3);
        }

        [Fact]
        public void One_reset_is_one_event_even_before_the_chart_is_laid_out ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 1, 2, 3, 4);
            chart.CategoryAxis.Zoom (1, 2);
            chart.ValueAxis.Zoom (1, 2);
            var changes = 0;
            chart.ZoomChanged += (_, _) => changes++;
            chart.ResetZoom ();
            chart.ResetZoom ();

            Assert.Equal (1, changes);
        }

        [Fact]
        public void Lines_are_cut_off_at_the_plot_when_zoomed ()
        {
            Chart.AddSeries ("A", ChartSeriesType.Line, 5, 5, 5, 5, 5, 5);
            Chart.Series[0].LineWidth = 6;
            on.Show ();
            Chart.CategoryAxis.Zoom (1, 4);
            var plot = on.Layout.PlotArea;
            var y = on.Layout.Markers ()[2].Center.Y;

            Assert.NotEqual (Color.White.ToArgb (), on.At (new PointF (plot.X + 3, y)).ToArgb ());
            Assert.Equal (Color.White.ToArgb (), on.At (new PointF (plot.X - 3, y)).ToArgb ());
        }
    }
}
