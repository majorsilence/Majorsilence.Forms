using System.Diagnostics;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Media;
using MediaFoundationSpike;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioProbe;

// Proves sound comes out, not just that an engine says it is playing: plays a 440 Hz tone and measures it in what
// Windows mixes for the default output device (WASAPI loopback, which is taken before the endpoint's own volume
// and mute, so a muted speaker does not hide it). Other programs' sound lands in the same capture, so the tone is
// measured at its own frequency and compared with a neighbouring one.
internal static class Program
{
    private const double Tone = 440;
    private const double Neighbour = 1000;

    private static readonly object gate = new ();
    private static readonly List<float> captured = [];
    private static WaveFormat format = null!;
    private static double quiet = 0.02;   // below this a step tone counts as absent; raised to clear other sound on the machine

    // Usage: AudioProbe <folder of clips made by ../make-test-media.sh> <vlc|mf> [libvlc folder]
    [STAThread]
    private static int Main (string[] args)
    {
        if (args.Length < 2 || !Directory.Exists (args[0])) {
            Console.Error.WriteLine ("Pass the folder of test clips, then vlc or mf, then the libvlc folder for vlc.");
            return 2;
        }

        var media = args[0];
        HeadlessRenderer.Use ();

        using IMediaEngine engine = args[1] == "mf"
            ? new MediaFoundationEngine ()
            : new LibVlcEngine (args.Length > 2 ? args[2] : null, "--quiet");

        Console.WriteLine ($"engine {args[1]} available: {engine.IsAvailable} ({engine.UnavailableReason}); {(Environment.Is64BitProcess ? "x64" : "x86")}; waveOut devices: {Native.waveOutGetNumDevs ()}");

        if (!engine.IsAvailable)
            return 1;

        using var enumerator = new MMDeviceEnumerator ();
        var device = enumerator.GetDefaultAudioEndpoint (DataFlow.Render, Role.Multimedia);
        Console.WriteLine ($"output: {device.FriendlyName}; endpoint volume {device.AudioEndpointVolume.MasterVolumeLevelScalar:0.00}, muted {device.AudioEndpointVolume.Mute}");

        using var capture = new WasapiLoopbackCapture (device);
        format = capture.WaveFormat;

        if (format.Encoding != WaveFormatEncoding.IeeeFloat && format is not WaveFormatExtensible { BitsPerSample: 32 }) {
            Console.WriteLine ($"capture format {format} is not 32-bit float; not measured");
            return 1;
        }

        capture.DataAvailable += (_, e) => {
            lock (gate)
                for (var i = 0; i + 4 <= e.BytesRecorded; i += 4 * format.Channels)
                    captured.Add (BitConverter.ToSingle (e.Buffer, i));   // first channel only
        };
        capture.StartRecording ();
        Pump (300);

        var floor = Measure (800);
        Console.WriteLine ($"nothing playing: {floor}");
        quiet = Math.Max (quiet, Math.Max (floor.Amplitude, floor.Other) * 4);

        if (Environment.GetEnvironmentVariable ("PROBE_ONLY") == "latency") {
            Latency (engine, Path.Combine (media, "tone8.wav"));
            return 0;
        }

        if (Environment.GetEnvironmentVariable ("PROBE_ONLY") == "steps") {
            Steps (engine, media, null);
            return 0;
        }

        // The same clips through a bare LibVLCSharp player (no video callbacks, none of LibVlcPlayback), to tell
        // a wrapper fault from a libvlc one.
        if (Environment.GetEnvironmentVariable ("PROBE_ONLY") == "direct") {
            Steps (engine, media, "direct");
            return 0;
        }

        if (Environment.GetEnvironmentVariable ("PROBE_ONLY") != "formats")
            Controls (engine, Path.Combine (media, "tone8.wav"), floor);

        // PROBE_PASSES repeats the format pass, to see whether a silent start recurs and on which file.
        var passes = int.TryParse (Environment.GetEnvironmentVariable ("PROBE_PASSES"), out var p) ? p : 1;

        for (var pass = 0; pass < passes; pass++)
            Formats (engine, media, floor);

        capture.StopRecording ();
        return 0;
    }

