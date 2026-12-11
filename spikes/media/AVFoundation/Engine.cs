using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Majorsilence.Forms;
using Majorsilence.Forms.Media;

namespace AVFoundationSpike;

internal sealed class AVFoundationEngine : IMediaEngine
{
    public bool IsAvailable => OperatingSystem.IsMacOS () && Class.AVPlayerItemVideoOutput != 0;
    public string? UnavailableReason => IsAvailable ? null : "AVFoundation is not available.";

    public IMediaPlayback Open (Uri source) => new AVFoundationPlayback (source);

    public void Dispose () { }
}

// AVPlayer + AVPlayerItemVideoOutput, driven by polling from one thread of our own: no key-value observers, no
// notification observers, no completion blocks. Everything the seam needs turned out to be readable that way.
internal sealed class AVFoundationPlayback : IMediaPlayback
{
    private const int ItemReady = 1;
    private const int ItemFailed = 2;
    private const int ControlPaused = 0;
    private const int ControlWaiting = 1;
    private const int ControlPlaying = 2;

    private readonly nint player;
    private readonly nint item;
    private nint output;
    private readonly Thread pump;
    private readonly ManualResetEventSlim closing = new ();
    private readonly object gate = new ();
    private IVideoSink? sink;
    private volatile bool wants_play;
    private volatile bool ready;
    private volatile MediaState reported = MediaState.Stopped;
    private int generation;
    private volatile bool disposed;
    private float volume = 1f;
    private bool muted;
    private string? pending_error;

    // Experiment: does turning the frame thread's own run loop stand in for the main one? (It does not.)
    public static bool TurnOwnRunLoop;

    // Set before the item is ready. The output scales for us, so the cap costs no code here.
    public int MaximumFrameWidth = 4096;
    public int MaximumFrameHeight = 2304;

    // Spike instrumentation.
    public readonly Stopwatch Clock = Stopwatch.StartNew ();
    public readonly ConcurrentQueue<string> Log = new ();
    public readonly ConcurrentQueue<double> Ticks = new ();
    public int Frames;
    public long LastFrameAt;
    public long CopyPixelBufferTicks;
    public long CopyTicks;
    public (int W, int H) BufferSize;
    public (int W, int H) NativeSize;
    public bool HasVideo;
    public bool HasAudio;
    public string? Rotation;
    public string? VideoTrack;   // null when the asset has no video track at all
    public double ReadyAfterMs = double.NaN;

    public AVFoundationPlayback (Uri source)
    {
        using var pool = new AutoreleasePool ();

        var url = source.IsFile
            ? ObjC.Send (Class.NSUrl, Sel.FileUrlWithPath, ObjC.String (source.LocalPath))
            : ObjC.Send (Class.NSUrl, Sel.UrlWithString, ObjC.String (source.AbsoluteUri));

        item = ObjC.Send (ObjC.Send (Class.AVPlayerItem, Sel.Alloc), Sel.InitWithUrl, url);
        player = ObjC.Send (ObjC.Send (Class.AVPlayer, Sel.Alloc), Sel.InitWithPlayerItem, item);
        State = MediaState.Stopped;

        pump = new Thread (Pump) { IsBackground = true, Name = "media-frames" };
        pump.Start ();
    }

    public MediaState State { get; private set; }
    public string? ErrorMessage { get; private set; }
    public event EventHandler? StateChanged;

    public TimeSpan Position {
        get {
            if (disposed)
                return TimeSpan.Zero;

            using var pool = new AutoreleasePool ();
            var seconds = ObjC.SendTime (player, Sel.CurrentTime).Seconds;
            return double.IsFinite (seconds) ? TimeSpan.FromSeconds (Math.Max (0, seconds)) : TimeSpan.Zero;
        }
        set {
            if (!disposed && State is MediaState.Playing or MediaState.Paused)
                Seek (Math.Max (0, value.TotalSeconds));
        }
    }

    public TimeSpan? Duration {
        get {
            if (disposed)
                return null;

            using var pool = new AutoreleasePool ();
            var seconds = ObjC.SendTime (item, Sel.Duration).Seconds;
            return double.IsFinite (seconds) && seconds > 0 ? TimeSpan.FromSeconds (seconds) : null;
        }
    }

    public float Volume {
        get => volume;
        set {
            volume = Math.Clamp (value, 0f, 1f);

            if (!disposed) {
                using var pool = new AutoreleasePool ();
                ObjC.SendVoid (player, Sel.SetVolume, volume);
            }
        }
    }

    public bool Muted {
        get => muted;
        set {
            muted = value;

            if (!disposed) {
                using var pool = new AutoreleasePool ();
                ObjC.SendVoid (player, Sel.SetMuted, (byte) (value ? 1 : 0));
            }
        }
    }

    // Not on the seam yet; here to measure what the platform does with it. Setting a rate also starts playback.
    public double Rate {
        get { using var pool = new AutoreleasePool (); return ObjC.SendFloat (player, Sel.Rate); }
        set { using var pool = new AutoreleasePool (); ObjC.SendVoid (player, Sel.SetRate, (float) value); }
    }

