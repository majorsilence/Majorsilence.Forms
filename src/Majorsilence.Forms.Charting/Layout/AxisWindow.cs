using System;

namespace Majorsilence.Forms.Charting.Layout
{
    // An axis and the part of it that is shown. Both scales are the same one when it is not zoomed.
    internal sealed record AxisWindow (ChartAxis Axis, AxisScale Full, AxisScale Shown, double Smallest)
    {
        public bool IsZoomed => !ReferenceEquals (Full, Shown);

        // The limits to zoom to for a part of what is shown, where 0 to 1 is all of it. Null is the whole axis.
        public (double From, double To)? Part (double from, double to)
        {
            var start = Full.Fraction (Shown.Minimum);
            var length = Full.Fraction (Shown.Maximum) - start;

            // As far in as it goes: shortening it again would only move it.
            if (to - from < 1 && length <= Smallest * 1.000001)
                return Axis.View;

            return Fit (Full, Smallest, start + from * length, start + to * length);
        }

        // Moves a part, given in fractions of the whole, to be inside it. Null when nothing is left out.
        public static (double From, double To)? Fit (AxisScale full, double smallest, double from, double to)
        {
            var length = Math.Max (to - from, Math.Min (smallest, 1));

            // Coordinates are floats, so zooming out by as much as in can end a little short.
            if (!(length < 1 - 1e-5))
                return null;

            from = Math.Clamp ((from + to - length) / 2, 0, 1 - length);
            return (full.ValueAt (from), full.ValueAt (from + length));
        }

        // The same for limits given as values.
        public static (double From, double To)? Fit (AxisScale full, double smallest, (double From, double To)? view)
            => view is { } v ? Fit (full, smallest, full.Fraction (v.From), full.Fraction (v.To)) : null;
    }

    // Categories by their number: the first is from 0 to 1.
    internal sealed class CategoryScale : AxisScale
    {
        public CategoryScale (double minimum, double maximum) : base (minimum, maximum, Array.Empty<double> ())
        {
        }

        public override string Format (double tick, string? format, bool percent) => string.Empty;
    }
}
