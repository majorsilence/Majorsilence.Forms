using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Majorsilence.Forms;
using Majorsilence.Forms.Media;

namespace MediaFoundationSpike;

internal enum MediaEvent : uint
{
    LoadStart = 1, Progress, Suspend, Abort, Error, Emptied, Stalled, Play, Pause, LoadedMetadata, LoadedData, Waiting,
    Playing, CanPlay, CanPlayThrough, Seeking, Seeked, TimeUpdate, Ended, RateChange, DurationChange, VolumeChange,
    FormatChange = 1000, FirstFrameReady = 1009, BufferingStarted = 1005, BufferingEnded = 1006,
}

[GeneratedComClass]
internal sealed partial class Notify (Action<MediaEvent, nint, uint> handler) : IMFMediaEngineNotify
{
    public void EventNotify (uint mediaEvent, nint param1, uint param2) => handler ((MediaEvent) mediaEvent, param1, param2);
}

internal sealed class MediaFoundationEngine : IMediaEngine
{
    private static readonly int startup = Start ();

    public bool IsAvailable => startup >= 0;
    public string? UnavailableReason => startup >= 0 ? null : $"Media Foundation is not available (0x{startup:X8}).";

    public IMediaPlayback Open (Uri source) => new MediaFoundationPlayback (source, null);

    /// <summary>What a Stream overload on the seam would call. The name is only a container-type hint.</summary>
    public static MediaFoundationPlayback OpenBytes (byte[] data, string name) => new (new Uri ("file:///" + name), data);

    public void Dispose () { }

    private static int Start ()
    {
        try {
            return Native.MFStartup (Native.MfVersion, 0);
        } catch (DllNotFoundException) {
            return unchecked((int) 0x8007007E);   // Windows N without the media feature pack
        }
    }
}

internal sealed class MediaFoundationPlayback : IMediaPlayback
{
    private readonly IMFMediaEngine engine;
    private readonly IWICImagingFactory wic;
    private readonly Notify notify;
    private readonly Thread pump;
    private readonly ManualResetEventSlim closing = new ();
    private readonly object gate = new ();
    private IVideoSink? sink;
    private IWICBitmap? bitmap;
    private nint bitmap_pointer;
    private int bitmap_width;
    private int bitmap_height;
    private int generation;
    private bool disposed;
    private float volume = 1f;
    private bool muted;

    public int MaximumFrameWidth = 1920;
    public int MaximumFrameHeight = 1080;

    // Spike instrumentation.
    public readonly ConcurrentQueue<(double Ms, MediaEvent Event, nint P1, uint P2)> Log = new ();
    public readonly Stopwatch Clock = Stopwatch.StartNew ();
    public int Frames;
    public readonly ConcurrentQueue<double> Ticks = new ();
    public long TransferTicks;
    public long CopyTicks;
    public int TransferFailures;
    public int LastTransferError;

    public MediaFoundationPlayback (Uri source, byte[]? data)
    {
        wic = Native.Create<IWICImagingFactory> (Native.ClsidWicImagingFactory);
        notify = new Notify (OnEvent);

        Marshal.ThrowExceptionForHR (Native.MFCreateAttributes (out var attributes_pointer, 2));
        var attributes = Native.Wrap<IMFAttributes> (attributes_pointer);
        var callback = Native.Com.GetOrCreateComInterfaceForObject (notify, CreateComInterfaceFlags.None);
        attributes.SetUnknown (Native.MediaEngineCallback, callback);
        attributes.SetUINT32 (Native.MediaEngineVideoOutputFormat, Native.DxgiFormatB8G8R8A8Unorm);

        if (Environment.GetEnvironmentVariable ("SPIKE_D3D") is "1")
            UseHardware (attributes);

        // No DXGI device manager (unless asked above) and no HWND: frame-server mode with software decoding.
        var factory = Native.Create<IMFMediaEngineClassFactory> (Native.ClsidMediaEngineClassFactory);
        factory.CreateInstance (0, attributes, out var engine_pointer);
        engine = Native.Wrap<IMFMediaEngine> (engine_pointer);
        Marshal.Release (callback);
        Native.Release (attributes);
        Native.Release (factory);

        State = MediaState.Stopped;

        if (data is null) {
            var url = Marshal.StringToBSTR (source.IsFile ? source.LocalPath : source.AbsoluteUri);
            engine.SetSource (url);
            Marshal.FreeBSTR (url);
        } else {
            var stream = Native.SHCreateMemStream (data, (uint) data.Length);
            Marshal.ThrowExceptionForHR (Native.MFCreateMFByteStreamOnStream (stream, out var bytes));
            var url = Marshal.StringToBSTR (source.AbsoluteUri);
            ((IMFMediaEngineEx) engine).SetSourceFromByteStream (bytes, url);
            Marshal.FreeBSTR (url);
            Marshal.Release (bytes);
            Marshal.Release (stream);
        }

        pump = new Thread (Pump) { IsBackground = true, Name = "media-frames" };
        pump.Start ();
    }

