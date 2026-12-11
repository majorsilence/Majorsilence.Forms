using System.Diagnostics;
using System.Net;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Media;
using SkiaSharp;

namespace MediaFoundationSpike;

internal static class Program
{
    private static readonly MediaFoundationEngine engine = new ();

    // Usage: MediaFoundationSpike <folder of clips made by ../make-test-media.sh>
    [STAThread]   // as a UI thread would be
    private static int Main (string[] args)
    {
        if (args.Length != 1 || !Directory.Exists (args[0])) {
            Console.Error.WriteLine ("Pass the folder of test clips.");
            return 2;
        }

        var media = args[0];
        HeadlessRenderer.Use ();
        Console.WriteLine ($"engine available: {engine.IsAvailable} ({engine.UnavailableReason}); {Environment.OSVersion.VersionString}; {(Environment.Is64BitProcess ? "x64" : "x86")}");

        Console.WriteLine ($"waveOut devices: {Native.waveOutGetNumDevs ()}");

        // SPIKE_ONLY runs one part; SPIKE_D3D=1 gives the engine a D3D11 device.
        switch (Environment.GetEnvironmentVariable ("SPIKE_ONLY")) {
            case "seek": SeekDiagnosis (media); return 0;
            case "accuracy": SeekAccuracy (media, "seek.mp4"); SeekAccuracy (media, "seek_nob.mp4"); return 0;
            case "performance": Performance (media); return 0;
            case "churn": Churn (media, 900); return 0;
            case "network": Unreachable (); return 0;
        }

        Formats (media);
        Colours (media);
        Behaviour (media);
        SeekAccuracy (media, "seek.mp4");
        Streams (media);
        Performance (media);
        Churn (media, 150);
        return 0;
    }

    private static void Section (string name) => Console.WriteLine ($"{Environment.NewLine}== {name} ==");

    private static bool Wait (Func<bool> condition, int milliseconds = 8000)
    {
        try {
            HeadlessRenderer.PumpUntil (condition, TimeSpan.FromMilliseconds (milliseconds));
            return true;
        } catch (TimeoutException) {
            return false;
        }
    }

    private static void Sleep (int milliseconds)
    {
        var until = Stopwatch.StartNew ();
        Wait (() => until.ElapsedMilliseconds >= milliseconds, milliseconds + 2000);
    }

    // A VideoView in a form, playing muted, with the playback instrumented.
    private sealed class Player : IDisposable
    {
        private sealed class Capture (MediaFoundationPlayback playback) : IMediaEngine
        {
            public bool IsAvailable => true;
            public string? UnavailableReason => null;
            public IMediaPlayback Open (Uri source) => playback;
            public void Dispose () { }
        }

        public readonly Form Form = new () { Width = 640, Height = 480, FormBorderStyle = FormBorderStyle.None };
        public readonly VideoView View;
        public readonly MediaFoundationPlayback Playback;
        public readonly List<MediaState> States = [];

        public Player (string path, MediaFoundationPlayback? playback = null)
        {
            Playback = playback ?? (MediaFoundationPlayback) engine.Open (new Uri (path));
            Playback.Muted = true;
            View = new VideoView { Left = 0, Top = 0, Width = 640, Height = 360, Engine = new Capture (Playback), Stretch = VideoStretch.Uniform };
            View.StateChanged += (_, _) => States.Add (View.State);
            Form.Controls.Add (View);
            Form.Show ();
            View.Source = new Uri (Path.IsPathRooted (path) || path.Contains ("://", StringComparison.Ordinal) ? path : "file:///" + path);
        }

        public bool Start () => Do (() => View.Play (), () => View.State is MediaState.Playing or MediaState.Error) && View.State == MediaState.Playing;

        private static bool Do (Action action, Func<bool> done)
        {
            action ();
            return Wait (done);
        }

        // The colour on screen at a point of the VideoView, through the real control and renderer.
        public string Colour (double x, double y)
        {
            using var shot = SKBitmap.Decode (HeadlessRenderer.CapturePng (Form, 640, 480));
            var pixel = shot.GetPixel ((int) (x * View.Width), (int) (y * View.Height));
            return Name (pixel);
        }

        public string Quadrants () => $"{Colour (.25, .25)},{Colour (.75, .25)},{Colour (.25, .75)},{Colour (.75, .75)}";

