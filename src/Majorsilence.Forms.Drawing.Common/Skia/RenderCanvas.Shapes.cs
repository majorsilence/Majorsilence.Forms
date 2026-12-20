using System;
using System.Drawing;
using Majorsilence.Forms.Drawing.Drawing2D;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// The GDI+ drawing state a <c>Graphics</c> passes with every shape: antialiasing (its <c>SmoothingMode</c>), the blend
    /// (its <c>CompositingMode</c>) and the origin hatch patterns are aligned to (its <c>RenderingOrigin</c>).
    /// </summary>
    internal readonly record struct RenderPaintOptions (bool Antialias, RenderBlendMode Blend, Point RenderingOrigin);

    // Shapes drawn with Drawing.Common's own brushes and pens: what Graphics' draw calls do, moved here so Graphics no longer
    // builds paints or Skia paths itself (#686 stage 3). The bodies are Graphics', unchanged.
    internal sealed partial class RenderCanvas
    {
        /// <summary>
        /// A paint that may be the per-thread pooled one (a solid brush, a plain pen) or one built for this call (a shader
        /// brush, a dashed or capped pen). Disposing it frees only the latter, so callers can always <c>using</c> it.
        /// </summary>
        internal readonly struct PaintLease : IDisposable
        {
            private readonly bool owns;

            internal PaintLease (SKPaint paint, bool owns)
            {
                Paint = paint;
                this.owns = owns;
            }

            internal SKPaint Paint { get; }

            public static implicit operator SKPaint (PaintLease lease) => lease.Paint;

            public void Dispose ()
            {
                if (owns)
                    Paint.Dispose ();
            }
        }

        /// <summary>The fill paint for <paramref name="brush"/>: the pooled one for a solid colour, a built one otherwise.</summary>
        /// <remarks>
        /// Gradient, hatch and texture brushes build an owned shader per call, which is not safe to pool, so they are
        /// built and disposed. GDI+ applies the rendering origin to hatch (and dither) patterns only -- not to textures or
        /// gradients, which have their own transforms (GFX-17).
        /// </remarks>
        internal static PaintLease FillPaint (Brush brush, in RenderPaintOptions options)
        {
            if (brush is SolidBrush solid)
                return new PaintLease (Fill (solid.Color, options.Antialias, options.Blend), owns: false);

            var paint = brush.CreatePaint ();
            paint.IsAntialias = options.Antialias;
            paint.BlendMode = options.Blend.ToSkia ();

            if (brush is HatchBrush && options.RenderingOrigin != Point.Empty && paint.Shader is { } shader) {
                paint.Shader = shader.WithLocalMatrix (SKMatrix.CreateTranslation (options.RenderingOrigin.X, options.RenderingOrigin.Y));
                shader.Dispose ();
            }

            return new PaintLease (paint, owns: true);
        }

        /// <summary>
        /// Whether <paramref name="pen"/> is expressible by the pooled stroke paint, i.e. it leaves every property the pool
        /// cannot carry at its System.Drawing default.
        /// </summary>
        /// <remarks>
        /// GFX-23: the pool only ever reassigns colour, width, miter and antialiasing on one shared <c>SKPaint</c>. A dash
        /// effect, a non-miter join, a cap, a custom cap or a stroking brush all need state that would have to be built (and
        /// then cleared again) per call, so a pen carrying any of them takes <see cref="Pen.CreatePaint"/> instead. A plain
        /// pen (overwhelmingly the common case, and the one the pool was measured against) takes the pooled path with no
        /// allocation.
        /// </remarks>
        internal static bool IsPooledPen (Pen pen)
            => pen.DashStyle == DashStyle.Solid
                && pen.LineJoin == LineJoin.Miter
                && pen.StartCap == LineCap.Flat
                && pen.EndCap == LineCap.Flat
                && pen.CustomStartCap is null
                && pen.CustomEndCap is null
                && pen.Brush is null or SolidBrush;

        /// <summary>The stroke paint for <paramref name="pen"/>: the pooled one for a plain pen, a built one otherwise (GFX-23).</summary>
        internal static PaintLease StrokePaint (Pen pen, in RenderPaintOptions options)
        {
            if (!IsPooledPen (pen)) {
                var built = pen.CreatePaint ();
                built.IsAntialias = options.Antialias;
                built.BlendMode = options.Blend.ToSkia ();
                return new PaintLease (built, owns: true);
            }

            // Skia defaults StrokeMiter to 4, System.Drawing's Pen.MiterLimit to 10, so a mitred corner on a thick pen
            // was being bevelled off while DrawPath kept it (GFX-23).
            return new PaintLease (Stroke (pen.Color, pen.Width, options.Antialias, options.Blend, pen.MiterLimit), owns: false);
        }

        public void FillRectangle (Brush brush, RectangleF rect, in RenderPaintOptions options)
        {
            // A solid colour is the seam's own pooled fill; a shader brush builds its paint.
            if (brush is SolidBrush solid) {
                FillRectangle (solid.Color, rect.X, rect.Y, rect.Width, rect.Height, options.Antialias, options.Blend);
                return;
            }

            using var paint = FillPaint (brush, options);
            canvas.DrawRect (rect.ToSkia (), paint);
        }

        public void DrawRectangle (Pen pen, RectangleF rect, in RenderPaintOptions options)
        {
            using var paint = StrokePaint (pen, options);
            canvas.DrawRect (rect.ToSkia (), paint);
        }

        public void DrawLine (Pen pen, PointF p1, PointF p2, in RenderPaintOptions options)
        {
            // A plain pen is the pooled stroke, horizontal and vertical lines filled as rectangles (TryLineAsRect).
            if (IsPooledPen (pen)) {
                DrawLine (pen.Color, pen.Width, p1.X, p1.Y, p2.X, p2.Y, options.Antialias, options.Blend, pen.MiterLimit);
                return;
            }

            // Dashes, caps, joins and brush strokes need a paint built from the whole pen (GFX-23).
            using var paint = StrokePaint (pen, options);
            canvas.DrawLine (p1.X, p1.Y, p2.X, p2.Y, paint);
        }

        public void FillEllipse (Brush brush, RectangleF rect, in RenderPaintOptions options)
        {
            using var paint = FillPaint (brush, options);
            canvas.DrawOval (rect.ToSkia (), paint);
        }

        public void DrawEllipse (Pen pen, RectangleF rect, in RenderPaintOptions options)
        {
            using var paint = StrokePaint (pen, options);
            canvas.DrawOval (rect.ToSkia (), paint);
        }

        /// <summary>A rounded rectangle; see <see cref="RoundedRectangleGeometry"/> for how radii that do not fit shrink.</summary>
        public void FillRoundedRectangle (Brush brush, RectangleF rect, float topLeft, float topRight, float bottomRight, float bottomLeft, in RenderPaintOptions options)
        {
            using var rounded = RoundedRectangleGeometry.Create (rect, topLeft, topRight, bottomRight, bottomLeft);
            using var paint = FillPaint (brush, options);
            canvas.DrawRoundRect (rounded, paint);
        }

        /// <inheritdoc cref="FillRoundedRectangle(Brush, RectangleF, float, float, float, float, in RenderPaintOptions)"/>
        public void FillRoundedRectangle (Brush brush, RectangleF rect, float radius, in RenderPaintOptions options)
        {
            using var rounded = RoundedRectangleGeometry.Create (rect, radius);
            using var paint = FillPaint (brush, options);
            canvas.DrawRoundRect (rounded, paint);
        }

        /// <inheritdoc cref="FillRoundedRectangle(Brush, RectangleF, float, float, float, float, in RenderPaintOptions)"/>
        public void DrawRoundedRectangle (Pen pen, RectangleF rect, float topLeft, float topRight, float bottomRight, float bottomLeft, in RenderPaintOptions options)
        {
            using var rounded = RoundedRectangleGeometry.Create (rect, topLeft, topRight, bottomRight, bottomLeft);
            using var paint = StrokePaint (pen, options);
            canvas.DrawRoundRect (rounded, paint);
        }

        /// <inheritdoc cref="FillRoundedRectangle(Brush, RectangleF, float, float, float, float, in RenderPaintOptions)"/>
        public void DrawRoundedRectangle (Pen pen, RectangleF rect, float radius, in RenderPaintOptions options)
        {
            using var rounded = RoundedRectangleGeometry.Create (rect, radius);
            using var paint = StrokePaint (pen, options);
            canvas.DrawRoundRect (rounded, paint);
        }

        public void DrawArc (Pen pen, RectangleF rect, float startAngle, float sweepAngle, in RenderPaintOptions options)
        {
            using var paint = StrokePaint (pen, options);
            using var path = new SKPath ();
            path.AddArc (rect.ToSkia (), startAngle, sweepAngle);
            canvas.DrawPath (path, paint);
        }

        public void DrawPie (Pen pen, RectangleF rect, float startAngle, float sweepAngle, in RenderPaintOptions options)
        {
            using var paint = StrokePaint (pen, options);
            using var path = PiePath (rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);
            canvas.DrawPath (path, paint);
        }

        public void FillPie (Brush brush, RectangleF rect, float startAngle, float sweepAngle, in RenderPaintOptions options)
        {
            using var paint = FillPaint (brush, options);
            using var path = PiePath (rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);
            canvas.DrawPath (path, paint);
        }

        // The wedge: centre, a line out to the arc, the arc, and back. ArcTo with forceMoveTo false joins the arc to the
        // centre; AddArc starts a new contour at the arc instead, and the closed shape is then the arc and its chord - a
        // circle segment, not a slice. GraphicsPath.AddPie builds it the same way.
        private static SKPath PiePath (float x, float y, float width, float height, float startAngle, float sweepAngle)
        {
            var path = new SKPath ();
            path.MoveTo (x + width / 2f, y + height / 2f);
            path.ArcTo (new SKRect (x, y, x + width, y + height), startAngle, sweepAngle, forceMoveTo: false);
            path.Close ();
            return path;
        }

        public void DrawBezier (Pen pen, PointF pt1, PointF pt2, PointF pt3, PointF pt4, in RenderPaintOptions options)
        {
            using var paint = StrokePaint (pen, options);
            using var path = new SKPath ();
            path.MoveTo (pt1.X, pt1.Y);
            path.CubicTo (pt2.X, pt2.Y, pt3.X, pt3.Y, pt4.X, pt4.Y);
            canvas.DrawPath (path, paint);
        }

        /// <summary>
        /// Consecutive cubic Beziers as one path: a per-curve draw call restarts the pen's dash pattern at every join (GFX-23).
        /// </summary>
        public void DrawBeziers (Pen pen, ReadOnlySpan<PointF> points, in RenderPaintOptions options)
        {
            using var paint = StrokePaint (pen, options);
            using var path = new SKPath ();
            SkiaCalls.MoveTo (path, points[0].X, points[0].Y);
            for (int i = 0; i + 3 < points.Length; i += 3)
                SkiaCalls.CubicTo (path, points[i + 1].X, points[i + 1].Y, points[i + 2].X, points[i + 2].Y, points[i + 3].X, points[i + 3].Y);
            canvas.DrawPath (path, paint);
        }

        /// <summary>
        /// A cardinal spline through <paramref name="points"/> from <paramref name="offset"/> to <paramref name="last"/>, with
        /// GDI+'s <paramref name="tension"/> (0 = straight lines).
        /// </summary>
        /// <remarks>
        /// Catmull-Rom, converted to tension-scaled tangents (matches GDI+'s interpretation of the tension parameter): for
        /// each segment P1->P2, the neighbouring points P0 and P3 (clamped to the array ends) give the tangents, subdivided
        /// into a fixed number of steps per segment for a smooth curve.
        /// </remarks>
        public void DrawCurve (Pen pen, ReadOnlySpan<PointF> points, int offset, int last, float tension, in RenderPaintOptions options)
        {
            using var paint = StrokePaint (pen, options);
            using var path = new SKPath ();
            SkiaCalls.MoveTo (path, points[offset].X, points[offset].Y);

            const int stepsPerSegment = 24;
            for (int i = offset; i < last; i++) {
                var p0 = points[Math.Max (i - 1, 0)];
                var p1 = points[i];
                var p2 = points[i + 1];
                var p3 = points[Math.Min (i + 2, points.Length - 1)];

                for (int s = 1; s <= stepsPerSegment; s++) {
                    float t = s / (float) stepsPerSegment;
                    float t2 = t * t;
                    float t3 = t2 * t;

                    float m0x = tension * (p2.X - p0.X);
                    float m0y = tension * (p2.Y - p0.Y);
                    float m1x = tension * (p3.X - p1.X);
                    float m1y = tension * (p3.Y - p1.Y);

                    float h00 = 2 * t3 - 3 * t2 + 1;
                    float h10 = t3 - 2 * t2 + t;
                    float h01 = -2 * t3 + 3 * t2;
                    float h11 = t3 - t2;

                    float x = h00 * p1.X + h10 * m0x + h01 * p2.X + h11 * m1x;
                    float y = h00 * p1.Y + h10 * m0y + h01 * p2.Y + h11 * m1y;

                    SkiaCalls.LineTo (path, x, y);
                }
            }

            canvas.DrawPath (path, paint);
        }

        private static SKPath Polyline (ReadOnlySpan<PointF> points, bool close)
        {
            var path = new SKPath ();
            SkiaCalls.MoveTo (path, points[0].X, points[0].Y);
            for (int i = 1; i < points.Length; i++)
                SkiaCalls.LineTo (path, points[i].X, points[i].Y);
            if (close)
                SkiaCalls.Close (path);
            return path;
        }

        private static SKPath Polyline (ReadOnlySpan<Point> points, bool close)
        {
            var path = new SKPath ();
            SkiaCalls.MoveTo (path, points[0].X, points[0].Y);
            for (int i = 1; i < points.Length; i++)
                SkiaCalls.LineTo (path, points[i].X, points[i].Y);
            if (close)
                SkiaCalls.Close (path);
            return path;
        }

        /// <summary>A closed polygon, filled with Skia's default (winding) rule, as GDI's plain FillPolygon here always has.</summary>
        public void FillPolygon (Brush brush, ReadOnlySpan<PointF> points, in RenderPaintOptions options)
        {
            using var path = Polyline (points, close: true);
            using var paint = FillPaint (brush, options);
            canvas.DrawPath (path, paint);
        }

        /// <inheritdoc cref="FillPolygon(Brush, ReadOnlySpan{PointF}, in RenderPaintOptions)"/>
        public void FillPolygon (Brush brush, ReadOnlySpan<Point> points, in RenderPaintOptions options)
        {
            using var path = Polyline (points, close: true);
            using var paint = FillPaint (brush, options);
            canvas.DrawPath (path, paint);
        }

        public void DrawPolygon (Pen pen, ReadOnlySpan<PointF> points, in RenderPaintOptions options)
        {
            using var path = Polyline (points, close: true);
            using var paint = StrokePaint (pen, options);
            canvas.DrawPath (path, paint);
        }

        public void DrawPolygon (Pen pen, ReadOnlySpan<Point> points, in RenderPaintOptions options)
        {
            using var path = Polyline (points, close: true);
            using var paint = StrokePaint (pen, options);
            canvas.DrawPath (path, paint);
        }

        /// <summary>
        /// An open polyline as one path: the pen's join and dash phase belong to the polyline as a whole, so segment-at-a-time
        /// stroking would give every joint two butt ends and restart the dash at every vertex (GFX-23).
        /// </summary>
        public void DrawLines (Pen pen, ReadOnlySpan<PointF> points, in RenderPaintOptions options)
        {
            using var paint = StrokePaint (pen, options);
            using var path = Polyline (points, close: false);
            canvas.DrawPath (path, paint);
        }

        /// <summary>Strokes the path itself, curves and all (not a polyline through its points, GFX-23).</summary>
        public void DrawPath (Pen pen, GraphicsPath path, in RenderPaintOptions options)
        {
            using var paint = StrokePaint (pen, options);
            canvas.DrawPath (path.ToSKPath (), paint);
        }

        /// <summary>Fills the path itself, with its own fill mode.</summary>
        public void FillPath (Brush brush, GraphicsPath path, in RenderPaintOptions options)
        {
            using var paint = FillPaint (brush, options);

            var skPath = path.ToSKPath ();
            skPath.FillType = path.FillMode == FillMode.Winding ? SKPathFillType.Winding : SKPathFillType.EvenOdd;

            canvas.DrawPath (skPath, paint);
        }

        /// <summary>Fills a region's float shape, aliased like a region clip (GFX-44); an infinite region fills everything.</summary>
        public void FillRegion (Brush brush, Region region, in RenderPaintOptions options)
        {
            using var lease = FillPaint (brush, options);
            SKPaint paint = lease;
            paint.IsAntialias = false;     // a pooled paint is re-armed on every rent

            if (region.IsInfinite ())
                canvas.DrawPaint (paint);
            else
                canvas.DrawPath (region.GetSKPath (), paint);
        }
    }
}
