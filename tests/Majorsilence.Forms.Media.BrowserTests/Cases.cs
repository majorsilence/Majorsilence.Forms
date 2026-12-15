using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Majorsilence.Forms.Media.BrowserTests;

// The engine cases follow tests/Majorsilence.Forms.Media.Tests/MediaEngineContract.cs, awaiting where it pumps: there is
// one thread here, and blocking it would stop the browser. The clips are described in that project's Media/README.md.
internal sealed class Cases
{
    private static readonly Color Red = Color.FromArgb (255, 0, 0), Lime = Color.FromArgb (0, 255, 0), Blue = Color.FromArgb (0, 0, 255), White = Color.White;

    private readonly Form form;
    private readonly Uri page;
    private readonly HttpClient http = new ();
    private readonly NativeMediaEngine engine = new ();
    private readonly string other_allowed;
    private readonly string other_refused;
    private readonly bool hold;
    private int passed;
    private int failed;

    public Cases (Form form, Uri page)
    {
        this.form = form;
        this.page = page;

        var query = page.Query.TrimStart ('?').Split ('&', StringSplitOptions.RemoveEmptyEntries)
            .Select (pair => pair.Split ('=', 2)).ToDictionary (pair => pair[0], pair => Uri.UnescapeDataString (pair.ElementAtOrDefault (1) ?? ""));
        other_allowed = query.GetValueOrDefault ("cors", "");
        other_refused = query.GetValueOrDefault ("nocors", "");
        hold = query.ContainsKey ("hold");
    }

    public async Task Run ()
    {
        try {
            await Dom.Load ();
            await Fetch ();

            // Left playing for a screenshot.
            if (hold) {
                var view = View ();
                view.Presentation = VideoPresentation.Hosted;
                view.Loop = true;
                view.Load (Local ("quad.mp4"));
                view.Muted = true;
                view.Play ();
                return;
            }

            await Engine ();
            await CrossOrigin ();
            await Hosted ();
        } catch (Exception ex) {
            await Report ($"FAIL the run itself: {ex}");
            failed++;
        }

        await Report ($"done: {passed} passed, {failed} failed");
    }

    private async Task Report (string line)
    {
        Console.WriteLine (line);
        await http.PostAsync (new Uri (page, "report"), new StringContent (line));
    }

    // Local files are ones in the runtime's own file system.
    private async Task Fetch ()
    {
        Directory.CreateDirectory (Path.Combine (AppContext.BaseDirectory, "Media"));

        foreach (var name in new[] { "quad.mp4", "quad_rot90.mp4", "seek.mp4", "odd.mp4", "tone.mp3", "tone.m4a", "garbage.mp4" })
            await File.WriteAllBytesAsync (Local (name), await http.GetByteArrayAsync (new Uri (page, "media/" + name)));
    }

    private static string Local (string name) => Path.Combine (AppContext.BaseDirectory, "Media", name);

    private IMediaPlayback Open (string name) => engine.Open (new Uri (Local (name)));

    private static async Task Until (Func<bool> condition, double seconds = 20)
    {
        var watch = Stopwatch.StartNew ();

        while (!condition ()) {
            if (watch.Elapsed.TotalSeconds > seconds)
                throw new TimeoutException ($"Not within {seconds} s.");

            await Task.Delay (20);
        }
    }

    private static Task Wait (double seconds) => Task.Delay (TimeSpan.FromSeconds (seconds));

    private static void Check (bool condition, string what)
    {
        if (!condition)
            throw new InvalidOperationException (what);
    }

    private async Task Case (string name, Func<Task> body)
    {
        try {
            await body ();
            passed++;
            await Report ($"pass {name}");
        } catch (Exception ex) {
            failed++;
            await Report ($"FAIL {name}: {ex.GetType ().Name}: {ex.Message}");
        } finally {
            foreach (var control in form.Controls.ToArray ()) {
                form.Controls.Remove (control);
                control.Dispose ();
            }
        }
    }

