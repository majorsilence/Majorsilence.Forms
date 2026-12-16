using System;
using System.Collections.Generic;
using System.Linq;

namespace Majorsilence.Forms.Charting
{
    /// <summary>How a set of values is spread, for a box plot.</summary>
    public sealed class ChartBox
    {
        /// <summary>Initializes a box from numbers that are already known.</summary>
        /// <param name="lower">The end of the lower whisker.</param>
        /// <param name="firstQuartile">The value a quarter of the way up.</param>
        /// <param name="median">The value in the middle.</param>
        /// <param name="thirdQuartile">The value three quarters of the way up.</param>
        /// <param name="upper">The end of the upper whisker.</param>
        /// <param name="outliers">Values beyond the whiskers, each of which is drawn.</param>
        public ChartBox (double lower, double firstQuartile, double median, double thirdQuartile, double upper, IEnumerable<double>? outliers = null)
        {
            if (!(lower <= firstQuartile && firstQuartile <= median && median <= thirdQuartile && thirdQuartile <= upper) || ChartPoint.Usable (lower) is null || ChartPoint.Usable (upper) is null)
                throw new ArgumentException ("The numbers of a box must be in order, from the lower whisker to the upper.");

            (Lower, FirstQuartile, Median, ThirdQuartile, Upper) = (lower, firstQuartile, median, thirdQuartile, upper);
            Outliers = outliers?.Where (v => ChartPoint.Usable (v) is not null).ToArray () ?? [];
        }

        /// <summary>Works a box out from values. Null when there are none.</summary>
        /// <remarks>The quartiles are interpolated between values, as the QUARTILE.INC function of spreadsheets does. The whiskers reach the furthest values within one and a
        /// half times the height of the box, and those beyond are outliers.</remarks>
        public static ChartBox? FromValues (IEnumerable<double> values)
        {
            ArgumentNullException.ThrowIfNull (values);
            var sorted = values.Where (v => ChartPoint.Usable (v) is not null).Order ().ToArray ();

            if (sorted.Length == 0)
                return null;

            var (first, third) = (At (sorted, 0.25), At (sorted, 0.75));
            var reach = 1.5 * (third - first);
            var inside = sorted.Where (v => v >= first - reach && v <= third + reach).ToArray ();

            // With few values a quartile can be between an outlier and the rest, so a whisker can have nothing to reach.
            return new ChartBox (Math.Min (inside[0], first), first, At (sorted, 0.5), third, Math.Max (inside[^1], third), sorted.Where (v => v < first - reach || v > third + reach));
        }

        internal static double At (double[] sorted, double part)
        {
            var place = part * (sorted.Length - 1);
            var below = (int) place;
            return below + 1 < sorted.Length ? sorted[below] + (sorted[below + 1] - sorted[below]) * (place - below) : sorted[below];
        }

        /// <summary>Gets the end of the lower whisker.</summary>
        public double Lower { get; }

        /// <summary>Gets the value a quarter of the way up: the bottom of the box.</summary>
        public double FirstQuartile { get; }

        /// <summary>Gets the value in the middle.</summary>
        public double Median { get; }

        /// <summary>Gets the value three quarters of the way up: the top of the box.</summary>
        public double ThirdQuartile { get; }

        /// <summary>Gets the end of the upper whisker.</summary>
        public double Upper { get; }

        /// <summary>Gets the values beyond the whiskers.</summary>
        public IReadOnlyList<double> Outliers { get; }
    }
}
