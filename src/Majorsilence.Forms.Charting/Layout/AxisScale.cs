using System;
using System.Collections.Generic;

namespace Majorsilence.Forms.Charting.Layout
{
    // A range of values with the ticks to label. Knows nothing about pixels.
    internal abstract class AxisScale
    {
        protected AxisScale (double minimum, double maximum, IReadOnlyList<double> ticks)
        {
            Minimum = minimum;
            Maximum = maximum;
            Ticks = ticks;
        }

        public double Minimum { get; }

        public double Maximum { get; }

        public IReadOnlyList<double> Ticks { get; }

        // 0 at Minimum and 1 at Maximum; outside that for a value beyond a fixed limit.
        public virtual double Fraction (double value) => (value - Minimum) / (Maximum - Minimum);

        // The other way round.
        public virtual double ValueAt (double fraction) => Minimum + fraction * (Maximum - Minimum);

        public abstract string Format (double tick, string? format, bool percent);
    }
}
