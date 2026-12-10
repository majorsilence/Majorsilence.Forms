using System.Collections.Generic;
using System.Drawing;
using System.Runtime.Versioning;
using System.Runtime.CompilerServices;
using SkiaSharp;

namespace Majorsilence.Forms
{
    /// <summary>
    /// A collection of extension methods to facilitate working with Skia.
    /// </summary>
    public static class SkiaExtensions
    {
        // WinForms' disabled-image matrix (ToolStripRenderer.DisabledImageColorMatrix: its greyscale
        // matrix times a 0.7 transparency one): half-weight luminance lifted by 0.38, at 70% alpha. A
        // plain luminance greyscale left a black icon black, so a disabled toolbar of dark glyphs --
        // ReportDesigner's B/I/U and export buttons -- looked exactly like an enabled one.
        // Skia's matrix is column-vector with a normalized translate column; GDI+'s is its transpose.
        private static readonly SKColorFilter disabled_matrix = SKColorFilter.CreateColorMatrix (
                [
                    0.2125f, 0.2577f, 0.0361f, 0,    0.38f,
                    0.2125f, 0.2577f, 0.0361f, 0,    0.38f,
                    0.2125f, 0.2577f, 0.0361f, 0,    0.38f,
                    0,       0,       0,       0.7f, 0
                ]);
        private static readonly float[] focus_dash_intervals = [1f, 1f];

        /// <summary>
        /// Clips a canvas to the specified rectangle.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void Clip (this SKCanvas canvas, Rectangle rectangle) => canvas.ClipRect (rectangle.ToSKRect ());

        /// <summary>
        /// Draws a control's background.
        /// </summary>
        public static void DrawBackground (this SKCanvas canvas, Rectangle bounds, ControlStyle style)
            => canvas.DrawBackground (bounds, style, style.GetBackgroundColor ());

        /// <summary>
        /// Draws a control's background with an explicitly resolved color (e.g. the WinForms-style
        /// ambient background inherited from the parent control); border geometry still comes from
        /// the style.
        /// </summary>
        public static void DrawBackground (this SKCanvas canvas, Rectangle bounds, ControlStyle style, SKColor backgroundColor)
        {
            var radii = CornerRadii.Of (style.Border);
            var shadows = style.GetBoxShadows ();
            var layers = style.GetBackgroundGradients ();
            var borderWidth = style.Border.GetWidth ();

            if (shadows.Count > 0) {
                var (fx, fy, fw, fh) = ShadowFace (bounds.Width, bounds.Height, shadows);

                // Shadows first, the control's own face on top -- a positive offset (the only direction
                // alert-buddy's own design brief uses, "4px down and right") leaves the face flush with
                // the near corner and only the shadow's own sliver showing past its far edge, which is
                // what reads as a flat, hard, offset shadow with no blur (#285). The strip the shadows
                // claim outside the face is left transparent, exactly like a Transparent control, so
                // whatever sits behind this one shows through it -- the space an app using box-shadow is
                // expected to have reserved for it. CSS paints the first shadow on top, so they are drawn
                // last to first.
                canvas.Clear (SKColors.Transparent);

                for (var i = shadows.Count - 1; i >= 0; i--)
                    if (!shadows[i].Inset)
                        DrawOuterShadow (canvas, fx, fy, fw, fh, radii, shadows[i]);

                if (radii.Any)
                    FillRoundedRectangle (canvas, fx, fy, fw - borderWidth, fh - borderWidth, backgroundColor, radii, borderWidth);
                else
                    canvas.FillRectangle (fx, fy, fw, fh, backgroundColor);

                DrawBackgroundLayers (canvas, fx, fy, fw, fh, radii, layers);

                // Inset shadows sit above the background and below the border, as CSS paints them.
                for (var i = shadows.Count - 1; i >= 0; i--)
                    if (shadows[i].Inset)
                        DrawInsetShadow (canvas, fx, fy, fw, fh, radii, borderWidth, shadows[i]);

                return;
            }

            if (radii.Any) {
                canvas.Clear (SKColors.Transparent);
                FillRoundedRectangle (canvas, 0, 0, bounds.Width - borderWidth, bounds.Height - borderWidth, backgroundColor, radii, borderWidth);
                DrawBackgroundLayers (canvas, 0, 0, bounds.Width, bounds.Height, radii, layers);
                return;
            }

            canvas.Clear (backgroundColor);
            DrawBackgroundLayers (canvas, 0, 0, bounds.Width, bounds.Height, radii, layers);
        }

