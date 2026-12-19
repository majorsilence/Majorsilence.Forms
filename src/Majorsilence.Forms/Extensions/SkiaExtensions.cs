using System.Collections.Generic;
using System.Drawing;
using System.Runtime.Versioning;
using System.Runtime.CompilerServices;
using Majorsilence.Forms.Drawing.Rendering;
using SkiaSharp;

namespace Majorsilence.Forms
{
    /// <summary>
    /// A collection of extension methods to facilitate working with Skia.
    /// </summary>
    /// <remarks>
    /// The Skia calls behind these helpers live in Drawing.Common's <c>SkiaPrimitives</c> (#686 stage 2); this class
    /// keeps the public signatures and turns a <see cref="ControlStyle"/> into the values those calls take.
    /// </remarks>
    internal static class SkiaExtensions
    {
        /// <summary>
        /// Clips a canvas to the specified rectangle.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void Clip (this RenderCanvas canvas, Rectangle rectangle) => canvas.ClipRect (rectangle);

        /// <summary>
        /// Draws a control's background.
        /// </summary>
        public static void DrawBackground (this RenderCanvas canvas, Rectangle bounds, ControlStyle style)
            => canvas.DrawBackground (bounds, style, style.GetBackgroundColor ());

        /// <summary>
        /// Draws a control's background with an explicitly resolved color (e.g. the WinForms-style
        /// ambient background inherited from the parent control); border geometry still comes from
        /// the style.
        /// </summary>
        public static void DrawBackground (this RenderCanvas canvas, Rectangle bounds, ControlStyle style, Color backgroundColor)
        {
            var radii = RadiiOf (style.Border);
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
                canvas.Clear (Color.FromArgb (0, 255, 255, 255));

                for (var i = shadows.Count - 1; i >= 0; i--)
                    if (!shadows[i].Inset)
                        RenderPrimitives.DrawOuterShadow (canvas, fx, fy, fw, fh, radii, ToRender (shadows[i]));

                if (radii.Any)
                    RenderPrimitives.FillRoundedRectangle (canvas, fx, fy, fw - borderWidth, fh - borderWidth, backgroundColor, radii, borderWidth);
                else
                    canvas.FillRectangle (fx, fy, fw, fh, backgroundColor);

                DrawBackgroundLayers (canvas, fx, fy, fw, fh, radii, layers);

                // Inset shadows sit above the background and below the border, as CSS paints them.
                for (var i = shadows.Count - 1; i >= 0; i--)
                    if (shadows[i].Inset)
                        RenderPrimitives.DrawInsetShadow (canvas, fx, fy, fw, fh, radii, borderWidth, ToRender (shadows[i]));

                return;
            }

