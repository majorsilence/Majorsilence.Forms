using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// Spike: owns a BGRA premultiplied bitmap and the canvas drawn into it, and hands finished pixels to a
    /// host without the host seeing a Skia type.
    /// </summary>
    internal sealed class RenderSurface : IDisposable
    {
        private readonly SKBitmap bitmap;
        private readonly SKCanvas skCanvas;

        public RenderSurface (int width, int height)
        {
            bitmap = new SKBitmap (new SKImageInfo (width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
            skCanvas = new SKCanvas (bitmap);
            Canvas = new RenderCanvas (skCanvas);
        }

        /// <summary>
        /// Draws straight into BGRA premultiplied memory the host owns, with no copy: what Avalonia's
        /// <c>WriteableBitmap</c> framebuffer, Wpf's back buffer or a Cairo image surface hand out each frame. The
        /// host keeps the memory alive until this surface is disposed; disposing it never frees that memory.
        /// </summary>
        public RenderSurface (IntPtr pixels, int width, int height, int rowBytes)
        {
            if (pixels == IntPtr.Zero)
                throw new ArgumentNullException (nameof (pixels));

            bitmap = new SKBitmap ();
            if (!bitmap.InstallPixels (new SKImageInfo (width, height, SKColorType.Bgra8888, SKAlphaType.Premul), pixels, rowBytes)) {
                bitmap.Dispose ();
                throw new ArgumentException ("The pixel memory does not fit the given size and row bytes.", nameof (rowBytes));
            }
            skCanvas = new SKCanvas (bitmap);
            Canvas = new RenderCanvas (skCanvas);
        }

        public int Width => bitmap.Width;

        public int Height => bitmap.Height;

        /// <summary>Bytes from the start of one row to the start of the next.</summary>
        public int RowBytes => bitmap.RowBytes;

        public RenderCanvas Canvas { get; }

        /// <summary>
        /// The pixels in place, with no copy: what a backend that blits from native memory (Wpf's
        /// <c>WriteableBitmap</c>, WinForms' GDI bitmap, a Cairo image surface) would take. Valid until the surface
        /// is disposed.
        /// </summary>
        public IntPtr PixelsPointer => bitmap.GetPixels ();

        /// <summary>The pixels in place, as a span. Valid until the surface is disposed.</summary>
        public ReadOnlySpan<byte> PixelSpan => bitmap.GetPixelSpan ();

        /// <summary>Copies the pixels into <paramref name="destination"/>: the handoff for a host that needs its own buffer.</summary>
        public void CopyPixelsTo (Span<byte> destination) => bitmap.GetPixelSpan ().CopyTo (destination);

        public void Dispose ()
        {
            skCanvas.Dispose ();
            bitmap.Dispose ();
        }
    }
}
