using System;
using System.Drawing;
using System.IO;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    // Not a check: set MAJORSILENCE_CHART_RENDER_DIR to a folder to write charts there for a person to look at.
    public class RenderSamples
    {
        [Fact]
        public void Write_charts_to_look_at ()
        {
            var directory = Environment.GetEnvironmentVariable ("MAJORSILENCE_CHART_RENDER_DIR");
            Assert.SkipWhen (string.IsNullOrEmpty (directory), "MAJORSILENCE_CHART_RENDER_DIR is not set.");

            void Save (string name, Chart chart)
            {
                using var file = File.Create (Path.Combine (directory!, name + ".png"));
                chart.SavePng (file, new Size (480, 320), 2);
            }

            Chart Months (ChartSeriesType first, ChartSeriesType second)
            {
                var chart = new Chart { Title = "Visitors by month" };
                string[] months = ["January", "February", "March", "April", "May", "June", "July", "August"];
                double?[] a = [120, 98, 143, 170, 210, 260, 310, 295], b = [80, 110, 90, 130, 180, 170, 240, 260];
                chart.ValueAxis.Title = "Visitors";
                chart.CategoryAxis.Title = "Month";

                foreach (var (name, type, values) in new[] { ("North gate", first, a), ("South gate", second, b) }) {
                    var series = chart.Series.Add (name, type);

                    for (var i = 0; i < months.Length; i++)
                        series.Points.Add (months[i], values[i]);
                }

                return chart;
            }

            var columns = Months (ChartSeriesType.Column, ChartSeriesType.Column);
            columns.Series[0].ShowLabels = true;
            columns.ValueAxis.ShowStripes = true;
            Save ("columns", columns);

            var stacked = Months (ChartSeriesType.Column, ChartSeriesType.Column);
            stacked.Stacking = ChartStacking.Percent;
            stacked.Series[0].ShowLabels = stacked.Series[1].ShowLabels = true;
            stacked.Legend.Position = ChartLegendPosition.Right;
            Save ("percent", stacked);

            Save ("bars", Months (ChartSeriesType.Bar, ChartSeriesType.Bar));

            var lines = Months (ChartSeriesType.Spline, ChartSeriesType.StepLine);
            lines.Series[0].Points[3].Value = null;
            lines.Series[0].ShowLabels = true;
            lines.BackColor = Color.FromArgb (30, 30, 34);
            lines.ForeColor = Color.Gainsboro;
            Save ("lines-dark", lines);

            foreach (var type in new[] { ChartSeriesType.Pie, ChartSeriesType.Doughnut }) {
                var chart = new Chart { Title = "Tickets by type" };
                var series = chart.Series.Add ("Tickets", type);
                series.ShowLabels = true;
                series.LabelContent = ChartLabelContent.Percent;

                foreach (var (name, value) in new[] { ("Adult", 46), ("Child", 27), ("Senior", 14), ("Group", 10), ("Staff", 3) })
                    series.Points.Add (name, value);

                chart.Legend.Position = type == ChartSeriesType.Pie ? ChartLegendPosition.Right : ChartLegendPosition.Bottom;
                Save (type.ToString ().ToLowerInvariant (), chart);
            }

            Save ("area", Months (ChartSeriesType.SplineArea, ChartSeriesType.Area));

            foreach (var stacking in new[] { ChartStacking.Stacked, ChartStacking.Percent }) {
                var chart = Months (ChartSeriesType.SplineArea, ChartSeriesType.SplineArea);
                chart.Stacking = stacking;
                chart.Series[0].ShowLabels = chart.Series[1].ShowLabels = true;
                var third = chart.Series.Add ("Boat", ChartSeriesType.Area);

                foreach (var point in chart.Series[1].Points)
                    third.Points.Add (point.Category, point.Category == "May" ? null : 60 + point.Value / 4);

                Save ("area-" + stacking.ToString ().ToLowerInvariant (), chart);
            }

            var random = new Random (7);
            var scatter = new Chart { Title = "Height and weight" };
            scatter.CategoryAxis.Title = "Height (cm)";
            scatter.ValueAxis.Title = "Weight (kg)";
            scatter.ValueAxis.IncludeZero = false;
            scatter.CategoryAxis.ShowGridLines = true;

            foreach (var (name, height) in new[] { ("Group A", 165), ("Group B", 178) }) {
                var series = scatter.Series.Add (name, ChartSeriesType.Scatter);

                for (var i = 0; i < 40; i++) {
                    var x = height + (random.NextDouble () + random.NextDouble () - 1) * 22;
                    series.Points.Add (x, x * 0.9 - 88 + random.NextDouble () * 18);
                }
            }

            Save ("scatter", scatter);

            var bubbles = new Chart { Title = "Towns", BackColor = Color.FromArgb (30, 30, 34), ForeColor = Color.Gainsboro };
            var towns = bubbles.Series.Add ("Towns", ChartSeriesType.Bubble);
            towns.Points.Add (12, 40, 900);
            towns.Points.Add (14, 44, 60);
            towns.Points.Add (25, 61, 2500);
            towns.Points.Add (38, 30, 400);
            towns.Points.Add (51, 72, 5200);
            towns.ShowLabels = true;
            Save ("bubble-dark", bubbles);

            var combined = Months (ChartSeriesType.Column, ChartSeriesType.Line);
            combined.Title = "Visitors and average spend";
            combined.Series[1].Name = "Spend";
            combined.Series[1].UseSecondaryAxis = true;
            combined.SecondaryValueAxis.Title = "Spend per visit";
            combined.SecondaryValueAxis.LabelFormat = "$0.00";

            foreach (var point in combined.Series[1].Points)
                point.Value /= 20;

            Save ("combined", combined);

            var growth = new Chart { Title = "Downloads" };
            growth.ValueAxis.Logarithmic = true;
            growth.CategoryAxis.Kind = ChartAxisKind.DateTime;
            var downloads = growth.Series.Add ("Downloads", ChartSeriesType.Line);
            downloads.ShowMarkers = false;

            for (var day = 0; day < 300; day += 3)
                downloads.Points.Add (new DateTime (2026, 1, 20).AddDays (day), 4 * Math.Pow (1.032, day) * (0.8 + random.NextDouble () * 0.4));

            Save ("log-dates", growth);

            var deliveries = new Chart { Title = "Deliveries" };
            deliveries.CategoryAxis.Kind = ChartAxisKind.DateTime;
            var days = deliveries.Series.Add ("Deliveries", ChartSeriesType.Column);

            foreach (var day in new[] { 1, 2, 3, 4, 5, 8, 9, 10, 11, 12 })
                days.Points.Add (new DateTime (2026, 6, day), 20 + day * 3 % 17);

            Save ("date-columns", deliveries);

            var sideways = Months (ChartSeriesType.Bar, ChartSeriesType.Bar);
            sideways.Series[1].UseSecondaryAxis = true;
            sideways.SecondaryValueAxis.Title = "South gate";
            Save ("bars-two-axes", sideways);
        }
    }
}
