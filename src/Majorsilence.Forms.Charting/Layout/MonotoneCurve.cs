using System;
using System.Drawing;

namespace Majorsilence.Forms.Charting.Layout
{
    // Monotone cubic interpolation (F. N. Fritsch and R. E. Carlson, 1980), as Bezier control points. A cardinal
    // spline, which is what Graphics.DrawCurve draws, bulges past the data: a series that never drops
    // below zero would be drawn dipping below it.
    internal static class MonotoneCurve
    {
        // Points must have strictly increasing X. Returns 3n - 2 points, the form Graphics.DrawBeziers takes.
        public static PointF[] ToBeziers (PointF[] points)
        {
            var n = points.Length;

            if (n < 2)
                return points;

            var slopes = new double[n - 1];

            for (var i = 0; i < n - 1; i++)
                slopes[i] = ((double) points[i + 1].Y - points[i].Y) / ((double) points[i + 1].X - points[i].X);

            var tangents = new double[n];
            tangents[0] = slopes[0];
            tangents[n - 1] = slopes[n - 2];

            for (var i = 1; i < n - 1; i++)
                tangents[i] = slopes[i - 1] * slopes[i] <= 0 ? 0 : (slopes[i - 1] + slopes[i]) / 2;

            for (var i = 0; i < n - 1; i++) {
                if (slopes[i] == 0) {
                    tangents[i] = tangents[i + 1] = 0;
                    continue;
                }

                var a = tangents[i] / slopes[i];
                var b = tangents[i + 1] / slopes[i];
                var length = a * a + b * b;

                if (length > 9) {
                    var limit = 3 / Math.Sqrt (length);
                    tangents[i] = limit * a * slopes[i];
                    tangents[i + 1] = limit * b * slopes[i];
                }
            }

            var result = new PointF[3 * n - 2];
            result[0] = points[0];

            for (var i = 0; i < n - 1; i++) {
                var third = (points[i + 1].X - points[i].X) / 3;
                result[3 * i + 1] = new PointF (points[i].X + third, (float) (points[i].Y + tangents[i] * third));
                result[3 * i + 2] = new PointF (points[i + 1].X - third, (float) (points[i + 1].Y - tangents[i + 1] * third));
                result[3 * i + 3] = points[i + 1];
            }

            return result;
        }
    }
}
