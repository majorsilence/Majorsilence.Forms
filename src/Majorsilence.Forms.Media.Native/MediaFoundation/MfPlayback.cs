using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;

namespace Majorsilence.Forms.Media.MediaFoundation
{
    internal enum MediaEvent : uint
    {
        Error = 5,
        LoadedMetadata = 10,
        Waiting = 12,
        Playing = 13,
        CanPlay = 14,
        Ended = 19,
    }

    [GeneratedComClass]
    internal sealed partial class Notify (Action<MediaEvent, nint, uint> handler) : IMFMediaEngineNotify
    {
        public void EventNotify (uint mediaEvent, nint param1, uint param2) => handler ((MediaEvent) mediaEvent, param1, param2);
    }

    // IMFMediaEngine in frame-server mode: no window and no Direct3D device, so decoding is in software. Frames
    // are pulled on a thread of our own, transferred into a WIC bitmap and copied to the sink.
    internal sealed class MfPlayback : MediaPlayback
    {
        private static readonly object startup_gate = new ();
        private static int? startup;

        private readonly TimeSpan open_timeout;
        private readonly Size maximum;
        private readonly ManualResetEventSlim closing = new ();
        private readonly object gate = new ();
        private readonly IMFMediaEngine? engine;
        private readonly IWICImagingFactory? wic;
        private readonly Notify? notify;
        private readonly Thread? pump;
        private IWICBitmap? bitmap;
        private nint bitmap_pointer;
        private int bitmap_width;
        private int bitmap_height;
        private bool has_metadata;
        private volatile bool replaying;     // Play was asked at the end and has not taken yet
        private long replay_asked;

        public static string? Probe ()
        {
            lock (startup_gate) {
                try {
                    startup ??= Native.MFStartup (Native.MfVersion, 0);
                } catch (DllNotFoundException) {
                    return "Media Foundation is missing. Windows N editions need the Media Feature Pack.";
                }

                return startup >= 0 ? null : $"Media Foundation did not start (0x{startup:X8}).";
            }
        }

        public MfPlayback (Uri source, TimeSpan openTimeout, Size maximumFrameSize) : base (source)
        {
            open_timeout = openTimeout;
            maximum = maximumFrameSize;

            if (FailIfMissing ())
                return;

            wic = Native.Create<IWICImagingFactory> (Native.ClsidWicImagingFactory);
            notify = new Notify (OnEvent);

            Marshal.ThrowExceptionForHR (Native.MFCreateAttributes (out var attributes_pointer, 2));
            var attributes = Native.Wrap<IMFAttributes> (attributes_pointer);
            var callback = Native.Com.GetOrCreateComInterfaceForObject (notify, CreateComInterfaceFlags.None);
            attributes.SetUnknown (Native.MediaEngineCallback, callback);
            attributes.SetUINT32 (Native.MediaEngineVideoOutputFormat, Native.DxgiFormatB8G8R8A8Unorm);

            var factory = Native.Create<IMFMediaEngineClassFactory> (Native.ClsidMediaEngineClassFactory);
            factory.CreateInstance (0, attributes, out var engine_pointer);
            engine = Native.Wrap<IMFMediaEngine> (engine_pointer);
            Marshal.Release (callback);
            Native.Release (attributes);
            Native.Release (factory);

            BeginOpening (open_timeout);

            var url = Marshal.StringToBSTR (source.IsFile ? source.LocalPath : source.AbsoluteUri);
            engine.SetSource (url);
            Marshal.FreeBSTR (url);

            pump = new Thread (Pump) { IsBackground = true, Name = "media-frames" };
            pump.Start ();
        }

        protected override TimeSpan GetPosition ()
        {
            var seconds = engine?.GetCurrentTime () ?? 0;
            return double.IsFinite (seconds) ? TimeSpan.FromSeconds (seconds) : TimeSpan.Zero;
        }

        protected override TimeSpan? GetDuration ()
        {
            var seconds = engine?.GetDuration () ?? double.NaN;
            return double.IsFinite (seconds) ? TimeSpan.FromSeconds (seconds) : null;
        }

        protected override Size? GetVideoSize ()
        {
            if (engine is null || !has_metadata || engine.HasVideo () == 0)
                return null;

            engine.GetNativeVideoSize (out var width, out var height);
            return new Size ((int) width, (int) height);
        }

        protected override void Seek (TimeSpan position) => engine?.SetCurrentTime (position.TotalSeconds);

        protected override void OnPlay (bool restart)
        {
            if (engine is null)
                return;

            if (restart) {
                engine.SetCurrentTime (0);
                replay_asked = Environment.TickCount64;
                replaying = true;
            }

            if (!has_metadata)
                Report (MediaState.Opening);

            ApplyRate ();
            engine.Play ();
        }

        protected override void OnPause ()
        {
            lock (gate) {
                replaying = false;
                engine?.Pause ();
            }
        }

        protected override void OnStop ()
        {
            if (engine is null)
                return;

            OnPause ();

            if (engine.GetReadyState () > 0)
                engine.SetCurrentTime (0);
        }

