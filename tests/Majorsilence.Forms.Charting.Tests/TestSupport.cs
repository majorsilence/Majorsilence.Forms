using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

// The platform backend and Theme are process-wide.
[assembly: CollectionBehavior (DisableTestParallelization = true)]

namespace Majorsilence.Forms.Charting.Tests
{
    internal static class TestBackend
    {
        [ModuleInitializer]
        internal static void Initialize () => Platform.Backend = new HeadlessPlatformBackend ();
    }

    internal static class Charts
    {
        // Every character is 7 wide and every line 14 high, so layout tests do not depend on the machine's fonts.
        public static ChartLayout Arrange (this Chart chart, int width = 400, int height = 300)
            => ChartLayout.Create (chart, new SizeF (width, height), chart.Font, chart.Font, (text, _) => new SizeF (text.Length * 7, 14));

        public static Chart With (ChartSeriesType type, params double?[] values)
        {
            var chart = new Chart ();
            chart.AddSeries ("First", type, values);
            return chart;
        }

        public static ChartSeries AddSeries (this Chart chart, string name, ChartSeriesType type, params double?[] values)
        {
            var series = chart.Series.Add (name, type);

            for (var i = 0; i < values.Length; i++)
                series.Points.Add (((char) ('A' + i)).ToString (), values[i]);

            return series;
        }

        public static ChartSeries AddPoints (this Chart chart, string name, ChartSeriesType type, params (double X, double? Value)[] points)
        {
            var series = chart.Series.Add (name, type);

            foreach (var (x, value) in points)
                series.Points.Add (x, value);

            return series;
        }

        public static BarMark[] Bars (this ChartLayout layout) => layout.Marks.OfType<BarMark> ().ToArray ();

        public static MarkerMark[] Markers (this ChartLayout layout) => layout.Marks.OfType<MarkerMark> ().ToArray ();

        public static SliceMark[] Slices (this ChartLayout layout) => layout.Marks.OfType<SliceMark> ().ToArray ();
    }
}