    // One long tone, so that each control can be measured while it still sounds.
    private static void Controls (IMediaEngine engine, string file, Level floor)
    {
        Console.WriteLine ($"{Environment.NewLine}== controls, {Path.GetFileName (file)} ==");

        using (var early = engine.Open (new Uri (file))) {
            early.Volume = 0.25f;
            early.Play ();
            Wait (() => early.State == MediaState.Playing);
            Pump (400);
            Console.WriteLine ($"volume 0.25 set before Play: {Measure (600).Against (floor)}");
        }

        Pump (400);

        using var playback = engine.Open (new Uri (file));
        var watch = Stopwatch.StartNew ();
        playback.Play ();
        Wait (() => playback.State == MediaState.Playing);
        Console.WriteLine ($"Playing after {watch.ElapsedMilliseconds} ms");

        Pump (300);
        var full = Measure (700);
        Console.WriteLine ($"volume 1:           {full.Against (floor)}");

        playback.Muted = true;
        Pump (300);
        Console.WriteLine ($"muted:              {Measure (600).Against (floor)}");

        playback.Muted = false;
        playback.Volume = 0.5f;
        Pump (300);
        var half = Measure (600);
        Console.WriteLine ($"unmuted, volume 0.5: {half.Against (floor)}; amplitude {half.Amplitude / full.Amplitude:0.00} of volume 1");

        playback.Volume = 0f;
        Pump (300);
        Console.WriteLine ($"volume 0:           {Measure (500).Against (floor)}");

        playback.Volume = 1f;
        playback.Pause ();
        Pump (300);
        Console.WriteLine ($"paused ({playback.State}):  {Measure (500).Against (floor)}");

        playback.Play ();
        Wait (() => playback.State == MediaState.Playing);
        Pump (300);
        Console.WriteLine ($"resumed ({playback.State}): {Measure (500).Against (floor)}");

        playback.Stop ();
        Pump (300);
        Console.WriteLine ($"stopped ({playback.State}): {Measure (500).Against (floor)}");
    }

    private static void Formats (IMediaEngine engine, string media, Level floor)
    {
        Console.WriteLine ($"{Environment.NewLine}== formats ==");
        string[] files = [
            "tone.wav", "tone.mp3", "tone.m4a", "tone.flac", "tone.ogg", "tone.opus",
            "quad.mp4", "quad.mov", "quad.mkv", "quad_vp8.webm", "quad_vp9.webm", "quad_av1.mp4", "quad.ogv",
            "quad_mpeg4.avi", "quad.wmv", "quad_hevc.mp4",
        ];

        foreach (var file in files) {
            using var playback = engine.Open (new Uri (Path.Combine (media, file)));
            var clock = Stopwatch.StartNew ();
            playback.Play ();

            // From Play, in 100 ms windows over 4.5 s (the clips are 3-4 s): when sound starts and stops, and when
            // the engine reports Playing and the end. '#' sounding, '.' quiet.
            long onset = -1, last = -1, playing = -1, ended = -1;
            var windows = new System.Text.StringBuilder ();

            while (clock.ElapsedMilliseconds < 4500) {
                var start = clock.ElapsedMilliseconds;
                var sound = Measure (100).Sounds (floor);
                windows.Append (sound ? '#' : '.');

                if (sound) {
                    last = clock.ElapsedMilliseconds;

                    if (onset < 0)
                        onset = start;
                }

                if (playing < 0 && playback.State == MediaState.Playing)
                    playing = clock.ElapsedMilliseconds;

                if (ended < 0 && playback.State is MediaState.Ended or MediaState.Error)
                    ended = clock.ElapsedMilliseconds;
            }

            Console.WriteLine ($"{file,-16} {playback.State,-8} [{windows}] sound {onset}-{last} ms, Playing seen at {playing} ms, end seen at {ended} ms {playback.ErrorMessage}");
            playback.Stop ();
            Pump (250);
        }
    }

    // How long each control takes to be heard: 100 ms windows after each call. '#' at least half the level
    // before the first call, '+' quieter but audible, '.' below the quiet threshold.
    private static void Latency (IMediaEngine engine, string file)
    {
        Console.WriteLine ($"{Environment.NewLine}== latency, {Path.GetFileName (file)}, 100 ms windows after each call ==");
        using var playback = engine.Open (new Uri (file));
        playback.Play ();
        Wait (() => playback.State == MediaState.Playing);
        Pump (500);
        var full = Measure (300).Amplitude;
        Console.WriteLine ($"level before: {full:0.0000}");

        (string Name, Action Call)[] calls = [
            ("Muted = true", () => playback.Muted = true),
            ("Muted = false", () => playback.Muted = false),
            ("Volume = 0", () => playback.Volume = 0f),
            ("Volume = 1", () => playback.Volume = 1f),
            ("Pause", playback.Pause),
            ("Play", playback.Play),
        ];

        foreach (var (name, call) in calls) {
            call ();
            var windows = new System.Text.StringBuilder ();

            for (var i = 0; i < 8; i++) {
                var level = Amplitude (Capture (100), Tone);
                windows.Append (level >= full / 2 ? '#' : level > quiet ? '+' : '.');
            }

            Console.WriteLine ($"{name,-14} [{windows}] {playback.State}");
        }

        playback.Stop ();
    }

