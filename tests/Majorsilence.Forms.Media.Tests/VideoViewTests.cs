using System;
using System.Drawing;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Media.Tests
{
    public class VideoViewTests
    {
        // Colours no theme paints.
        private static readonly Color Frame = Color.FromArgb (255, 0, 255);
        private static readonly Color Backdrop = Color.FromArgb (0, 255, 0);

        private static Uri Anything => new ("file:///nowhere.mp4");

        private static (Form, VideoView, FakeEngine) Show ()
        {
            var engine = new FakeEngine ();
            var view = new VideoView { Engine = engine, Left = 20, Top = 20, Width = 200, Height = 200 };
            view.Style.BackgroundColor = System.Drawing.Color.FromArgb (Backdrop.R, Backdrop.G, Backdrop.B);
            var form = new Form ();
            form.Controls.Add (view);
            form.Show ();
            return (form, view, engine);
        }

        private static Rectangle FrameBounds (Form form)
        {
            Pixels.Drain ();
            using var bitmap = Pixels.Capture (form);
            return Pixels.Bounds (bitmap, Frame);
        }

        [Fact]
        public void A_delivered_frame_is_painted_letterboxed_though_its_fourth_byte_is_zero ()
        {
            var (form, view, engine) = Show ();
            view.Source = Anything;
            view.Play ();
            engine.Last!.Deliver (64, 32, Frame);

            var painted = FrameBounds (form);

            Assert.False (painted.IsEmpty);
            Assert.InRange (painted.Width / (double) painted.Height, 1.9, 2.1);   // 2:1 in a square control
            using var bitmap = Pixels.Capture (form);
            var backdrop = Pixels.Bounds (bitmap, Backdrop);
            Assert.InRange (painted.Width / (double) backdrop.Width, 0.97, 1.03);   // as wide as the control
            Assert.True (backdrop.Height > painted.Height * 1.8);
            form.Close ();
        }

        // Decoders write B, G, R, X bytes, and the frame is drawn with red and blue swapped back. Magenta (the other tests'
        // frame) is the same either way round, so a red frame checks the swap.
        [Fact]
        public void A_red_frame_is_painted_red_not_blue ()
        {
            var red = Color.FromArgb (255, 0, 0);
            var blue = Color.FromArgb (0, 0, 255);
            var (form, view, engine) = Show ();
            view.Source = Anything;
            view.Play ();
            engine.Last!.Deliver (64, 64, red);

            Pixels.Drain ();
            using var bitmap = Pixels.Capture (form);

            Assert.False (Pixels.Bounds (bitmap, red).IsEmpty, "the frame should be painted red");
            Assert.True (Pixels.Bounds (bitmap, blue).IsEmpty, "red and blue should be swapped back, not painted blue");
            form.Close ();
        }

        [Fact]
        public void A_later_frame_replaces_an_earlier_one ()
        {
            var (form, view, engine) = Show ();
            view.Source = Anything;
            view.Play ();

            for (var i = 0; i < 4; i++) {
                engine.Last!.Deliver (64, 64, Backdrop);
                Assert.True (FrameBounds (form).IsEmpty);
                engine.Last!.Deliver (64, 64, Frame);
                Assert.False (FrameBounds (form).IsEmpty);
            }

            form.Close ();
        }

        [Fact]
        public void Stopping_clears_the_picture_and_pausing_keeps_it ()
        {
            var (form, view, engine) = Show ();
            view.Source = Anything;
            view.Play ();
            engine.Last!.Deliver (64, 64, Frame);

            view.Pause ();
            Assert.False (FrameBounds (form).IsEmpty);

            view.Stop ();
            Assert.True (FrameBounds (form).IsEmpty);
            form.Close ();
        }

        [Fact]
        public void Frames_arriving_before_the_UI_thread_runs_queue_one_repaint ()
        {
            var (form, view, engine) = Show ();
            view.Source = Anything;
            view.Play ();
            Pixels.Drain ();

            var repaints = 0;
            view.Invalidated += (_, _) => repaints++;

            for (var i = 0; i < 10; i++)
                engine.Last!.Deliver (32, 32, Frame);

            Pixels.Drain ();
            Assert.Equal (1, repaints);

            engine.Last!.Deliver (32, 32, Frame);
            Pixels.Drain ();
            Assert.Equal (2, repaints);
            form.Close ();
        }

        [Fact]
        public void No_engine_is_an_error_state_not_an_exception ()
        {
            var previous = MediaEngines.Default;
            MediaEngines.Default = null;

            try {
                using var view = new VideoView { AutoPlay = true };
                var changes = 0;
                view.StateChanged += (_, _) => changes++;

                view.Source = Anything;

                Assert.Equal (MediaState.Error, view.State);
                Assert.Contains ("MediaEngines.Default", view.ErrorMessage);
                Assert.Equal (1, changes);
            } finally {
                MediaEngines.Default = previous;
            }
        }

        [Fact]
        public void An_unavailable_engine_reports_its_reason ()
        {
            var engine = new FakeEngine { IsAvailable = false, UnavailableReason = "no decoder here" };
            using var view = new VideoView { Engine = engine };

            view.Source = Anything;

            Assert.Equal (MediaState.Error, view.State);
            Assert.Equal ("no decoder here", view.ErrorMessage);
            Assert.Null (engine.Last);
        }

        [Fact]
        public void AutoPlay_starts_the_new_source ()
        {
            using var view = new VideoView { Engine = new FakeEngine (), AutoPlay = true };

            view.Source = Anything;

            Assert.Equal (MediaState.Playing, view.State);
        }

        [Fact]
        public void Changing_the_source_disposes_the_old_playback_and_ignores_it ()
        {
            var engine = new FakeEngine ();
            using var view = new VideoView { Engine = engine };
            view.Source = Anything;
            var old = engine.Last!;
            var changes = 0;
            view.StateChanged += (_, _) => changes++;

            view.Source = new Uri ("file:///other.mp4");
            old.Become (MediaState.Ended);

            Assert.True (old.Disposed);
            Assert.NotSame (old, view.Playback);
            Assert.Equal (0, changes);
        }

        [Fact]
        public void Disposing_the_view_disposes_the_playback ()
        {
            var engine = new FakeEngine ();
            var view = new VideoView { Engine = engine };
            view.Source = Anything;

            view.Dispose ();

            Assert.True (engine.Last!.Disposed);
            Assert.Null (view.Playback);
        }

        [Theory]
        [InlineData (VideoStretch.Uniform, 0, 50, 200, 150)]
        [InlineData (VideoStretch.UniformToFill, -100, 0, 300, 200)]
        [InlineData (VideoStretch.Fill, 0, 0, 200, 200)]
        [InlineData (VideoStretch.None, 80, 90, 120, 110)]
        public void A_frame_is_fitted_by_the_stretch_mode (VideoStretch stretch, float left, float top, float right, float bottom)
        {
            var frame = stretch == VideoStretch.None ? (40, 20) : (400, 200);

            var fitted = VideoView.Fit (frame.Item1, frame.Item2, 200, 200, stretch);

            Assert.Equal ((left, top, right, bottom), fitted);
        }

        [Fact]
        public void The_decoder_is_never_handed_the_bitmap_being_painted ()
        {
            using var store = new VideoFrameStore (() => { });
            store.Lock (16, 16);
            store.Publish ();
            var painting = store.Acquire (out _, out _)!.Pixels;

            for (var i = 0; i < 5; i++) {
                Assert.NotEqual (painting, store.Lock (16, 16).Pixels);
                store.Publish ();
            }
        }

        [Fact]
        public void A_frame_buffer_is_padded_as_decoders_require ()
        {
            using var store = new VideoFrameStore (() => { });

            var buffer = store.Lock (100, 50);
            store.Publish ();
            var bitmap = store.Acquire (out var width, out var height)!;

            Assert.Equal (VideoFrameLayout.RowBytes (100), buffer.RowBytes);
            Assert.Equal (0, buffer.RowBytes % 128);
            Assert.Equal (64, bitmap.Height);
            Assert.Equal ((100, 50), (width, height));
        }
    }
}