            if (radii.Any) {
                canvas.Clear (Color.FromArgb (0, 255, 255, 255));
                RenderPrimitives.FillRoundedRectangle (canvas, 0, 0, bounds.Width - borderWidth, bounds.Height - borderWidth, backgroundColor, radii, borderWidth);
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

        /// <summary>
        /// Draws a control's outline (CSS <c>outline</c>) onto its parent's canvas: a ring around the control's face, which sits at
        /// (<paramref name="x"/>, <paramref name="y"/>) and is <paramref name="width"/> by <paramref name="height"/>, pushed out by the
        /// outline offset and following its corner radii.
        /// </summary>
        internal static void DrawOutline (this RenderCanvas canvas, float x, float y, int width, int height, ControlStyle style)
        {
            var line = style.GetOutlineStyle ();
            var thickness = style.GetOutlineWidth ();

            if (line == ControlOutlineStyle.None || thickness <= 0)
                return;

            var shadows = style.GetBoxShadows ();
            var (fx, fy, fw, fh) = shadows.Count > 0 ? ShadowFace (width, height, shadows) : (0, 0, width, height);

            // The stroke is centred on a line half its width outside the offset edge, so its inside edge is exactly `offset` out.
            var out_by = style.GetOutlineOffset () + thickness / 2f;
            var radii = RadiiOf (style.Border).Grow ((int) Math.Round (out_by));

            RenderPrimitives.DrawOutlineRing (canvas, x + fx - out_by, y + fy - out_by, Math.Max (0, fw + 2 * out_by), Math.Max (0, fh + 2 * out_by),
                radii, style.GetOutlineColor (), thickness, line == ControlOutlineStyle.Dashed);
        }

        // background-image gradient layers, over the background colour and inside the face's rounded shape; CSS paints the first
        // layer on top, so they are drawn last to first.
        private static void DrawBackgroundLayers (RenderCanvas canvas, int x, int y, int width, int height, RenderCornerRadii radii, IReadOnlyList<ControlGradient> layers)
        {
            if (layers.Count == 0 || width <= 0 || height <= 0)
                return;

            var rect = new RectangleF (x, y, width, height);

            canvas.SaveAndClipRoundRectangle (x, y, width, height, radii);

            for (var i = layers.Count - 1; i >= 0; i--) {
                using var shader = layers[i].CreateShader (rect);
                if (shader is not null)
                    canvas.FillRectangle (rect, shader);
            }

            canvas.Restore ();
        }

        // Pixels lent by an Image or Icon (GetSKBitmap), drawn without wrapping them: a Bitmap around them would own,
        // and could dispose, the image's own pixels. Kept apart from the owned-Bitmap path until images draw by Image (#686).
        internal static void DrawPixels (this RenderCanvas canvas, SKBitmap pixels, Rectangle rect, bool disabled = false)
            => SkiaPrimitives.DrawBitmap (canvas.SkiaCanvas, pixels, rect.ToSKRect (), disabled);

        /// <summary>
        /// Draws a bitmap.
        /// </summary>
        public static void DrawBitmap (this RenderCanvas canvas, Majorsilence.Forms.Drawing.Bitmap bitmap, Rectangle rect, bool disabled = false)
            => RenderPrimitives.DrawBitmap (canvas, bitmap, rect, disabled);

        /// <summary>
        /// Draws a bitmap.
        /// </summary>
        public static void DrawBitmap (this RenderCanvas canvas, Majorsilence.Forms.Drawing.Bitmap bitmap, float x, float y, bool disabled = false)
            => RenderPrimitives.DrawBitmap (canvas, bitmap, x, y, disabled);

        /// <summary>
        /// Draws a control's border.
        /// </summary>
        public static void DrawBorder (this RenderCanvas canvas, Rectangle bounds, ControlStyle style)
        {
            // If using border radius, currently all border sides are drawn, and all are the same color
            var radii = RadiiOf (style.Border);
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
                    RenderPrimitives.DrawRoundedRectangle (canvas, fx, fy, fw - style.Border.GetWidth (), fh - style.Border.GetWidth (), style.Border.GetColor (), radii, style.Border.GetWidth (), dashed);
                return;
            }

            // Left Border
            if (style.Border.Left.GetWidth () > 0) {
                var left_offset = fx + style.Border.Left.GetWidth () / 2f;
                RenderPrimitives.DrawBorderLine (canvas, left_offset, fy, left_offset, fy + fh, style.Border.Left.GetColor (), style.Border.Left.GetWidth (), dashed);
            }

            // Right Border
            if (style.Border.Right.GetWidth () > 0) {
                var right_offset = fx + fw - style.Border.Right.GetWidth () / 2f;
                RenderPrimitives.DrawBorderLine (canvas, right_offset, fy, right_offset, fy + fh, style.Border.Right.GetColor (), style.Border.Right.GetWidth (), dashed);
            }

            // Top Border
            if (style.Border.Top.GetWidth () > 0) {
                var top_offset = fy + style.Border.Top.GetWidth () / 2f;
                RenderPrimitives.DrawBorderLine (canvas, fx, top_offset, fx + fw, top_offset, style.Border.Top.GetColor (), style.Border.Top.GetWidth (), dashed);
            }

            // Bottom Border
            if (style.Border.Bottom.GetWidth () > 0) {
                var bottom_offset = fy + fh - style.Border.Bottom.GetWidth () / 2f;
                RenderPrimitives.DrawBorderLine (canvas, fx, bottom_offset, fx + fw, bottom_offset, style.Border.Bottom.GetColor (), style.Border.Bottom.GetWidth (), dashed);
            }
        }

        private static RenderCornerRadii RadiiOf (ControlBorderStyle border)
            => new (border.GetTopLeftRadius (), border.GetTopRightRadius (), border.GetBottomRightRadius (), border.GetBottomLeftRadius ());

        private static RenderShadow ToRender (ControlBoxShadow shadow)
            => new (shadow.Color, shadow.OffsetX, shadow.OffsetY, shadow.Blur, shadow.Spread, shadow.Inset);

        /// <summary>
        /// Draws an unfilled circle.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void DrawCircle (this RenderCanvas canvas, int x, int y, int radius, Color color, int strokeWidth = 1)
            => RenderPrimitives.DrawCircle (canvas, x, y, radius, color, strokeWidth);

        /// <summary>
        /// Draws a focus rectangle.
        /// </summary>
        public static void DrawFocusRectangle (this RenderCanvas canvas, int x, int y, int width, int height, int inset = 0)
            => RenderPrimitives.DrawFocusRectangle (canvas, x, y, width, height, inset);