        // Media Foundation's volume multiplies the signal.
        protected override void ApplySound ()
        {
            engine?.SetVolume (Amplitude);
            engine?.SetMuted (Muted ? 1 : 0);
        }

        protected override void ApplyRate ()
        {
            engine?.SetDefaultPlaybackRate (Rate);
            engine?.SetPlaybackRate (Rate);
        }

        protected override void OnSinkChanged (IVideoSink? sink)
        {
            lock (gate) { }   // waits out a frame being written to the old one
        }

        // A file that failed after opening can go on playing its sound.
        protected override void OnFailed ()
        {
            OnPause ();
            engine?.SetMuted (1);
        }

        protected override void Dispose (bool disposing)
        {
            closing.Set ();
            pump?.Join ();
            engine?.Shutdown ();
            Native.Release (engine);
            FreeBitmap ();
            Native.Release (wic);
        }

        private void OnEvent (MediaEvent media_event, nint param1, uint param2)
        {
            switch (media_event) {
                case MediaEvent.LoadedMetadata:
                    has_metadata = true;
                    break;
                case MediaEvent.CanPlay:
                    Opened ();
                    break;
                case MediaEvent.Waiting:
                    Report (MediaState.Opening);
                    break;
                case MediaEvent.Playing:
                    replaying = false;
                    Report (MediaState.Playing);
                    break;
                case MediaEvent.Ended:
                    Report (MediaState.Ended);
                    break;
                case MediaEvent.Error:
                    // MF_MEDIA_ENGINE_ERR: 2 network, 3 decode, 4 source not supported.
                    var category = (int) param1 switch {
                        2 => MediaError.Network,
                        3 => MediaError.Decode,
                        4 => UnexplainedError,
                        _ => MediaError.Other,
                    };
                    Fail (category, $"Media Foundation error {param1}, HRESULT 0x{param2:X8}: {Native.Describe (unchecked((int) param2))}");
                    break;

                // Pause is not listened to: the element pauses itself at the end and on every stop, and the late
                // event would overwrite the state those already have.
            }
        }

        // Frame-server mode is pull: ask whether there is a new frame more often than a display refreshes.
        private void Pump ()
        {
            while (!closing.Wait (4)) {
                try {
                    lock (gate) {
                        ReplayIfLost ();

                        if (engine!.OnVideoStreamTick (out _) == 0 /* S_FALSE: nothing new */)
                            DeliverFrame ();
                    }
                } catch (Exception ex) {
                    Fail (MediaError.Decode, ex.Message);
                    return;
                }
            }
        }

        // A Play made the moment the end is reported, as a looping view makes it, meets an element that is still
        // finishing. It may drop it and stay ended, or restart without raising Playing, having never counted itself
        // paused. So a little later the element is looked at: still ended, it is asked again; running, it is reported.
        // Called under gate.
        private void ReplayIfLost ()
        {
            if (!replaying || Environment.TickCount64 - replay_asked < 250 || engine!.IsSeeking () != 0)
                return;

            if (engine.IsEnded () == 0 && engine.IsPaused () == 0 && engine.GetCurrentTime () < engine.GetDuration () - 0.25) {
                replaying = false;
                Report (MediaState.Playing);
                return;
            }

            replay_asked = Environment.TickCount64;
            engine.SetCurrentTime (0);
            engine.Play ();
        }

        private unsafe void DeliverFrame ()
        {
            if (engine!.HasVideo () == 0)
                return;

            engine.GetNativeVideoSize (out var native_width, out var native_height);

            if (native_width == 0 || native_height == 0)
                return;

            var size = VideoFrameLayout.Fit (new Size ((int) native_width, (int) native_height), maximum);

            if (size.Width != bitmap_width || size.Height != bitmap_height) {
                FreeBitmap ();
                wic!.CreateBitmap ((uint) size.Width, (uint) size.Height, Native.PixelFormat32bppBGRA, 2 /* WICBitmapCacheOnLoad */, out bitmap_pointer);
                Marshal.AddRef (bitmap_pointer);
                bitmap = Native.Wrap<IWICBitmap> (bitmap_pointer);
                bitmap_width = size.Width;
                bitmap_height = size.Height;
            }

            var area = new RECT { Right = size.Width, Bottom = size.Height };   // also read as a WICRect

            if (engine.TransferVideoFrame (bitmap_pointer, 0, area, 0) < 0 || Sink is not { } sink)
                return;

            // Wrapped as a unique instance and released at once: a lock left to the finalizer freezes the picture.
            bitmap!.Lock (area, 1 /* WICBitmapLockRead */, out var lock_pointer);
            var bitmap_lock = Native.Wrap<IWICBitmapLock> (lock_pointer);

            try {
                bitmap_lock.GetStride (out var stride);
                bitmap_lock.GetDataPointer (out _, out var data);
                var buffer = sink.Lock (size.Width, size.Height);
                FrameCopy.Rotate (data, (nint) stride, size.Width, size.Height, buffer.Pixels, buffer.RowBytes, 0);
            } finally {
                Native.Release (bitmap_lock);
            }

            sink.Publish ();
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
}
