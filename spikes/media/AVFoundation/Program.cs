using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Media;
using SkiaSharp;

namespace AVFoundationSpike;

internal static class Program
{
    private static readonly AVFoundationEngine engine = new ();

    // Who turns the main thread's CFRunLoop, which AVFoundation turned out to need (SPIKE_RUNLOOP):
    //   ui (default)  the UI thread is the main thread and turns it between its own work, as a desktop backend does
    //   parked        the main thread does nothing else; the "UI" thread is another one, as in a test host
    //   pump          nobody; the frame thread turns its own run loop instead
    //   none          nobody
    private static readonly string run_loop = Environment.GetEnvironmentVariable ("SPIKE_RUNLOOP") ?? "ui";

    // Usage: AVFoundationSpike <folder of clips made by ../make-test-media.sh>
    private static int Main (string[] args)
    {
        if (args.Length != 1 || !Directory.Exists (args[0])) {
            Console.Error.WriteLine ("Pass the folder of test clips.");
            return 2;
        }

        AVFoundationPlayback.TurnOwnRunLoop = run_loop == "pump";

        if (run_loop != "parked")
            return Run (args[0]);

        var worker = new Thread (() => Environment.Exit (Run (args[0]))) { Name = "ui" };
        worker.Start ();

        // With no sources the call returns at once, having still drained the main dispatch queue.
        while (true) {
            if (Native.CFRunLoopRunInMode (Native.RunLoopDefaultMode, 0.05, 0) == 1 /* finished */)
                Thread.Sleep (2);
        }
    }

    private static int Run (string media)
    {
        media = Path.GetFullPath (media);   // new Uri (path) takes only a rooted one
        HeadlessRenderer.Use ();
        Console.WriteLine ($"engine available: {engine.IsAvailable} ({engine.UnavailableReason}); {RuntimeInformation.OSDescription}; process {RuntimeInformation.ProcessArchitecture} on {RuntimeInformation.OSArchitecture}; {RuntimeInformation.FrameworkDescription}; main run loop: {run_loop}");

        // SPIKE_ONLY runs one part.
        switch (Environment.GetEnvironmentVariable ("SPIKE_ONLY")) {
            case "formats": Formats (media); return 0;
            case "behaviour": Behaviour (media); return 0;
            case "seek": SeekDiagnosis (media); return 0;
            case "accuracy": SeekAccuracy (media, "seek.mp4"); SeekAccuracy (media, "seek_nob.mp4"); return 0;
            case "performance": Performance (media); return 0;
            case "churn": Churn (media, 900); return 0;
            case "network": Network (media); return 0;
        }

        Formats (media);
        Colours (media);
        Behaviour (media);
        SeekAccuracy (media, "seek.mp4");
        SeekAccuracy (media, "seek_nob.mp4");
        Network (media);
        Performance (media);
        Churn (media, 150);
        return 0;
    }

    private static void Section (string name) => Console.WriteLine ($"{Environment.NewLine}== {name} ==");

