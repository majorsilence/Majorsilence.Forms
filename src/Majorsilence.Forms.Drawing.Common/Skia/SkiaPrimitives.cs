using System;
using System.Collections.Concurrent;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// Per-corner radii of a rounded box (#286). When all four are equal the uniform round-rect calls draw, so
    /// a theme that never sets per-corner radii renders byte for byte as it did before they existed.
    /// </summary>
    internal readonly record struct RenderCornerRadii (int TopLeft, int TopRight, int BottomRight, int BottomLeft)
    {
        public bool Any => TopLeft > 0 || TopRight > 0 || BottomRight > 0 || BottomLeft > 0;

        public bool Uniform => TopLeft == TopRight && TopRight == BottomRight && BottomRight == BottomLeft;

        // CSS grows a rounded corner by the spread of a shadow cast from it, and never below zero; a square corner stays square.
        public RenderCornerRadii Grow (int by)
            => new (Corner (TopLeft, by), Corner (TopRight, by), Corner (BottomRight, by), Corner (BottomLeft, by));

        private static int Corner (int radius, int by) => radius == 0 ? 0 : Math.Max (0, radius + by);
    }

    /// <summary>One CSS <c>box-shadow</c>, resolved: colour, offset, blur radius, spread and whether it is inset.</summary>
    internal readonly record struct RenderShadow (System.Drawing.Color Color, int OffsetX, int OffsetY, int Blur, int Spread, bool Inset);

    /// <summary>
    /// The Skia calls behind the core's drawing helpers (<c>SkiaExtensions</c>), moved here so the core stops
    /// creating paints, path effects, mask filters and round rects itself (#686 stage 2).
    /// </summary>
    /// <remarks>
    /// The bodies are the core's, unchanged, including the per-thread paint: renderers call these for every
    /// border, grid line, background and glyph, and a new <c>SKPaint</c> per call was 28 % of a DataGridView
    /// scroll repaint (DataGridViewScrollBenchmarks). The pooled paint is set in full (colour, style, stroke
    /// width, antialiasing) by every helper that uses it, and nothing else is ever set on it; a helper that needs
    /// a path effect or a filter keeps its own paint.
    /// </remarks>
    internal static class SkiaPrimitives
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

        private static readonly ConcurrentDictionary<int, SKMaskFilter> blur_filters = new ();

        [ThreadStatic]
        private static SKPaint? t_paint;

        [ThreadStatic]
        private static SKPaint? t_bitmapPaint;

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
        private static SKPaint BitmapPaint (bool disabled)
        {
            var paint = t_bitmapPaint ??= new SKPaint ();
            paint.ColorFilter = disabled ? disabled_matrix : null;
            return paint;
        }

        // CSS's blur radius is twice the standard deviation of the Gaussian it describes.
        private static SKMaskFilter BlurFilter (int blur) => blur_filters.GetOrAdd (blur, b => SKMaskFilter.CreateBlur (SKBlurStyle.Normal, b / 2f));

        // A dash and a gap each three border-widths long: the CSS 'dashed' look closely enough, and
        // proportional so a thick dashed border is not a row of hairlines.
        private static SKPathEffect DashEffect (float width)
        {
            var dash = Math.Max (3f, width * 3f);

            return SKPathEffect.CreateDash (new[] { dash, dash }, 0);
        }

        private static SKRoundRect RoundRectOf (float x, float y, float width, float height, RenderCornerRadii r)
        {
            var rect = new SKRoundRect ();

            rect.SetRectRadii (new SKRect (x, y, x + width, y + height), new[] {
                new SKPoint (r.TopLeft, r.TopLeft), new SKPoint (r.TopRight, r.TopRight),
                new SKPoint (r.BottomRight, r.BottomRight), new SKPoint (r.BottomLeft, r.BottomLeft)
            });

            return rect;
        }

        public static void FillRectangle (SKCanvas canvas, int x, int y, int width, int height, SKColor color)
            => canvas.DrawRect (x, y, width, height, Paint (color));

        public static void DrawLine (SKCanvas canvas, float x1, float y1, float x2, float y2, SKColor color, int thickness)
        {
            if (RenderCanvas.TryLineAsRect (canvas, x1, y1, x2, y2, thickness, out var rect)) {
                canvas.DrawRect (rect, Paint (color));
                return;
            }

            canvas.DrawLine (x1, y1, x2, y2, Paint (color, strokeWidth: thickness));
        }

        public static void DrawRectangle (SKCanvas canvas, int x, int y, int width, int height, SKColor color, int strokeWidth)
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
                canvas.DrawPoint (x + half, y + half, paint);
            } else if (width <= strokeWidth) {
                canvas.DrawLine (x + half, y + half, x + half, y + height - half, paint);
            } else if (height <= strokeWidth) {
                canvas.DrawLine (x + half, y + half, x + width - half, y + half, paint);
            } else {
                canvas.DrawRect (x + half, y + half, width - strokeWidth, height - strokeWidth, paint);
            }
        }

        public static void DrawRoundedRectangle (SKCanvas canvas, int x, int y, int width, int height, SKColor color, int rx, int ry, float strokeWidth)
        {
            var paint = Paint (color, stroke: true, strokeWidth: strokeWidth, antialias: true);

            // Inset by half the stroke width, as DrawRectangle does and for the same reason.
            var half = strokeWidth * 0.5f;
            var adjustedWidth = Math.Max (0, width - strokeWidth);
            var adjustedHeight = Math.Max (0, height - strokeWidth);
            canvas.DrawRoundRect (x + half, y + half, adjustedWidth, adjustedHeight, rx, ry, paint);
        }

        public static void FillRoundedRectangle (SKCanvas canvas, int x, int y, int width, int height, SKColor color, int rx, int ry, float strokeWidth)
            => canvas.DrawRoundRect (x + .5f, y + .5f, width, height, rx, ry, Paint (color, strokeWidth: strokeWidth, antialias: true));

        /// <summary>A rounded outline with per-corner radii, solid or dashed.</summary>
        public static void DrawRoundedRectangle (SKCanvas canvas, int x, int y, int width, int height, SKColor color, RenderCornerRadii radii, float strokeWidth, bool dashed)
        {
            if (radii.Uniform && !dashed) {
                DrawRoundedRectangle (canvas, x, y, width, height, color, radii.TopLeft, radii.TopLeft, strokeWidth);
                return;
            }

            // Same half-stroke inset as the uniform overload, for the same reason.
            var half = strokeWidth * 0.5f;
            using var effect = dashed ? DashEffect (strokeWidth) : null;
            using var paint = new SKPaint { Color = color, IsStroke = true, IsAntialias = true, StrokeWidth = strokeWidth, PathEffect = effect };
            using var rect = RoundRectOf (x + half, y + half, Math.Max (0, width - strokeWidth), Math.Max (0, height - strokeWidth), radii);

            canvas.DrawRoundRect (rect, paint);
        }

        /// <summary>A filled rounded box with per-corner radii.</summary>
        public static void FillRoundedRectangle (SKCanvas canvas, int x, int y, int width, int height, SKColor color, RenderCornerRadii radii, float strokeWidth)
        {
            if (radii.Uniform) {
                FillRoundedRectangle (canvas, x, y, width, height, color, radii.TopLeft, radii.TopLeft, strokeWidth);
                return;
            }

            var paint = Paint (color, antialias: true);
            using var rect = RoundRectOf (x + .5f, y + .5f, width, height, radii);

            canvas.DrawRoundRect (rect, paint);
        }

        /// <summary>One side of a box border: a solid line through the pooled paint, or a dashed one.</summary>
        public static void DrawBorderLine (SKCanvas canvas, float x1, float y1, float x2, float y2, SKColor color, int thickness, bool dashed)
        {
            if (!dashed) {
                DrawLine (canvas, x1, y1, x2, y2, color, thickness);
                return;
            }

            using var effect = DashEffect (thickness);
            using var paint = new SKPaint { Color = color, StrokeWidth = thickness, PathEffect = effect };

            canvas.DrawLine (x1, y1, x2, y2, paint);
        }

        public static void DrawCircle (SKCanvas canvas, int x, int y, int radius, SKColor color, int strokeWidth)
            => canvas.DrawCircle (x, y, radius, Paint (color, stroke: true, strokeWidth: strokeWidth, antialias: true));

        public static void FillCircle (SKCanvas canvas, int x, int y, int radius, SKColor color)
            => canvas.DrawCircle (x, y, radius, Paint (color, antialias: true));

        public static void DrawPath (SKCanvas canvas, SKPath path, SKColor color, int thickness)
            => canvas.DrawPath (path, Paint (color, stroke: true, strokeWidth: thickness));

        public static void DrawFocusRectangle (SKCanvas canvas, int x, int y, int width, int height, int inset)
        {
            // A white rectangle, then a black dotted one on top of it.
            DrawRectangle (canvas, x + inset, y + inset, width - (2 * inset) - 1, height - (2 * inset) - 1, SKColors.White, 1);

            using var effect = SKPathEffect.CreateDash (focus_dash_intervals, 0);
            using var paint = new SKPaint { Color = SKColors.Black, IsStroke = true, StrokeWidth = 1, PathEffect = effect };

            canvas.DrawRect (x + inset, y + inset, width - (2 * inset) - 1, height - (2 * inset) - 1, paint);
        }

        public static void DrawBitmap (SKCanvas canvas, SKBitmap bitmap, SKRect rect, bool disabled)
            => canvas.DrawBitmap (bitmap, rect, BitmapPaint (disabled));

        public static void DrawBitmap (SKCanvas canvas, SKBitmap bitmap, float x, float y, bool disabled)
            => canvas.DrawBitmap (bitmap, x, y, BitmapPaint (disabled));

        /// <summary>A CSS outer box shadow, cast from a face at (<paramref name="fx"/>, <paramref name="fy"/>).</summary>
        public static void DrawOuterShadow (SKCanvas canvas, int fx, int fy, int fw, int fh, RenderCornerRadii radii, RenderShadow shadow)
        {
            // The hard shadow the property started as, drawn exactly as it always was.
            if (shadow.Blur == 0 && shadow.Spread == 0) {
                if (radii.Any)
                    FillRoundedRectangle (canvas, fx + shadow.OffsetX, fy + shadow.OffsetY, fw, fh, SystemColorPalette.ToSKColor (shadow.Color), radii, 0);
                else
                    FillRectangle (canvas, fx + shadow.OffsetX, fy + shadow.OffsetY, fw, fh, SystemColorPalette.ToSKColor (shadow.Color));
                return;
            }

            var spread = shadow.Spread;
            var grown = radii.Grow (spread);
            using var shape = RoundRectOf (fx + shadow.OffsetX - spread, fy + shadow.OffsetY - spread, Math.Max (0, fw + 2 * spread), Math.Max (0, fh + 2 * spread), grown);
            using var face = RoundRectOf (fx, fy, fw, fh, radii);
            using var paint = new SKPaint { Color = SystemColorPalette.ToSKColor (shadow.Color), IsAntialias = true, MaskFilter = shadow.Blur > 0 ? BlurFilter (shadow.Blur) : null };

            // A shadow is never seen through the face, even a translucent one, as in CSS.
            canvas.Save ();
            canvas.ClipRoundRect (face, SKClipOperation.Difference, antialias: true);
            canvas.DrawRoundRect (shape, paint);
            canvas.Restore ();
        }

        /// <summary>A CSS inset box shadow, inside the padding box of a face with a border of <paramref name="borderWidth"/>.</summary>
        public static void DrawInsetShadow (SKCanvas canvas, int fx, int fy, int fw, int fh, RenderCornerRadii radii, int borderWidth, RenderShadow shadow)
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

            using var paint = new SKPaint { Color = SystemColorPalette.ToSKColor (shadow.Color), IsAntialias = true, MaskFilter = shadow.Blur > 0 ? BlurFilter (shadow.Blur) : null };

            canvas.Save ();
            canvas.ClipRoundRect (clip, SKClipOperation.Intersect, antialias: true);
            canvas.DrawPath (path, paint);
            canvas.Restore ();
        }

        /// <summary>A CSS outline ring: a stroke of <paramref name="thickness"/> around the given box, solid or dashed.</summary>
        public static void DrawOutlineRing (SKCanvas canvas, float x, float y, float width, float height, RenderCornerRadii radii, SKColor color, float thickness, bool dashed)
        {
            using var effect = dashed ? DashEffect (thickness) : null;
            using var paint = new SKPaint { Color = color, IsStroke = true, IsAntialias = true, StrokeWidth = thickness, PathEffect = effect };
            using var rect = RoundRectOf (x, y, width, height, radii);

            canvas.DrawRoundRect (rect, paint);
        }

        /// <summary>
        /// Saves the canvas and clips it to a rounded box, for background layers. With no radii it only saves, so
        /// the caller always restores.
        /// </summary>
        public static void SaveAndClipRoundRect (SKCanvas canvas, int x, int y, int width, int height, RenderCornerRadii radii)
        {
            canvas.Save ();

            if (!radii.Any)
                return;

            using var clip = RoundRectOf (x, y, width, height, radii);
            canvas.ClipRoundRect (clip, SKClipOperation.Intersect, antialias: true);
        }

        /// <summary>A new transparent premultiplied BGRA bitmap of the given size, filled with <paramref name="shader"/>.</summary>
        public static SKBitmap ShaderBitmap (int width, int height, SKShader? shader)
        {
            var bitmap = new SKBitmap (width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            bitmap.Erase (SKColors.Transparent);

            using var canvas = new SKCanvas (bitmap);
            using var paint = new SKPaint { Shader = shader, IsAntialias = true };
            canvas.DrawRect (0, 0, width, height, paint);
            return bitmap;
        }

        /// <summary>Fills <paramref name="rect"/> with a shader (one background-image layer).</summary>
        public static void FillWithShader (SKCanvas canvas, SKRect rect, SKShader shader)
        {
            using var paint = new SKPaint { Shader = shader, IsAntialias = true };
            canvas.DrawRect (rect, paint);
        }
    }
}