    private async Task Frames (Uri source, Color a, Color b, Color c, Color d, Size? size = null)
    {
        using var playback = engine.Open (source);
        var sink = new Sink ();
        playback.VideoSink = sink;
        playback.Play ();
        await Until (() => playback.State == MediaState.Error || sink.Shows (a, b, c, d), 10);
        Check (playback.State == MediaState.Playing, $"{playback.State} {playback.ErrorMessage}");
        Check (size is null || playback.VideoSize == size, $"video size {playback.VideoSize}");
    }

    private async Task Engine ()
    {
        await Case ("a missing file is not found", async () => {
            using var playback = Open ("nothing.mp4");
            await Until (() => playback.State == MediaState.Error, 5);
            Check (playback.Error == MediaError.NotFound, $"{playback.Error}");
        });

        await Case ("a file that is not media is unsupported", async () => {
            using var playback = Open ("garbage.mp4");
            await Until (() => playback.State == MediaState.Error, 10);
            Check (playback.Error == MediaError.Unsupported, $"{playback.Error}");
        });

        await Case ("opening without playing learns the length", async () => {
            using var playback = Open ("quad.mp4");
            await Until (() => playback.Duration is not null, 10);
            await Wait (0.3);
            Check (playback.State == MediaState.Stopped && playback.Position == TimeSpan.Zero, $"{playback.State} {playback.Position}");
            Check (Math.Abs (playback.Duration!.Value.TotalSeconds - 4) < 0.2, $"{playback.Duration}");
        });

        await Case ("the picture arrives the right way up", () => Frames (new Uri (Local ("quad.mp4")), Red, Lime, Blue, White, new Size (640, 360)));
        await Case ("a rotated recording arrives upright", () => Frames (new Uri (Local ("quad_rot90.mp4")), Lime, White, Red, Blue, new Size (360, 640)));
        await Case ("a web address plays", () => Frames (new Uri (page, "media/quad.mp4"), Red, Lime, Blue, White));

        await Case ("an odd size shows no padding", async () => {
            using var full = new NativeMediaEngine { MaximumFrameSize = new Size (1920, 1080) };
            using var playback = full.Open (new Uri (Local ("odd.mp4")));
            var sink = new Sink ();
            playback.VideoSink = sink;
            playback.Play ();
            await Until (() => sink.Shows (Red, Red, Red, Red));
            Check (sink.Size == new Size (642, 362), $"{sink.Size}");
        });

        await Case ("play, pause and stop", async () => {
            using var playback = Open ("quad.mp4");
            playback.Play ();
            await Until (() => playback.State == MediaState.Playing && playback.Position.TotalSeconds > 0.3);
            playback.Pause ();
            await Wait (0.3);
            var at = playback.Position;
            await Wait (0.5);
            Check (playback.State == MediaState.Paused && Math.Abs ((playback.Position - at).TotalSeconds) < 0.1, $"{playback.State} {at} {playback.Position}");
            playback.Play ();
            await Until (() => playback.State == MediaState.Playing);
            playback.Stop ();
            await Wait (0.5);
            Check (playback.State == MediaState.Stopped && playback.Position == TimeSpan.Zero, $"{playback.State} {playback.Position}");
        });

        await Case ("the end is reported once and play starts again", async () => {
            using var playback = Open ("seek.mp4");
            var sink = new Sink ();
            playback.VideoSink = sink;
            var ended = 0;
            playback.StateChanged += (_, _) => ended += playback.State == MediaState.Ended ? 1 : 0;
            playback.Play ();
            await Until (() => playback.State == MediaState.Ended);
            var at = playback.Position.TotalSeconds;
            await Wait (0.5);
            Check (ended == 1 && at is > 3.6 and < 4.25, $"ended {ended} times at {at}");
            Check (sink.Centre (White), "the last frame is not kept");
            playback.Play ();
            await Until (() => playback.State == MediaState.Playing && sink.Centre (Red));
        });

        await Case ("seeking lands on the right picture", async () => {
            using var playback = Open ("seek.mp4");
            var sink = new Sink ();
            playback.VideoSink = sink;
            playback.Play ();
            await Until (() => playback.State == MediaState.Playing && sink.Centre (Red));
            playback.Position = TimeSpan.FromSeconds (2.4);
            await Until (() => sink.Centre (Blue), 5);
            playback.Pause ();
            await Wait (0.3);
            playback.Position = TimeSpan.FromSeconds (1.5);
            await Until (() => sink.Centre (Lime), 5);
            Check (playback.State == MediaState.Paused, $"{playback.State}");
        });

        await Case ("the position moves at the rate", async () => {
            using var playback = Open ("quad.mp4");
            playback.Rate = 2f;
            playback.Play ();
            await Until (() => playback.Position.TotalSeconds > 0.2);
            var from = playback.Position;
            var watch = Stopwatch.StartNew ();
            await Wait (1.4);
            var speed = (playback.Position - from).TotalSeconds / watch.Elapsed.TotalSeconds;
            Check (speed is > 1.4 and < 2.6, $"{speed}");
        });

        foreach (var sound in new[] { "tone.mp3", "tone.m4a" })
            await Case ($"sound alone plays to the end ({sound})", async () => {
                using var playback = Open (sound);
                playback.Play ();
                await Until (() => playback.State == MediaState.Ended);
                Check (playback.VideoSize is null, $"{playback.VideoSize}");
            });

        await Case ("a stream plays", async () => {
            using var content = new MemoryStream (File.ReadAllBytes (Local ("quad.mp4")));
            using var playback = engine.Open (content);
            var sink = new Sink ();
            playback.VideoSink = sink;
            playback.Play ();
            await Until (() => sink.Shows (Red, Lime, Blue, White));
        });

        await Case ("the sink is not written after dispose", async () => {
            var playback = Open ("quad.mp4");
            var sink = new Sink ();
            playback.VideoSink = sink;
            playback.Play ();
            await Until (() => sink.Frames > 2);
            playback.Dispose ();
            var after = sink.Frames;
            await Wait (0.5);
            Check (after == sink.Frames, "written after dispose");
        });

        await Case ("many playbacks can be opened and dropped", async () => {
            for (var i = 0; i < 40; i++) {
                using var playback = Open ("quad.mp4");
                playback.VideoSink = new Sink ();
                playback.Play ();
                await Wait (i % 3 * 0.05);
            }

            await Frames (new Uri (Local ("quad.mp4")), Red, Lime, Blue, White);
        });
    }

