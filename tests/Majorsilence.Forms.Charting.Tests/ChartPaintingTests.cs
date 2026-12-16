using System.Drawing;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    // What the geometry cannot show: the order things are drawn in, and how they are filled.
    public class ChartPaintingTests
    {
        private static readonly Size size = new (400, 300);

        private static Color At (Chart chart, PointF location)
        {
            using var image = chart.ToBitmap (size);
            return image.GetPixel ((int) location.X, (int) location.Y);
        }

        private static Layout.ChartLayout Arranged (Chart chart)
        {
            chart.Size = size;
            return chart.CurrentLayout ();
        }

        private static Chart Plain () => new () { BackColor = Color.White, Palette = [Color.FromArgb (200, 0, 0), Color.FromArgb (0, 0, 200)] };

        [Fact]
        public void An_area_is_filled_lightly_and_a_stacked_one_fully ()
        {
            using var chart = Plain ();
            chart.ValueAxis.ShowGridLines = false;
            chart.AddSeries ("A", ChartSeriesType.Area, 100, 100, 100);
            var area = Arranged (chart).Areas[0];
            var inside = new PointF (area.Upper[0].X + 30, (area.Upper[0].Y + area.Lower[0].Y) / 2);

            var light = At (chart, inside);
            Assert.Equal (light.G, light.B);
            Assert.InRange (light.G, 180, 220);

            chart.Stacking = ChartStacking.Stacked;
            Assert.Equal (Color.FromArgb (255, 200, 0, 0), At (chart, inside));
        }

        [Fact]
        public void A_small_bubble_is_drawn_over_a_large_one_that_comes_after_it ()
        {
            using var chart = Plain ();
            var series = chart.Series.Add ("Towns", ChartSeriesType.Bubble);
            series.Points.Add (5, 50, 60);
            series.Points.Add (5, 50, 5000);
            series.Points.Add (9, 50, 60);
            series.Points[0].Color = Color.FromArgb (0, 120, 0);
            var small = Arranged (chart).Markers ()[0];
            var center = At (chart, small.Center);

            Assert.True (center.G > center.R, $"The large bubble covers the small one: {center}");
        }

        [Fact]
        public void Columns_are_in_front_of_an_area ()
        {
            using var chart = Plain ();
            chart.AddSeries ("Columns", ChartSeriesType.Column, 60, 60);
            chart.AddSeries ("Area", ChartSeriesType.Area, 100, 100);
            var bar = Arranged (chart).Bars ()[0];
            var location = new PointF (bar.Bounds.Right - 4, bar.Bounds.Bottom - 10);

            Assert.Equal (Color.FromArgb (255, 200, 0, 0), At (chart, location));
        }
    }
}
