using System;
using System.Threading;
using SkiaSharp;

namespace Majorsilence.Forms.Media
{
    // Three bitmaps, so the decoder and the UI thread each always own one outright and neither waits for the other.
    // The third is "the newest finished frame"; both sides trade for it with one Interlocked.Exchange. Two would
    // not do: a swap during a paint would hand the decoder the bitmap still being drawn.
    internal sealed class VideoFrameStore : IVideoSink, IDisposable
    {
        private const int IndexMask = 3;
        private const int Fresh = 4;

        private readonly Frame[] frames = [new (), new (), new ()];
        private readonly Action frame_ready;

        private int write_index;        // owned by the decoder thread
        private int paint_index = 1;    // owned by the UI thread
        private int shared = 2;         // an index, plus Fresh while the UI thread has not taken it

        public VideoFrameStore (Action frameReady) => frame_ready = frameReady;

        public VideoFrameBuffer Lock (int width, int height)
        {
            var frame = frames[write_index];
            var padded_width = VideoFrameLayout.RowBytes (width) / 4;
            var rows = VideoFrameLayout.Rows (height);

            if (frame.Bitmap is null || frame.Bitmap.Width != padded_width || frame.Bitmap.Height != rows) {
                frame.Bitmap?.Dispose ();
                // Opaque: decoders leave the fourth byte as anything, often zero, which as alpha is invisible.
                frame.Bitmap = new SKBitmap (new SKImageInfo (padded_width, rows, SKColorType.Bgra8888, SKAlphaType.Opaque));
            }

            frame.Width = width;
            frame.Height = height;

            return new VideoFrameBuffer (frame.Bitmap.GetPixels (), frame.Bitmap.RowBytes);
        }

        public void Publish ()
        {
            // Skia caches by generation id, which writing through the pointer does not move.
            frames[write_index].Bitmap?.NotifyPixelsChanged ();
            write_index = Interlocked.Exchange (ref shared, write_index | Fresh) & IndexMask;
            frame_ready ();
        }

        /// <summary>The newest finished frame, or null if there is none. UI thread only.</summary>
        public SKBitmap? Acquire (out int width, out int height)
        {
            if ((Volatile.Read (ref shared) & Fresh) != 0)
                paint_index = Interlocked.Exchange (ref shared, paint_index) & IndexMask;

            var frame = frames[paint_index];
            width = frame.Width;
            height = frame.Height;
            return frame.Bitmap;
        }

        /// <summary>Forgets every frame. Only while no engine is writing.</summary>
        public void Clear ()
        {
            foreach (var frame in frames) {
                frame.Bitmap?.Dispose ();
                frame.Bitmap = null;
                frame.Width = frame.Height = 0;
            }

            shared &= IndexMask;
        }

        public void Dispose () => Clear ();

        private sealed class Frame
        {
            public SKBitmap? Bitmap;
            public int Width;
            public int Height;
        }
    }
}