    public int TimeControlStatus { get { using var pool = new AutoreleasePool (); return (int) ObjC.Send (player, Sel.TimeControlStatus); } }

    public IVideoSink? VideoSink {
        set {
            if (disposed || ReferenceEquals (sink, value))
                return;

            Stop ();

            lock (gate)       // waits out a frame in flight, so the old sink is not written after this returns
                sink = value;
        }
    }

    public void Play ()
    {
        if (disposed || State == MediaState.Error)
            return;

        using var pool = new AutoreleasePool ();

        lock (gate) {
            // At the end the player would stay there: play alone does nothing.
            if (State == MediaState.Ended) {
                Seek (0);
                reported = MediaState.Paused;   // so the poll can report Playing, and Ended again later
            }

            wants_play = true;
            ObjC.SendVoid (player, Sel.Play);
        }
    }

    public void Pause ()
    {
        if (disposed || State is not (MediaState.Playing or MediaState.Opening))
            return;

        using var pool = new AutoreleasePool ();

        // Under the gate, or the poll could report Playing from a reading taken before the pause.
        lock (gate) {
            Interlocked.Increment (ref generation);
            wants_play = false;
            ObjC.SendVoid (player, Sel.Pause);
            reported = MediaState.Paused;
        }

        Change (MediaState.Paused);
    }

    public void Stop ()
    {
        if (disposed || State == MediaState.Error)
            return;

        using var pool = new AutoreleasePool ();

        lock (gate) {
            Interlocked.Increment (ref generation);
            wants_play = false;
            ObjC.SendVoid (player, Sel.Pause);

            if (ready)
                Seek (0);

            reported = MediaState.Stopped;
        }

        Change (MediaState.Stopped);
    }

    public void Dispose ()
    {
        if (disposed)
            return;

        disposed = true;
        closing.Set ();
        pump.Join ();

        using var pool = new AutoreleasePool ();
        ObjC.SendVoid (player, Sel.Pause);

        if (output != 0) {
            ObjC.SendVoid (item, Sel.RemoveOutput, output);
            ObjC.SendVoid (output, Sel.Release);
        }

        ObjC.SendVoid (player, Sel.ReplaceCurrentItem, (nint) 0);
        ObjC.SendVoid (item, Sel.Release);
        ObjC.SendVoid (player, Sel.Release);
    }

    // Exact: the default tolerance snaps to a keyframe, which can be seconds away.
    private void Seek (double seconds) => ObjC.SendVoid (player, Sel.SeekToTimeTolerance, CMTime.FromSeconds (seconds), CMTime.Zero, CMTime.Zero);

    private void Change (MediaState state)
    {
        if (State == state)
            return;

        State = state;
        StateChanged?.Invoke (this, EventArgs.Empty);
    }

    private void Pump ()
    {
        while (!closing.Wait (4)) {
            using var pool = new AutoreleasePool ();

            if (TurnOwnRunLoop)
                _ = Native.CFRunLoopRunInMode (Native.RunLoopDefaultMode, 0, 0);

            lock (gate) {
                PollState ();

                if (output != 0)
                    DeliverFrame ();
            }
        }
    }

    // The frame thread reads what an observer would have been told.
    private void PollState ()
    {
        var status = (int) ObjC.Send (item, Sel.Status);

        if (status == ItemFailed) {
            if (reported != MediaState.Error) {
                pending_error = Describe (ObjC.Send (item, Sel.Error));
                Report (MediaState.Error);
            }

            return;
        }

        if (status == ItemReady && !ready)
            OnReady ();

        if (!wants_play)
            return;

        switch ((int) ObjC.Send (player, Sel.TimeControlStatus)) {
            case ControlPlaying:
                Report (MediaState.Playing);
                break;
            case ControlWaiting when reported == MediaState.Stopped:
                Report (MediaState.Opening);
                break;
            case ControlPaused when ready && reported == MediaState.Playing:
                // The player pauses itself at the end of the item; nothing else stops a playback we asked to play.
                var at = ObjC.SendTime (player, Sel.CurrentTime).Seconds;
                var length = ObjC.SendTime (item, Sel.Duration).Seconds;
                Log.Enqueue ($"paused-itself@{Clock.ElapsedMilliseconds} t={at:0.000} of {length:0.000}");

                if (!double.IsFinite (length) || at >= length - 0.1) {
                    wants_play = false;
                    Report (MediaState.Ended);
                }

                break;
        }
    }

