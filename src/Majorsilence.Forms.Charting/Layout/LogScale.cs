using System;
using System.Collections.Generic;
using System.Globalization;

namespace Majorsilence.Forms.Charting.Layout
{
    // Equal distances are equal ratios. Covers whole powers of ten unless the limits are fixed.
    internal sealed class LogScale : AxisScale
    {
        private readonly double low;
        private readonly double range;

        private LogScale (double minimum, double maximum, IReadOnlyList<double> ticks) : base (minimum, maximum, ticks)
        {
            low = Math.Log10 (minimum);
            range = Math.Log10 (maximum) - low;
        }

        // Zero and below are infinitely far down, so they are put at the bottom: that is where a column starts.
        public override double Fraction (double value) => value <= 0 ? 0 : (Math.Log10 (value) - low) / range;

        public override double ValueAt (double fraction) => Math.Pow (10, low + fraction * range);

        // The data must be greater than zero. A fixed limit that is not is ignored.
        public static LogScale Create (double dataMinimum, double dataMaximum, int targetTicks, double? fixedMinimum = null, double? fixedMaximum = null)
        {
            var minimum = fixedMinimum is > 0 ? fixedMinimum.Value : Power (Math.Floor (Math.Log10 (dataMinimum) + 1e-9));
            var maximum = fixedMaximum is > 0 && fixedMaximum > minimum ? fixedMaximum.Value : Power (Math.Ceiling (Math.Log10 (dataMaximum) - 1e-9));

            if (!(maximum > minimum))
                maximum = minimum * 10;

            var first = (int) Math.Floor (Math.Log10 (minimum) + 1e-9);
            var last = (int) Math.Ceiling (Math.Log10 (maximum) - 1e-9);
            var decades = last - first;

            // A short range also gets 2 and 5 of each power; a long one skips powers.
            double[] multiples = decades * 3 <= Math.Max (targetTicks, 3) ? [1, 2, 5] : [1];
            var every = Math.Max (1, (int) Math.Ceiling (decades / (double) Math.Max (1, targetTicks)));
            var ticks = new List<double> ();

            for (var power = first; power <= last; power += every) {
                foreach (var multiple in multiples) {
                    var tick = multiple * Power (power);

                    if (tick >= minimum * (1 - 1e-9) && tick <= maximum * (1 + 1e-9))
                        ticks.Add (tick);
                }
            }

            // Zoomed in between two of those there is nothing to read, so the ticks are at equal distances.
            if (ticks.Count < 2)
                return new LogScale (minimum, maximum, LinearScale.Create (minimum, maximum, targetTicks, minimum, maximum).Ticks);

            return new LogScale (minimum, maximum, ticks);
        }

        private static double Power (double exponent) => Math.Pow (10, exponent);

        public override string Format (double tick, string? format, bool percent)
        {
            if (format is not null)
                return tick.ToString (format, CultureInfo.CurrentCulture);

            return tick is >= 1e-4 and < 1e9
                ? tick.ToString ("#,0.####", CultureInfo.CurrentCulture)
                : tick.ToString ("0E+0", CultureInfo.CurrentCulture);
        }
    }
}