    private static bool Wait (Func<bool> condition, int milliseconds = 8000)
    {
        try {
            HeadlessRenderer.PumpUntil (() => {
                if (run_loop == "ui")
                    _ = Native.CFRunLoopRunInMode (Native.RunLoopDefaultMode, 0, 0);

                return condition ();
            }, TimeSpan.FromMilliseconds (milliseconds));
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

    private static double Since (long timestamp) => (Stopwatch.GetTimestamp () - timestamp) * 1000.0 / Stopwatch.Frequency;

    // A VideoView in a form, playing muted, with the playback instrumented.
    private sealed class Player : IDisposable
    {
        private sealed class Capture (AVFoundationPlayback playback) : IMediaEngine
        {
            public bool IsAvailable => true;
            public string? UnavailableReason => null;
            public IMediaPlayback Open (Uri source) => playback;
            public void Dispose () { }
        }

        public readonly Form Form = new () { Width = 640, Height = 480, FormBorderStyle = FormBorderStyle.None };
        public readonly VideoView View;
        public readonly AVFoundationPlayback Playback;
        public readonly List<MediaState> States = [];

        public Player (string path)
        {
            var uri = new Uri (path);
            Playback = (AVFoundationPlayback) engine.Open (uri);
            Playback.Muted = true;
            View = new VideoView { Left = 0, Top = 0, Width = 640, Height = 360, Engine = new Capture (Playback), Stretch = VideoStretch.Uniform };
            View.StateChanged += (_, _) => States.Add (View.State);
            Form.Controls.Add (View);
            Form.Show ();
            View.Source = uri;
        }

        public bool Start ()
        {
            View.Play ();
            Wait (() => View.State is MediaState.Playing or MediaState.Error);
            return View.State == MediaState.Playing;
        }

        // The colour on screen at a point of the VideoView, through the real control and renderer.
        public string Colour (double x, double y)
        {
            using var shot = SKBitmap.Decode (HeadlessRenderer.CapturePng (Form, 640, 480));
            return Name (shot.GetPixel ((int) (x * View.Width), (int) (y * View.Height)));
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
            "quad_mpeg4.avi", "quad.wmv", "tone.mp3", "tone.m4a", "tone_alac.m4a", "tone.wav", "tone.flac", "tone.ogg", "tone.opus",
            "space dir é.mp4", "odd.mp4", "truncated.mp4", "garbage.mp4", "does-not-exist.mp4",
        ];

        foreach (var file in files) {
            if (!File.Exists (Path.Combine (media, file)) && file != "does-not-exist.mp4") {
                Console.WriteLine ($"{file,-20} (clip not generated on this machine)");
                continue;
            }

            var watch = Stopwatch.StartNew ();
            using var player = new Player (Path.Combine (media, file));
            player.Start ();
            var playing_ms = watch.ElapsedMilliseconds;
            var p = player.Playback;

            if (player.View.State != MediaState.Playing) {
                Console.WriteLine ($"{file,-20} {player.View.State,-8} after {playing_ms} ms: {p.ErrorMessage} [{string.Join (" ", p.Log)}]");
                continue;
            }

            if (p.HasVideo)
                Wait (() => p.Frames > 0, 3000);

            var from = p.Position;
            Sleep (500);
            var advanced = (p.Position - from).TotalSeconds;
            var picture = p.HasVideo && p.Frames > 0 ? $"presentation {p.NativeSize.W}x{p.NativeSize.H} buffer {p.BufferSize.W}x{p.BufferSize.H} frames={p.Frames} [{player.Quadrants ()}]" : p.HasVideo ? "NO FRAMES" : p.VideoTrack is null ? "" : $"A VIDEO TRACK WITH NO PICTURE ({p.VideoTrack})";
            Console.WriteLine ($"{file,-20} {player.View.State,-8} v={p.HasVideo} a={p.HasAudio} dur={p.Duration?.TotalSeconds:0.00} ready {p.ReadyAfterMs:0} ms, playing {playing_ms} ms, advanced {advanced:0.00} s in 0.5 s {picture}");
        }

        using var rotated = new Player (Path.Combine (media, "quad_rot90.mp4"));
        rotated.Start ();
        Wait (() => rotated.Playback.Frames > 3);
        var r = rotated.Playback;
        Console.WriteLine ($"quad_rot90.mp4       presentation {r.NativeSize.W}x{r.NativeSize.H}, buffer {r.BufferSize.W}x{r.BufferSize.H}, {r.Rotation}");
        Console.WriteLine ($"                     on screen (the source's upright order is red,lime / blue,white): [{rotated.Colour (.4, .25)},{rotated.Colour (.6, .25)},{rotated.Colour (.4, .75)},{rotated.Colour (.6, .75)}]");
    }

    private static void Colours (string media)
    {
        Section ("frame bytes straight from the engine (B,G,R,X)");
        var playback = (AVFoundationPlayback) engine.Open (new Uri (Path.Combine (media, "quad.mp4")));
        playback.Muted = true;
        var sink = new RawSink ();
        playback.VideoSink = sink;
        playback.Play ();
        Wait (() => sink.Published > 3);
        Console.WriteLine ($"top-left (red source) bytes: {sink.At (10, 10)}; top-right (lime): {sink.At (400, 10)}; bottom-left (blue): {sink.At (10, 300)}; bottom-right (white): {sink.At (400, 300)}");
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
                pixels = Marshal.AllocHGlobal (row_bytes * VideoFrameLayout.Rows (height));
            }

            return new VideoFrameBuffer (pixels, row_bytes);
        }

        public void Publish () => Published++;

        public string At (int x, int y)
        {
            var p = (byte*) pixels + y * row_bytes + x * 4;
            return $"{p[0]:X2} {p[1]:X2} {p[2]:X2} {p[3]:X2}";
        }

        public void Free () => Marshal.FreeHGlobal (pixels);
    }

