using System;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// One video frame a decoder writes straight into: B, G, R, X bytes, <see cref="RowBytes"/> apart, drawn with red
    /// and blue swapped back by <see cref="RenderCanvas.DrawVideoFrame"/>. The engine format is Rgb888x because it is
    /// the one whose fourth byte the engine ignores: decoders leave anything there, often zero, and a Bgra8888 bitmap
    /// blends by it even when marked opaque (#686 stage 5: VideoFrameStore's bitmaps, moved here unchanged).
    /// </summary>
    internal sealed class RenderVideoFrame : IDisposable
    {
        // Red and blue swapped, alpha kept: shared by every frame, as the store's one paint was.
        internal static readonly SKPaint SwapRedAndBlue = new () {
            ColorFilter = SKColorFilter.CreateColorMatrix ([
                0, 0, 1, 0, 0,
                0, 1, 0, 0, 0,
                1, 0, 0, 0, 0,
                0, 0, 0, 1, 0,
            ]),
        };

        private readonly SKBitmap bitmap;

        /// <summary>A frame <paramref name="paddedWidth"/> pixels by <paramref name="rows"/>, opaque.</summary>
        public RenderVideoFrame (int paddedWidth, int rows)
            => bitmap = new SKBitmap (new SKImageInfo (paddedWidth, rows, SKColorType.Rgb888x, SKAlphaType.Opaque));

        /// <summary>Where the decoder writes the first row.</summary>
        public IntPtr Pixels => bitmap.GetPixels ();

        /// <summary>The bytes from one row to the next.</summary>
        public int RowBytes => bitmap.RowBytes;

        /// <summary>The rows allocated, padding included.</summary>
        public int Height => bitmap.Height;

        internal SKBitmap SkiaBitmap => bitmap;

        /// <summary>
        /// Tells the engine the pixels were rewritten through <see cref="Pixels"/>: it caches by generation id, which
        /// writing through the pointer does not move.
        /// </summary>
        public void NotifyPixelsChanged () => bitmap.NotifyPixelsChanged ();

        /// <inheritdoc/>
        public void Dispose () => bitmap.Dispose ();
    }

    internal sealed partial class RenderCanvas
    {
        /// <summary>
        /// Draws the top-left <paramref name="width"/> x <paramref name="height"/> pixels of <paramref name="frame"/> (the
        /// rest is decoder padding) into the box with the given edges, red and blue swapped back.
        /// </summary>
        public void DrawVideoFrame (RenderVideoFrame frame, int width, int height, float left, float top, float right, float bottom)
            => canvas.DrawBitmap (frame.SkiaBitmap, new SKRect (0, 0, width, height), new SKRect (left, top, right, bottom), RenderVideoFrame.SwapRedAndBlue);
    }
}