        private static string Name (SKColor c)
        {
            static int Level (byte v) => v > 200 ? 1 : v < 60 ? 0 : 2;
            return (Level (c.Red), Level (c.Green), Level (c.Blue)) switch {
                (1, 0, 0) => "red", (0, 1, 0) => "lime", (0, 0, 1) => "blue", (1, 1, 1) => "white", (0, 0, 0) => "black",
                _ => $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}",
            };
        }

        public void Dispose () { View.Dispose (); Form.Close (); }
    }

    private static void Formats (string media)
    {
        Section ("formats");
        string[] files = [
            "quad.mp4", "quad.mov", "quad.mkv", "quad_hevc.mp4", "quad_av1.mp4", "quad_vp8.webm", "quad_vp9.webm", "quad.ogv",
            "quad_mpeg4.avi", "quad.wmv", "tone.mp3", "tone.m4a", "tone.wav", "tone.flac", "tone.ogg", "tone.opus",
            "space dir é.mp4", "odd.mp4", "truncated.mp4", "garbage.mp4", "does-not-exist.mp4",
        ];

        foreach (var file in files) {
            var watch = Stopwatch.StartNew ();
            using var player = new Player (Path.Combine (media, file));
            player.Start ();
            var playing_ms = watch.ElapsedMilliseconds;
            var p = player.Playback;

            if (player.View.State != MediaState.Playing) {
                Console.WriteLine ($"{file,-20} {player.View.State,-8} {p.ErrorMessage} after {playing_ms} ms");
                continue;
            }

            if (p.HasVideo)
                Wait (() => p.Frames > 0, 3000);

            Sleep (300);
            var picture = p.HasVideo && p.Frames > 0 ? $"{p.NativeSize.W}x{p.NativeSize.H} frames={p.Frames} [{player.Quadrants ()}]" : p.HasVideo ? "NO FRAMES" : "";
            Console.WriteLine ($"{file,-20} {player.View.State,-8} v={p.HasVideo} a={p.HasAudio} dur={p.Duration?.TotalSeconds:0.00} t={p.Position.TotalSeconds:0.00} {playing_ms} ms {picture}{(p.TransferFailures > 0 ? $" transferFailures={p.TransferFailures} 0x{p.LastTransferError:X8}" : "")}");
        }

        using var rotated = new Player (Path.Combine (media, "quad_rot90.mp4"));
        rotated.Start ();
        Wait (() => rotated.Playback.Frames > 3);
        Console.WriteLine ($"quad_rot90.mp4       native={rotated.Playback.NativeSize} quadrants(upright source order is red,lime,blue,white)=[{rotated.Colour (.4, .25)},{rotated.Colour (.6, .25)},{rotated.Colour (.4, .75)},{rotated.Colour (.6, .75)}]");
    }

    private static void Colours (string media)
    {
        Section ("frame bytes straight from the engine (B,G,R,X)");
        var playback = (MediaFoundationPlayback) engine.Open (new Uri (Path.Combine (media, "quad.mp4")));
        playback.Muted = true;
        var sink = new RawSink ();
        playback.VideoSink = sink;
        playback.Play ();
        Wait (() => sink.Published > 3);
        Console.WriteLine ($"top-left (red source) bytes: {sink.At (10, 10)}; bottom-left (blue source): {sink.At (10, 300)}");
        playback.Dispose ();
        var count = sink.Published;
        Sleep (200);
        Console.WriteLine ($"frames after Dispose: {sink.Published - count}");
        sink.Free ();
    }

    private sealed unsafe class RawSink : IVideoSink
    {
        private nint pixels;
        private int row_bytes;
        public int Published;

        public VideoFrameBuffer Lock (int width, int height)
        {
            if (pixels == 0) {
                row_bytes = VideoFrameLayout.RowBytes (width);
                pixels = System.Runtime.InteropServices.Marshal.AllocHGlobal (row_bytes * VideoFrameLayout.Rows (height));
            }

            return new VideoFrameBuffer (pixels, row_bytes);
        }

        public void Publish () => Published++;

        public string At (int x, int y)
        {
            var p = (byte*) pixels + y * row_bytes + x * 4;
            return $"{p[0]:X2} {p[1]:X2} {p[2]:X2} {p[3]:X2}";
        }

        public void Free () => System.Runtime.InteropServices.Marshal.FreeHGlobal (pixels);
    }

    private static void Behaviour (string media)
    {
        Section ("behaviour (quad.mp4, 4 s)");
        using var player = new Player (Path.Combine (media, "quad.mp4"));
        var p = player.Playback;
        Console.WriteLine ($"before Play: state={player.View.State} duration={p.Duration?.TotalSeconds} frames={p.Frames}");
        Wait (() => p.Duration is not null, 3000);
        Sleep (300);
        Console.WriteLine ($"before Play, 300 ms later: duration={p.Duration?.TotalSeconds:0.000} frames={p.Frames} state={player.View.State}");

        player.Start ();
        Sleep (1000);
        player.View.Pause ();
        Wait (() => player.View.State == MediaState.Paused);
        var paused_at = p.Position;
        var paused_frames = p.Frames;
        Sleep (500);
        Console.WriteLine ($"pause: {player.View.State} at {paused_at.TotalSeconds:0.000}, 500 ms later {p.Position.TotalSeconds:0.000}, extra frames {p.Frames - paused_frames}, picture {player.Colour (.25, .25)}");

        player.View.Stop ();
        Sleep (400);
        Console.WriteLine ($"stop: {player.View.State} position {p.Position.TotalSeconds:0.000}, picture {player.Colour (.25, .25)}");

        p.Position = TimeSpan.FromSeconds (2);
        Console.WriteLine ($"seek while stopped is ignored: {p.Position.TotalSeconds:0.000}");

        player.Start ();
        var first = p.Position;
        Sleep (1000);
        Console.WriteLine ($"replay after stop: from {first.TotalSeconds:0.000}, advanced {(p.Position - first).TotalSeconds:0.00} s in 1 s");

        p.Rate = 2;
        var from = p.Position;
        Sleep (1000);
        Console.WriteLine ($"rate 2: advanced {(p.Position - from).TotalSeconds:0.00} s in 1 s (reported rate {p.Rate})");
        p.Rate = 1;

        var watch = Stopwatch.StartNew ();
        var ended = Wait (() => player.View.State == MediaState.Ended);
        Sleep (200);
        Console.WriteLine ($"end: reached={ended} after {watch.ElapsedMilliseconds} ms, position {p.Position.TotalSeconds:0.000}, picture {player.Colour (.25, .25)}");

        player.View.Play ();
        var restarted = Wait (() => player.View.State == MediaState.Playing, 3000);
        Console.WriteLine ($"Play after Ended restarts: {restarted} at {p.Position.TotalSeconds:0.000}");
        Console.WriteLine ($"states seen: {string.Join (" > ", player.States)}");

        p.Loop = true;
        p.Position = TimeSpan.FromSeconds (3.5);
        Sleep (1500);
        Console.WriteLine ($"loop: state {player.View.State} position {p.Position.TotalSeconds:0.00} after crossing the end");

        p.Volume = 5;
        p.Volume = .25f;
        Console.WriteLine ($"volume clamps and round trips: {p.Volume}");
        Console.WriteLine ("events: " + string.Join (" ", p.Log.Where (e => e.Event != MediaEvent.TimeUpdate && e.Event != MediaEvent.Progress).Select (e => $"{e.Event}@{e.Ms:0}")));
    }

    private static void SeekAccuracy (string media, string file)
    {
        Section ($"seek accuracy ({file}: red, lime, blue, white; one second each, one keyframe)");
        using var player = new Player (Path.Combine (media, file));
        var p = player.Playback;
        player.Start ();
        player.View.Pause ();
        Wait (() => player.View.State == MediaState.Paused);

        foreach (var (seconds, expected) in new[] { (2.5, "blue"), (1.5, "lime"), (3.5, "white"), (0.5, "red"), (1.97, "lime"), (2.03, "blue") }) {
            var frames = p.Frames;
            var watch = Stopwatch.StartNew ();
            p.Position = TimeSpan.FromSeconds (seconds);
            Wait (() => !p.Seeking && p.Frames > frames, 3000);
            var ms = watch.ElapsedMilliseconds;
            Sleep (100);
            Console.WriteLine ($"paused seek to {seconds}: position {p.Position.TotalSeconds:0.000}, new frames {p.Frames - frames}, picture {player.Colour (.5, .25)} (want {expected}), {ms} ms");
        }
    }

    // Reads the engine's bytes directly, with no control or renderer in between.
    private static void SeekDiagnosis (string media)
    {
        foreach (var file in new[] { "seek.mp4", "seek_gop15.mp4", "seek_nob.mp4" }) {
            foreach (var paused in new[] { true, false }) {
                Section ($"seek diagnosis {file}, {(paused ? "paused" : "playing")} (raw bytes at 10,10 as B,G,R,X; tick = presentation time of each new frame)");
                var playback = (MediaFoundationPlayback) engine.Open (new Uri (Path.Combine (media, file)));
                playback.Muted = true;
                var sink = new RawSink ();
                playback.VideoSink = sink;
                playback.Play ();
                Wait (() => sink.Published > 0);

                if (paused) {
                    playback.Pause ();
                    Wait (() => playback.State == MediaState.Paused);
                }

                Sleep (300);

                foreach (var seconds in new[] { 2.5, 1.5, 3.2, 0.5 }) {
                    playback.Ticks.Clear ();
                    playback.Position = TimeSpan.FromSeconds (seconds);
                    Sleep (paused ? 500 : 200);
                    var ticks = playback.Ticks.ToArray ();
                    Console.WriteLine ($"seek {seconds}: position {playback.Position.TotalSeconds:0.000} bytes[{sink.At (10, 10)}] ticks {ticks.Length}: {string.Join (" ", ticks.Take (6).Select (t => t.ToString ("0.000")))}");
                }

                playback.Dispose ();
                sink.Free ();
            }
        }
    }

    private static void Streams (string media)
    {
        Section ("streams");
        var bytes = File.ReadAllBytes (Path.Combine (media, "quad.mp4"));
        using (var player = new Player ("memory.mp4", MediaFoundationEngine.OpenBytes (bytes, "memory.mp4"))) {
            var ok = player.Start ();
            Wait (() => player.Playback.Frames > 3);
            Console.WriteLine ($"byte stream: playing={ok} duration={player.Playback.Duration?.TotalSeconds:0.00} picture [{player.Quadrants ()}] {player.Playback.ErrorMessage}");
        }

        var port = 47813;
        using var listener = new HttpListener ();
        listener.Prefixes.Add ($"http://localhost:{port}/");
        listener.Start ();
        var requests = new List<string> ();
        _ = Serve (listener, bytes, requests);

        using (var player = new Player ($"http://localhost:{port}/quad.mp4", (MediaFoundationPlayback) engine.Open (new Uri ($"http://localhost:{port}/quad.mp4")))) {
            var ok = player.Start ();
            Wait (() => player.Playback.Frames > 3);
            Console.WriteLine ($"http: playing={ok} duration={player.Playback.Duration?.TotalSeconds:0.00} frames={player.Playback.Frames} {player.Playback.ErrorMessage}");
        }

        Console.WriteLine ($"http requests: {string.Join (" | ", requests)}");
        listener.Stop ();

        Unreachable ();
    }

    private static void Unreachable ()
    {
        foreach (var url in new[] { "http://localhost:1/none.mp4", "http://no-such-host.invalid/none.mp4" }) {
            using var refused = new Player (url, (MediaFoundationPlayback) engine.Open (new Uri (url)));
            var watch = Stopwatch.StartNew ();
            refused.View.Play ();
            Wait (() => refused.View.State == MediaState.Error, 45000);
            Console.WriteLine ($"unreachable {url}: {refused.View.State} after {watch.ElapsedMilliseconds} ms: {refused.Playback.ErrorMessage}");
            Console.WriteLine ("  events: " + string.Join (" ", refused.Playback.Log.Select (e => $"{e.Event}@{e.Ms:0}")));
        }
    }

    private static async Task Serve (HttpListener listener, byte[] data, List<string> requests)
    {
        while (listener.IsListening) {
            try {
                var context = await listener.GetContextAsync ().ConfigureAwait (false);
                var range = context.Request.Headers["Range"];
                lock (requests)
                    requests.Add ($"{context.Request.HttpMethod} {range ?? "(no range)"}");

                var start = 0;
                var end = data.Length - 1;

                if (range is not null && range.StartsWith ("bytes=", StringComparison.Ordinal)) {
                    var parts = range[6..].Split ('-');
                    start = int.Parse (parts[0], System.Globalization.CultureInfo.InvariantCulture);

                    if (parts[1].Length > 0)
                        end = Math.Min (end, int.Parse (parts[1], System.Globalization.CultureInfo.InvariantCulture));

                    context.Response.StatusCode = 206;
                    context.Response.Headers["Content-Range"] = $"bytes {start}-{end}/{data.Length}";
                }

                context.Response.Headers["Accept-Ranges"] = "bytes";
                context.Response.ContentType = "video/mp4";
                context.Response.ContentLength64 = end - start + 1;

                if (context.Request.HttpMethod != "HEAD")
                    await context.Response.OutputStream.WriteAsync (data.AsMemory (start, end - start + 1)).ConfigureAwait (false);

                context.Response.Close ();
            } catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or IOException or InvalidOperationException) {
                // The client hangs up on ranges it no longer wants.
            }
        }
    }

    private static void Performance (string media)
    {
        Section ("1920x1080 at 60 fps, software decode, headless (no painting)");

        foreach (var (maximum_width, maximum_height) in new[] { (1920, 1080), (640, 360) }) {
            var playback = (MediaFoundationPlayback) engine.Open (new Uri (Path.Combine (media, "big1080p60.mp4")));
            playback.MaximumFrameWidth = maximum_width;
            playback.MaximumFrameHeight = maximum_height;
            playback.Muted = true;
            var sink = new RawSink ();
            playback.VideoSink = sink;
            playback.Play ();
            Wait (() => playback.Frames > 0);
            var process = Process.GetCurrentProcess ();
            var cpu = process.TotalProcessorTime;
            var frames = playback.Frames;
            var transfer = playback.TransferTicks;
            var copy = playback.CopyTicks;
            var watch = Stopwatch.StartNew ();
            Sleep (6000);
            process.Refresh ();
            var delivered = playback.Frames - frames;
            double Ms (long ticks) => ticks * 1000.0 / Stopwatch.Frequency / delivered;
            Console.WriteLine ($"cap {maximum_width}x{maximum_height}: {delivered / watch.Elapsed.TotalSeconds:0.0} fps, TransferVideoFrame {Ms (playback.TransferTicks - transfer):0.00} ms, copy {Ms (playback.CopyTicks - copy):0.00} ms, CPU {(process.TotalProcessorTime - cpu) / watch.Elapsed * 100:0}% of one core");
            playback.Dispose ();
            sink.Free ();
        }
    }

    private static void Churn (string media, int times)
    {
        Section ($"open / play / dispose, {times} times");
        var process = Process.GetCurrentProcess ();
        var path = Path.Combine (media, "quad.mp4");

        // A hang here is a finding, so say where it stopped instead of sitting there.
        var step = "";
        var progressed = Stopwatch.StartNew ();
        using var watchdog = new System.Threading.Timer (_ => {
            if (progressed.Elapsed.TotalSeconds > 20) {
                Console.WriteLine ($"HUNG for 20 s in: {step}");
                Environment.Exit (3);
            }
        }, null, 1000, 1000);

        void At (string name, int i)
        {
            step = $"{name}, cycle {i}";
            progressed.Restart ();
        }

        for (var i = 0; i <= times; i++) {
            At ("open", i);
            var playback = (MediaFoundationPlayback) engine.Open (new Uri (path));
            playback.Muted = true;
            var sink = new RawSink ();
            playback.VideoSink = sink;
            At ("play", i);
            playback.Play ();

            if (i % 3 == 0)
                Wait (() => sink.Published > 0, 3000);   // the rest are closed while still opening

            At ("dispose", i);
            playback.Dispose ();
            sink.Free ();
            Wait (() => true);

            if (i % (times / 3) == 0) {
                GC.Collect ();
                GC.WaitForPendingFinalizers ();
                Sleep (500);
                process.Refresh ();
                Console.WriteLine ($"after {i}: private {process.PrivateMemorySize64 / 1024 / 1024} MB, handles {process.HandleCount}, threads {process.Threads.Count}");
            }
        }
    }
}
