using System;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// A control's or window's back buffer: premultiplied pixels in the platform's byte order, with a canvas that
    /// lives as long as the buffer, so a repaint opens no new canvas and makes no new <see cref="RenderCanvas"/>
    /// (#686 stage 3).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Before this, every paint of every control made a new <c>SKCanvas</c> over its bitmap (<c>BufferCanvas.Open</c>)
    /// and, with the render seam, a <see cref="RenderCanvas"/> over that. Each paint now saves the long-lived canvas and
    /// restores it to that count when it ends, which puts the matrix and clip back exactly as a fresh canvas had them:
    /// identity and the whole buffer.
    /// </para>
    /// <para>
    /// An opaque buffer on Windows in a ported app is painted through a surface with horizontal RGB pixel geometry, so
    /// its text gets subpixel (ClearType-style) antialiasing as upstream's does; a translucent one cannot, because
    /// subpixel coverage over transparent pixels fringes. That is a property of the paint, not the buffer, so the buffer
    /// keeps one canvas of each kind and makes the second only when it is first asked for.
    /// </para>
    /// </remarks>
    internal sealed class RenderBuffer : IDisposable
    {
        private readonly SKBitmap bitmap;

        private SKCanvas? plain;
        private RenderCanvas? plain_render;

        private SKSurface? subpixel;
        private RenderCanvas? subpixel_render;

        /// <summary>A transparent buffer of the given size in pixels.</summary>
        public RenderBuffer (int width, int height)
        {
            bitmap = new SKBitmap (width, height, SKImageInfo.PlatformColorType, SKAlphaType.Premul);
        }

        /// <summary>A transparent premultiplied buffer in a given byte order, for a device that needs that one (a printer's DIB).</summary>
        public RenderBuffer (int width, int height, RenderPixelFormat format)
        {
            bitmap = new SKBitmap (new SKImageInfo (width, height, format.ToSkia (), SKAlphaType.Premul));
        }

        private RenderBuffer (SKBitmap pixels) => bitmap = pixels;

        /// <summary>
        /// A deep copy of the pixels, never one sharing this buffer's memory: a copy drawn back into this buffer, as a
        /// scroll does, would otherwise read pixels it was overwriting. Null when the copy cannot be allocated.
        /// </summary>
        public RenderBuffer? Copy () => BitmapCopy.Of (bitmap) is { } copy ? new RenderBuffer (copy) : null;

        /// <summary>The pixels as a PNG file, encoded as a snapshot of a surface is.</summary>
        public byte[] EncodePng ()
        {
            using var image = SKImage.FromBitmap (bitmap);
            using var data = image.Encode (SKEncodedImageFormat.Png, 100);
            return data.ToArray ();
        }

        /// <summary>All the pixel bytes, row after row.</summary>
        public ReadOnlySpan<byte> PixelBytes => bitmap.GetPixelSpan ();

        /// <summary>The width in pixels.</summary>
        public int Width => bitmap.Width;

        /// <summary>The height in pixels.</summary>
        public int Height => bitmap.Height;

        /// <summary>Bytes from the start of one row to the next.</summary>
        public int RowBytes => bitmap.RowBytes;

        /// <summary>The first pixel; rows follow every <see cref="RowBytes"/>.</summary>
        public IntPtr Pixels => bitmap.GetPixels ();

        /// <summary>The pixels as a Skia bitmap, for code inside the seam (compositing, readback).</summary>
        internal SKBitmap Bitmap => bitmap;

        /// <summary>
        /// Starts a paint. Dispose the result to end it, which restores the canvas and flushes it.
        /// </summary>
        /// <param name="subpixelText">Whether text in this paint may use subpixel antialiasing (an opaque buffer only).</param>
        public Paint Open (bool subpixelText)
        {
            if (subpixelText) {
                subpixel ??= SKSurface.Create (bitmap.Info, bitmap.GetPixels (), bitmap.RowBytes, new SKSurfaceProperties (SKPixelGeometry.RgbHorizontal));

                if (subpixel is not null)
                    return new Paint (subpixel.Canvas, subpixel_render ??= new RenderCanvas (subpixel.Canvas));
            }

            plain ??= new SKCanvas (bitmap);
            return new Paint (plain, plain_render ??= new RenderCanvas (plain));
        }

        /// <summary>One paint into a <see cref="RenderBuffer"/>; see <see cref="Open"/>.</summary>
        internal readonly struct Paint : IDisposable
        {
            private readonly int save_count;

            internal Paint (SKCanvas canvas, RenderCanvas render)
            {
                Canvas = canvas;
                Render = render;
                save_count = canvas.Save ();
            }

            /// <summary>The Skia canvas, for code not yet on the seam.</summary>
            internal SKCanvas Canvas { get; }

            /// <summary>The canvas to draw on.</summary>
            public RenderCanvas Render { get; }

            /// <summary>Ends the paint: restores the matrix and clip the paint started with and flushes.</summary>
            public void Dispose ()
            {
                Canvas.RestoreToCount (save_count);
                Canvas.Flush ();
            }
        }

        private int holds;
        private bool dispose_pending;

        /// <summary>
        /// Keeps the pixels alive until <see cref="Release"/>, for a paint that runs application code: a handler
        /// there can dispose or resize the control, and Skia drawing into freed memory takes the process down.
        /// </summary>
        public void Hold () => holds++;

        /// <summary>Ends a <see cref="Hold"/>, carrying out a <see cref="Dispose"/> made while it was on.</summary>
        public void Release ()
        {
            if (--holds == 0 && dispose_pending)
                Dispose ();
        }

        /// <inheritdoc/>
        public void Dispose ()
        {
            if (holds > 0) {
                dispose_pending = true;
                return;
            }

            subpixel?.Dispose ();
            plain?.Dispose ();
            bitmap.Dispose ();
        }
    }
}
