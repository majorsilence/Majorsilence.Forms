using System.Drawing;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// Spike: the Skia-free drawing surface the core would call instead of an <c>SKCanvas</c>. Every
    /// parameter is a BCL or neutral type; the <c>SKPaint</c>s live here, per thread, so the pooling the
    /// performance plan (F8, F15) depends on survives the move.
    /// </summary>
    /// <remarks>
    /// Concrete and sealed, not an interface: the hot calls (a fill, a line) are a few hundred nanoseconds, and
    /// a virtual hop plus a defensive copy is the cost this design exists to avoid. Each method sets every
    /// paint property any call on the shared paint changes, as <c>Graphics</c>' and <c>SkiaExtensions</c>' pooled
    /// paints do today, so a call never sees a neighbour's state.
    /// </remarks>
    internal sealed class RenderCanvas
    {
        private readonly SKCanvas canvas;

        // One paint per thread, for fills and strokes alike. Every method below sets colour, style, width,
        // antialiasing and blend mode before it draws, which is the whole set the shared paint can carry.
        [ThreadStatic]
        private static SKPaint? t_paint;

        // Gradient colours for the two-stop case, reused per thread: Skia copies them into the shader, so the
        // array is free again as soon as CreateLinearGradient returns.
        [ThreadStatic]
        private static SKColor[]? t_two_colors;

        private static readonly float[] two_stops = [0f, 1f];

        internal RenderCanvas (SKCanvas canvas)
        {
            this.canvas = canvas ?? throw new ArgumentNullException (nameof (canvas));
        }

        private static SKPaint Paint (Color color, RenderPaintStyle style, float width, bool antialias, RenderBlendMode blend)
        {
            var paint = t_paint ??= new SKPaint ();
            paint.Color = SystemColorPalette.ToSKColor (color);
            paint.Style = (SKPaintStyle)style;
            paint.StrokeWidth = width;
            paint.IsAntialias = antialias;
            paint.BlendMode = (SKBlendMode)blend;
            return paint;
        }

        // --- State and transforms ---

        public int Save () => canvas.Save ();

        public void RestoreToCount (int count) => canvas.RestoreToCount (count);

        public void Translate (float dx, float dy) => canvas.Translate (dx, dy);

        public void Scale (float sx, float sy) => canvas.Scale (sx, sy);

        public void ClipRect (RectangleF rect, RenderClipOp op = RenderClipOp.Intersect, bool antialias = false)
            => canvas.ClipRect (new SKRect (rect.Left, rect.Top, rect.Right, rect.Bottom), (SKClipOperation)op, antialias);

        // --- Drawing ---

        public void Clear (Color color) => canvas.Clear (SystemColorPalette.ToSKColor (color));

        public void FillRectangle (Color color, float x, float y, float width, float height,
            bool antialias = false, RenderBlendMode blend = RenderBlendMode.SrcOver)
            => canvas.DrawRect (x, y, width, height, Paint (color, RenderPaintStyle.Fill, 1, antialias, blend));

        public void DrawLine (Color color, float width, float x0, float y0, float x1, float y1, bool antialias = false)
            => canvas.DrawLine (x0, y0, x1, y1, Paint (color, RenderPaintStyle.Stroke, width, antialias, RenderBlendMode.SrcOver));

        /// <summary>
        /// Fills a rectangle with a two-colour linear gradient from <paramref name="start"/> to <paramref name="end"/>:
        /// the common <c>LinearGradientBrush</c> case. The shader is built per call, as the brush builds it today,
        /// but on the per-thread paint rather than a new one, and taken off the paint again before returning so a
        /// later solid fill on the same thread is not shaded.
        /// </summary>
        public void FillLinearGradient (RectangleF rect, PointF start, PointF end, Color from, Color to,
            RenderTileMode tile = RenderTileMode.Clamp, bool antialias = true)
        {
            var colors = t_two_colors ??= new SKColor[2];
            colors[0] = SystemColorPalette.ToSKColor (from);
            colors[1] = SystemColorPalette.ToSKColor (to);

            using var shader = SKShader.CreateLinearGradient (new SKPoint (start.X, start.Y), new SKPoint (end.X, end.Y),
                colors, two_stops, (SKShaderTileMode)tile);

            // Opaque black, because the paint's alpha multiplies the shader's.
            var paint = Paint (Color.Black, RenderPaintStyle.Fill, 1, antialias, RenderBlendMode.SrcOver);
            paint.Shader = shader;
            try {
                canvas.DrawRect (rect.X, rect.Y, rect.Width, rect.Height, paint);
            } finally {
                paint.Shader = null;
            }
        }

        public void DrawText (string text, Font font, Color color, float x, float y)
        {
            if (string.IsNullOrEmpty (text)) return;
            canvas.DrawText (text, x, y, SKTextAlign.Left, font.GetSKFont (),
                Paint (color, RenderPaintStyle.Fill, 1, true, RenderBlendMode.SrcOver));
        }

        public void DrawBitmap (Bitmap bitmap, float x, float y)
        {
            var sk = bitmap.GetSKBitmap ();
            if (sk is null) return;
            canvas.DrawBitmap (sk, x, y);
        }
    }
}
