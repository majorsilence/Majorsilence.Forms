using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class ChartReferenceTests
    {
        private const float Close = 0.05f;

        [Fact]
        public void A_line_is_level_with_its_value ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 30);
            chart.ValueAxis.References.AddLine (30, "Goal");
            var layout = chart.Arrange ();
            var line = Assert.Single (layout.References);

            Assert.Equal (layout.Bars ()[1].Bounds.Top, line.Bounds.Y, Close);
            Assert.Equal (layout.PlotArea.Width, line.Bounds.Width, Close);
            Assert.Equal (0, line.Bounds.Height);
        }

        [Fact]
        public void On_bars_a_value_line_is_upright ()
        {
            var chart = Charts.With (ChartSeriesType.Bar, 10, 30);
            chart.ValueAxis.References.AddLine (10);
            var layout = chart.Arrange ();

            Assert.Equal (layout.Bars ()[0].Bounds.Right, layout.References[0].Bounds.X, Close);
            Assert.Equal (layout.PlotArea.Height, layout.References[0].Bounds.Height, Close);
        }

        [Fact]
        public void The_axis_reaches_a_line_above_the_data_but_not_a_band ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 30);
            var before = chart.Arrange ().Scale!.Maximum;

            chart.ValueAxis.References.AddBand (20, 5000);
            Assert.Equal (before, chart.Arrange ().Scale!.Maximum);

            chart.ValueAxis.References.AddLine (200);
            Assert.True (chart.Arrange ().Scale!.Maximum >= 200);
        }

        [Fact]
        public void A_line_beyond_a_fixed_limit_is_not_drawn ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 30);
            chart.ValueAxis.Maximum = 40;
            chart.ValueAxis.References.AddLine (40);
            chart.ValueAxis.References.AddLine (41);

            Assert.Equal (40, ((ChartReferenceLine) Assert.Single (chart.Arrange ().References).Reference).Value);
        }

        [Fact]
        public void A_band_is_cut_off_at_the_plot_whichever_way_round_it_is_given ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 30);
            chart.ValueAxis.References.AddBand (10, 1e9);
            chart.ValueAxis.References.AddBand (1e9, 10);
            chart.ValueAxis.References.AddBand (1e8, 1e9);
            var layout = chart.Arrange ();

            Assert.Equal (2, layout.References.Count);
            Assert.Equal (layout.References[0].Bounds, layout.References[1].Bounds);
            Assert.Equal (layout.PlotArea.Top, layout.References[0].Bounds.Top, Close);
            Assert.Equal (layout.Bars ()[0].Bounds.Top, layout.References[0].Bounds.Bottom, Close);
        }

        [Fact]
        public void On_a_category_axis_a_place_is_counted_in_categories ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 1, 2, 3, 4);
            chart.CategoryAxis.References.AddLine (1.5);
            chart.CategoryAxis.References.AddBand (2, 4);
            var layout = chart.Arrange ();
            var bars = layout.Bars ();

            Assert.Equal (bars[1].Anchor.X, layout.References[0].Bounds.X, Close);
            Assert.Equal ((bars[1].Anchor.X + bars[2].Anchor.X) / 2, layout.References[1].Bounds.Left, Close);
            Assert.Equal (layout.PlotArea.Right, layout.References[1].Bounds.Right, Close);
        }

        [Fact]
        public void A_date_axis_reaches_a_deadline_after_the_data ()
        {
            var chart = new Chart ();
            chart.CategoryAxis.Kind = ChartAxisKind.DateTime;
            var series = chart.Series.Add ("Work", ChartSeriesType.Line);
            series.Points.Add (new DateTime (2026, 6, 1), 1);
            series.Points.Add (new DateTime (2026, 6, 10), 2);
            chart.CategoryAxis.References.AddLine (new DateTime (2026, 8, 1), "Deadline");
            var layout = chart.Arrange ();

            Assert.True (layout.XScale!.Maximum >= new DateTime (2026, 8, 1).ToOADate ());
            Assert.True (layout.References[0].Bounds.X > layout.Markers ()[1].Center.X + 50);
        }

        [Fact]
        public void A_line_on_the_second_axis_is_measured_by_it ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 30);
            var other = chart.AddSeries ("Other", ChartSeriesType.Line, 500, 1000);
            other.UseSecondaryAxis = true;
            chart.SecondaryValueAxis.References.AddLine (500);
            var layout = chart.Arrange ();

            Assert.Equal (layout.Markers ()[0].Center.Y, layout.References[0].Bounds.Y, Close);
            Assert.True (layout.Scale!.Maximum < 100);
        }

        [Fact]
        public void A_line_on_an_axis_with_no_series_does_not_bring_it_into_view ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 30);
            chart.SecondaryValueAxis.References.AddLine (500, "Nothing");
            var layout = chart.Arrange ();

            Assert.Null (layout.SecondaryScale);
            Assert.Empty (layout.References);
        }

        [Fact]
        public void A_logarithmic_axis_leaves_out_a_line_at_zero_and_starts_a_band_at_its_end ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 1, 1000);
            chart.ValueAxis.Logarithmic = true;
            chart.ValueAxis.References.AddLine (0);
            chart.ValueAxis.References.AddBand (0, 10);
            var layout = chart.Arrange ();
            var band = Assert.Single (layout.References);

            Assert.Null (layout.Message);
            Assert.Equal (layout.PlotArea.Bottom, band.Bounds.Bottom, Close);
            Assert.Equal (layout.PlotArea.Height / 3, band.Bounds.Height, 0.5f);
        }

        [Fact]
        public void A_label_is_above_its_line_or_below_it_at_the_top_of_the_plot ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 30);
            chart.ValueAxis.Maximum = 40;
            chart.ValueAxis.References.AddLine (20, "Middle");
            chart.ValueAxis.References.AddLine (40, "Top");
            var layout = chart.Arrange ();
            var (middle, top) = (layout.References[0], layout.References[1]);

            Assert.True (middle.Label!.Location.Y + 7 <= middle.Bounds.Y);
            Assert.True (top.Label!.Location.Y - 7 >= top.Bounds.Y);
            Assert.All (layout.References, r => Assert.True (r.Label!.Location.X + r.Label.Size.Width / 2 <= layout.PlotArea.Right));
        }

        [Fact]
        public void A_label_at_the_right_edge_is_on_the_left_of_its_line ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 1, 2);
            chart.CategoryAxis.References.AddLine (0.2, "Left");
            chart.CategoryAxis.References.AddLine (1.95, "Right");
            var layout = chart.Arrange ();

            Assert.True (layout.References[0].Label!.Location.X > layout.References[0].Bounds.X);
            Assert.True (layout.References[1].Label!.Location.X < layout.References[1].Bounds.X);
        }

        [Fact]
        public void A_label_moves_to_the_left_when_only_that_is_clear_of_the_data ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 100);
            chart.ValueAxis.References.AddLine (60, "The goal for the year");
            var layout = chart.Arrange ();
            Assert.True (layout.References[0].Label!.Location.X < layout.Bars ()[0].Bounds.Right);

            chart.Series[0].Points[0].Value = 100;
            Assert.True (chart.Arrange ().References[0].Label!.Location.X > layout.Bars ()[1].Bounds.Left);
        }

        [Theory]
        [InlineData (ChartSeriesType.Line)]
        [InlineData (ChartSeriesType.StepLine)]
        public void A_line_of_data_counts_as_something_to_keep_clear_of (ChartSeriesType type)
        {
            var chart = Charts.With (type, 0, 0, 100);
            chart.ValueAxis.References.AddLine (40, "The goal for the year");
            var layout = chart.Arrange ();

            Assert.True (layout.References[0].Label!.Location.X < layout.PlotArea.X + layout.PlotArea.Width / 2);
        }

        [Fact]
        public void A_data_label_with_a_line_through_it_has_a_background ()
        {
            using var chart = Charts.With (ChartSeriesType.Column, 50, 100);
            chart.Size = new Size (400, 300);
            chart.Series[0].ShowLabels = true;
            chart.ValueAxis.ShowGridLines = false;
            var line = chart.ValueAxis.References.AddLine (54);
            (line.Color, line.Dashed) = (Color.Red, false);
            var layout = chart.CurrentLayout ();
            var label = layout.DataLabels[0];
            using var image = chart.ToBitmap (chart.Size);

            bool Red (float x)
            {
                var y = (int) layout.References[0].Bounds.Y;
                return image.GetPixel ((int) x, y) is { R: > 200, G: < 80 } || image.GetPixel ((int) x, y - 1) is { R: > 200, G: < 80 };
            }

            Assert.True (layout.IsCrossed (label));
            Assert.False (Red (label.Location.X - label.Size.Width / 2 - 1));
            Assert.True (Red (label.Location.X - label.Size.Width / 2 - 8));
        }

        [Fact]
        public void Labels_do_not_cover_each_other_or_those_of_the_data ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 10, 10);
            chart.Series[0].ShowLabels = true;
            Assert.Equal (3, chart.Arrange ().DataLabels.Count);

            chart.ValueAxis.References.AddLine (10, "A long name that reaches the last column");
            chart.ValueAxis.References.AddLine (10.1, "Another one");
            var layout = chart.Arrange ();

            Assert.NotNull (layout.References[0].Label);
            Assert.Null (layout.References[1].Label);
            Assert.True (layout.DataLabels.Count < 3);
        }

        [Fact]
        public void Zooming_moves_lines_and_hides_those_out_of_view ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 100);
            chart.ValueAxis.References.AddLine (30);
            chart.ValueAxis.References.AddLine (90);
            chart.ValueAxis.Zoom (20, 40);
            var layout = chart.Arrange ();

            Assert.Equal (layout.PlotArea.Y + layout.PlotArea.Height / 2, Assert.Single (layout.References).Bounds.Y, 0.5f);
        }

        [Fact]
        public void Changing_or_removing_one_repaints_the_chart ()
        {
            using var chart = Charts.With (ChartSeriesType.Column, 10, 30);
            chart.Size = new Size (400, 300);
            var line = chart.ValueAxis.References.AddLine (10);
            var before = chart.CurrentLayout ().References[0].Bounds.Y;

            line.Value = 20;
            Assert.True (chart.CurrentLayout ().References[0].Bounds.Y < before);

            chart.ValueAxis.References.Clear ();
            var without = chart.CurrentLayout ();
            Assert.Empty (without.References);

            line.Value = 25;
            Assert.Same (without, chart.CurrentLayout ());   // no longer part of the chart
        }

        [Theory]
        [InlineData (double.NaN)]
        [InlineData (double.PositiveInfinity)]
        public void A_place_must_be_a_number (double value)
        {
            var references = new Chart ().ValueAxis.References;

            Assert.Throws<ArgumentOutOfRangeException> (() => references.AddLine (value));
            Assert.Throws<ArgumentOutOfRangeException> (() => references.AddBand (0, value));
            Assert.Throws<ArgumentOutOfRangeException> (() => references.AddLine (1).Value = value);
        }

        [Fact]
        public void A_screen_reader_is_told_what_each_one_is_and_exactly_where ()
        {
            using var chart = Charts.With (ChartSeriesType.Column, 10, 100);
            chart.Size = new Size (400, 300);
            chart.ValueAxis.References.AddLine (97.5, "Goal");
            chart.ValueAxis.References.AddBand (20, 40, "Normal");
            chart.ValueAxis.References.AddLine (50);
            chart.CategoryAxis.References.AddLine (1.5, "Moved");
            var names = Enumerable.Range (0, chart.AccessibilityObject.GetChildCount ()).Select (i => chart.AccessibilityObject.GetChild (i)!)
                .Where (c => c.Role == AccessibleRole.StaticText).Select (c => c.Name);

            Assert.Equal ([$"Goal: {97.5.ToString (CultureInfo.CurrentCulture)}", "Normal: 20 – 40", "Moved: B"], names);
        }

        [Fact]
        public void A_line_is_painted_over_the_data_and_a_band_behind_it ()
        {
            using var chart = Charts.With (ChartSeriesType.Column, 100);
            chart.Size = new Size (400, 300);
            chart.Palette = [Color.FromArgb (0, 0, 200)];
            chart.ValueAxis.References.AddBand (20, 40).Color = Color.Red;
            var line = chart.ValueAxis.References.AddLine (60);
            (line.Color, line.Dashed, line.LineWidth) = (Color.Lime, false, 3);
            var layout = chart.CurrentLayout ();
            var bar = layout.Bars ()[0].Bounds;
            using var image = chart.ToBitmap (chart.Size);

            Color At (float x, RectangleF place) => image.GetPixel ((int) x, (int) (place.Y + place.Height / 2));

            Assert.Equal (Color.Lime.ToArgb (), At (bar.X + bar.Width / 2, layout.References[1].Bounds).ToArgb ());
            Assert.Equal (Color.FromArgb (0, 0, 200), At (bar.X + bar.Width / 2, layout.References[0].Bounds));
            var beside = At (bar.X - 10, layout.References[0].Bounds);
            Assert.True (beside.R > beside.B + 20, beside.ToString ());
        }
    }
}