    private static void Behaviour (string media)
    {
        Section ("behaviour (quad.mp4, 4 s)");
        using var player = new Player (Path.Combine (media, "quad.mp4"));
        var p = player.Playback;
        Console.WriteLine ($"before Play: state={player.View.State} duration={p.Duration?.TotalSeconds} frames={p.Frames}");
        Wait (() => p.Duration is not null, 3000);
        Sleep (300);
        Console.WriteLine ($"before Play, 300 ms later: duration={p.Duration?.TotalSeconds:0.000} (ready after {p.ReadyAfterMs:0} ms) frames={p.Frames} state={player.View.State}");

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
        Sleep (200);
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
        Console.WriteLine ($"end: reached={ended} after {watch.ElapsedMilliseconds} ms, position {p.Position.TotalSeconds:0.000} of {p.Duration?.TotalSeconds:0.000}, picture {player.Colour (.25, .25)}, timeControlStatus {p.TimeControlStatus}");

        player.View.Play ();
        var restarted = Wait (() => player.View.State == MediaState.Playing, 3000);
        Sleep (300);
        Console.WriteLine ($"Play after Ended restarts: {restarted} at {p.Position.TotalSeconds:0.000}");
        Console.WriteLine ($"states seen: {string.Join (" > ", player.States)}");

        p.Volume = 5;
        p.Volume = .25f;
        Console.WriteLine ($"volume clamps and round trips: {p.Volume}");
        Console.WriteLine ("poll log: " + string.Join (" ", p.Log));
    }

    private static void SeekAccuracy (string media, string file)
    {
        Section ($"seek accuracy ({file}: red, lime, blue, white; one second each, one keyframe)");
        using var player = new Player (Path.Combine (media, file));
        var p = player.Playback;
        player.Start ();
        player.View.Pause ();
        Wait (() => player.View.State == MediaState.Paused);
        Sleep (200);

        foreach (var (seconds, expected) in new[] { (2.5, "blue"), (1.5, "lime"), (3.5, "white"), (0.5, "red"), (1.97, "lime"), (2.03, "blue") }) {
            var frames = p.Frames;
            p.Ticks.Clear ();
            var asked = Stopwatch.GetTimestamp ();
            p.Position = TimeSpan.FromSeconds (seconds);
            Wait (() => p.Frames > frames, 3000);
            var ms = (p.LastFrameAt - asked) * 1000.0 / Stopwatch.Frequency;
            Sleep (200);
            Console.WriteLine ($"paused seek to {seconds}: position {p.Position.TotalSeconds:0.000}, new frames {p.Frames - frames} (display times {string.Join (" ", p.Ticks.Select (t => t.ToString ("0.000")))}), picture {player.Colour (.5, .25)} (want {expected}), first frame after {ms:0} ms");
        }

        player.View.Play ();
        Wait (() => player.View.State == MediaState.Playing);

        foreach (var (seconds, expected) in new[] { (2.2, "blue"), (0.2, "red") }) {
            p.Ticks.Clear ();
            p.Position = TimeSpan.FromSeconds (seconds);
            Sleep (250);
            Console.WriteLine ($"playing seek to {seconds}: position {p.Position.TotalSeconds:0.000} 250 ms later, picture {player.Colour (.5, .25)} (want {expected}), display times {string.Join (" ", p.Ticks.Take (5).Select (t => t.ToString ("0.000")))}");
        }
    }

