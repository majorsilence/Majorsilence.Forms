using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class CartesianLayoutTests
    {
        private const float Close = 0.05f;

        [Fact]
        public void Column_heights_are_in_proportion_and_stand_on_zero ()
        {
            var layout = Charts.With (ChartSeriesType.Column, 10, 20, 40).Arrange ();
            var bars = layout.Bars ();

            Assert.Equal (2, bars[1].Bounds.Height / bars[0].Bounds.Height, 2);
            Assert.Equal (4, bars[2].Bounds.Height / bars[0].Bounds.Height, 2);
            Assert.All (bars, b => Assert.Equal (layout.ZeroLine!.Value, b.Bounds.Bottom, Close));
            Assert.True (bars[0].Bounds.Right < bars[1].Bounds.Left);
        }

        [Fact]
        public void Bars_run_across_with_the_first_category_at_the_top ()
        {
            var layout = Charts.With (ChartSeriesType.Bar, 10, 20).Arrange ();
            var bars = layout.Bars ();

            Assert.True (layout.Horizontal);
            Assert.Equal (2, bars[1].Bounds.Width / bars[0].Bounds.Width, 2);
            Assert.All (bars, b => Assert.Equal (layout.ZeroLine!.Value, b.Bounds.Left, Close));
            Assert.True (bars[0].Bounds.Bottom < bars[1].Bounds.Top);
        }

        [Fact]
        public void Negative_columns_hang_from_zero ()
        {
            var layout = Charts.With (ChartSeriesType.Column, 10, -10).Arrange ();
            var bars = layout.Bars ();

            Assert.Equal (layout.ZeroLine!.Value, bars[0].Bounds.Bottom, Close);
            Assert.Equal (layout.ZeroLine!.Value, bars[1].Bounds.Top, Close);
            Assert.Equal (bars[0].Bounds.Height, bars[1].Bounds.Height, Close);
        }

        [Fact]
        public void Clustered_columns_of_a_category_are_side_by_side ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 10);
            chart.AddSeries ("Second", ChartSeriesType.Column, 10, 10);
            var bars = chart.Arrange ().Bars ();

            Assert.Equal (bars[0].Bounds.Right, bars[2].Bounds.Left, Close);   // A: first, second
            Assert.True (bars[2].Bounds.Right < bars[1].Bounds.Left);          // then B
        }

        [Fact]
        public void Stacked_columns_stand_on_each_other_and_negatives_go_down ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10);
            chart.AddSeries ("Down", ChartSeriesType.Column, -5);
            chart.AddSeries ("Top", ChartSeriesType.Column, 20);
            chart.Stacking = ChartStacking.Stacked;
            var layout = chart.Arrange ();
            var bars = layout.Bars ();

            Assert.Equal (bars[0].Bounds.Top, bars[2].Bounds.Bottom, Close);
            Assert.Equal (layout.ZeroLine!.Value, bars[1].Bounds.Top, Close);
            Assert.True (layout.Scale!.Maximum >= 30 && layout.Scale.Minimum <= -5);
        }

        [Fact]
        public void Percent_columns_fill_the_plot_whatever_their_totals ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 1, 300);
            chart.AddSeries ("Second", ChartSeriesType.Column, 3, 100);
            chart.Stacking = ChartStacking.Percent;
            var layout = chart.Arrange ();
            var bars = layout.Bars ();

            Assert.Equal (1, layout.Scale!.Maximum, 6);
            Assert.Equal (layout.PlotArea.Top, bars[2].Bounds.Top, Close);
            Assert.Equal (layout.PlotArea.Top, bars[3].Bounds.Top, Close);
            Assert.Equal (0.25, bars[0].Share!.Value, 6);
            Assert.Equal (layout.PlotArea.Height / 4, bars[0].Bounds.Height, Close);
        }

        [Theory]
        [InlineData (null)]
        [InlineData (double.NaN)]
        [InlineData (double.PositiveInfinity)]
        public void A_missing_value_breaks_a_line_and_leaves_a_column_slot_empty (double? missing)
        {
            var line = Charts.With (ChartSeriesType.Line, 1, 2, missing, 3, 4).Arrange ();
            var columns = Charts.With (ChartSeriesType.Column, 1, missing, 3).Arrange ();

            Assert.Equal ([2, 2], line.Lines.Select (l => l.Points.Length));
            Assert.Equal (2, columns.Bars ().Length);
            Assert.Equal (3, columns.CategoryLabels.Count);
        }

        [Fact]
        public void A_point_with_no_neighbours_is_visible_without_markers ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 1, 2, null, 3);
            chart.Series[0].ShowMarkers = false;

            Assert.Equal ([false, false, true], chart.Arrange ().Markers ().Select (m => m.Visible));
        }

        [Fact]
        public void A_spline_stays_between_neighbouring_values ()
        {
            var layout = Charts.With (ChartSeriesType.Spline, 0, 0, 100, 0, 5, 90, 91).Arrange ();
            var beziers = layout.Lines.Single ().Beziers!;

            Assert.Equal (19, beziers.Length);

            for (var i = 0; i + 3 < beziers.Length; i += 3) {
                var (low, high) = (Math.Min (beziers[i].Y, beziers[i + 3].Y), Math.Max (beziers[i].Y, beziers[i + 3].Y));

                for (var step = 1; step < 20; step++)
                    Assert.InRange (Bezier (beziers.AsSpan (i, 4), step / 20f), low - 0.01f, high + 0.01f);
            }
        }

        private static float Bezier (ReadOnlySpan<PointF> p, float t)
        {
            var u = 1 - t;
            return u * u * u * p[0].Y + 3 * u * u * t * p[1].Y + 3 * u * t * t * p[2].Y + t * t * t * p[3].Y;
        }

        [Fact]
        public void A_step_line_holds_each_value_until_the_next_point ()
        {
            var points = Charts.With (ChartSeriesType.StepLine, 1, 2).Arrange ().Lines.Single ().Points;

            Assert.Equal (3, points.Length);
            Assert.Equal (points[0].Y, points[1].Y);
            Assert.Equal (points[2].X, points[1].X);
        }

        [Fact]
        public void Series_line_up_by_category_and_not_by_position ()
        {
            var chart = new Chart ();
            chart.Series.Add ("First").Points.Add ("A", 1);
            chart.Series[0].Points.Add ("B", 1);
            var line = chart.Series.Add ("Second", ChartSeriesType.Line);
            line.Points.Add ("B", 2);
            line.Points.Add ("A", 1);
            var layout = chart.Arrange ();

            Assert.Equal (layout.Bars ()[0].Anchor.X, layout.Markers ().Single (m => m.Point.Category == "A").Center.X, Close);
            Assert.True (layout.Lines[0].Points[0].X < layout.Lines[0].Points[1].X);
        }

        [Fact]
        public void A_repeated_category_does_not_hide_a_point ()
        {
            var chart = new Chart ();
            chart.Series.Add ("First").Points.Add ("A", 1);
            chart.Series[0].Points.Add ("A", 2);
            var bars = chart.Arrange ().Bars ();

            Assert.True (bars[0].Bounds.Right < bars[1].Bounds.Left);
        }

        [Fact]
        public void Long_category_names_slope_and_short_ones_do_not ()
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("First");

            foreach (var name in new[] { "Northern region", "Southern region", "Eastern region", "Western region" })
                series.Points.Add (name, 1);

            Assert.All (chart.Arrange ().CategoryLabels, l => Assert.Equal (-45, l.Angle));
            Assert.All (chart.Arrange (width: 900).CategoryLabels, l => Assert.Equal (0, l.Angle));
        }

        [Fact]
        public void Category_labels_are_thinned_when_there_are_too_many ()
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("First");

            for (var i = 0; i < 200; i++)
                series.Points.Add ($"Day {i}", i);

            var labels = chart.Arrange ().CategoryLabels;

            Assert.InRange (labels.Count, 2, 60);
            Assert.True (labels[1].Location.X - labels[0].Location.X >= 14);
        }

        [Theory]
        [InlineData (ChartLegendPosition.Bottom)]
        [InlineData (ChartLegendPosition.Top)]
        [InlineData (ChartLegendPosition.Left)]
        [InlineData (ChartLegendPosition.Right)]
        public void Nothing_overlaps_the_plot_or_leaves_the_chart (ChartLegendPosition position)
        {
            foreach (var type in new[] { ChartSeriesType.Column, ChartSeriesType.Bar }) {
                var chart = Charts.With (type, 1234567, -20, 30);
                chart.AddSeries ("Second", type, 1, 2, 3);
                chart.Title = "Title";
                chart.CategoryAxis.Title = "Categories";
                chart.ValueAxis.Title = "Values";
                chart.Legend.Position = position;
                var layout = chart.Arrange ();
                var chart_bounds = new RectangleF (0, 0, 400, 300);
                var outside = layout.Legend.SelectMany (l => new[] { l.Swatch, l.TextBounds })
                    .Concat (layout.ValueLabels.Concat (layout.CategoryLabels).Append (layout.Title!).Append (layout.ValueTitle!).Append (layout.CategoryTitle!).Select (Bounds))
                    .ToList ();

                Assert.Equal (4 + layout.ValueLabels.Count + 3 + 3, outside.Count);
                Assert.True (layout.PlotArea.Width > 100 && layout.PlotArea.Height > 60);

                for (var i = 0; i < outside.Count; i++) {
                    Assert.True (chart_bounds.Contains (outside[i]), $"{type} {position}: {outside[i]} is outside the chart");
                    Assert.False (layout.PlotArea.IntersectsWith (outside[i]), $"{type} {position}: {outside[i]} is over the plot {layout.PlotArea}");

                    for (var j = i + 1; j < outside.Count; j++)
                        Assert.False (outside[i].IntersectsWith (outside[j]), $"{type} {position}: {outside[i]} overlaps {outside[j]}");
                }
            }
        }

        private static RectangleF Bounds (ChartText text)
        {
            var (w, h) = text.Angle == -90 ? (text.Size.Height, text.Size.Width) : (text.Size.Width, text.Size.Height);

            return text.Anchor switch {
                TextAnchor.MiddleRight => new RectangleF (text.Location.X - w, text.Location.Y - h / 2, w, h),
                TextAnchor.TopCenter => new RectangleF (text.Location.X - w / 2, text.Location.Y, w, h),
                _ => new RectangleF (text.Location.X - w / 2, text.Location.Y - h / 2, w, h),
            };
        }

        [Fact]
        public void Data_labels_never_overlap ()
        {
            var chart = new Chart ();
            var series = chart.Series.Add ("First", ChartSeriesType.Line);
            series.ShowLabels = true;

            for (var i = 0; i < 100; i++)
                series.Points.Add (i.ToString (), 1000 + i % 3);

            var labels = chart.Arrange ().DataLabels.Select (l => new RectangleF (l.Location.X - l.Size.Width / 2, l.Location.Y - l.Size.Height / 2, l.Size.Width, l.Size.Height)).ToList ();

            Assert.InRange (labels.Count, 2, 99);
            Assert.All (labels, a => Assert.Single (labels, b => b.IntersectsWith (a)));
        }

        [Fact]
        public void Mixing_bars_with_columns_is_explained_and_not_half_drawn ()
        {
            var chart = Charts.With (ChartSeriesType.Bar, 1);
            chart.AddSeries ("Second", ChartSeriesType.Column, 1);

            Assert.Contains ("Bar", chart.Arrange ().Message);
            Assert.Empty (chart.Arrange ().Marks);

            chart.Series[1].Visible = false;
            Assert.Null (chart.Arrange ().Message);
        }

        [Fact]
        public void No_data_shows_the_empty_text ()
        {
            Assert.Equal ("No data", new Chart ().Arrange ().Message);
            Assert.Equal ("No data", Charts.With (ChartSeriesType.Column, null, double.NaN).Arrange ().Message);
            Assert.Null (Charts.With (ChartSeriesType.Column, 0, 0).Arrange ().Message);
        }

        [Fact]
        public void Any_size_can_be_laid_out ()
        {
            foreach (var type in Enum.GetValues<ChartSeriesType> ()) {
                var chart = Charts.With (type, 1e300, -1e300, 5);
                chart.Series[0].ShowLabels = true;
                chart.Title = "Title";
                chart.ValueAxis.Title = chart.CategoryAxis.Title = "Axis";

                foreach (var size in new[] { 0, 1, 10, 40, 90 })
                    Assert.All (chart.Arrange (size, size).Marks, m => Assert.True (float.IsFinite (m.Anchor.X) && float.IsFinite (m.Anchor.Y)));
            }
        }
    }
}
