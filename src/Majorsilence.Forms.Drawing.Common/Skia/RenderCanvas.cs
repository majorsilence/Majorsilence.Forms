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
    internal sealed partial class RenderCanvas : IDisposable
    {
        private readonly SKCanvas canvas;

        // Two paints per thread, one per style, each with its style set once when it is made. Every SKPaint setter
        // is a call into native Skia, and a grid line (the line-as-rectangle fill) is only a few of them plus one
        // DrawRect: one shared paint that set style, width and miter on every call made TableBorders 10% slower
        // than today's Graphics. So a fill sets only colour, antialiasing and blend mode, and a stroke adds width and
        // miter: the whole set each paint can carry, so a call never sees a neighbour's state.
        [ThreadStatic]
        private static SKPaint? t_fill;

        [ThreadStatic]
        private static SKPaint? t_stroke;

        // Gradient colours for the two-stop case, reused per thread: Skia copies them into the shader, so the
        // array is free again as soon as CreateLinearGradient returns.
        [ThreadStatic]
        private static SKColor[]? t_two_colors;

        private static readonly float[] two_stops = [0f, 1f];

        internal RenderCanvas (SKCanvas canvas)
            : this (canvas, ownsCanvas: false)
        {
        }

        /// <param name="canvas">The Skia canvas to draw onto.</param>
        /// <param name="ownsCanvas">Whether <see cref="Dispose"/> disposes <paramref name="canvas"/>.</param>
        internal RenderCanvas (SKCanvas canvas, bool ownsCanvas)
        {
            this.canvas = canvas ?? throw new ArgumentNullException (nameof (canvas));
            owns_canvas = ownsCanvas;
        }

        private readonly bool owns_canvas;

        /// <summary>A canvas over a 1 x 1 pixel of its own, for measuring text where nothing is drawn.</summary>
        internal static RenderCanvas ForMeasuring () => new (new SKCanvas (new SKBitmap (1, 1)), ownsCanvas: true);

        /// <summary>A canvas, owned by the result, that draws straight into <paramref name="image"/>'s pixels; null when it has none.</summary>
        internal static RenderCanvas? ForImage (Image image)
            => image.GetSKBitmap () is { } bitmap ? new RenderCanvas (new SKCanvas (bitmap), ownsCanvas: true) : null;

        /// <summary>
        /// The Skia canvas underneath, for the code that still names Skia until #686 stage 4 moves it to
        /// <c>Majorsilence.Forms.Skia</c>. New code draws through this class instead.
        /// </summary>
        internal SKCanvas SkiaCanvas => canvas;

        /// <summary>Disposes the Skia canvas if this was made owning it; a borrowed canvas is left alone.</summary>
        public void Dispose ()
        {
            if (owns_canvas)
                canvas.Dispose ();
        }

        // System.Drawing's Pen.MiterLimit default; Skia's own is 4, which bevels a thick pen's corners (GFX-23).
        private const float DefaultMiter = 10;

        private static SKPaint Fill (Color color, bool antialias, RenderBlendMode blend)
        {
            var paint = t_fill ??= new SKPaint { Style = SKPaintStyle.Fill };
            paint.Color = SystemColorPalette.ToSKColor (color);
            paint.IsAntialias = antialias;
            paint.BlendMode = blend.ToSkia ();
            return paint;
        }

        private static SKPaint Stroke (Color color, float width, bool antialias, RenderBlendMode blend, float miter)
        {
            var paint = t_stroke ??= new SKPaint { Style = SKPaintStyle.Stroke };
            paint.Color = SystemColorPalette.ToSKColor (color);
            paint.StrokeWidth = width;
            paint.StrokeMiter = miter;
            paint.IsAntialias = antialias;
            paint.BlendMode = blend.ToSkia ();
            return paint;
        }

        // --- State and transforms ---

        public int Save () => canvas.Save ();

        public void RestoreToCount (int count) => canvas.RestoreToCount (count);

        public void Translate (float dx, float dy) => canvas.Translate (dx, dy);

        public void Scale (float sx, float sy) => canvas.Scale (sx, sy);

        public void Scale (float s) => canvas.Scale (s);

        // Scales about (px, py), as SKCanvas.Scale (sx, sy, px, py) does.
        public void Scale (float sx, float sy, float px, float py) => canvas.Scale (sx, sy, px, py);

        public void ClipRect (RectangleF rect, RenderClipOp op = RenderClipOp.Intersect, bool antialias = false)
            => canvas.ClipRect (rect.ToSkia (), op.ToSkia (), antialias);

        // --- Drawing ---

        public void Clear (Color color) => canvas.Clear (SystemColorPalette.ToSKColor (color));

        public void FillRectangle (Color color, float x, float y, float width, float height,
            bool antialias = false, RenderBlendMode blend = RenderBlendMode.SrcOver)
            => canvas.DrawRect (x, y, width, height, Fill (color, antialias, blend));

        // Fills a closed polygon in one colour: the path a caller built point by point, with the pooled fill paint.
        public void FillPolygon (Color color, ReadOnlySpan<PointF> points, bool antialias = false,
            RenderBlendMode blend = RenderBlendMode.SrcOver)
        {
            if (points.Length == 0)
                return;

            using var path = new SKPath ();
            path.MoveTo (points[0].X, points[0].Y);
            // Through SkiaCalls: a per-point call made straight from a loop grows the stack on 32-bit (Skia32BitStackTests).
            for (var i = 1; i < points.Length; i++)
                SkiaCalls.LineTo (path, points[i].X, points[i].Y);
            path.Close ();
            canvas.DrawPath (path, Fill (color, antialias, blend));
        }

        // Clips to a rectangle given by its edges, for the same reason as FillRectangleLTRB.
        public void ClipRectLTRB (float left, float top, float right, float bottom)
            => canvas.ClipRect (new SKRect (left, top, right, bottom));

        // Fills a rectangle given by its edges: the same float edges an SKRect built from them has, where converting
        // to a width could round a fractional scale differently.
        public void FillRectangleLTRB (Color color, float left, float top, float right, float bottom,
            bool antialias = false, RenderBlendMode blend = RenderBlendMode.SrcOver)
            => canvas.DrawRect (new SKRect (left, top, right, bottom), Fill (color, antialias, blend));

        // Strokes a rectangle given by its edges, with a plain SKPaint's miter (4) so the corners match code that built one.
        public void StrokeRectangle (Color color, float width, float left, float top, float right, float bottom,
            bool antialias = false, RenderBlendMode blend = RenderBlendMode.SrcOver)
            => canvas.DrawRect (new SKRect (left, top, right, bottom), Stroke (color, width, antialias, blend, 4f));

        /// <summary>Strokes a line with flat caps, the shape of a plain <c>Pen</c>.</summary>
        /// <remarks>
        /// Without antialiasing a horizontal or vertical line is filled as the rectangle it covers: the same pixels in
        /// a quarter of the time (see <see cref="TryLineAsRect"/>).
        /// </remarks>
        public void DrawLine (Color color, float width, float x0, float y0, float x1, float y1, bool antialias = false,
            RenderBlendMode blend = RenderBlendMode.SrcOver, float miter = DefaultMiter)
        {
            if (!antialias && TryLineAsRect (canvas, x0, y0, x1, y1, width, out var rect)) {
                canvas.DrawRect (rect, Fill (color, antialias: false, blend));
                return;
            }

            canvas.DrawLine (x0, y0, x1, y1, Stroke (color, width, antialias, blend, miter));
        }

        /// <summary>
        /// The rectangle a horizontal or vertical line of <paramref name="width"/> covers, when filling it draws the
        /// same pixels as stroking the line with flat caps and no antialiasing.
        /// </summary>
        /// <remarks>
        /// Skia draws a line wider than a hairline by building the stroke's outline as a path and filling that: 1.3 us
        /// for a one-pixel grid line, against 0.35 us for filling the rectangle it covers. Grids and report tables
        /// draw hundreds of such lines a frame; a DataGridView spent a third of a scroll repaint on its cell borders
        /// (DataGridViewScrollBenchmarks). Under a canvas matrix that only scales (mirrored included) and translates,
        /// the two give the same pixels: LineAsRectParityTests compares them over integral and fractional positions,
        /// both directions, zero length, widths 1 to 3, scales from 0.75 to 3 and -2, a clip and a translucent colour.
        /// A rotated or skewed canvas, a diagonal line or a hairline keeps the stroke.
        /// </remarks>
        internal static bool TryLineAsRect (SKCanvas canvas, float x1, float y1, float x2, float y2, float width, out SKRect rect)
        {
            rect = default;
            if (!(width > 0) || (x1 != x2 && y1 != y2))
                return false;

            var m = canvas.TotalMatrix;
            if (m.SkewX != 0 || m.SkewY != 0 || m.Persp0 != 0 || m.Persp1 != 0 || m.Persp2 != 1)
                return false;

            var half = width / 2f;
            rect = x1 == x2
                ? new SKRect (x1 - half, Math.Min (y1, y2), x1 + half, Math.Max (y1, y2))
                : new SKRect (Math.Min (x1, x2), y1 - half, Math.Max (x1, x2), y1 + half);
            return true;
        }

        /// <summary>
        /// Fills a rectangle with a two-colour linear gradient from <paramref name="start"/> to <paramref name="end"/>:
        /// the common <c>LinearGradientBrush</c> case. The shader is built per call, as the brush builds it today,
        /// but on the per-thread paint rather than a new one, and taken off the paint again before returning so a
        /// later solid fill on the same thread is not shaded.
        /// </summary>
        // Fills `rect` with a linear gradient through `colors`, evenly spaced from `start` to `end` (Skia's null
        // positions). Two colours reuse the per-thread array; more allocate the one Skia's API takes.
        public void FillLinearGradient (RectangleF rect, PointF start, PointF end, ReadOnlySpan<Color> colors, bool antialias = false)
            => FillLinearGradient (SKRect.Create (rect.X, rect.Y, rect.Width, rect.Height), start, end, colors, null, antialias);

        // The same, over a rectangle given by its edges (no Right recomputed from a width), with explicit 0..1 stop
        // positions, or null to space the colours evenly.
        public void FillLinearGradientLTRB (float left, float top, float right, float bottom, PointF start, PointF end,
            ReadOnlySpan<Color> colors, float[]? positions = null, bool antialias = false)
            => FillLinearGradient (new SKRect (left, top, right, bottom), start, end, colors, positions, antialias);

        private void FillLinearGradient (SKRect rect, PointF start, PointF end, ReadOnlySpan<Color> colors, float[]? positions, bool antialias)
        {
            var stops = colors.Length == 2 ? t_two_colors ??= new SKColor[2] : new SKColor[colors.Length];
            for (var i = 0; i < colors.Length; i++)
                stops[i] = SystemColorPalette.ToSKColor (colors[i]);

            using var shader = SKShader.CreateLinearGradient (new SKPoint (start.X, start.Y), new SKPoint (end.X, end.Y),
                stops, positions, SKShaderTileMode.Clamp);

            var paint = Fill (Color.Black, antialias, RenderBlendMode.SrcOver);
            paint.Shader = shader;
            try {
                canvas.DrawRect (rect, paint);
            } finally {
                paint.Shader = null;
            }
        }

        public void FillLinearGradient (RectangleF rect, PointF start, PointF end, Color from, Color to,
            RenderTileMode tile = RenderTileMode.Clamp, bool antialias = true)
        {
            var colors = t_two_colors ??= new SKColor[2];
            colors[0] = SystemColorPalette.ToSKColor (from);
            colors[1] = SystemColorPalette.ToSKColor (to);

            using var shader = SKShader.CreateLinearGradient (new SKPoint (start.X, start.Y), new SKPoint (end.X, end.Y),
                colors, two_stops, tile.ToSkia ());

            // Opaque black, because the paint's alpha multiplies the shader's.
            var paint = Fill (Color.Black, antialias, RenderBlendMode.SrcOver);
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
                Fill (color, true, RenderBlendMode.SrcOver));
        }

        public void DrawBitmap (Bitmap bitmap, float x, float y)
        {
            var sk = bitmap.GetSKBitmap ();
            if (sk is null) return;
            canvas.DrawBitmap (sk, x, y);
        }
    }
}
