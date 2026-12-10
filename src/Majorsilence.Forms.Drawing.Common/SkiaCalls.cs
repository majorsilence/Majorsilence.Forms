using System.Runtime.CompilerServices;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing
{
    /// <summary>
    /// The Skia calls made once per point or per pixel, each in a frame of its own.
    /// </summary>
    /// <remarks>
    /// SkiaSharp before 4.157 declares its .NET 7+ imports without a calling convention, which is stdcall on
    /// 32-bit Windows, while libSkiaSharp is cdecl (mono/SkiaSharp#5168). Neither side then pops the
    /// arguments, so a call the JIT inlines leaves them on the stack until the method holding it returns.
    /// A loop over a point array or a picture runs out of stack that way: <see cref="SKPath.LineTo(float, float)"/>
    /// needs about 30,000 points on a 1 MB thread. Calling through a method that is never inlined makes that
    /// method the one holding the call, and returning from it releases the arguments. The same rule is why
    /// the public per-item members that reach Skia (<see cref="Image.Width"/>, <see cref="Bitmap.SetPixel"/>,
    /// ...) are marked <see cref="MethodImplOptions.NoInlining"/>: an application's own loop is protected too.
    /// Any new loop over caller-sized data calls Skia through here.
    /// </remarks>
    internal static class SkiaCalls
    {
        private const MethodImplOptions OwnFrame = MethodImplOptions.NoInlining;

        [MethodImpl (OwnFrame)]
        public static void MoveTo (SKPath path, float x, float y) => path.MoveTo (x, y);

        [MethodImpl (OwnFrame)]
        public static void MoveTo (SKPath path, SKPoint point) => path.MoveTo (point);

        [MethodImpl (OwnFrame)]
        public static void LineTo (SKPath path, float x, float y) => path.LineTo (x, y);

        [MethodImpl (OwnFrame)]
        public static void LineTo (SKPath path, SKPoint point) => path.LineTo (point);

        [MethodImpl (OwnFrame)]
        public static void QuadTo (SKPath path, SKPoint control, SKPoint end) => path.QuadTo (control, end);

        [MethodImpl (OwnFrame)]
        public static void ConicTo (SKPath path, SKPoint control, SKPoint end, float weight) => path.ConicTo (control, end, weight);

        [MethodImpl (OwnFrame)]
        public static void CubicTo (SKPath path, float x0, float y0, float x1, float y1, float x2, float y2)
            => path.CubicTo (x0, y0, x1, y1, x2, y2);

        [MethodImpl (OwnFrame)]
        public static void CubicTo (SKPath path, SKPoint control1, SKPoint control2, SKPoint end)
            => path.CubicTo (control1, control2, end);

        [MethodImpl (OwnFrame)]
        public static void Close (SKPath path) => path.Close ();

        [MethodImpl (OwnFrame)]
        public static void AddRect (SKPath path, SKRect rect) => path.AddRect (rect);

        [MethodImpl (OwnFrame)]
        public static SKPathVerb Next (SKPath.RawIterator iterator, SKPoint[] points) => iterator.Next (points);

        [MethodImpl (OwnFrame)]
        public static float ConicWeight (SKPath.RawIterator iterator) => iterator.ConicWeight ();

        [MethodImpl (OwnFrame)]
        public static bool Next (SKRegion.RectIterator iterator, out SKRectI rect) => iterator.Next (out rect);

        [MethodImpl (OwnFrame)]
        public static SKPoint MapPoint (SKMatrix matrix, SKPoint point) => matrix.MapPoint (point);

        [MethodImpl (OwnFrame)]
        public static SKPoint MapVector (SKMatrix matrix, float x, float y) => matrix.MapVector (x, y);

        [MethodImpl (OwnFrame)]
        public static SKRect MapRect (SKMatrix matrix, SKRect rect) => matrix.MapRect (rect);

        [MethodImpl (OwnFrame)]
        public static SKColor GetPixel (SKBitmap bitmap, int x, int y) => bitmap.GetPixel (x, y);

        [MethodImpl (OwnFrame)]
        public static void SetPixel (SKBitmap bitmap, int x, int y, SKColor color) => bitmap.SetPixel (x, y, color);
    }
}
