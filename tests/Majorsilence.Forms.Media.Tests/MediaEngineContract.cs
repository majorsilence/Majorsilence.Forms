using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Media.Tests
{
    /// <summary>What every engine has to do. One subclass per engine; a missing engine skips with its reason.</summary>
    public abstract class MediaEngineContract
    {
        private static readonly Color Red = Color.FromArgb (255, 0, 0);
        private static readonly Color Lime = Color.FromArgb (0, 255, 0);
        private static readonly Color Blue = Color.FromArgb (0, 0, 255);
        private static readonly Color White = Color.FromArgb (255, 255, 255);

        private static readonly TimeSpan Patience = TimeSpan.FromSeconds (20);

        /// <summary>Makes the engine under test, set up to stay off the sound card.</summary>
        protected abstract IMediaEngine CreateEngine ();

        // For the cases that wait on sound to play. Overridden where a machine with no sound device cannot.
        protected virtual void RequireSoundOutput () { }

        private readonly List<IMediaPlayback> opened = [];

        private Recording Engine ()
        {
            var engine = new Recording (CreateEngine (), opened);

            if (!engine.IsAvailable) {
                var reason = engine.UnavailableReason;
                engine.Dispose ();
                Assert.Skip ($"Engine not available. {reason}");
            }

            return engine;
        }

        private static string Clip (string name) => Path.Combine (AppContext.BaseDirectory, "Media", name);

        private static Uri ClipUri (string name) => new (Clip (name));

        // A timeout alone says nothing from a machine one cannot sit at, so it carries what the playbacks said.
        private void Until (Func<bool> condition, TimeSpan? limit = null)
        {
            try {
                HeadlessRenderer.PumpUntil (condition, limit ?? Patience);
            } catch (TimeoutException ex) {
                var said = string.Join ("; ", opened.Select (p => $"{p.State} {p.Error} '{p.ErrorMessage}' at {p.Position} of {p.Duration}, picture {p.VideoSize}"));
                throw new TimeoutException ($"{ex.Message} Playbacks: {said}", ex);
            }
        }

        private sealed class Recording (IMediaEngine engine, List<IMediaPlayback> opened) : IMediaEngine
        {
            public bool IsAvailable => engine.IsAvailable;
            public string? UnavailableReason => engine.UnavailableReason;
            public TimeSpan OpenTimeout { get => engine.OpenTimeout; set => engine.OpenTimeout = value; }
            public Size MaximumFrameSize { get => engine.MaximumFrameSize; set => engine.MaximumFrameSize = value; }
            public IMediaPlayback Open (Uri source) => Keep (engine.Open (source));
            public IMediaPlayback Open (Stream source) => Keep (engine.Open (source));
            public void Dispose () => engine.Dispose ();

            private IMediaPlayback Keep (IMediaPlayback playback)
            {
                opened.Add (playback);
                return playback;
            }
        }

        // Lets the engine and the UI thread run for a while.
        private static void Run (double seconds)
        {
            var watch = Stopwatch.StartNew ();
            HeadlessRenderer.PumpUntil (() => watch.Elapsed.TotalSeconds >= seconds, TimeSpan.FromSeconds (seconds + 20));
        }

        [Fact]
        public void A_missing_file_is_not_found ()
        {
            using var engine = Engine ();
            using var playback = engine.Open (new Uri (Path.Combine (Path.GetTempPath (), $"{Guid.NewGuid ():N}.mp4")));

            playback.Play ();

            Until (() => playback.State == MediaState.Error, TimeSpan.FromSeconds (5));
            Assert.Equal (MediaError.NotFound, playback.Error);
            Assert.NotNull (playback.ErrorMessage);
        }

        [Fact]
        public void A_file_that_is_not_media_is_unsupported ()
        {
            using var engine = Engine ();
            using var playback = engine.Open (ClipUri ("garbage.mp4"));

            playback.Play ();

            Until (() => playback.State == MediaState.Error, TimeSpan.FromSeconds (10));
            Assert.Equal (MediaError.Unsupported, playback.Error);
        }

        [Fact]
        public void A_server_that_never_answers_times_out ()
        {
            using var engine = Engine ();
            engine.OpenTimeout = TimeSpan.FromSeconds (2);
            var listener = new TcpListener (IPAddress.Loopback, 0);   // connections queue and are never read
            listener.Start ();

            try {
                using var playback = engine.Open (new Uri ($"http://127.0.0.1:{((IPEndPoint) listener.LocalEndpoint).Port}/quad.mp4"));
                playback.Play ();

                Until (() => playback.State == MediaState.Error, TimeSpan.FromSeconds (10));
                Assert.Equal (MediaError.Network, playback.Error);
            } finally {
                listener.Stop ();
            }
        }

        [Fact]
        public void Opening_without_playing_stays_stopped_and_learns_the_length ()
        {
            using var engine = Engine ();
            using var playback = engine.Open (ClipUri ("quad.mp4"));

            Until (() => playback.Duration is not null, TimeSpan.FromSeconds (10));
            Run (0.3);

            Assert.Equal (MediaState.Stopped, playback.State);
            Assert.Equal (TimeSpan.Zero, playback.Position);
            Assert.InRange (playback.Duration!.Value.TotalSeconds, 3.8, 4.2);
        }

        [Fact]
        public void Play_pause_and_stop_change_the_state_on_the_UI_thread ()
        {
            using var engine = Engine ();
            using var playback = engine.Open (ClipUri ("quad.mp4"));
            var ui = Environment.CurrentManagedThreadId;
            var states = new List<MediaState> ();
            var other_threads = 0;
            playback.StateChanged += (_, _) => {
                states.Add (playback.State);

                if (Environment.CurrentManagedThreadId != ui)
                    other_threads++;
            };

            playback.Play ();
            Until (() => playback.State == MediaState.Playing && playback.Position > TimeSpan.FromSeconds (0.3));

            playback.Pause ();
            Assert.Equal (MediaState.Paused, playback.State);
            Run (0.3);
            var paused_at = playback.Position;
            Run (0.5);
            Assert.InRange ((playback.Position - paused_at).TotalSeconds, -0.1, 0.1);
            Assert.Equal (MediaState.Paused, playback.State);

            playback.Play ();
            Until (() => playback.State == MediaState.Playing);

            playback.Stop ();
            Assert.Equal (MediaState.Stopped, playback.State);
            Run (0.5);

            Assert.Equal (MediaState.Stopped, playback.State);   // nothing late arrived
            Assert.Equal (TimeSpan.Zero, playback.Position);
            Assert.Equal (0, other_threads);
            Assert.Equal (MediaState.Stopped, states[^1]);
            Assert.DoesNotContain (MediaState.Error, states);
        }

        [Fact]
        public void The_end_is_reported_once_and_play_starts_again ()
        {
            using var engine = Engine ();
            using var playback = engine.Open (ClipUri ("seek.mp4"));
            var sink = new CaptureSink ();
            playback.VideoSink = sink;
            var ended = 0;
            playback.StateChanged += (_, _) => ended += playback.State == MediaState.Ended ? 1 : 0;

            playback.Play ();
            Until (() => playback.State == MediaState.Ended);
            var at_end = playback.Position;
            Run (0.5);

            Assert.Equal (1, ended);
            Assert.InRange (at_end.TotalSeconds, 3.6, 4.25);
            Assert.True (sink.Shows (White), sink.Describe ());   // the last frame is kept

            playback.Play ();
            Until (() => playback.State == MediaState.Playing && sink.Shows (Red));
        }

        [Fact]
        public void The_picture_arrives_the_right_way_up_and_round ()
        {
            using var engine = Engine ();
            using var playback = engine.Open (ClipUri ("quad.mp4"));
            var sink = new CaptureSink ();
            playback.VideoSink = sink;

            playback.Play ();
            Until (() => sink.Quadrants (Red, Lime, Blue, White));

            Assert.Equal (new Size (640, 360), sink.Size);
            Assert.Equal (new Size (640, 360), playback.VideoSize);
        }

        [Fact]
        public void A_rotated_recording_arrives_upright ()
        {
            using var engine = Engine ();
            using var playback = engine.Open (ClipUri ("quad_rot90.mp4"));
            var sink = new CaptureSink ();
            playback.VideoSink = sink;

            playback.Play ();

            // A quarter turn clockwise on screen or the other way, by the sign of the rotation: ffmpeg's
            // "-display_rotation 90" turns counterclockwise, putting the top right (lime) at the top left.
            Until (() => sink.Quadrants (Lime, White, Red, Blue));

            Assert.Equal (new Size (360, 640), sink.Size);
            Assert.Equal (new Size (360, 640), playback.VideoSize);
        }

        [Fact]
        public void An_odd_size_shows_no_padding ()
        {
            using var engine = Engine ();
            using var playback = engine.Open (ClipUri ("odd.mp4"));
            var sink = new CaptureSink ();
            playback.VideoSink = sink;

            playback.Play ();
            Until (() => sink.Quadrants (Red, Red, Red, Red));

            Assert.Equal (new Size (642, 362), sink.Size);
            Assert.True (sink.CornersAre (Red), sink.Describe ());
        }

        [Fact]
        public void Frames_are_no_larger_than_the_cap ()
        {
            using var engine = Engine ();
            engine.MaximumFrameSize = new Size (320, 320);
            using var playback = engine.Open (ClipUri ("quad.mp4"));
            var sink = new CaptureSink ();
            playback.VideoSink = sink;

            playback.Play ();
            Until (() => sink.Quadrants (Red, Lime, Blue, White));

            Assert.Equal (new Size (320, 180), sink.Size);
            Assert.Equal (new Size (640, 360), playback.VideoSize);
        }

        [Fact]
        public void Seeking_lands_on_the_right_picture ()
        {
            using var engine = Engine ();
            using var playback = engine.Open (ClipUri ("seek.mp4"));
            var sink = new CaptureSink ();
            playback.VideoSink = sink;
            playback.Play ();
            Until (() => playback.State == MediaState.Playing && sink.Shows (Red));

            playback.Position = TimeSpan.FromSeconds (2.4);
            Until (() => sink.Shows (Blue), TimeSpan.FromSeconds (5));
            Assert.InRange (playback.Position.TotalSeconds, 2.3, 3.0);

            playback.Pause ();
            Run (0.3);
            playback.Position = TimeSpan.FromSeconds (1.5);
            Until (() => Math.Abs (playback.Position.TotalSeconds - 1.5) < 0.2, TimeSpan.FromSeconds (5));
            Assert.Equal (MediaState.Paused, playback.State);
        }

        [Fact]
        public void The_position_moves_at_the_rate ()
        {
            RequireSoundOutput ();
            using var engine = Engine ();
            using var playback = engine.Open (ClipUri ("quad.mp4"));
            playback.Rate = 2f;
            playback.Play ();
            Until (() => playback.Position > TimeSpan.FromSeconds (0.2));

            var from = playback.Position;
            var watch = Stopwatch.StartNew ();
            Run (1.4);   // long enough that a position updated in steps averages out
            var speed = (playback.Position - from).TotalSeconds / watch.Elapsed.TotalSeconds;

            Assert.InRange (speed, 1.4, 2.6);
        }

        [Fact]
        public void Volume_and_mute_are_kept_and_clamped ()
        {
            RequireSoundOutput ();
            using var engine = Engine ();
            using var playback = engine.Open (ClipUri ("tone.mp3"));

            playback.Volume = 3f;
            Assert.Equal (1f, playback.Volume);
            playback.Volume = 0.25f;
            playback.Muted = true;
            playback.Play ();
            Until (() => playback.State == MediaState.Playing);

            Assert.Equal (0.25f, playback.Volume);
            Assert.True (playback.Muted);
        }

        [Theory]
        [InlineData ("tone.mp3")]
        [InlineData ("tone.m4a")]
        public void Sound_alone_plays_to_the_end (string file)
        {
            RequireSoundOutput ();
            using var engine = Engine ();
            using var playback = engine.Open (ClipUri (file));

            playback.Play ();
            Until (() => playback.State == MediaState.Ended);

            Assert.Null (playback.VideoSize);
            Assert.InRange (playback.Duration!.Value.TotalSeconds, 2.8, 3.2);
        }

        [Fact]
        public void A_path_with_spaces_and_accents_plays ()
        {
            using var engine = Engine ();
            var folder = Directory.CreateTempSubdirectory ("mf media é ");

            try {
                var path = Path.Combine (folder.FullName, "a clip é #1.mp4");
                File.Copy (Clip ("quad.mp4"), path);
                using var playback = engine.Open (new Uri (path));
                var sink = new CaptureSink ();
                playback.VideoSink = sink;

                playback.Play ();
                Until (() => sink.Quadrants (Red, Lime, Blue, White));
            } finally {
                folder.Delete (true);
            }
        }

        [Fact]
        public void A_stream_plays ()
        {
            using var engine = Engine ();
            using var stream = new MemoryStream (File.ReadAllBytes (Clip ("quad.mp4")));
            using var playback = engine.Open (stream);
            var sink = new CaptureSink ();
            playback.VideoSink = sink;

            playback.Play ();
            Until (() => sink.Quadrants (Red, Lime, Blue, White));
        }

        [Fact]
        public void A_web_address_plays ()
        {
            using var engine = Engine ();
            using var server = new ClipServer (Clip ("quad.mp4"));
            using var playback = engine.Open (server.Address);
            var sink = new CaptureSink ();
            playback.VideoSink = sink;

            playback.Play ();
            Until (() => sink.Quadrants (Red, Lime, Blue, White));
        }

        [Fact]
        public void The_sink_is_not_written_after_dispose ()
        {
            using var engine = Engine ();
            var playback = engine.Open (ClipUri ("quad.mp4"));
            var sink = new CaptureSink ();
            playback.VideoSink = sink;
            playback.Play ();
            Until (() => sink.Frames > 2);

            var watch = Stopwatch.StartNew ();
            playback.Dispose ();

            Assert.InRange (watch.Elapsed.TotalSeconds, 0, 3);
            var after = sink.Frames;
            var locks = sink.Locks;
            Run (0.5);
            Assert.Equal (after, sink.Frames);
            Assert.Equal (locks, sink.Locks);
        }

        [Fact]
        public void Many_playbacks_can_be_opened_and_dropped ()
        {
            using var engine = Engine ();

            for (var i = 0; i < 60; i++) {
                using var playback = engine.Open (ClipUri ("quad.mp4"));
                playback.VideoSink = new CaptureSink ();
                playback.Play ();

                // Dropped at different moments: before opening, while opening, while playing.
                Run (i % 3 == 0 ? 0 : i % 3 == 1 ? 0.02 : 0.15);
            }
        }

        [Fact]
        public void A_looping_view_starts_again ()
        {
            using var engine = Engine ();
            using var view = new VideoView { Engine = engine, Loop = true, AutoPlay = true };
            var starts = 0;
            view.StateChanged += (_, _) => starts += view.State == MediaState.Playing ? 1 : 0;

            view.Source = ClipUri ("seek.mp4");

            Until (() => starts >= 2);
        }
    }

    // Keeps a copy of the newest frame.
    internal sealed class CaptureSink : IVideoSink
    {
        private readonly object gate = new ();
        private byte[] writing = [];
        private byte[] shown = [];
        private GCHandle handle;
        private int row_bytes;
        private int width;
        private int height;
        private Size shown_size;
        private int shown_row_bytes;
        private int frames;
        private int locks;

        public int Frames => Volatile.Read (ref frames);

        public int Locks => Volatile.Read (ref locks);

        public Size Size {
            get { lock (gate) return shown_size; }
        }

        public VideoFrameBuffer Lock (int width, int height)
        {
            Interlocked.Increment (ref locks);
            row_bytes = VideoFrameLayout.RowBytes (width);
            var length = row_bytes * VideoFrameLayout.Rows (height);

            if (writing.Length != length) {
                if (handle.IsAllocated)
                    handle.Free ();

                writing = new byte[length];
                handle = GCHandle.Alloc (writing, GCHandleType.Pinned);
            }

            this.width = width;
            this.height = height;
            return new VideoFrameBuffer (handle.AddrOfPinnedObject (), row_bytes);
        }

        public void Publish ()
        {
            lock (gate) {
                shown = (byte[]) writing.Clone ();
                shown_size = new Size (width, height);
                shown_row_bytes = row_bytes;
            }

            Interlocked.Increment (ref frames);
        }

        private Color At (int x, int y)
        {
            var i = y * shown_row_bytes + x * 4;
            return Color.FromArgb (shown[i + 2], shown[i + 1], shown[i]);
        }

        private bool Near (int x, int y, Color color)
        {
            var pixel = At (x, y);
            return Math.Abs (pixel.R - color.R) <= 40 && Math.Abs (pixel.G - color.G) <= 40 && Math.Abs (pixel.B - color.B) <= 40;
        }

        public bool Shows (Color color)
        {
            lock (gate)
                return !shown_size.IsEmpty && Near (shown_size.Width / 2 + 4, shown_size.Height / 2 + 4, color);
        }

        public bool Quadrants (Color top_left, Color top_right, Color bottom_left, Color bottom_right)
        {
            lock (gate) {
                if (shown_size.IsEmpty)
                    return false;

                int left = shown_size.Width / 4, right = shown_size.Width * 3 / 4;
                int top = shown_size.Height / 4, bottom = shown_size.Height * 3 / 4;

                return Near (left, top, top_left) && Near (right, top, top_right)
                    && Near (left, bottom, bottom_left) && Near (right, bottom, bottom_right);
            }
        }

        public bool CornersAre (Color color)
        {
            lock (gate) {
                int right = shown_size.Width - 1, bottom = shown_size.Height - 1;
                return Near (0, 0, color) && Near (right, 0, color) && Near (0, bottom, color) && Near (right, bottom, color);
            }
        }

        public string Describe ()
        {
            lock (gate)
                return shown_size.IsEmpty ? "no frame" : $"{shown_size}, middle {At (shown_size.Width / 2 + 4, shown_size.Height / 2 + 4)}, corner {At (shown_size.Width - 1, shown_size.Height - 1)}";
        }
    }

    // Serves one file over HTTP on the loopback, with ranges, which media stacks ask for.
    internal sealed class ClipServer : IDisposable
    {
        private readonly TcpListener listener = new (IPAddress.Loopback, 0);
        private readonly byte[] content;

        public ClipServer (string path)
        {
            content = File.ReadAllBytes (path);
            listener.Start ();
            Address = new Uri ($"http://127.0.0.1:{((IPEndPoint) listener.LocalEndpoint).Port}/{Path.GetFileName (path)}");
            _ = Task.Run (Accept);
        }

        public Uri Address { get; }

        private async Task Accept ()
        {
            try {
                while (true) {
                    var client = await listener.AcceptTcpClientAsync ().ConfigureAwait (false);
                    _ = Task.Run (() => Answer (client));
                }
            } catch (Exception ex) when (ex is SocketException or ObjectDisposedException) {
                // Disposed.
            }
        }

        private async Task Answer (TcpClient client)
        {
            using (client) {
                try {
                    var stream = client.GetStream ();
                    var reader = new StreamReader (stream);
                    var request = await reader.ReadLineAsync ().ConfigureAwait (false);
                    long from = 0, to = content.Length - 1;
                    var ranged = false;

                    while (await reader.ReadLineAsync ().ConfigureAwait (false) is { Length: > 0 } header) {
                        if (!header.StartsWith ("Range: bytes=", StringComparison.OrdinalIgnoreCase))
                            continue;

                        var parts = header["Range: bytes=".Length..].Split ('-');
                        ranged = true;
                        from = long.Parse (parts[0]);

                        if (parts.Length > 1 && parts[1].Length > 0)
                            to = Math.Min (to, long.Parse (parts[1]));
                    }

                    var head = ranged ? $"HTTP/1.1 206 Partial Content\r\nContent-Range: bytes {from}-{to}/{content.Length}\r\n" : "HTTP/1.1 200 OK\r\n";
                    head += $"Content-Type: video/mp4\r\nAccept-Ranges: bytes\r\nContent-Length: {Math.Max (0, to - from + 1)}\r\nConnection: close\r\n\r\n";
                    await stream.WriteAsync (System.Text.Encoding.ASCII.GetBytes (head)).ConfigureAwait (false);

                    if (request?.StartsWith ("HEAD", StringComparison.Ordinal) != true && to >= from)
                        await stream.WriteAsync (content.AsMemory ((int) from, (int) (to - from + 1))).ConfigureAwait (false);
                } catch (IOException) {
                    // The client went away.
                }
            }
        }

        public void Dispose () => listener.Stop ();
    }
}