    private async Task CrossOrigin ()
    {
        if (other_allowed.Length == 0 || other_refused.Length == 0)
            return;

        await Case ("another origin that allows it shows frames", () => Frames (new Uri (other_allowed + "quad.mp4"), Red, Lime, Blue, White));

        await Case ("another origin that does not says so", async () => {
            using var playback = engine.Open (new Uri (other_refused + "quad.mp4"));
            playback.VideoSink = new Sink ();
            playback.Play ();
            await Until (() => playback.State == MediaState.Error, 10);
            Check (playback.ErrorMessage!.Contains ("CORS", StringComparison.Ordinal), playback.ErrorMessage!);
        });

        await Case ("sound from such an origin still plays", async () => {
            using var playback = engine.Open (new Uri (other_refused + "tone.mp3"));
            playback.Play ();
            await Until (() => playback.State is MediaState.Ended or MediaState.Error, 15);
            Check (playback.State == MediaState.Ended, $"{playback.State} {playback.ErrorMessage}");
        });

        await Case ("no such file on another origin is a network error", async () => {
            using var playback = engine.Open (new Uri (other_allowed + "nothing.mp4"));
            playback.Play ();
            await Until (() => playback.State == MediaState.Error, 10);
            Check (playback.Error == MediaError.Network, $"{playback.Error} {playback.ErrorMessage}");
        });
    }