    // Optional: hand the engine a D3D11 device so it can decode on the GPU. Leaks the device; spike only.
    private static void UseHardware (IMFAttributes attributes)
    {
        Marshal.ThrowExceptionForHR (Native.D3D11CreateDevice (0, 1 /* HARDWARE */, 0, 0x800 | 0x20 /* VIDEO_SUPPORT | BGRA_SUPPORT */, 0, 0, 7, out var device, out _, out var context));
        var thread_safety = (ID3D10Multithread) Native.Com.GetOrCreateObjectForComInstance (device, CreateObjectFlags.None);
        thread_safety.SetMultithreadProtected (1);
        Marshal.ThrowExceptionForHR (Native.MFCreateDXGIDeviceManager (out var token, out var manager_pointer));
        var manager = (IMFDXGIDeviceManager) Native.Com.GetOrCreateObjectForComInstance (manager_pointer, CreateObjectFlags.None);
        manager.ResetDevice (device, token);
        attributes.SetUnknown (Native.MediaEngineDxgiManager, manager_pointer);
        Marshal.Release (manager_pointer);
        Marshal.Release (context);
    }

    public MediaState State { get; private set; }
    public string? ErrorMessage { get; private set; }
    public uint ErrorCode { get; private set; }
    public int ErrorHResult { get; private set; }
    public event EventHandler? StateChanged;

    public bool HasVideo => !disposed && engine.HasVideo () != 0;
    public bool HasAudio => !disposed && engine.HasAudio () != 0;
    public bool Seeking => !disposed && engine.IsSeeking () != 0;
    public (uint W, uint H) NativeSize { get { engine.GetNativeVideoSize (out var w, out var h); return (w, h); } }

    public TimeSpan Position {
        get {
            if (disposed)
                return TimeSpan.Zero;

            var seconds = engine.GetCurrentTime ();
            return double.IsFinite (seconds) ? TimeSpan.FromSeconds (Math.Max (0, seconds)) : TimeSpan.Zero;
        }
        set {
            if (!disposed && State is MediaState.Playing or MediaState.Paused)
                engine.SetCurrentTime (Math.Max (0, value.TotalSeconds));
        }
    }

    public TimeSpan? Duration {
        get {
            if (disposed)
                return null;

            var seconds = engine.GetDuration ();
            return double.IsFinite (seconds) && seconds > 0 ? TimeSpan.FromSeconds (seconds) : null;
        }
    }

    public float Volume {
        get => volume;
        set {
            volume = Math.Clamp (value, 0f, 1f);

            if (!disposed)
                engine.SetVolume (volume);
        }
    }

    public bool Muted {
        get => muted;
        set {
            muted = value;

            if (!disposed)
                engine.SetMuted (value ? 1 : 0);
        }
    }

    // Not on the seam yet; here to measure what the platform does with it.
    public double Rate {
        get => engine.GetPlaybackRate ();
        set { engine.SetDefaultPlaybackRate (value); engine.SetPlaybackRate (value); }
    }

