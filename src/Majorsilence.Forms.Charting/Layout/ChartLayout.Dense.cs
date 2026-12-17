using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Majorsilence.Forms.Charting.Layout
{
    // Charts with more points than there is room to see. Every point keeps its mark, so that tooltips, the keyboard and screen readers have
    // all of them. Only what would not show is not drawn.
    internal sealed partial class ChartLayout
    {
        internal const int Many = 5000;      // shapes, above which those that would not show are looked for
        private const float Closest = 4;     // between markers, on average; nearer than this they run together
        private const float Column = 0.5f;   // one pixel of a screen at twice the size

        private int measured_every = 1;   // with a great many categories, only every so many are measured, and so can be labelled

        // Which points of a line to draw, or null for all. In each column of pixels a line covers what is between its lowest and highest point
        // there, and it enters at the first and leaves at the last, so those four draw the same picture as all of them (as in Jugel and others,
        // "M4: A Visualization-Oriented Time Series Data Aggregation", 2014). Out of view it keeps the two nearest on each side, which is
        // what a curve into the plot depends on. The lower edge of a range or a stacked area counts as much as the upper.
        internal static int[]? Thin (PointF[] points, float[]? lower, float left, float right)
        {
            var most = 4 * ((right - left) / Column + 2);

            if (points.Length <= most)
                return null;

            var first = 0;
            var last = points.Length - 1;

            while (first < last && points[first + 1].X < left)
                first++;

            while (last > first && points[last - 1].X > right)
                last--;

            (first, last) = (Math.Max (0, first - 1), Math.Min (points.Length - 1, last + 1));

            var kept = new List<int> ();
            Span<int> chosen = stackalloc int[6];

            for (var start = first; start <= last;) {
                var column = MathF.Floor ((points[start].X - left) / Column);
                var end = start;
                var (low, high, low_under, high_under) = (start, start, start, start);

                for (; end <= last && MathF.Floor ((points[end].X - left) / Column) == column; end++) {
                    low = points[end].Y < points[low].Y ? end : low;
                    high = points[end].Y > points[high].Y ? end : high;

                    if (lower is not null) {
                        low_under = lower[end] < lower[low_under] ? end : low_under;
                        high_under = lower[end] > lower[high_under] ? end : high_under;
                    }
                }

                (chosen[0], chosen[1], chosen[2], chosen[3], chosen[4], chosen[5]) = (start, low, high, low_under, high_under, end - 1);
                chosen.Sort ();

                foreach (var i in chosen) {
                    if (kept.Count == 0 || kept[^1] < i)
                        kept.Add (i);
                }

                start = end;
            }

            return [.. kept];
        }

        // Columns thinner than a pixel that start at the same place: the longest covers the others.
        private void HideCoveredBars ()
        {
            if (marks.Count <= Many)
                return;

            var longest = new Dictionary<(ChartSeries, int, bool, Color), ChartMark> ();

            foreach (var mark in marks) {
                if (!(mark.Series.ChartType is ChartSeriesType.Column or ChartSeriesType.Bar) || IsStacked (mark.Series) || Thickness (mark) > 1)
                    continue;

                var key = (mark.Series, (int) MathF.Floor (mark.Place / Column), mark.Rises, mark.Color);

                if (longest.TryGetValue (key, out var other)) {
                    var shorter = Length (mark) > Length (other) ? other : mark;
                    shorter.Hidden = true;

                    if (shorter == mark)
                        continue;
                }

                longest[key] = mark;
            }

            float Thickness (ChartMark mark) => Horizontal ? mark.Bounds.Height : mark.Bounds.Width;

            float Length (ChartMark mark) => Horizontal ? mark.Bounds.Width : mark.Bounds.Height;
        }

        // Where the markers of a scatter chart lie all over one another, enough of them to cover the same places. What each covers is noted on a
        // grid of one unit, for the last series first, as that is drawn over the others. Within a series they are taken in a mixed
        // order: along the axis, each would stick out a little from under the next.
        private void HideCoveredMarkers ()
        {
            if (marks.Count <= Many)
                return;

            var clip = Rectangle.FromLTRB ((int) MathF.Floor (Clip.Left), (int) MathF.Floor (Clip.Top), (int) MathF.Ceiling (Clip.Right), (int) MathF.Ceiling (Clip.Bottom));
            var covered = new bool[clip.Width * clip.Height];

            foreach (var marker in marks.OfType<MarkerMark> ().Where (m => m.Series.ChartType == ChartSeriesType.Scatter).GroupBy (m => m.Series).Reverse ().SelectMany (g => Mixed (g.ToArray ()))) {
                var radius = marker.Radius + MarkerRing;
                var center = marker.Center;
                var (top, bottom) = (Math.Max (clip.Top, (int) MathF.Floor (center.Y - radius)), Math.Min (clip.Bottom - 1, (int) MathF.Floor (center.Y + radius)));
                var (left, right) = (Math.Max (clip.Left, (int) MathF.Floor (center.X - radius)), Math.Min (clip.Right - 1, (int) MathF.Floor (center.X + radius)));
                var shows = false;

                for (var y = top; y <= bottom; y++) {
                    for (var x = left; x <= right; x++) {
                        var (dx, dy) = (x + 0.5f - center.X, y + 0.5f - center.Y);
                        ref var square = ref covered[(y - clip.Top) * clip.Width + x - clip.Left];

                        // By its middle, so that a marker covers another at the same place.
                        if (!square && dx * dx + dy * dy <= radius * radius)
                            shows = square = true;
                    }
                }

                marker.Hidden = !shows;
            }

            // Every one once, because the step is a prime that does not divide how many there are.
            static IEnumerable<MarkerMark> Mixed (MarkerMark[] all)
            {
                var step = all.Length % 7919 == 0 ? 7907 : 7919;

                for (var i = 0; i < all.Length; i++)
                    yield return all[(int) ((long) i * step % all.Length)];
            }
        }

        // Only those that can be labelled, when there are far more than that: measuring is most of the work for a long list of names.
        private List<SizeF> MeasureCategories (float length)
        {
            if (categories.Count <= 200)
                return categories.Select (Measure).ToList ();

            // Labels are at least the height of a line apart, whichever way they are turned.
            measured_every = Math.Max (1, (int) (shown_categories * line_height / Math.Max (1, length)));

            return categories.Select ((name, i) => i % measured_every == 0 && i + 1 > first_category && i < first_category + shown_categories ? Measure (name) : SizeF.Empty).ToList ();
        }
    }
}
