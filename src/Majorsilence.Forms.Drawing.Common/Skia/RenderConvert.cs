using System.Drawing;
using System.Numerics;
using System.Runtime.CompilerServices;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// The one place the Skia-free vocabulary turns into SkiaSharp's and back. Code outside Drawing.Common
    /// never sees the Skia side; code inside it calls these rather than casting by hand, so a layout change is
    /// caught by <c>RenderSeamTests</c> instead of becoming a silent wrong value.
    /// </summary>
    /// <remarks>
    /// Every enum conversion is a cast (the layouts match), and every value conversion copies fields, so the
    /// JIT inlines them to nothing more than the code they replace.
    /// </remarks>
    internal static class RenderConvert
    {
        // Enums: Render* to SK*.

        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKPaintStyle ToSkia (this RenderPaintStyle v) => (SKPaintStyle)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKClipOperation ToSkia (this RenderClipOp v) => (SKClipOperation)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKBlendMode ToSkia (this RenderBlendMode v) => (SKBlendMode)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKShaderTileMode ToSkia (this RenderTileMode v) => (SKShaderTileMode)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKStrokeCap ToSkia (this RenderStrokeCap v) => (SKStrokeCap)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKStrokeJoin ToSkia (this RenderStrokeJoin v) => (SKStrokeJoin)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKPathFillType ToSkia (this RenderFillRule v) => (SKPathFillType)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKColorType ToSkia (this RenderPixelFormat v) => (SKColorType)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKAlphaType ToSkia (this RenderAlphaType v) => (SKAlphaType)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKEncodedImageFormat ToSkia (this RenderImageFormat v) => (SKEncodedImageFormat)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKTextAlign ToSkia (this RenderTextAlign v) => (SKTextAlign)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKFontStyleWeight ToSkia (this RenderFontWeight v) => (SKFontStyleWeight)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKFontStyleSlant ToSkia (this RenderFontSlant v) => (SKFontStyleSlant)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKFontStyleWidth ToSkia (this RenderFontWidth v) => (SKFontStyleWidth)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKFontEdging ToSkia (this RenderFontEdging v) => (SKFontEdging)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKFontHinting ToSkia (this RenderFontHinting v) => (SKFontHinting)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKBlurStyle ToSkia (this RenderBlurStyle v) => (SKBlurStyle)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKFilterMode ToSkia (this RenderFilterMode v) => (SKFilterMode)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKMipmapMode ToSkia (this RenderMipmapMode v) => (SKMipmapMode)v;

        // Enums: SK* to Render*. Only for the types whose Skia side Drawing.Common reads back (a decoded
        // bitmap's format, a typeface's style); the subset enums can receive a Skia value they do not name,
        // which then round-trips unchanged because the underlying number is kept.

        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static RenderPixelFormat ToRender (this SKColorType v) => (RenderPixelFormat)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static RenderAlphaType ToRender (this SKAlphaType v) => (RenderAlphaType)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static RenderImageFormat ToRender (this SKEncodedImageFormat v) => (RenderImageFormat)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static RenderFontWeight ToRender (this SKFontStyleWeight v) => (RenderFontWeight)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static RenderFontSlant ToRender (this SKFontStyleSlant v) => (RenderFontSlant)v;
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static RenderFontWidth ToRender (this SKFontStyleWidth v) => (RenderFontWidth)v;

        // Values with a BCL twin.

        /// <summary>The colour to paint, with system colours resolved through <see cref="SystemColorPalette"/>.</summary>
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKColor ToSkia (this Color c) => SystemColorPalette.ToSKColor (c);
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static Color ToColor (this SKColor c) => Color.FromArgb (c.Alpha, c.Red, c.Green, c.Blue);

        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKRect ToSkia (this RectangleF r) => new (r.Left, r.Top, r.Right, r.Bottom);
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKRect ToSkia (this Rectangle r) => new (r.Left, r.Top, r.Right, r.Bottom);
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKRectI ToSkiaI (this Rectangle r) => new (r.Left, r.Top, r.Right, r.Bottom);
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static RectangleF ToRectangleF (this SKRect r) => RectangleF.FromLTRB (r.Left, r.Top, r.Right, r.Bottom);
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static Rectangle ToRectangle (this SKRectI r) => Rectangle.FromLTRB (r.Left, r.Top, r.Right, r.Bottom);

        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKPoint ToSkia (this PointF p) => new (p.X, p.Y);
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static PointF ToPointF (this SKPoint p) => new (p.X, p.Y);

        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SKSize ToSkia (this SizeF s) => new (s.Width, s.Height);
        [MethodImpl (MethodImplOptions.AggressiveInlining)] public static SizeF ToSizeF (this SKSize s) => new (s.Width, s.Height);

        /// <summary>An affine matrix; <c>Matrix3x2</c> is row-vector, so M31/M32 are the translation.</summary>
        public static SKMatrix ToSkia (this Matrix3x2 m) => new (m.M11, m.M21, m.M31, m.M12, m.M22, m.M32, 0, 0, 1);

        /// <summary>The affine part of <paramref name="m"/>; its perspective terms are dropped.</summary>
        public static Matrix3x2 ToMatrix3x2 (this SKMatrix m) => new (m.ScaleX, m.SkewY, m.SkewX, m.ScaleY, m.TransX, m.TransY);
    }
}