    public bool Loop { set => engine.SetLoop (value ? 1 : 0); }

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
        if (!disposed && State != MediaState.Error)
            engine.Play ();
    }

    public void Pause ()
    {
        if (!disposed && State is MediaState.Playing or MediaState.Opening)
            engine.Pause ();
    }

    public void Stop ()
    {
        if (disposed || State == MediaState.Error)
            return;

        Interlocked.Increment (ref generation);
        engine.Pause ();

        if (engine.GetReadyState () > 0)
            engine.SetCurrentTime (0);

        Change (MediaState.Stopped);
    }

    public void Dispose ()
    {
        if (disposed)
            return;

        disposed = true;
        closing.Set ();
        pump.Join ();
        engine.Shutdown ();
        Native.Release (engine);
        FreeBitmap ();
        Native.Release (wic);
    }

    private void OnEvent (MediaEvent media_event, nint param1, uint param2)
    {
        Log.Enqueue ((Clock.Elapsed.TotalMilliseconds, media_event, param1, param2));

        MediaState? next = media_event switch {
            MediaEvent.Waiting => MediaState.Opening,
            MediaEvent.Playing => MediaState.Playing,
            MediaEvent.Pause => MediaState.Paused,
            MediaEvent.Ended => MediaState.Ended,
            MediaEvent.Error => MediaState.Error,
            _ => null,
        };

        if (next is null)
            return;

        var raised = Volatile.Read (ref generation);

        Application.RunOnUIThread (() => {
            if (disposed || raised != Volatile.Read (ref generation))
                return;

            if (next == MediaState.Error) {
                ErrorCode = (uint) param1;
                ErrorHResult = unchecked((int) param2);
                ErrorMessage = $"Media Foundation error {param1}, HRESULT 0x{param2:X8}: {Native.Describe (ErrorHResult)}";
            }

            // The element pauses itself on reaching the end; that is Ended, not Paused.
            if (next == MediaState.Paused && engine.IsEnded () != 0)
                return;

            if (next == MediaState.Opening && State is not MediaState.Stopped)
                return;

            Change (next.Value);
        });
    }

    private void Change (MediaState state)
    {
        if (State == state)
            return;

        State = state;
        StateChanged?.Invoke (this, EventArgs.Empty);
    }

    // Frame-server mode is pull: ask whether there is a new frame about as often as a display refreshes, or faster.
    private void Pump ()
    {
        while (!closing.Wait (4)) {
            lock (gate) {
                if (engine.OnVideoStreamTick (out var presentation_time) != 0 /* S_FALSE: nothing new */)
                    continue;

                Ticks.Enqueue (presentation_time / 1e7);

                DeliverFrame ();
            }
        }
    }

    internal void TransferNow ()
    {
        lock (gate)
            DeliverFrame ();
    }

    private unsafe void DeliverFrame ()
    {
        engine.GetNativeVideoSize (out var native_width, out var native_height);

        if (native_width == 0 || native_height == 0)
            return;

        var scale = Math.Min (1.0, Math.Min (MaximumFrameWidth / (double) native_width, MaximumFrameHeight / (double) native_height));
        var width = Math.Max (1, (int) (native_width * scale));
        var height = Math.Max (1, (int) (native_height * scale));

        if (width != bitmap_width || height != bitmap_height) {
            FreeBitmap ();
            wic.CreateBitmap ((uint) width, (uint) height, Native.PixelFormat32bppBGRA, 2 /* WICBitmapCacheOnLoad */, out bitmap_pointer);
            Marshal.AddRef (bitmap_pointer);
            bitmap = Native.Wrap<IWICBitmap> (bitmap_pointer);
            bitmap_width = width;
            bitmap_height = height;
        }

        var target = new RECT { Right = width, Bottom = height };
        var started = Stopwatch.GetTimestamp ();
        var result = engine.TransferVideoFrame (bitmap_pointer, 0, target, 0);
        var transferred = Stopwatch.GetTimestamp ();

        if (result < 0) {
            TransferFailures++;
            LastTransferError = result;
            return;
        }

        Interlocked.Increment (ref Frames);

        if (sink is null)
            return;

        var area = new RECT { Right = width, Bottom = height };   // read as WICRect
        bitmap!.Lock (area, 1 /* WICBitmapLockRead */, out var lock_pointer);
        var bitmap_lock = Native.Wrap<IWICBitmapLock> (lock_pointer);
        bitmap_lock.GetStride (out var stride);
        bitmap_lock.GetDataPointer (out _, out var data);
        var buffer = sink.Lock (width, height);

        for (var row = 0; row < height; row++)
            Buffer.MemoryCopy ((void*) (data + row * (nint) stride), (void*) (buffer.Pixels + row * (nint) buffer.RowBytes), buffer.RowBytes, width * 4);

        Native.Release (bitmap_lock);
        sink.Publish ();

        TransferTicks += transferred - started;
        CopyTicks += Stopwatch.GetTimestamp () - transferred;
    }

    private void FreeBitmap ()
    {
        Native.Release (bitmap);
        bitmap = null;

        if (bitmap_pointer != 0)
            Marshal.Release (bitmap_pointer);

        bitmap_pointer = 0;
        bitmap_width = bitmap_height = 0;
    }
}