        // Where the control's own "face" sits once its outer shadows have claimed room for themselves: each side gives up however
        // far the furthest shadow reaches past it (offset, spread and blur together), and the face moves away from the shadows so
        // the two never overlap incorrectly. A hard shadow with a positive offset leaves the face flush with the top-left corner and
        // the shadow peeking out past its bottom-right edge; a negative one is the mirror image (#285). Shared by DrawBackground and
        // DrawBorder so the border always lines up with the face.
        private static (int X, int Y, int Width, int Height) ShadowFace (int width, int height, IReadOnlyList<ControlBoxShadow> shadows)
        {
            int left = 0, top = 0, right = 0, bottom = 0;

            foreach (var shadow in shadows) {
                if (shadow.Inset)
                    continue;

                var reach = shadow.Spread + shadow.Blur;
                left = Math.Max (left, reach - shadow.OffsetX);
                right = Math.Max (right, reach + shadow.OffsetX);
                top = Math.Max (top, reach - shadow.OffsetY);
                bottom = Math.Max (bottom, reach + shadow.OffsetY);
            }

            return (left, top, Math.Max (0, width - left - right), Math.Max (0, height - top - bottom));
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, SKMaskFilter> blur_filters = new ();

        // CSS's blur radius is twice the standard deviation of the Gaussian it describes.
        private static SKMaskFilter BlurFilter (int blur) => blur_filters.GetOrAdd (blur, b => SKMaskFilter.CreateBlur (SKBlurStyle.Normal, b / 2f));

        private static void DrawOuterShadow (SKCanvas canvas, int fx, int fy, int fw, int fh, CornerRadii radii, ControlBoxShadow shadow)
        {
            // The hard shadow the property started as, drawn exactly as it always was.
            if (shadow.Blur == 0 && shadow.Spread == 0) {
                if (radii.Any)
                    FillRoundedRectangle (canvas, fx + shadow.OffsetX, fy + shadow.OffsetY, fw, fh, shadow.Color, radii, 0);
                else
                    canvas.FillRectangle (fx + shadow.OffsetX, fy + shadow.OffsetY, fw, fh, shadow.Color);
                return;
            }

            var spread = shadow.Spread;
            var grown = radii.Grow (spread);
            using var shape = RoundRectOf (fx + shadow.OffsetX - spread, fy + shadow.OffsetY - spread, Math.Max (0, fw + 2 * spread), Math.Max (0, fh + 2 * spread), grown);
            using var face = RoundRectOf (fx, fy, fw, fh, radii);
            using var paint = new SKPaint { Color = shadow.Color, IsAntialias = true, MaskFilter = shadow.Blur > 0 ? BlurFilter (shadow.Blur) : null };

            // A shadow is never seen through the face, even a translucent one, as in CSS.
            canvas.Save ();
            canvas.ClipRoundRect (face, SKClipOperation.Difference, antialias: true);
            canvas.DrawRoundRect (shape, paint);
            canvas.Restore ();
        }

        private static void DrawInsetShadow (SKCanvas canvas, int fx, int fy, int fw, int fh, CornerRadii radii, int borderWidth, ControlBoxShadow shadow)
        {
            // Cast inside the padding box: everything inside the face except a hole the shape of the face, moved by the offset and
            // shrunk by the spread, then blurred.
            var inner = radii.Grow (-borderWidth);
            float ix = fx + borderWidth, iy = fy + borderWidth, iw = Math.Max (0, fw - 2 * borderWidth), ih = Math.Max (0, fh - 2 * borderWidth);
            using var clip = RoundRectOf (ix, iy, iw, ih, inner);

            var spread = shadow.Spread;
            using var hole = RoundRectOf (ix + shadow.OffsetX + spread, iy + shadow.OffsetY + spread, Math.Max (0, iw - 2 * spread), Math.Max (0, ih - 2 * spread), inner.Grow (-spread));

            var margin = shadow.Blur + Math.Abs (shadow.OffsetX) + Math.Abs (shadow.OffsetY) + Math.Abs (spread) + 1;
            using var path = new SKPath { FillType = SKPathFillType.EvenOdd };
            path.AddRect (new SKRect (ix - margin, iy - margin, ix + iw + margin, iy + ih + margin));
            path.AddRoundRect (hole);

            using var paint = new SKPaint { Color = shadow.Color, IsAntialias = true, MaskFilter = shadow.Blur > 0 ? BlurFilter (shadow.Blur) : null };

            canvas.Save ();
            canvas.ClipRoundRect (clip, SKClipOperation.Intersect, antialias: true);
            canvas.DrawPath (path, paint);
            canvas.Restore ();
        }

        /// <summary>
        /// Draws a control's outline (CSS <c>outline</c>) onto its parent's canvas: a ring around the control's face, which sits at
        /// (<paramref name="x"/>, <paramref name="y"/>) and is <paramref name="width"/> by <paramref name="height"/>, pushed out by the
        /// outline offset and following its corner radii.
        /// </summary>
        internal static void DrawOutline (this SKCanvas canvas, float x, float y, int width, int height, ControlStyle style)
        {
            var line = style.GetOutlineStyle ();
            var thickness = style.GetOutlineWidth ();

            if (line == ControlOutlineStyle.None || thickness <= 0)
                return;

            var shadows = style.GetBoxShadows ();
            var (fx, fy, fw, fh) = shadows.Count > 0 ? ShadowFace (width, height, shadows) : (0, 0, width, height);

            // The stroke is centred on a line half its width outside the offset edge, so its inside edge is exactly `offset` out.
            var out_by = style.GetOutlineOffset () + thickness / 2f;
            var radii = CornerRadii.Of (style.Border).Grow ((int) Math.Round (out_by));

            using var effect = line == ControlOutlineStyle.Dashed ? DashEffect (thickness) : null;
            using var paint = new SKPaint { Color = style.GetOutlineColor (), IsStroke = true, IsAntialias = true, StrokeWidth = thickness, PathEffect = effect };
            using var rect = RoundRectOf (x + fx - out_by, y + fy - out_by, Math.Max (0, fw + 2 * out_by), Math.Max (0, fh + 2 * out_by), radii);

            canvas.DrawRoundRect (rect, paint);
        }

        // background-image gradient layers, over the background colour and inside the face's rounded shape; CSS paints the first
        // layer on top, so they are drawn last to first.
        private static void DrawBackgroundLayers (SKCanvas canvas, int x, int y, int width, int height, CornerRadii radii, IReadOnlyList<ControlGradient> layers)
        {
            if (layers.Count == 0 || width <= 0 || height <= 0)
                return;

            var rect = new SKRect (x, y, x + width, y + height);
            using var clip = radii.Any ? RoundRectOf (x, y, width, height, radii) : null;

            canvas.Save ();
            if (clip is not null)
                canvas.ClipRoundRect (clip, SKClipOperation.Intersect, antialias: true);

            for (var i = layers.Count - 1; i >= 0; i--) {
                using var shader = layers[i].CreateShader (rect);
                if (shader is null)
                    continue;
                using var paint = new SKPaint { Shader = shader, IsAntialias = true };
                canvas.DrawRect (rect, paint);
            }

            canvas.Restore ();
        }

        // The SKColor helpers here made a new SKPaint per call, and renderers call them for every border, grid line,
        // background and glyph they paint: 28 % of a DataGridView scroll repaint was its cell borders, mostly making
        // and finalising paints (DataGridViewScrollBenchmarks). Each thread keeps one paint and every helper sets all
        // four properties any of them changes -- colour, style, stroke width and antialiasing -- so it draws with
        // exactly what a fresh paint with those four set had. Nothing else may be set on it; a helper that needs a
        // path effect or a filter keeps its own paint. Graphics pools its SKColor helpers the same way.
        [ThreadStatic]
        private static SKPaint? t_paint;

        private static SKPaint Paint (SKColor color, bool stroke = false, float strokeWidth = 0, bool antialias = false)
        {
            var paint = t_paint ??= new SKPaint ();
            paint.Color = color;
            paint.IsStroke = stroke;
            paint.StrokeWidth = strokeWidth;
            paint.IsAntialias = antialias;
            return paint;
        }

        // For the bitmap helpers: a default paint, with the disabled filter or none.
        [ThreadStatic]
        private static SKPaint? t_bitmapPaint;

        private static SKPaint BitmapPaint (bool disabled)
        {
            var paint = t_bitmapPaint ??= new SKPaint ();
            paint.ColorFilter = disabled ? disabled_matrix : null;
            return paint;
        }

        /// <summary>
        /// Draws a bitmap.
        /// </summary>
        public static void DrawBitmap (this SKCanvas canvas, SKBitmap bitmap, Rectangle rect, bool disabled = false)
            => canvas.DrawBitmap (bitmap, rect.ToSKRect (), BitmapPaint (disabled));

        /// <summary>
        /// Draws a bitmap.
        /// </summary>
        public static void DrawBitmap (this SKCanvas canvas, SKBitmap bitmap, float x, float y, bool disabled = false)
            => canvas.DrawBitmap (bitmap, x, y, BitmapPaint (disabled));

        /// <summary>
        /// Draws a control's border.
        /// </summary>
        public static void DrawBorder (this SKCanvas canvas, Rectangle bounds, ControlStyle style)
        {
            // If using border radius, currently all border sides are drawn, and all are the same color
            var radii = CornerRadii.Of (style.Border);
            var dashed = style.Border.GetLineStyle () == ControlBorderLineStyle.Dashed;

            // box-shadow (#285) shrinks the control's own face away from the full bounds (see
            // ShadowFace/DrawBackground); the border has to be drawn around that same smaller rect, or
            // it would ring the shadow as well as the face. Without a shadow this is (0, 0, bounds).
            var shadows = style.GetBoxShadows ();
            var (fx, fy, fw, fh) = shadows.Count > 0 ? ShadowFace (bounds.Width, bounds.Height, shadows) : (0, 0, bounds.Width, bounds.Height);

            if (radii.Any) {
                // A stroke of width 0 is not "no stroke" to Skia but a hairline, so a rounded control with no
                // border (a CSS `border-radius` without a `border`) was drawn with a one-pixel ring.
                if (style.Border.GetWidth () > 0)
                    DrawRoundedRectangle (canvas, fx, fy, fw - style.Border.GetWidth (), fh - style.Border.GetWidth (), style.Border.GetColor (), radii, style.Border.GetWidth (), dashed);
                return;
            }

            // Left Border
            if (style.Border.Left.GetWidth () > 0) {
                var left_offset = fx + style.Border.Left.GetWidth () / 2f;
                DrawBorderLine (canvas, left_offset, fy, left_offset, fy + fh, style.Border.Left.GetColor (), style.Border.Left.GetWidth (), dashed);
            }

            // Right Border
            if (style.Border.Right.GetWidth () > 0) {
                var right_offset = fx + fw - style.Border.Right.GetWidth () / 2f;
                DrawBorderLine (canvas, right_offset, fy, right_offset, fy + fh, style.Border.Right.GetColor (), style.Border.Right.GetWidth (), dashed);
            }

            // Top Border
            if (style.Border.Top.GetWidth () > 0) {
                var top_offset = fy + style.Border.Top.GetWidth () / 2f;
                DrawBorderLine (canvas, fx, top_offset, fx + fw, top_offset, style.Border.Top.GetColor (), style.Border.Top.GetWidth (), dashed);
            }

            // Bottom Border
            if (style.Border.Bottom.GetWidth () > 0) {
                var bottom_offset = fy + fh - style.Border.Bottom.GetWidth () / 2f;
                DrawBorderLine (canvas, fx, bottom_offset, fx + fw, bottom_offset, style.Border.Bottom.GetColor (), style.Border.Bottom.GetWidth (), dashed);
            }
        }

        // Per-corner radii (#286). When all four are equal the old uniform helpers draw, so a theme that
        // never uses the new properties renders byte-for-byte as before.
        private readonly record struct CornerRadii (int TopLeft, int TopRight, int BottomRight, int BottomLeft)
        {
            public bool Any => TopLeft > 0 || TopRight > 0 || BottomRight > 0 || BottomLeft > 0;

            public bool Uniform => TopLeft == TopRight && TopRight == BottomRight && BottomRight == BottomLeft;

            public static CornerRadii Of (ControlBorderStyle border)
                => new (border.GetTopLeftRadius (), border.GetTopRightRadius (), border.GetBottomRightRadius (), border.GetBottomLeftRadius ());

            // CSS grows a rounded corner by the spread of a shadow cast from it, and never below zero; a square corner stays square.
            public CornerRadii Grow (int by)
                => new (Corner (TopLeft, by), Corner (TopRight, by), Corner (BottomRight, by), Corner (BottomLeft, by));

            private static int Corner (int radius, int by) => radius == 0 ? 0 : Math.Max (0, radius + by);
        }

        // A dash and a gap each three border-widths long: the CSS 'dashed' look closely enough, and
        // proportional so a thick dashed border is not a row of hairlines.
        private static SKPathEffect DashEffect (float width)
        {
            var dash = Math.Max (3f, width * 3f);

            return SKPathEffect.CreateDash (new[] { dash, dash }, 0);
        }

        private static void DrawBorderLine (SKCanvas canvas, float x1, float y1, float x2, float y2, SKColor color, int thickness, bool dashed)
        {
            if (!dashed) {
                canvas.DrawLine (x1, y1, x2, y2, color, thickness);
                return;
            }

            using var effect = DashEffect (thickness);
            using var paint = new SKPaint { Color = color, StrokeWidth = thickness, PathEffect = effect };

            canvas.DrawLine (x1, y1, x2, y2, paint);
        }

        private static SKRoundRect RoundRectOf (float x, float y, float width, float height, CornerRadii r)
        {
            var rect = new SKRoundRect ();

            rect.SetRectRadii (new SKRect (x, y, x + width, y + height), new[] {
                new SKPoint (r.TopLeft, r.TopLeft), new SKPoint (r.TopRight, r.TopRight),
                new SKPoint (r.BottomRight, r.BottomRight), new SKPoint (r.BottomLeft, r.BottomLeft)
            });

            return rect;
        }

        private static void DrawRoundedRectangle (SKCanvas canvas, int x, int y, int width, int height, SKColor color, CornerRadii radii, float strokeWidth, bool dashed)
        {
            if (radii.Uniform && !dashed) {
                canvas.DrawRoundedRectangle (x, y, width, height, color, radii.TopLeft, radii.TopLeft, strokeWidth);
                return;
            }

            // Same half-stroke inset as DrawRoundedRectangle, for the same reason.
            var half = strokeWidth * 0.5f;
            using var effect = dashed ? DashEffect (strokeWidth) : null;
            using var paint = new SKPaint { Color = color, IsStroke = true, IsAntialias = true, StrokeWidth = strokeWidth, PathEffect = effect };
            using var rect = RoundRectOf (x + half, y + half, Math.Max (0, width - strokeWidth), Math.Max (0, height - strokeWidth), radii);

            canvas.DrawRoundRect (rect, paint);
        }

        private static void FillRoundedRectangle (SKCanvas canvas, int x, int y, int width, int height, SKColor color, CornerRadii radii, float strokeWidth)
        {
            if (radii.Uniform) {
                canvas.FillRoundedRectangle (x, y, width, height, color, radii.TopLeft, radii.TopLeft, strokeWidth);
                return;
            }

            var paint = Paint (color, antialias: true);
            using var rect = RoundRectOf (x + .5f, y + .5f, width, height, radii);

            canvas.DrawRoundRect (rect, paint);
        }

        /// <summary>
        /// Draws an unfilled circle.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void DrawCircle (this SKCanvas canvas, int x, int y, int radius, SKColor color, int strokeWidth = 1)
        {
            canvas.DrawCircle (x, y, radius, Paint (color, stroke: true, strokeWidth: strokeWidth, antialias: true));
        }

        /// <summary>
        /// Draws a focus rectangle.
        /// </summary>
        public static void DrawFocusRectangle (this SKCanvas canvas, int x, int y, int width, int height, int inset = 0)
        {
            // Draw a white rectangle
            canvas.DrawRectangle (x + inset, y + inset, width - (2 * inset) - 1, height - (2 * inset) - 1, SKColors.White);

            // Draw a black dashed rectangle on top of it
            using var effect = SKPathEffect.CreateDash (focus_dash_intervals, 0);
            using var paint = new SKPaint { Color = SKColors.Black, IsStroke = true, StrokeWidth = 1, PathEffect = effect };

            canvas.DrawRect (x + inset, y + inset, width - (2 * inset) - 1, height - (2 * inset) - 1, paint);
        }

        /// <summary>
        /// Draws an focus rectangle.
        /// </summary>
        public static void DrawFocusRectangle (this SKCanvas canvas, Rectangle rectangle, int inset = 0)
            => DrawFocusRectangle (canvas, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height, inset);

        /// <summary>
        /// Draws a line.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void DrawLine (this SKCanvas canvas, float x1, float y1, float x2, float y2, SKColor color, int thickness = 1)
        {
            if (TryLineAsRect (canvas, x1, y1, x2, y2, thickness, out var rect)) {
                canvas.DrawRect (rect, Paint (color));
                return;
            }

            canvas.DrawLine (x1, y1, x2, y2, Paint (color, strokeWidth: thickness));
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
        /// Draws a path.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void DrawPath (this SKCanvas canvas, SKPath path, SKColor color, int thickness = 1)
        {
            canvas.DrawPath (path, Paint (color, stroke: true, strokeWidth: thickness));
        }

        /// <summary>
        /// Draws an unfilled rectangle.
        /// </summary>
        public static void DrawRectangle (this SKCanvas canvas, int x, int y, int width, int height, SKColor color, int strokeWidth = 1)
        {
            var paint = Paint (color, stroke: true, strokeWidth: strokeWidth);

            // Inset by half the stroke width so the stroke is fully inside the specified bounds.
            // In Skia's coordinate system, pixel (i,j) occupies [i,i+1)x[j,j+1), so a centered
            // stroke at an integer coordinate straddles a pixel edge and can bleed outside the
            // buffer at fractional DPI scales (e.g. 150%).
            var half = strokeWidth * 0.5f;

            // When the requested rectangle is thinner than the stroke width, subtracting the
            // stroke width from the dimensions can produce zero or negative sizes, which Skia
            // will not render. In those cases, approximate the rectangle as a line or point
            // so thin glyphs (e.g. text carets) still appear.
            if (width <= strokeWidth && height <= strokeWidth) {
                // Degenerate case: both dimensions are very small, render a single point.
                canvas.DrawPoint (x + half, y + half, paint);
            } else if (width <= strokeWidth) {
                // Very thin vertical rectangle: draw a vertical line centered in the bounds.
                canvas.DrawLine (x + half, y + half, x + half, y + height - half, paint);
            } else if (height <= strokeWidth) {
                // Very thin horizontal rectangle: draw a horizontal line centered in the bounds.
                canvas.DrawLine (x + half, y + half, x + width - half, y + half, paint);
            } else {
                // Normal rectangle: inset by the stroke width so the stroke stays inside bounds.
                canvas.DrawRect (x + half, y + half, width - strokeWidth, height - strokeWidth, paint);
            }
        }

        /// <summary>
        /// Draws an unfilled rectangle.
        /// </summary>
        public static void DrawRectangle (this SKCanvas canvas, Rectangle rectangle, SKColor color, int strokeWidth = 1)
            => DrawRectangle (canvas, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height, color, strokeWidth);

        /// <summary>
        /// Draws an unfilled rectangle with rounded corners.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void DrawRoundedRectangle (this SKCanvas canvas, int x, int y, int width, int height, SKColor color, int rx = 3, int ry = 3, float strokeWidth = 1)
        {
            var paint = Paint (color, stroke: true, strokeWidth: strokeWidth, antialias: true);

            // Inset by half the stroke width so the stroke is fully inside the specified bounds.
            // In Skia's coordinate system, pixel (i,j) occupies [i,i+1)x[j,j+1), so a centered
            // stroke at an integer coordinate straddles a pixel edge and can bleed outside the
            // buffer at fractional DPI scales (e.g. 150%).
            var half = strokeWidth * 0.5f;
            var adjustedWidth = Math.Max (0, width - strokeWidth);
            var adjustedHeight = Math.Max (0, height - strokeWidth);
            canvas.DrawRoundRect (x + half, y + half, adjustedWidth, adjustedHeight, rx, ry, paint);
        }

        /// <summary>
        /// Draws a filled circle.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void FillCircle (this SKCanvas canvas, int x, int y, int radius, SKColor color)
        {
            canvas.DrawCircle (x, y, radius, Paint (color, antialias: true));
        }

        /// <summary>
        /// Draws a filled rectangle.
        /// </summary>
        public static void FillRectangle (this SKCanvas canvas, Rectangle rectangle, SKColor color)
            => FillRectangle (canvas, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height, color);

        /// <summary>
        /// Draws a filled rectangle.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void FillRectangle (this SKCanvas canvas, int x, int y, int width, int height, SKColor color)
        {
            canvas.DrawRect (x, y, width, height, Paint (color));
        }

        /// <summary>
        /// Draws a filled rectangle with rounded corners.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void FillRoundedRectangle (this SKCanvas canvas, int x, int y, int width, int height, SKColor color, int rx = 3, int ry = 3, float strokeWidth = 1)
        {
            canvas.DrawRoundRect (x + .5f, y + .5f, width, height, rx, ry, Paint (color, strokeWidth: strokeWidth, antialias: true));
        }

        /// <summary>
        /// Gets the size of the specified bitmap.
        /// </summary>
        public static Size GetSize (this SKBitmap bitmap) => new Size (bitmap.Width, bitmap.Height);

        /// <summary>
        /// Converts an SKImage to a cross-platform <see cref="Bitmap"/>.
        /// </summary>
        public static Bitmap ToBitmap (this SKImage skiaImage)
            => new Bitmap (SKBitmap.FromImage (skiaImage));

        /// <summary>
        /// Converts an SKBitmap to a cross-platform <see cref="Bitmap"/>.
        /// </summary>
        public static Bitmap ToBitmap (this SKBitmap skiaBitmap)
            => new Bitmap (Majorsilence.Forms.Drawing.BitmapCopy.Of (skiaBitmap));

        /// <summary>
        /// Converts an SKRect to a Rectangle.
        /// </summary>
        public static Rectangle ToRectangle (this SKRect rect) => new Rectangle ((int)rect.Left, (int)rect.Top, (int)rect.Width, (int)rect.Height);

        /// <summary>
        /// Converts an SKSize to a Size.
        /// </summary>
        public static Size ToSize (this SKSize size) => new Size ((int)size.Width, (int)size.Height);

        /// <summary>
        /// Converts a Rectangle to an SKRect.
        /// </summary>
        public static SKRect ToSKRect (this Rectangle rect) => new SKRect (rect.X, rect.Y, rect.Right, rect.Bottom);

        /// <summary>
        /// Converts a Size to an SKSize.
        /// </summary>
        public static SKSize ToSKSize (this Size size) => new SKSize (size.Width, size.Height);
    }
}
