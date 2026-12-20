using System.Drawing;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// The styled shapes the core's controls paint (CSS borders, corner radii, shadows, the focus rectangle), on a
    /// <see cref="RenderCanvas"/> with paint colours (#686 stage 4).
    /// </summary>
    /// <remarks>
    /// One-line forwards to <see cref="SkiaPrimitives"/>, converting colours as every <see cref="RenderCanvas"/> paint does
    /// (through <see cref="SystemColorPalette"/>, as the core's <c>ToSKColor</c> did), so a pixel comes out the same.
    /// </remarks>
    internal static class RenderPrimitives
    {
        /// <summary>Draws a bitmap into the rectangle with the given edges (no Right recomputed from a width), sampled as <c>SKCanvas.DrawBitmap</c> samples.</summary>
        public static void DrawBitmapLTRB (RenderCanvas canvas, Bitmap bitmap, float left, float top, float right, float bottom)
            => SkiaPrimitives.DrawBitmap (canvas.SkiaCanvas, bitmap.GetSKBitmap ()!, new SkiaSharp.SKRect (left, top, right, bottom), disabled: false);

        /// <summary>The <c>SkiaPrimitives.FillRectangle</c> shape, drawn with a paint colour (#686 stage 4).</summary>
        public static void FillRectangle (RenderCanvas canvas, int x, int y, int width, int height, Color color)
            => SkiaPrimitives.FillRectangle (canvas.SkiaCanvas, x, y, width, height, SystemColorPalette.ToSKColor (color));

        /// <summary>The <c>SkiaPrimitives.DrawLine</c> shape, drawn with a paint colour (#686 stage 4).</summary>
        public static void DrawLine (RenderCanvas canvas, float x1, float y1, float x2, float y2, Color color, int thickness)
            => SkiaPrimitives.DrawLine (canvas.SkiaCanvas, x1, y1, x2, y2, SystemColorPalette.ToSKColor (color), thickness);

        /// <summary>The <c>SkiaPrimitives.DrawRectangle</c> shape, drawn with a paint colour (#686 stage 4).</summary>
        public static void DrawRectangle (RenderCanvas canvas, int x, int y, int width, int height, Color color, int strokeWidth)
            => SkiaPrimitives.DrawRectangle (canvas.SkiaCanvas, x, y, width, height, SystemColorPalette.ToSKColor (color), strokeWidth);

        /// <summary>The <c>SkiaPrimitives.DrawRoundedRectangle</c> shape, drawn with a paint colour (#686 stage 4).</summary>
        public static void DrawRoundedRectangle (RenderCanvas canvas, int x, int y, int width, int height, Color color, int rx, int ry, float strokeWidth)
            => SkiaPrimitives.DrawRoundedRectangle (canvas.SkiaCanvas, x, y, width, height, SystemColorPalette.ToSKColor (color), rx, ry, strokeWidth);

        /// <summary>The <c>SkiaPrimitives.FillRoundedRectangle</c> shape, drawn with a paint colour (#686 stage 4).</summary>
        public static void FillRoundedRectangle (RenderCanvas canvas, int x, int y, int width, int height, Color color, int rx, int ry, float strokeWidth)
            => SkiaPrimitives.FillRoundedRectangle (canvas.SkiaCanvas, x, y, width, height, SystemColorPalette.ToSKColor (color), rx, ry, strokeWidth);

        /// <summary>A rounded outline with per-corner radii, solid or dashed.</summary>
        public static void DrawRoundedRectangle (RenderCanvas canvas, int x, int y, int width, int height, Color color, RenderCornerRadii radii, float strokeWidth, bool dashed)
            => SkiaPrimitives.DrawRoundedRectangle (canvas.SkiaCanvas, x, y, width, height, SystemColorPalette.ToSKColor (color), radii, strokeWidth, dashed);

        /// <summary>A filled rounded box with per-corner radii.</summary>
        public static void FillRoundedRectangle (RenderCanvas canvas, int x, int y, int width, int height, Color color, RenderCornerRadii radii, float strokeWidth)
            => SkiaPrimitives.FillRoundedRectangle (canvas.SkiaCanvas, x, y, width, height, SystemColorPalette.ToSKColor (color), radii, strokeWidth);

        /// <summary>One side of a box border: a solid line through the pooled paint, or a dashed one.</summary>
        public static void DrawBorderLine (RenderCanvas canvas, float x1, float y1, float x2, float y2, Color color, int thickness, bool dashed)
            => SkiaPrimitives.DrawBorderLine (canvas.SkiaCanvas, x1, y1, x2, y2, SystemColorPalette.ToSKColor (color), thickness, dashed);

        /// <summary>The <c>SkiaPrimitives.DrawCircle</c> shape, drawn with a paint colour (#686 stage 4).</summary>
        public static void DrawCircle (RenderCanvas canvas, int x, int y, int radius, Color color, int strokeWidth)
            => SkiaPrimitives.DrawCircle (canvas.SkiaCanvas, x, y, radius, SystemColorPalette.ToSKColor (color), strokeWidth);

        /// <summary>The <c>SkiaPrimitives.FillCircle</c> shape, drawn with a paint colour (#686 stage 4).</summary>
        public static void FillCircle (RenderCanvas canvas, int x, int y, int radius, Color color)
            => SkiaPrimitives.FillCircle (canvas.SkiaCanvas, x, y, radius, SystemColorPalette.ToSKColor (color));

        /// <summary>The <c>SkiaPrimitives.DrawPath</c> shape, drawn with a paint colour (#686 stage 4).</summary>
        public static void DrawPath (RenderCanvas canvas, RenderPath path, Color color, int thickness)
            => SkiaPrimitives.DrawPath (canvas.SkiaCanvas, path.SkiaPath, SystemColorPalette.ToSKColor (color), thickness);

        /// <summary>The <c>SkiaPrimitives.DrawFocusRectangle</c> shape, drawn with a paint colour (#686 stage 4).</summary>
        public static void DrawFocusRectangle (RenderCanvas canvas, int x, int y, int width, int height, int inset)
            => SkiaPrimitives.DrawFocusRectangle (canvas.SkiaCanvas, x, y, width, height, inset);

        /// <summary>The <c>SkiaPrimitives.DrawBitmap</c> shape, drawn with a paint colour (#686 stage 4).</summary>
        public static void DrawBitmap (RenderCanvas canvas, Bitmap bitmap, RectangleF rect, bool disabled)
            => SkiaPrimitives.DrawBitmap (canvas.SkiaCanvas, bitmap.GetSKBitmap ()!, rect.ToSkia (), disabled);

        /// <summary>The <c>SkiaPrimitives.DrawBitmap</c> shape, drawn with a paint colour (#686 stage 4).</summary>
        public static void DrawBitmap (RenderCanvas canvas, Bitmap bitmap, float x, float y, bool disabled)
            => SkiaPrimitives.DrawBitmap (canvas.SkiaCanvas, bitmap.GetSKBitmap ()!, x, y, disabled);

        /// <summary>A CSS outer box shadow, cast from a face at (<paramref name="fx"/>, <paramref name="fy"/>).</summary>
        public static void DrawOuterShadow (RenderCanvas canvas, int fx, int fy, int fw, int fh, RenderCornerRadii radii, RenderShadow shadow)
            => SkiaPrimitives.DrawOuterShadow (canvas.SkiaCanvas, fx, fy, fw, fh, radii, shadow);

        /// <summary>A CSS inset box shadow, inside the padding box of a face with a border of <paramref name="borderWidth"/>.</summary>
        public static void DrawInsetShadow (RenderCanvas canvas, int fx, int fy, int fw, int fh, RenderCornerRadii radii, int borderWidth, RenderShadow shadow)
            => SkiaPrimitives.DrawInsetShadow (canvas.SkiaCanvas, fx, fy, fw, fh, radii, borderWidth, shadow);

        /// <summary>A CSS outline ring: a stroke of <paramref name="thickness"/> around the given box, solid or dashed.</summary>
        public static void DrawOutlineRing (RenderCanvas canvas, float x, float y, float width, float height, RenderCornerRadii radii, Color color, float thickness, bool dashed)
            => SkiaPrimitives.DrawOutlineRing (canvas.SkiaCanvas, x, y, width, height, radii, SystemColorPalette.ToSKColor (color), thickness, dashed);
    }
}
