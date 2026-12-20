using System;
using System.Threading;
using Majorsilence.Forms.Drawing.Rendering;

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

            if (frame.Bitmap is null || frame.PaddedWidth != padded_width || frame.Rows != rows) {
                frame.Bitmap?.Dispose ();
                // B, G, R, X bytes; RenderVideoFrame says why its format ignores the fourth, and swaps red and blue back
                // as the frame is drawn.
                frame.Bitmap = new RenderVideoFrame (padded_width, rows);

                // Kept rather than asked of the bitmap on every frame.
                frame.PaddedWidth = padded_width;
                frame.Rows = rows;
                frame.RowBytes = frame.Bitmap.RowBytes;
                frame.Pixels = frame.Bitmap.Pixels;
            }

            frame.Width = width;
            frame.Height = height;

            return new VideoFrameBuffer (frame.Pixels, frame.RowBytes);
        }

        public void Publish ()
        {
            frames[write_index].Bitmap?.NotifyPixelsChanged ();
            write_index = Interlocked.Exchange (ref shared, write_index | Fresh) & IndexMask;
            frame_ready ();
        }

        /// <summary>The newest finished frame, or null if there is none. UI thread only.</summary>
        public RenderVideoFrame? Acquire (out int width, out int height)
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
            public RenderVideoFrame? Bitmap;
            public IntPtr Pixels;
            public int RowBytes;
            public int PaddedWidth;
            public int Rows;
            public int Width;
            public int Height;
        }
    }
}
