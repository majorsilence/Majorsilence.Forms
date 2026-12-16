using System;
using System.Collections.Generic;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;

namespace Majorsilence.Forms.Charting
{
    // Counts values into ranges of equal width with round numbers for edges.
    internal static class ChartBins
    {
        private const int Most = 60;
        private const int MostOfWidth = 10000;

        public static List<(double From, double To, int Count)> Count (IEnumerable<double> values, int? about)
        {
            if (about is < 1 or > 1000)
                throw new ArgumentOutOfRangeException (nameof (about), about, "The number of bins must be from 1 to 1000.");

            var sorted = Sort (values);

            if (sorted.Length == 0)
                return [];

            var range = sorted[^1] - sorted[0];
            var step = LinearScale.NiceStep (range > 0 ? range / (about ?? Suggest (sorted, range)) : sorted[0] == 0 ? 1 : Math.Abs (sorted[0]) * 0.1);
            return Count (sorted, step);
        }

        public static List<(double From, double To, int Count)> CountOfWidth (IEnumerable<double> values, double width)
        {
            if (!(width > 0) || double.IsInfinity (width))
                throw new ArgumentOutOfRangeException (nameof (width), width, "The width of a bin must be greater than zero.");

            var sorted = Sort (values);

            if (sorted.Length == 0)
                return [];

            if ((sorted[^1] - sorted[0]) / width > MostOfWidth)
                throw new ArgumentOutOfRangeException (nameof (width), width, $"The values would need more than {MostOfWidth} bins of this width.");

            return Count (sorted, width);
        }

        private static double[] Sort (IEnumerable<double> values) => values.Where (v => ChartPoint.Usable (v) is not null).Order ().ToArray ();

        private static List<(double From, double To, int Count)> Count (double[] sorted, double step)
        {
            var first = Math.Floor (sorted[0] / step + 1e-9);
            var count = Math.Max (1, (int) (Math.Ceiling (sorted[^1] / step - 1e-9) - first));
            var counts = new int[count];

            // A value on an edge is in the bin that starts there, except at the very end.
            foreach (var value in sorted)
                counts[Math.Clamp ((int) Math.Floor (value / step - first + 1e-9), 0, count - 1)]++;

            return counts.Select ((c, i) => ((first + i) * step, (first + i + 1) * step, c)).ToList ();
        }

        // By Freedman and Diaconis, whose width depends on how close together the middle half is, so that a few far values do not put the rest into one bin.
        private static int Suggest (double[] sorted, double range)
        {
            var width = 2 * (ChartBox.At (sorted, 0.75) - ChartBox.At (sorted, 0.25)) / Math.Cbrt (sorted.Length);
            var bins = width > 0 ? range / width : Math.Log2 (sorted.Length) + 1;
            return (int) Math.Clamp (Math.Ceiling (bins), 1, Most);
        }
    }
}