    // A view of 320 x 240 at 40,30, so that a wrong position or size cannot pass for a right one.
    private VideoView View (Control? parent = null)
    {
        var view = new VideoView { Engine = engine, Bounds = new Rectangle (40, 30, 320, 240) };
        (parent?.Controls ?? form.Controls).Add (view);
        return view;
    }

    private async Task<VideoView> HostedPlaying (string source, Control? parent = null)
    {
        var view = View (parent);
        view.Presentation = VideoPresentation.Hosted;
        view.Load (source);
        view.Muted = true;
        view.Play ();
        await Until (() => view.IsHosted && Dom.Videos () == 1 && Dom.Visible () && Dom.Time () > 0.2);
        return view;
    }

    // Where the view is on the page, which the canvas fills from its top left.
    // In logical pixels, which are the page's: PointToScreen answers in the display's.
    private Point OnPage (Control control)
    {
        var at = control.Location;

        // Up to a child of the form; above that is the form's own surface.
        for (var child = control; !form.Controls.Contains (child) && child.Parent is { } parent; child = parent)
            at.Offset (parent.Location);

        return at;
    }

    private static async Task Lies (double left, double top, double width, double height)
    {
        bool There () => Math.Abs (Dom.Left () - left) <= 1.5 && Math.Abs (Dom.Top () - top) <= 1.5
            && Math.Abs (Dom.Width () - width) <= 1.5 && Math.Abs (Dom.Height () - height) <= 1.5;

        try {
            await Until (There, 5);
        } catch (TimeoutException) {
            throw new InvalidOperationException ($"element at {Dom.Left ()},{Dom.Top ()} {Dom.Width ()}x{Dom.Height ()}, expected {left},{top} {width}x{height}");
        }
    }

