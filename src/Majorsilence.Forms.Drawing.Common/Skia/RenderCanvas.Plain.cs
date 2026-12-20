using System.Drawing;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>A path built point by point, for the shapes the core's renderers draw (#686 stage 4).</summary>
    /// <remarks>
    /// A thin owner of the engine's path: the renderers build one, fill or stroke it, and dispose of it, as they did
    /// the <c>SKPath</c> it replaces, so it adds no allocation of its own.
    /// </remarks>
    internal sealed class RenderPath : IDisposable
    {
        internal SKPath SkiaPath { get; } = new ();

        public void MoveTo (float x, float y) => SkiaCalls.MoveTo (SkiaPath, x, y);

        // Through SkiaCalls, which keeps the call out of a caller's loop frame on 32-bit Windows (Skia32BitStackTests).
        public void LineTo (float x, float y) => SkiaCalls.LineTo (SkiaPath, x, y);

        public void QuadTo (float x1, float y1, float x2, float y2) => SkiaPath.QuadTo (x1, y1, x2, y2);

        public void CubicTo (float x1, float y1, float x2, float y2, float x3, float y3) => SkiaPath.CubicTo (x1, y1, x2, y2, x3, y3);

        // An arc of the ellipse in the box, from startAngle through sweepAngle degrees (clockwise, 0 along +x), joined to the
        // contour by a line unless forceMoveTo starts a new one: SKPath.ArcTo's oval form.
        public void ArcTo (float left, float top, float right, float bottom, float startAngle, float sweepAngle, bool forceMoveTo)
            => SkiaPath.ArcTo (new SKRect (left, top, right, bottom), startAngle, sweepAngle, forceMoveTo);

        public void Close () => SkiaPath.Close ();

        public void Dispose () => SkiaPath.Dispose ();
    }

    /// <summary>How a line is stroked: its width, the shape of its ends and corners, and the miter limit.</summary>
    /// <remarks>The defaults are a fresh <c>SKPaint</c>'s, so a stroke built from a width alone draws what one did.</remarks>
    internal readonly record struct RenderStroke (float Width, RenderStrokeCap Cap = RenderStrokeCap.Butt,
        RenderStrokeJoin Join = RenderStrokeJoin.Miter, float Miter = 4f);

    // Shapes in one plain colour, for the core's renderers. Each draws with the pooled fill or stroke paint, set
    // in full for the call, in place of the SKPaint a renderer used to create per paint.
    internal sealed partial class RenderCanvas
    {
        [ThreadStatic]
        private static SKPaint? t_styled_stroke;

        private static SKPaint StyledStroke (Color color, in RenderStroke stroke, bool antialias)
        {
            var paint = t_styled_stroke ??= new SKPaint { Style = SKPaintStyle.Stroke };
            paint.Color = SystemColorPalette.ToSKColor (color);
            paint.StrokeWidth = stroke.Width;
            paint.StrokeCap = stroke.Cap.ToSkia ();
            paint.StrokeJoin = stroke.Join.ToSkia ();
            paint.StrokeMiter = stroke.Miter;
            paint.IsAntialias = antialias;
            return paint;
        }

        /// <summary>Intersects the clip with <paramref name="path"/>, in its default winding fill.</summary>
        public void ClipPath (RenderPath path, bool antialias)
            => canvas.ClipPath (path.SkiaPath, SKClipOperation.Intersect, antialias);

        /// <summary>
        /// Draws pixels lent by an Image or Icon (<c>GetSKBitmap</c>) into <paramref name="rect"/> without wrapping them:
        /// a Bitmap around them would own, and could dispose, the image's own pixels.
        /// </summary>
        internal void DrawPixels (SKBitmap pixels, Rectangle rect, bool disabled = false)
            => SkiaPrimitives.DrawBitmap (canvas, pixels, new SKRect (rect.X, rect.Y, rect.Right, rect.Bottom), disabled);

        public void FillPath (Color color, RenderPath path, bool antialias = false)
            => canvas.DrawPath (path.SkiaPath, Fill (color, antialias, RenderBlendMode.SrcOver));

        public void StrokePath (Color color, in RenderStroke stroke, RenderPath path, bool antialias = false)
            => canvas.DrawPath (path.SkiaPath, StyledStroke (color, stroke, antialias));

        // A rounded rectangle by its edges, with the corners' x and y radii.
        public void FillRoundRectangle (Color color, float left, float top, float right, float bottom, float rx, float ry,
            bool antialias = false)
            => canvas.DrawRoundRect (new SKRect (left, top, right, bottom), rx, ry, Fill (color, antialias, RenderBlendMode.SrcOver));

        public void StrokeRoundRectangle (Color color, in RenderStroke stroke, float left, float top, float right, float bottom,
            float rx, float ry, bool antialias = false)
            => canvas.DrawRoundRect (new SKRect (left, top, right, bottom), rx, ry, StyledStroke (color, stroke, antialias));

        public void FillCircle (Color color, float cx, float cy, float radius, bool antialias = false)
            => canvas.DrawCircle (cx, cy, radius, Fill (color, antialias, RenderBlendMode.SrcOver));

        public void StrokeCircle (Color color, in RenderStroke stroke, float cx, float cy, float radius, bool antialias = false)
            => canvas.DrawCircle (cx, cy, radius, StyledStroke (color, stroke, antialias));

        // A stroked line with the stroke's caps, never filled as a rectangle (DrawLine's shortcut is for flat caps only).
        public void StrokeLine (Color color, in RenderStroke stroke, float x0, float y0, float x1, float y1, bool antialias = false)
            => canvas.DrawLine (x0, y0, x1, y1, StyledStroke (color, stroke, antialias));

        // A point drawn with the stroke: a dot as wide as the stroke, round with round caps.
        public void DrawPoint (Color color, in RenderStroke stroke, float x, float y, bool antialias = false)
            => canvas.DrawPoint (x, y, StyledStroke (color, stroke, antialias));

        // Clears to transparent black (all zero), where Clear (Color.Transparent) would leave transparent white.
        public void Clear () => canvas.Clear ();

        /// <summary>Fills <paramref name="rect"/> with <paramref name="shader"/>, antialiased.</summary>
        public void FillRectangle (RectangleF rect, RenderShader shader)
            => SkiaPrimitives.FillWithShader (canvas, rect.ToSkia (), shader.SkiaShader);

        /// <summary>
        /// Saves the canvas and clips it to the rounded box, antialiased; a box with no radii is only saved. Pair with
        /// <see cref="Restore"/>.
        /// </summary>
        public void SaveAndClipRoundRectangle (int x, int y, int width, int height, RenderCornerRadii radii)
            => SkiaPrimitives.SaveAndClipRoundRect (canvas, x, y, width, height, radii);

        [ThreadStatic]
        private static SKPaint? t_opacity_paint;

        // Draws a buffer at (x, y), faded to `alpha`: how a parent composites a child's surface, which a CSS opacity
        // fades as a whole.
        public void DrawBuffer (RenderBuffer buffer, float x, float y, byte alpha = 255)
        {
            SKPaint? paint = null;

            if (alpha < 255) {
                paint = t_opacity_paint ??= new SKPaint ();
                paint.Color = new SKColor (255, 255, 255, alpha);
            }

            canvas.DrawBitmap (buffer.Bitmap, x, y, paint);
        }

        // A control's Region as its window region (upstream's SetWindowRgn, CTL-23): the region's own pixel outline,
        // scaled to device pixels and moved to where the control sits, with soft edges. Skia treats an empty path as no
        // clip at all, so an empty region clips everything explicitly.
        public void ClipWindowRegion (Region region, float scale, float dx, float dy)
        {
            var sk_region = region.GetSKRegion ();

            if (sk_region.IsEmpty) {
                canvas.ClipRect (SKRect.Empty);
                return;
            }

            using var path = sk_region.GetBoundaryPath ();
            path.Transform (SKMatrix.CreateScale (scale, scale));
            path.Offset (dx, dy);
            canvas.ClipPath (path, SKClipOperation.Intersect, antialias: true);
        }

        // A layer composited back at `alpha` when it is restored: what draws into it fades as one.
        public int SaveLayer (byte alpha)
        {
            using var paint = new SKPaint { Color = new SKColor (255, 255, 255, alpha) };
            return canvas.SaveLayer (paint);
        }
    }
}
