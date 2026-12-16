using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Automation;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public sealed class ChartKeyboardTests : IDisposable
    {
        private readonly Form form = new () { ClientSize = new Size (640, 400) };
        private readonly List<string> clicks = [];
        private Chart chart = null!;

        public void Dispose ()
        {
            form.Dispose ();
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        private Chart Show (ChartSeriesType type, bool second = true)
        {
            chart = Charts.With (type, 10, 20, 30);

            if (second)
                chart.AddSeries ("Second", type, 5, 15, 25);

            chart.Name = "sales";
            chart.Title = "Visitors";
            chart.Location = new Point (20, 30);
            chart.Size = new Size (500, 320);
            chart.PointClick += (_, e) => clicks.Add (e.Series.Name + " " + e.Point.Category);
            form.Controls.Add (chart);
            form.Show ();
            chart.Focus ();
            return chart;
        }

        private string Press (params Keys[] keys)
        {
            foreach (var key in keys)
                HeadlessRenderer.KeyDown (form, key);

            return chart.FocusedMark is { } mark ? mark.Series.Name + " " + mark.Point.Category : "none";
        }

        [Fact]
        public void Arrow_keys_walk_the_points_of_a_column_chart ()
        {
            Show (ChartSeriesType.Column);

            Assert.Equal ("First A", Press (Keys.Right));
            Assert.Equal ("First B", Press (Keys.Right));
            Assert.Equal ("Second B", Press (Keys.Down));
            Assert.Equal ("Second B", Press (Keys.Down));
            Assert.Equal ("Second C", Press (Keys.End));
            Assert.Equal ("Second C", Press (Keys.Right));
            Assert.Equal ("First C", Press (Keys.Up));
            Assert.Equal ("First A", Press (Keys.Home));
            Assert.Equal ("First A", Press (Keys.Left));
        }

        [Fact]
        public void A_bar_chart_uses_up_and_down_along_its_categories ()
        {
            Show (ChartSeriesType.Bar);
            Press (Keys.Home);
            var top = chart.FocusedMark!.Anchor.Y;
            Press (Keys.Down);

            Assert.True (chart.FocusedMark!.Anchor.Y > top);
            Assert.Equal ("First", chart.FocusedMark.Series.Name);
            Press (Keys.Right);
            Assert.Equal ("Second", chart.FocusedMark.Series.Name);
        }

        [Fact]
        public void A_pie_goes_round ()
        {
            Show (ChartSeriesType.Pie, second: false);

            Assert.Equal ("First A", Press (Keys.Right));
            Assert.Equal ("First C", Press (Keys.Left));
            Assert.Equal ("First A", Press (Keys.Right));
        }

        [Fact]
        public void A_missing_value_is_passed_over_to_the_nearest_point ()
        {
            Show (ChartSeriesType.Line);
            chart.Series[1].Points[1].Value = null;
            Press (Keys.Home, Keys.Right);

            Assert.StartsWith ("Second ", Press (Keys.Down), StringComparison.Ordinal);
        }

        [Fact]
        public void Enter_and_space_click_the_point ()
        {
            Show (ChartSeriesType.Column);
            Press (Keys.Right, Keys.Enter, Keys.Right, Keys.Space);

            Assert.Equal (["First A", "First B"], clicks);
        }

        [Fact]
        public void Enter_and_escape_belong_to_the_form_until_a_point_is_chosen ()
        {
            var accepted = 0;
            var cancelled = 0;
            var ok = new Button { Location = new Point (540, 10) };
            var cancel = new Button { Location = new Point (540, 50) };
            ok.Click += (_, _) => accepted++;
            cancel.Click += (_, _) => cancelled++;
            form.Controls.Add (ok);
            form.Controls.Add (cancel);
            form.AcceptButton = ok;
            form.CancelButton = cancel;
            Show (ChartSeriesType.Column);

            Press (Keys.Enter);
            Assert.Equal (1, accepted);
            Press (Keys.Right, Keys.Enter);
            Assert.Equal ((1, "First A"), (accepted, Assert.Single (clicks)));
            Assert.Equal ("none", Press (Keys.Escape));
            Assert.Equal (0, cancelled);
            Press (Keys.Enter);
            Assert.Equal (2, accepted);

            // Points replaced by new data: the one that was chosen is no longer there to click.
            Press (Keys.Right);
            chart.Series[0].Points.Clear ();
            Press (Keys.Enter);
            Assert.Equal (3, accepted);
        }

        [Fact]
        public void The_chosen_point_is_outlined_only_while_the_chart_has_focus ()
        {
            Theme.ApplyStyleSheet (ThemeStyleSheet.Parse ("Chart::focus { color: #ff00fe; }"));
            var other = new TextBox { Location = new Point (540, 10), Width = 60 };
            form.Controls.Add (other);
            Show (ChartSeriesType.Column);

            int Outline ()
            {
                using var bitmap = SkiaSharp.SKBitmap.Decode (HeadlessRenderer.CapturePng (form, 640, 400));
                return bitmap.Pixels.Count (p => p.Red == 0xff && p.Green == 0 && p.Blue == 0xfe);
            }

            Assert.Equal (0, Outline ());
            Press (Keys.Right);
            Assert.NotEqual (0, Outline ());
            other.Focus ();
            Assert.Equal (0, Outline ());
        }

        [Fact]
        public void The_tree_has_a_group_per_series_and_an_element_per_point ()
        {
            Show (ChartSeriesType.Column);
            Press (Keys.Right);
            var element = AutomationProvider.BuildTree (form).Self ().Single (e => e.AutomationId == "sales");

            Assert.Equal ("Visitors", element.Name);
            Assert.Equal ("chart", element.Role);
            Assert.Equal (["First", "Second"], element.Children.Select (c => c.Name));
            Assert.All (element.Children, c => Assert.Equal (("grouping", 3), (c.Role, c.Children.Count)));

            var point = element.Children[0].Children[0];
            Assert.Contains ("First", point.Name, StringComparison.Ordinal);
            Assert.Contains ("A", point.Name, StringComparison.Ordinal);
            Assert.Equal ("10", point.Value);
            Assert.True (point.Focused);
            Assert.Single (element.Self (), e => e.Role == "graphic" && e.Focused);
        }

        [Fact]
        public void A_points_bounds_are_where_it_is_drawn ()
        {
            Show (ChartSeriesType.Column);
            var element = AutomationProvider.BuildTree (form).Self ().Single (e => e.AutomationId == "sales");
            var bar = chart.CurrentLayout ().Bars ().First (b => b.Series == chart.Series[0]);
            var expected = Rectangle.Round (bar.Bounds);
            expected.Offset (element.Bounds.Location);

            Assert.Equal (expected, element.Children[0].Children[0].Bounds);
        }

        [Fact]
        public void A_pies_slices_are_directly_under_the_chart_and_can_be_activated ()
        {
            Show (ChartSeriesType.Pie, second: false);
            var accessible = chart.AccessibilityObject;

            Assert.Equal (AccessibleRole.Chart, accessible.Role);
            Assert.Equal (3, accessible.GetChildCount ());
            accessible.GetChild (1)!.DoDefaultAction ();
            Assert.Equal ("First B", Assert.Single (clicks));
            Assert.Null (accessible.GetChild (3));

            Press (Keys.End);
            Assert.Same (accessible.GetChild (2), accessible.GetFocused ());
        }

        [Fact]
        public void An_empty_chart_says_so ()
        {
            Show (ChartSeriesType.Column);
            chart.Series.Clear ();

            Assert.Equal (0, chart.AccessibilityObject.GetChildCount ());
            Assert.Equal ("No data", chart.AccessibilityObject.Value);
            Assert.Equal ("none", Press (Keys.Right));
        }
    }
}
