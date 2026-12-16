using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    // Funnels, pyramids and treemaps.
    public class ShapeLayoutTests
    {
        private const float Close = 0.05f;

        private static TrapezoidMark[] Shapes (ChartLayout layout) => layout.Marks.Cast<TrapezoidMark> ().ToArray ();

        private static double Area (TrapezoidMark mark) => (mark.TopWidth + mark.BottomWidth) / 2.0 * mark.Bounds.Height;

        [Fact]
        public void A_funnel_stage_is_as_wide_as_its_value_and_narrows_to_the_next ()
        {
            var stages = Shapes (Charts.With (ChartSeriesType.Funnel, 100, 60, 20).Arrange ());

            Assert.Equal (0.6, stages[1].TopWidth / stages[0].TopWidth, 0.001);
            Assert.Equal (0.2, stages[2].TopWidth / stages[0].TopWidth, 0.001);
            Assert.Equal (stages[1].TopWidth, stages[0].BottomWidth, Close);
            Assert.Equal (stages[2].TopWidth, stages[2].BottomWidth, Close);
            Assert.Equal (stages[0].Bounds.Bottom, stages[1].Bounds.Top, Close);
            Assert.Equal (stages[0].Bounds.Height, stages[2].Bounds.Height, Close);
        }

        [Fact]
        public void A_funnel_stage_before_a_wider_one_is_straight ()
        {
            var stages = Shapes (Charts.With (ChartSeriesType.Funnel, 50, 100, 0).Arrange ());

            Assert.Equal (stages[0].TopWidth, stages[0].BottomWidth, Close);
            Assert.Equal (stages[0].TopWidth * 2, stages[1].TopWidth, Close);
            Assert.Equal (0, stages[1].BottomWidth, Close);
            Assert.Equal (3, stages.Length);   // zero is a stage nobody reached
        }

        [Fact]
        public void Shares_of_a_funnel_are_of_its_first_stage_and_of_a_pyramid_of_the_whole ()
        {
            Assert.Equal ([1, 0.5, 0.25], Charts.With (ChartSeriesType.Funnel, 80, 40, 20).Arrange ().Marks.Select (m => m.Share!.Value));
            Assert.Equal ([0.5, 0.25, 0.25], Charts.With (ChartSeriesType.Pyramid, 40, 20, 20).Arrange ().Marks.Select (m => m.Share!.Value));
            Assert.Equal ([1, 2], Charts.With (ChartSeriesType.Funnel, 50, 100).Arrange ().Marks.Select (m => m.Share!.Value));
            Assert.Null (Charts.With (ChartSeriesType.Funnel, 0, 5).Arrange ().Marks[1].Share);
        }

        [Fact]
        public void The_area_of_a_pyramid_layer_is_its_value ()
        {
            var layers = Shapes (Charts.With (ChartSeriesType.Pyramid, 10, 40, 25, 25).Arrange ());
            var whole = layers.Sum (Area);

            Assert.Equal ([0.1, 0.4, 0.25, 0.25], layers.Select (l => Area (l) / whole), (a, b) => Math.Abs (a - b) < 0.001);
            Assert.Equal (0, layers[0].TopWidth, Close);

            for (var i = 1; i < layers.Length; i++) {
                Assert.Equal (layers[i - 1].BottomWidth, layers[i].TopWidth, Close);
                Assert.Equal (layers[i - 1].Bounds.Bottom, layers[i].Bounds.Top, Close);
            }
        }

        [Theory]
        [InlineData (400, 300)]
        [InlineData (150, 600)]
        [InlineData (700, 90)]
        public void Treemap_areas_are_the_values_and_fill_the_plot_without_overlap (int width, int height)
        {
            double?[] values = [5, 120, 33, 64, 2, 40, 310, 18, 77, 1];
            var layout = Charts.With (ChartSeriesType.Treemap, values).Arrange (width, height);
            var cells = Shapes (layout);
            var plot = layout.PlotArea;

            Assert.Equal (values.OrderByDescending (v => v), cells.Select (c => (double?) c.Value));

            foreach (var cell in cells) {
                Assert.Equal (cell.Value / values.Sum ()!.Value, Area (cell) / (plot.Width * plot.Height), 0.0005);
                Assert.True (RectangleF.Inflate (plot, Close, Close).Contains (cell.Bounds));
                Assert.DoesNotContain (cells, c => c != cell && RectangleF.Inflate (c.Bounds, -Close, -Close).IntersectsWith (cell.Bounds));
            }
        }

        [Fact]
        public void The_published_squarified_example ()
        {
            // From the paper: 6, 6, 4, 3, 2, 2, 1 in 6 by 4. The first column is the two sixes, 3 by 2 each.
            var cells = ChartLayout.Squarify (new double[] { 6, 6, 4, 3, 2, 2, 1 }.Select (v => v / 24).ToArray (), new RectangleF (0, 0, 6, 4));

            Assert.Equal (new RectangleF (0, 0, 3, 2), cells[0]);
            Assert.Equal (new RectangleF (0, 2, 3, 2), cells[1]);
            Assert.Equal (7 / 3.0, cells[2].Height, 0.001);
            Assert.Equal (12 / 7.0, cells[2].Width, 0.001);
            Assert.Equal (9 / 7.0, cells[3].Width, 0.001);
        }

        [Fact]
        public void A_row_takes_as_many_as_keep_it_square ()
        {
            var cells = ChartLayout.Squarify (Enumerable.Repeat (1 / 9.0, 9).ToArray (), new RectangleF (0, 0, 90, 90));
            Assert.All (cells, c => Assert.Equal ((30, 30), (c.Width, c.Height), (a, b) => Math.Abs (a.Item1 - b.Item1) < Close && Math.Abs (a.Item2 - b.Item2) < Close));
        }

        [Fact]
        public void A_treemap_has_one_colour_but_for_points_with_their_own ()
        {
            var chart = Charts.With (ChartSeriesType.Treemap, 4, 3, 2);
            Assert.Single (chart.Arrange ().Marks.Select (m => m.Color).Distinct ());
            chart.Series[0].Points[1].Color = Color.Firebrick;
            Assert.Equal ([false, true, false], chart.Arrange ().Marks.Select (m => m.Color == Color.Firebrick));
        }

        [Fact]
        public void A_low_cell_has_its_name_and_not_its_value ()
        {
            var chart = Charts.With (ChartSeriesType.Treemap, 60);
            chart.Series[0].ShowLabels = true;
            Assert.Equal (["A"], chart.Arrange (200, 40).DataLabels.Select (l => l.Text));
            Assert.Empty (chart.Arrange (200, 26).DataLabels);
        }

        [Fact]
        public void A_treemap_names_its_cells_and_adds_values_on_request ()
        {
            var chart = Charts.With (ChartSeriesType.Treemap, 60, 40);
            chart.Series[0].Points[0].Category = "Photos";

            Assert.Equal (["Photos", "B"], chart.Arrange ().DataLabels.Select (l => l.Text));
            chart.Series[0].ShowLabels = true;
            Assert.Equal (["Photos", "60", "B", "40"], chart.Arrange ().DataLabels.Select (l => l.Text));
        }

        [Fact]
        public void A_long_name_in_a_treemap_is_shortened_but_a_number_is_left_out ()
        {
            var chart = Charts.With (ChartSeriesType.Treemap, 123456789012);
            chart.Series[0].ShowLabels = true;
            chart.Series[0].Points[0].Category = "A name of thirty characters wide";
            var label = Assert.Single (chart.Arrange (90, 120).DataLabels);

            Assert.StartsWith ("A name", label.Text, StringComparison.Ordinal);
            Assert.True (label.Size.Width <= 90);
        }

        [Fact]
        public void Shapes_are_hit_inside_their_slopes_only ()
        {
            var layout = Charts.With (ChartSeriesType.Pyramid, 10, 90).Arrange ();
            var top = Shapes (layout)[0];

            Assert.Same (top, layout.HitTest (new Point ((int) top.Anchor.X, (int) top.Anchor.Y)));
            Assert.Null (layout.HitTest (new Point ((int) top.Bounds.Left + 1, (int) top.Bounds.Top + 1)));
            Assert.Same (Shapes (layout)[1], layout.HitTest (new Point ((int) layout.Marks[1].Anchor.X, (int) layout.Marks[1].Anchor.Y)));
        }

        [Fact]
        public void A_label_that_does_not_fit_is_beside_its_stage_and_clear_of_it ()
        {
            var chart = Charts.With (ChartSeriesType.Funnel, 1000, 40, 1);
            chart.Series[0].ShowLabels = true;
            var layout = chart.Arrange ();
            var (inside, beside) = (layout.DataLabels[0], layout.DataLabels[1]);
            var stage = Shapes (layout)[1];

            Assert.Same (layout.Marks[0], inside.On);
            Assert.Null (beside.On);

            for (var y = -7; y <= 7; y++)
                Assert.True (beside.Location.X - beside.Size.Width / 2 >= stage.Anchor.X + stage.WidthAt (stage.Anchor.Y + y) / 2);

            Assert.All (layout.DataLabels, l => Assert.True (l.Location.X + l.Size.Width / 2 <= 400));
        }

        [Fact]
        public void Labels_beside_low_stages_clear_the_slope_and_stay_in_the_chart ()
        {
            // Too low for text, so every label is beside its stage, and the widest is as wide as the funnel.
            var wide = Charts.With (ChartSeriesType.Funnel, Enumerable.Repeat ((double?) 1234567, 24).ToArray ());
            wide.Legend.Visible = false;
            wide.Series[0].ShowLabels = true;
            var layout = wide.Arrange ();
            Assert.NotEmpty (layout.DataLabels);
            Assert.All (layout.DataLabels, l => Assert.True (l.On is null && l.Location.X + l.Size.Width / 2 <= 400));

            // A slope of 45 degrees or less, where the stage is much wider at the top of the text than at its middle.
            var steep = Charts.With (ChartSeriesType.Funnel, 1000, 100, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            steep.Legend.Visible = false;
            steep.Series[0].ShowLabels = true;
            layout = steep.Arrange (900, 300);
            var stage = Shapes (layout)[1];
            var label = layout.DataLabels.Single (l => l.Text == "100");
            Assert.Null (label.On);
            Assert.True (label.Location.X - label.Size.Width / 2 >= stage.Anchor.X + stage.WidthAt (stage.Anchor.Y - 7) / 2 + 5);
        }

        [Theory]
        [InlineData (ChartSeriesType.Funnel)]
        [InlineData (ChartSeriesType.Pyramid)]
        [InlineData (ChartSeriesType.Treemap)]
        [InlineData (ChartSeriesType.RadialGauge)]
        public void Nothing_to_draw_is_said_and_another_series_is_refused (ChartSeriesType type)
        {
            var chart = Charts.With (type);
            chart.ValueAxis.References.AddLine (5, "Goal");
            Assert.Equal ("No data", chart.Arrange ().Message);
            chart.ToBitmap (new Size (200, 150)).Dispose ();

            chart.Series[0].Points.Add ("A", 3);
            Assert.Null (chart.Arrange ().Message);
            Assert.NotEmpty (chart.Arrange ().Marks);

            chart.AddSeries ("Second", ChartSeriesType.Column, 1);
            Assert.Contains ("only visible series", chart.Arrange ().Message, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData (ChartSeriesType.Funnel)]
        [InlineData (ChartSeriesType.Pyramid)]
        [InlineData (ChartSeriesType.Treemap)]
        [InlineData (ChartSeriesType.RadialGauge)]
        public void Any_size_can_be_laid_out (ChartSeriesType type)
        {
            var chart = Charts.With (type, 30, 20, 1e300, 1e-300);
            chart.Series[0].ShowLabels = true;

            foreach (var (width, height) in new[] { (1, 1), (12, 200), (200, 12), (30, 30) }) {
                using var bitmap = chart.ToBitmap (new Size (width, height));
                Assert.All (chart.Arrange (width, height).Marks, m => Assert.True (float.IsFinite (m.Anchor.X + m.Anchor.Y + m.Bounds.Width)));
            }
        }
    }
}
