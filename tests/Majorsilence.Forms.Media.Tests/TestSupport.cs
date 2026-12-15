using System;
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

// The platform backend and MediaEngines.Default are process-wide.
[assembly: CollectionBehavior (DisableTestParallelization = true)]

namespace Majorsilence.Forms.Media.Tests
{
    internal static class TestBackend
    {
        [ModuleInitializer]
        internal static void Initialize () => Platform.Backend = new HeadlessPlatformBackend ();
    }

    internal sealed class FakeEngine : IMediaEngine
    {
        public bool IsAvailable { get; set; } = true;
        public string? UnavailableReason { get; set; }
        public FakePlayback? Last { get; private set; }

        public TimeSpan OpenTimeout { get; set; }
        public Size MaximumFrameSize { get; set; }
        public Stream? LastStream { get; private set; }

        public IMediaPlayback Open (Uri source) => Last = new FakePlayback ();

        public IMediaPlayback Open (Stream source)
        {
            LastStream = source;
            return Last = new FakePlayback ();
        }

        public void Dispose () { }
    }

    internal class FakePlayback : IMediaPlayback
    {
        public MediaState State { get; private set; }
        public MediaError Error => MediaError.None;
        public string? ErrorMessage => null;
        public Size? VideoSize => null;
        public float Rate { get; set; } = 1f;
        public TimeSpan Position { get; set; }
        public TimeSpan? Duration { get; set; }
        public float Volume { get; set; } = 1f;
        public bool Muted { get; set; }
        public IVideoSink? Sink { get; private set; }
        public IVideoSink? VideoSink { set => Sink = value; }
        public bool Disposed { get; private set; }
        public event EventHandler? StateChanged;

        public void Play () => Become (MediaState.Playing);
        public void Pause () => Become (MediaState.Paused);
        public void Stop () => Become (MediaState.Stopped);
        public virtual void Dispose () => Disposed = true;

        public void Become (MediaState state)
        {
            State = state;
            StateChanged?.Invoke (this, EventArgs.Empty);
        }

        // As a decoder does it. The fourth byte is zero on purpose: LibVLC's RV32 leaves it so.
        public void Deliver (int width, int height, Color color)
        {
            var buffer = Sink!.Lock (width, height);
            var pixel = color.B | (color.G << 8) | (color.R << 16);

            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    Marshal.WriteInt32 (buffer.Pixels, y * buffer.RowBytes + x * 4, pixel);

            Sink.Publish ();
        }
    }

    internal static class Pixels
    {
        public static SKBitmap Capture (Form form) => SKBitmap.Decode (HeadlessRenderer.CapturePng (form, 400, 300));

        // The rectangle covering every pixel close to the colour; empty when there are none.
        public static Rectangle Bounds (SKBitmap bitmap, Color color)
        {
            int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;

            // Everything asked of the bitmap once: per pixel it overflows the stack in a 32-bit test process.
            var pixels = bitmap.Pixels;
            var (width, height) = (bitmap.Width, bitmap.Height);

            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++) {
                    var p = pixels[y * width + x];

                    if (Math.Abs (p.Red - color.R) > 40 || Math.Abs (p.Green - color.G) > 40 || Math.Abs (p.Blue - color.B) > 40)
                        continue;

                    left = Math.Min (left, x);
                    top = Math.Min (top, y);
                    right = Math.Max (right, x);
                    bottom = Math.Max (bottom, y);
                }

            return right < 0 ? Rectangle.Empty : Rectangle.FromLTRB (left, top, right + 1, bottom + 1);
        }

        /// <summary>Runs everything posted to the UI thread so far.</summary>
        public static void Drain ()
        {
            var done = false;
            Application.RunOnUIThread (() => done = true);
            HeadlessRenderer.PumpUntil (() => done);
        }
    }
}