    // Clips of one second each at 440, 550 and 660 Hz, so a missing start or end shows as a short or absent step.
    private static void Steps (IMediaEngine engine, string media, string? player)
    {
        Console.WriteLine ($"{Environment.NewLine}== steps through {player ?? "the engine"}: a 440 Hz, b 550 Hz, c 660 Hz, one second each; 100 ms windows from Play ==");

        foreach (var file in new[] { "steps.wav", "steps.mp3", "steps.m4a", "steps.flac", "steps.ogg", "steps.opus" }) {
            if (player is not null) {
                Console.WriteLine ($"{file,-11} {Direct (Path.Combine (media, file))}");
                Pump (300);
                continue;
            }

            using var playback = engine.Open (new Uri (Path.Combine (media, file)));
            var clock = Stopwatch.StartNew ();
            playback.Play ();
            var windows = new System.Text.StringBuilder ();
            long ended = -1;

            while (clock.ElapsedMilliseconds < 4500) {
                float[] samples = Capture (100);
                double a = Amplitude (samples, 440), b = Amplitude (samples, 550), c = Amplitude (samples, 660);
                var top = Math.Max (a, Math.Max (b, c));
                windows.Append (top < quiet ? '.' : top == a ? 'a' : top == b ? 'b' : 'c');

                if (ended < 0 && playback.State is MediaState.Ended or MediaState.Error)
                    ended = clock.ElapsedMilliseconds;
            }

            var counts = $"a={windows.ToString ().Count (x => x == 'a')} b={windows.ToString ().Count (x => x == 'b')} c={windows.ToString ().Count (x => x == 'c')}";
            Console.WriteLine ($"{file,-11} [{windows}] {counts} windows, end seen at {ended} ms, duration {playback.Duration?.TotalSeconds:0.00} s");
            playback.Stop ();
            Pump (300);
        }
    }

    // LibVlcEngine has already called Core.Initialize with the folder, so this LibVLC loads the same libvlc.
    private static LibVLCSharp.Shared.LibVLC? direct;

    private static string Direct (string path)
    {
        direct ??= new LibVLCSharp.Shared.LibVLC ("--quiet");
        using var media = new LibVLCSharp.Shared.Media (direct, new Uri (path));
        using var player = new LibVLCSharp.Shared.MediaPlayer (media);
        long ended = -1;
        var clock = Stopwatch.StartNew ();
        player.EndReached += (_, _) => Interlocked.CompareExchange (ref ended, clock.ElapsedMilliseconds, -1);
        player.Play ();
        var windows = new System.Text.StringBuilder ();

        while (clock.ElapsedMilliseconds < 4500) {
            float[] samples = Capture (100);
            double a = Amplitude (samples, 440), b = Amplitude (samples, 550), c = Amplitude (samples, 660);
            var top = Math.Max (a, Math.Max (b, c));
            windows.Append (top < quiet ? '.' : top == a ? 'a' : top == b ? 'b' : 'c');
        }

        var length = player.Length;
        player.Stop ();
        return $"[{windows}] a={windows.ToString ().Count (x => x == 'a')} b={windows.ToString ().Count (x => x == 'b')} c={windows.ToString ().Count (x => x == 'c')} windows, EndReached at {Interlocked.Read (ref ended)} ms, length {length} ms";
    }

    private static float[] Capture (int milliseconds)
    {
        lock (gate)
            captured.Clear ();

        Pump (milliseconds);

        lock (gate)
            return [.. captured];
    }

    private static Level Measure (int milliseconds)
    {
        lock (gate)
            captured.Clear ();

        Pump (milliseconds);

        float[] samples;

        lock (gate)
            samples = [.. captured];

        return new Level (Amplitude (samples, Tone), Amplitude (samples, Neighbour), samples.Length);
    }

    // Goertzel: the amplitude of one frequency, as a fraction of full scale.
    private static double Amplitude (float[] samples, double frequency)
    {
        if (samples.Length == 0)
            return 0;

        var coefficient = 2 * Math.Cos (2 * Math.PI * frequency / format.SampleRate);
        double previous = 0, before = 0;

        foreach (var sample in samples) {
            var current = sample + coefficient * previous - before;
            before = previous;
            previous = current;
        }

        var power = previous * previous + before * before - coefficient * previous * before;
        return 2 * Math.Sqrt (Math.Max (power, 0)) / samples.Length;
    }

    private static void Pump (int milliseconds) => Wait (() => false, milliseconds);

    private static bool Wait (Func<bool> condition, int milliseconds = 8000)
    {
        try {
            HeadlessRenderer.PumpUntil (condition, TimeSpan.FromMilliseconds (milliseconds));
            return true;
        } catch (TimeoutException) {
            return false;
        }
    }

    private readonly record struct Level (double Amplitude, double Other, int Samples)
    {
        // Sounding: the tone stands well above the quiet floor and above a frequency it does not contain.
        // quiet, not a multiple of the floor alone: other programs' sound can raise the floor at the tone's frequency.
        public bool Sounds (Level floor) => Samples > 0 && Amplitude > quiet && Amplitude > Other * 10;

        public string Against (Level floor)
        {
            var sounding = Sounds (floor);
            return $"{(Samples == 0 ? "NO CAPTURE" : sounding ? "SOUND" : "silent")} 440 Hz {Amplitude:0.0000} (1 kHz {Other:0.0000}, {Samples} samples)";
        }

        public override string ToString () => $"440 Hz {Amplitude:0.00000}, 1 kHz {Other:0.00000}, {Samples} samples";
    }
}