        /// <summary>
        /// Draws an focus rectangle.
        /// </summary>
        public static void DrawFocusRectangle (this RenderCanvas canvas, Rectangle rectangle, int inset = 0)
            => DrawFocusRectangle (canvas, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height, inset);

        /// <summary>
        /// Draws a line.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void DrawLine (this RenderCanvas canvas, float x1, float y1, float x2, float y2, Color color, int thickness = 1)
            => RenderPrimitives.DrawLine (canvas, x1, y1, x2, y2, color, thickness);

        /// <summary>See <see cref="Majorsilence.Forms.Drawing.Rendering.RenderCanvas.TryLineAsRect"/>, where it moved (#686).</summary>
        internal static bool TryLineAsRect (SKCanvas canvas, float x1, float y1, float x2, float y2, float width, out SKRect rect)
            => Majorsilence.Forms.Drawing.Rendering.RenderCanvas.TryLineAsRect (canvas, x1, y1, x2, y2, width, out rect);

        /// <summary>
        /// Draws a path.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void DrawPath (this RenderCanvas canvas, RenderPath path, Color color, int thickness = 1)
            => RenderPrimitives.DrawPath (canvas, path, color, thickness);

        /// <summary>
        /// Draws an unfilled rectangle.
        /// </summary>
        public static void DrawRectangle (this RenderCanvas canvas, int x, int y, int width, int height, Color color, int strokeWidth = 1)
            => RenderPrimitives.DrawRectangle (canvas, x, y, width, height, color, strokeWidth);

        /// <summary>
        /// Draws an unfilled rectangle.
        /// </summary>
        public static void DrawRectangle (this RenderCanvas canvas, Rectangle rectangle, Color color, int strokeWidth = 1)
            => DrawRectangle (canvas, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height, color, strokeWidth);

        /// <summary>
        /// Draws an unfilled rectangle with rounded corners.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void DrawRoundedRectangle (this RenderCanvas canvas, int x, int y, int width, int height, Color color, int rx = 3, int ry = 3, float strokeWidth = 1)
            => RenderPrimitives.DrawRoundedRectangle (canvas, x, y, width, height, color, rx, ry, strokeWidth);

        /// <summary>
        /// Draws a filled circle.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void FillCircle (this RenderCanvas canvas, int x, int y, int radius, Color color)
            => RenderPrimitives.FillCircle (canvas, x, y, radius, color);

        /// <summary>
        /// Draws a filled rectangle.
        /// </summary>
        public static void FillRectangle (this RenderCanvas canvas, Rectangle rectangle, Color color)
            => FillRectangle (canvas, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height, color);

        /// <summary>
        /// Draws a filled rectangle.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void FillRectangle (this RenderCanvas canvas, int x, int y, int width, int height, Color color)
            => RenderPrimitives.FillRectangle (canvas, x, y, width, height, color);

        /// <summary>
        /// Draws a filled rectangle with rounded corners.
        /// </summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public static void FillRoundedRectangle (this RenderCanvas canvas, int x, int y, int width, int height, Color color, int rx = 3, int ry = 3, float strokeWidth = 1)
            => RenderPrimitives.FillRoundedRectangle (canvas, x, y, width, height, color, rx, ry, strokeWidth);

        /// <summary>
        /// Gets the size of the specified bitmap.
        /// </summary>
        public static Size GetSize (this Majorsilence.Forms.Drawing.Bitmap bitmap) => new Size (bitmap.Width, bitmap.Height);

        /// <summary>
        /// Converts an SKImage to a cross-platform <see cref="Bitmap"/>.
        /// </summary>
        public static Bitmap ToBitmap (this SKImage skiaImage)
            => new Bitmap (SKBitmap.FromImage (skiaImage));

        /// <summary>
        /// Converts an SKBitmap to a cross-platform <see cref="Bitmap"/>.
        /// </summary>
        public static Bitmap ToBitmap (this Majorsilence.Forms.Drawing.Bitmap skiaBitmap)
            => new Bitmap (Majorsilence.Forms.Drawing.BitmapCopy.Of (skiaBitmap?.GetSKBitmap ()));

        /// <summary>
        /// Converts an SKRect to a Rectangle.
        /// </summary>
        public static Rectangle ToRectangle (this SKRect rect) => new Rectangle ((int)rect.Left, (int)rect.Top, (int)rect.Width, (int)rect.Height);

        /// <summary>
        /// Converts a Rectangle to an SKRect.
        /// </summary>
        public static SKRect ToSKRect (this Rectangle rect) => new SKRect (rect.X, rect.Y, rect.Right, rect.Bottom);
    }
}