    private async Task Hosted ()
    {
        await Case ("hosted: the element lies over the view and copies no frames", async () => {
            var view = await HostedPlaying (Local ("quad.mp4"));
            var at = OnPage (view);
            await Lies (at.X, at.Y, 320, 240);
            Check (Dom.Fit () == "contain" && Dom.Clip () == "none", $"{Dom.Fit ()} {Dom.Clip ()}");
        });

        await Case ("hosted: the element follows the view and its stretch", async () => {
            var view = await HostedPlaying (Local ("quad.mp4"));
            view.Bounds = new Rectangle (100, 80, 480, 270);
            view.Stretch = VideoStretch.Fill;
            var at = OnPage (view);
            await Lies (at.X, at.Y, 480, 270);
            Check (Dom.Fit () == "fill", Dom.Fit ());
        });

        await Case ("hosted: scrolling moves the element and clips it", async () => {
            var panel = new Panel { Bounds = new Rectangle (20, 20, 400, 200), AutoScroll = true };
            form.Controls.Add (panel);
            var view = await HostedPlaying (Local ("quad.mp4"), panel);
            view.Bounds = new Rectangle (0, 0, 320, 240);
            panel.Controls.Add (new Panel { Bounds = new Rectangle (0, 600, 10, 10) });
            var before = OnPage (view);
            await Lies (before.X, before.Y, 320, 240);

            panel.AutoScrollPosition = new Point (0, 100);
            await Until (() => view.Top == -100, 5);
            await Lies (before.X, before.Y - 100, 320, 240);
            Check (Dom.Clip ().StartsWith ("inset(100px", StringComparison.Ordinal), $"clip {Dom.Clip ()}");
        });

        await Case ("hosted: moving a container moves the element", async () => {
            var panel = new Panel { Bounds = new Rectangle (10, 10, 500, 400) };
            var inner = new Panel { Bounds = new Rectangle (5, 5, 450, 350) };
            panel.Controls.Add (inner);
            form.Controls.Add (panel);
            var view = await HostedPlaying (Local ("quad.mp4"), inner);
            var at = OnPage (view);
            await Lies (at.X, at.Y, 320, 240);
            panel.Location = new Point (110, 60);
            await Lies (at.X + 100, at.Y + 50, 320, 240);
        });

        await Case ("hosted: a click on the picture is the view's", async () => {
            var view = await HostedPlaying (Local ("quad.mp4"));
            var at = OnPage (view);
            await Lies (at.X, at.Y, 320, 240);
            var clicks = 0;
            view.Click += (_, _) => clicks++;
            Check (Dom.Hit (at.X + 160, at.Y + 120) != "VIDEO", "the element takes the pointer");
            Dom.Click (at.X + 160, at.Y + 120);
            await Until (() => clicks == 1, 5);
        });

        await Case ("hosted: stop hides the element and play shows it", async () => {
            var view = await HostedPlaying (Local ("quad.mp4"));
            view.Stop ();
            await Until (() => !Dom.Visible (), 5);
            view.Play ();
            await Until (() => Dom.Visible (), 5);
        });

        await Case ("hosted: back to frames takes the element away", async () => {
            var view = await HostedPlaying (Local ("quad.mp4"));
            view.Presentation = VideoPresentation.Frames;
            await Until (() => Dom.Videos () == 0, 5);
            view.Presentation = VideoPresentation.Hosted;
            await Until (() => Dom.Videos () == 1 && Dom.Visible (), 5);
        });

        await Case ("hosted: a new source replaces the element", async () => {
            var view = await HostedPlaying (Local ("quad.mp4"));
            view.Load (Local ("seek.mp4"));
            view.Play ();
            await Until (() => view.IsHosted && Dom.Videos () == 1 && Dom.Visible () && Dom.Time () > 0.2, 10);
            var at = OnPage (view);
            await Lies (at.X, at.Y, 320, 240);
        });

        await Case ("hosted: disposing the view removes the element", async () => {
            var view = await HostedPlaying (Local ("quad.mp4"));
            form.Controls.Remove (view);
            view.Dispose ();
            await Until (() => Dom.Videos () == 0, 5);
        });

        if (other_refused.Length > 0)
            await Case ("hosted: another origin needs no permission", async () => {
                var view = View ();
                view.Presentation = VideoPresentation.Hosted;
                view.Source = new Uri (other_refused + "quad.mp4");
                view.Muted = true;
                view.Play ();
                await Until (() => view.State == MediaState.Error || (view.IsHosted && Dom.Videos () == 1 && Dom.Visible () && Dom.Time () > 0.2), 10);
                Check (view.State == MediaState.Playing, $"{view.State} {view.ErrorMessage}");
            });
    }

    private sealed class Sink : IVideoSink
    {
        private byte[] data = [];
        private GCHandle handle;
        private int row;

        public Size Size;
        public int Frames;

        public VideoFrameBuffer Lock (int width, int height)
        {
            row = VideoFrameLayout.RowBytes (width);
            var length = row * VideoFrameLayout.Rows (height);

            if (data.Length != length) {
                if (handle.IsAllocated)
                    handle.Free ();

                data = new byte[length];
                handle = GCHandle.Alloc (data, GCHandleType.Pinned);
            }

            Size = new Size (width, height);
            return new VideoFrameBuffer (handle.AddrOfPinnedObject (), row);
        }

        public void Publish () => Frames++;

        private bool Near (int x, int y, Color color)
        {
            var i = y * row + x * 4;
            return Math.Abs (data[i + 2] - color.R) <= 40 && Math.Abs (data[i + 1] - color.G) <= 40 && Math.Abs (data[i] - color.B) <= 40;
        }

        public bool Centre (Color color) => Frames > 0 && Near (Size.Width / 2 + 4, Size.Height / 2 + 4, color);

        // The four quarters: top left, top right, bottom left, bottom right.
        public bool Shows (Color a, Color b, Color c, Color d) => Frames > 0
            && Near (Size.Width / 4, Size.Height / 4, a) && Near (Size.Width * 3 / 4, Size.Height / 4, b)
            && Near (Size.Width / 4, Size.Height * 3 / 4, c) && Near (Size.Width * 3 / 4, Size.Height * 3 / 4, d);
    }
}
