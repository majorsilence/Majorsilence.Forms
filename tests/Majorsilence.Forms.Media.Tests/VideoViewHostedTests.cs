using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Media.Tests
{
    // VideoPresentation.Hosted, with stand-ins for the engine's element and the backend that shows it. What the element
    // then looks like in a page is the browser tests' to check.
    public class VideoViewHostedTests
    {
        private sealed class HostedPlayback : FakePlayback, IHostedVideoPlayback
        {
            public List<string> Calls { get; } = [];
            public object Element { get; } = new ();
            public Action<object>? Ready;

            public void Host (Action<object> ready)
            {
                Calls.Add ("host");
                Ready = ready;
            }

            public void Unhost () => Calls.Add ("unhost");

            public VideoStretch HostedStretch { set => Calls.Add ($"stretch {value}"); }

            public override void Dispose ()
            {
                Calls.Add ("dispose");
                base.Dispose ();
            }
        }

        private sealed class HostedEngine : IMediaEngine
        {
            public List<HostedPlayback> Opened { get; } = [];
            public bool IsAvailable => true;
            public string? UnavailableReason => null;
            public TimeSpan OpenTimeout { get; set; }
            public Size MaximumFrameSize { get; set; }

            public IMediaPlayback Open (Uri source)
            {
                var playback = new HostedPlayback ();
                Opened.Add (playback);
                return playback;
            }

            public IMediaPlayback Open (System.IO.Stream source) => Open (new Uri ("file:///stream"));
            public void Dispose () { }
        }

        private sealed class Factory : IHtmlElementFactory
        {
            public object? Wrapped;
            public object? Native { get; set; } = new ();

            public object? CreateNativeControl (object element)
            {
                Wrapped = element;
                return Native;
            }
        }

        private static (Form form, VideoView view, HostedEngine engine) Shown (Factory? factory, VideoPresentation presentation = VideoPresentation.Hosted)
        {
            HeadlessRenderer.Use ();
            var engine = new HostedEngine ();
            var view = new VideoView { Engine = engine, Presentation = presentation, ElementFactory = factory, Dock = DockStyle.Fill };
            var form = new Form { ClientSize = new Size (320, 180) };
            form.Controls.Add (view);
            form.Show ();
            view.Source = new Uri ("file:///a.mp4");
            return (form, view, engine);
        }

        private static NativeControlHost? Surface (VideoView view) => view.Controls.OfType<NativeControlHost> ().SingleOrDefault ();

        [Fact]
        public void Frames_is_the_default_and_leaves_the_engine_alone ()
        {
            var (form, view, engine) = Shown (new Factory (), VideoPresentation.Frames);

            using (form) {
                Assert.Equal (VideoPresentation.Frames, new VideoView ().Presentation);
                Assert.DoesNotContain ("host", engine.Opened[0].Calls);
                Assert.False (view.IsHosted);
            }
        }

        [Fact]
        public void The_element_is_put_in_the_view_once_the_engine_has_it ()
        {
            var factory = new Factory ();
            var (form, view, engine) = Shown (factory);

            using (form) {
                var playback = engine.Opened[0];
                Assert.False (view.IsHosted);

                playback.Ready! (playback.Element);

                Assert.True (view.IsHosted);
                Assert.Same (playback.Element, factory.Wrapped);
                Assert.Same (factory.Native, Surface (view)!.NativeControl);

                // Hidden while stopped, and laid out once it shows.
                view.Play ();
                Assert.Equal (view.ClientSize, Surface (view)!.Size);
            }
        }

        [Fact]
        public void A_stopped_source_hides_the_element ()
        {
            var (form, view, engine) = Shown (new Factory ());

            using (form) {
                var playback = engine.Opened[0];
                playback.Ready! (playback.Element);
                Assert.False (Surface (view)!.Visible);

                view.Play ();
                Assert.True (Surface (view)!.Visible);

                view.Stop ();
                Assert.False (Surface (view)!.Visible);
            }
        }

        [Fact]
        public void A_click_on_the_picture_is_the_view_s ()
        {
            var (form, view, engine) = Shown (new Factory ());

            using (form) {
                var playback = engine.Opened[0];
                playback.Ready! (playback.Element);
                view.Play ();
                var clicks = 0;
                view.Click += (_, _) => clicks++;

                var centre = view.PointToScreen (new Point (view.Width / 2, view.Height / 2));
                var at = form.PointToClient (centre);
                HeadlessRenderer.Click (form, at.X, at.Y);

                Assert.Equal (1, clicks);
            }
        }

        [Fact]
        public void A_new_source_lets_the_element_go_before_the_old_playback ()
        {
            var (form, view, engine) = Shown (new Factory ());

            using (form) {
                var first = engine.Opened[0];
                first.Ready! (first.Element);

                view.Source = new Uri ("file:///b.mp4");

                Assert.False (view.IsHosted);
                Assert.Null (Surface (view));
                Assert.Equal (["stretch Uniform", "host", "unhost", "dispose"], first.Calls);

                // The old playback's element arriving late is not the new source's.
                first.Ready! (first.Element);
                Assert.False (view.IsHosted);
            }
        }

        [Fact]
        public void Presentation_and_stretch_can_change_while_playing ()
        {
            var (form, view, engine) = Shown (new Factory ());

            using (form) {
                var playback = engine.Opened[0];
                playback.Ready! (playback.Element);

                view.Stretch = VideoStretch.UniformToFill;
                Assert.Equal ("stretch UniformToFill", playback.Calls[^1]);

                view.Presentation = VideoPresentation.Frames;
                Assert.False (view.IsHosted);
                Assert.Equal ("unhost", playback.Calls[^1]);

                view.Presentation = VideoPresentation.Hosted;
                playback.Ready! (playback.Element);
                Assert.True (view.IsHosted);
            }
        }

        [Fact]
        public void A_backend_that_shows_no_elements_gets_frames ()
        {
            var (form, view, engine) = Shown (factory: null);

            using (form) {
                Assert.DoesNotContain ("host", engine.Opened[0].Calls);
                Assert.False (view.IsHosted);
            }
        }

        [Fact]
        public void A_backend_that_refuses_the_element_gets_frames ()
        {
            var (form, view, engine) = Shown (new Factory { Native = null });

            using (form) {
                var playback = engine.Opened[0];
                playback.Ready! (playback.Element);

                Assert.False (view.IsHosted);
                Assert.Equal ("unhost", playback.Calls[^1]);
            }
        }
    }
}