    // Reads the engine's bytes directly, with no control or renderer in between.
    private static void SeekDiagnosis (string media)
    {
        foreach (var file in new[] { "seek.mp4", "seek_gop15.mp4", "seek_nob.mp4" }) {
            foreach (var paused in new[] { true, false }) {
                Section ($"seek diagnosis {file}, {(paused ? "paused" : "playing")} (raw bytes at 10,10 as B,G,R,X; tick = display time of each new frame)");
                var playback = (AVFoundationPlayback) engine.Open (new Uri (Path.Combine (media, file)));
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

    private static void Network (string media)
    {
        Section ("network");
        var bytes = File.ReadAllBytes (Path.Combine (media, "quad.mp4"));
        var port = 47813;
        using var listener = new HttpListener ();
        listener.Prefixes.Add ($"http://localhost:{port}/");
        listener.Prefixes.Add ($"http://127.0.0.1:{port}/");
        listener.Start ();
        var requests = new List<string> ();
        _ = Serve (listener, bytes, requests);

        foreach (var host in new[] { "localhost", "127.0.0.1" }) {
            using var player = new Player ($"http://{host}:{port}/quad.mp4");
            var ok = player.Start ();
            Wait (() => player.Playback.Frames > 3, 3000);
            Console.WriteLine ($"http://{host}: playing={ok} duration={player.Playback.Duration?.TotalSeconds:0.00} frames={player.Playback.Frames} {(ok ? $"[{player.Quadrants ()}]" : "")} {player.Playback.ErrorMessage}");
        }

        lock (requests)
            Console.WriteLine ($"http requests: {string.Join (" | ", requests)}");

        listener.Stop ();

        foreach (var url in new[] { "http://localhost:1/none.mp4", "http://no-such-host.invalid/none.mp4", "https://no-such-host.invalid/none.mp4" }) {
            using var refused = new Player (url);
            var watch = Stopwatch.StartNew ();
            refused.View.Play ();
            Wait (() => refused.View.State == MediaState.Error, 45000);
            Console.WriteLine ($"unreachable {url}: {refused.View.State} after {watch.ElapsedMilliseconds} ms: {refused.Playback.ErrorMessage}");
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
        Section ("large video, headless (no painting)");

        foreach (var (file, maximum_width, maximum_height) in new[] {
            ("big1080p60.mp4", 1920, 1080), ("big1080p60.mp4", 640, 360), ("big1080p60_hevc.mp4", 1920, 1080), ("big2160p60.mp4", 3840, 2160), ("big2160p60.mp4", 1280, 720),
        }) {
            if (!File.Exists (Path.Combine (media, file)))
                continue;

            var playback = (AVFoundationPlayback) engine.Open (new Uri (Path.Combine (media, file)));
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
            var fetch = playback.CopyPixelBufferTicks;
            var copy = playback.CopyTicks;
            var watch = Stopwatch.StartNew ();
            Sleep (6000);
            process.Refresh ();
            var delivered = playback.Frames - frames;
            double Ms (long ticks) => ticks * 1000.0 / Stopwatch.Frequency / Math.Max (1, delivered);
            Console.WriteLine ($"{file} cap {maximum_width}x{maximum_height}: buffer {playback.BufferSize.W}x{playback.BufferSize.H}, {delivered / watch.Elapsed.TotalSeconds:0.0} fps, copyPixelBuffer {Ms (playback.CopyPixelBufferTicks - fetch):0.00} ms, lock + copy rows {Ms (playback.CopyTicks - copy):0.00} ms, CPU {(process.TotalProcessorTime - cpu) / watch.Elapsed * 100:0}% of one core (this process only)");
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

        var total = Stopwatch.StartNew ();

        for (var i = 0; i <= times; i++) {
            At ("open", i);
            var playback = (AVFoundationPlayback) engine.Open (new Uri (path));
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
                Console.WriteLine ($"after {i}: working set {process.WorkingSet64 / 1024 / 1024} MB, threads {process.Threads.Count}, {total.Elapsed.TotalSeconds:0.0} s");
            }
        }
    }
}
