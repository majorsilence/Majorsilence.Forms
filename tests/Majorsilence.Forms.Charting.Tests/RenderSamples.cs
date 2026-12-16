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
        }
    }
}
