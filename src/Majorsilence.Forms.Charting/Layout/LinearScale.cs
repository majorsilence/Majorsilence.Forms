using System;
using System.Collections.Generic;
using System.Globalization;

namespace Majorsilence.Forms.Charting.Layout
{
    // The value axis: a range with round tick values. Knows nothing about pixels.
    internal sealed class LinearScale
    {
        private LinearScale (double minimum, double maximum, double step)
        {
            Minimum = minimum;
            Maximum = maximum;
            Step = step;

            // Counted in whole steps and multiplied, never accumulated: adding 0.1 ten times is not 1.
            var first = Math.Ceiling (minimum / step - 1e-9);
            var last = Math.Floor (maximum / step + 1e-9);
            var ticks = new List<double> ();

            for (var i = first; i <= last && ticks.Count < 1000; i++)
                ticks.Add (i == 0 ? 0 : i * step);   // not -0, which formats as "-0"

            Ticks = ticks;
        }

        public double Minimum { get; }

        public double Maximum { get; }

        public double Step { get; }

        public IReadOnlyList<double> Ticks { get; }

        // 0 at Minimum and 1 at Maximum; outside that for a value beyond a fixed limit.
        public double Fraction (double value) => (value - Minimum) / (Maximum - Minimum);

        public static LinearScale Create (double dataMinimum, double dataMaximum, int targetTicks, double? fixedMinimum = null, double? fixedMaximum = null)
        {
            var low = fixedMinimum ?? dataMinimum;
            var high = fixedMaximum ?? dataMaximum;

            if (fixedMaximum is not null && high <= low && fixedMinimum is not null) {
                fixedMaximum = null;
                high = dataMaximum;
            }

            if (!(high > low)) {
                // One distinct value, or data entirely outside the one fixed limit: open a range on the free side.
                var span = low == 0 ? 1 : Math.Abs (low) * 0.1;

                if (fixedMaximum is not null && fixedMinimum is null)
                    low = high - span;
                else if (fixedMinimum is not null || low == 0)
                    high = low + span;
                else {
                    high = low + span;
                    low -= span;
                }
            }

            var step = NiceStep ((high - low) / Math.Max (1, targetTicks));

            return new LinearScale (
                fixedMinimum ?? Math.Floor (low / step + 1e-9) * step,
                fixedMaximum ?? Math.Ceiling (high / step - 1e-9) * step,
                step);
        }

        // The smallest of 1, 2, 2.5 or 5 times a power of ten that is not below the given size.
        internal static double NiceStep (double rough)
        {
            var power = Math.Pow (10, Math.Floor (Math.Log10 (rough)));

            if (power == 0 || double.IsInfinity (power))
                return rough;

            foreach (var multiple in multiples) {
                if (multiple * power >= rough * (1 - 1e-9))
                    return multiple * power;
            }

            return 10 * power;
        }

        private static readonly double[] multiples = [1, 2, 2.5, 5];

        public string Format (double tick, string? format, bool percent)
        {
            if (format is not null)
                return tick.ToString (format, CultureInfo.CurrentCulture);

            var step = percent ? Step * 100 : Step;

            if (step < 1e-6 || Math.Max (Math.Abs (Minimum), Math.Abs (Maximum)) >= 1e15)
                return tick.ToString (percent ? "P" : "G4", CultureInfo.CurrentCulture);

            // As many decimals as the step needs, so no two labels read the same.
            var decimals = 0;

            while (decimals < 8 && Math.Abs (step - Math.Round (step, decimals)) > step * 1e-6)
                decimals++;

            return tick.ToString ((percent ? "P" : "N") + decimals.ToString (CultureInfo.InvariantCulture), CultureInfo.CurrentCulture);
        }
    }
}