    private void OnReady ()
    {
        ReadyAfterMs = Clock.Elapsed.TotalMilliseconds;

        var size = ObjC.SendSize (item, Sel.PresentationSize);
        NativeSize = ((int) size.Width, (int) size.Height);
        HasVideo = size.Width > 0 && size.Height > 0;

        // The synchronous track accessors are deprecated since macOS 15 in favour of a completion block; they still answer.
        var asset = ObjC.Send (item, Sel.Asset);
        HasAudio = ObjC.Send (ObjC.Send (asset, Sel.TracksWithMediaType, ObjC.String ("soun")), Sel.Count) > 0;
        var video = ObjC.Send (asset, Sel.TracksWithMediaType, ObjC.String ("vide"));

        if (ObjC.Send (video, Sel.Count) > 0) {
            var track = ObjC.Send (video, Sel.ObjectAtIndex, (nint) 0);
            var natural = ObjC.SendSize (track, Sel.NaturalSize);
            Rotation = $"track natural {natural.Width:0}x{natural.Height:0} transform {ObjC.SendTransform (track, Sel.PreferredTransform)}";
            VideoTrack = $"playable={ObjC.SendBool (track, Sel.IsPlayable)} decodable={ObjC.SendBool (track, Sel.IsDecodable)}";
        }

        if (HasVideo) {
            var attributes = ObjC.Send (Class.NSMutableDictionary, Sel.Dictionary);
            ObjC.SendVoid (attributes, Sel.SetObjectForKey, ObjC.Send (Class.NSNumber, Sel.NumberWithUnsignedInt, Native.PixelFormat32Bgra), Native.PixelFormatTypeKey);

            var scale = Math.Min (1.0, Math.Min (MaximumFrameWidth / size.Width, MaximumFrameHeight / size.Height));

            if (scale < 1) {
                ObjC.SendVoid (attributes, Sel.SetObjectForKey, ObjC.Send (Class.NSNumber, Sel.NumberWithUnsignedInt, (uint) Math.Max (1, size.Width * scale)), Native.PixelBufferWidthKey);
                ObjC.SendVoid (attributes, Sel.SetObjectForKey, ObjC.Send (Class.NSNumber, Sel.NumberWithUnsignedInt, (uint) Math.Max (1, size.Height * scale)), Native.PixelBufferHeightKey);
            }

            output = ObjC.Send (ObjC.Send (Class.AVPlayerItemVideoOutput, Sel.Alloc), Sel.InitWithPixelBufferAttributes, attributes);
            ObjC.SendVoid (item, Sel.AddOutput, output);
        }

        ready = true;
    }

    private void Report (MediaState next)
    {
        if (reported == next)
            return;

        reported = next;
        Log.Enqueue ($"{next}@{Clock.ElapsedMilliseconds}");
        var raised = Volatile.Read (ref generation);
        var error = pending_error;

        Application.RunOnUIThread (() => {
            if (disposed || raised != Volatile.Read (ref generation))
                return;

            if (next == MediaState.Error)
                ErrorMessage = error;

            Change (next);
        });
    }

    private static string Describe (nint error)
    {
        if (error == 0)
            return "AVFoundation gave no error object.";

        var reason = ObjC.ToManaged (ObjC.Send (error, Sel.LocalizedFailureReason));
        return $"{ObjC.ToManaged (ObjC.Send (error, Sel.Domain))} {ObjC.Send (error, Sel.Code)}: {ObjC.ToManaged (ObjC.Send (error, Sel.LocalizedDescription))}{(reason is null ? "" : " " + reason)}";
    }

    private unsafe void DeliverFrame ()
    {
        var time = ObjC.SendTime (item, Sel.CurrentTime);

        if (ObjC.SendBool (output, Sel.HasNewPixelBuffer, time) == 0)
            return;

        var started = Stopwatch.GetTimestamp ();
        CMTime display;
        var buffer = ObjC.Send (output, Sel.CopyPixelBuffer, time, (nint) (&display));
        var copied = Stopwatch.GetTimestamp ();

        if (buffer == 0)
            return;

        if (Native.CVPixelBufferLockBaseAddress (buffer, 1 /* read only */) != 0) {
            Native.CFRelease (buffer);
            return;
        }

        Ticks.Enqueue (display.Seconds);
        var width = (int) Native.CVPixelBufferGetWidth (buffer);
        var height = (int) Native.CVPixelBufferGetHeight (buffer);
        var stride = (nint) Native.CVPixelBufferGetBytesPerRow (buffer);
        var data = Native.CVPixelBufferGetBaseAddress (buffer);
        BufferSize = (width, height);

        if (sink is not null && data != 0) {
            var target = sink.Lock (width, height);

            for (var row = 0; row < height; row++)
                Buffer.MemoryCopy ((void*) (data + row * stride), (void*) (target.Pixels + row * (nint) target.RowBytes), target.RowBytes, width * 4);

            sink.Publish ();
        }

        _ = Native.CVPixelBufferUnlockBaseAddress (buffer, 1);
        Native.CFRelease (buffer);

        CopyPixelBufferTicks += copied - started;
        CopyTicks += Stopwatch.GetTimestamp () - copied;
        LastFrameAt = Stopwatch.GetTimestamp ();
        Interlocked.Increment (ref Frames);
    }
}
