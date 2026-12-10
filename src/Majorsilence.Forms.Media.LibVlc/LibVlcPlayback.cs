using System;
using System.Runtime.InteropServices;
using System.Threading;
using LibVLCSharp.Shared;
using VlcMedia = LibVLCSharp.Shared.Media;

namespace Majorsilence.Forms.Media
{
    // One libvlc media player. LibVLC raises its events and frame callbacks on its own threads and deadlocks if
    // they call back into it, so events are only posted to the UI thread and everything else happens there.
    internal sealed class LibVlcPlayback : IMediaPlayback
    {
        private readonly VlcMedia media;
        private readonly MediaPlayer player;
        private readonly int maximum_width;
        private readonly int maximum_height;

        // Held so the garbage collector does not free what native code calls.
        private readonly MediaPlayer.LibVLCVideoFormatCb format_callback;
        private readonly MediaPlayer.LibVLCVideoLockCb lock_callback;
        private readonly MediaPlayer.LibVLCVideoDisplayCb display_callback;

        private IVideoSink? sink;
        private IntPtr discard;          // where frames go with no sink, so libvlc never opens a window of its own
        private int discard_size;
        private int frame_width;
        private int frame_height;
        private int generation;          // moves on Stop, so events already queued from before it are dropped
        private float volume = 1f;
        private bool muted;
        private bool disposed;

        public LibVlcPlayback (LibVLC libvlc, Uri source, int maximumWidth, int maximumHeight)
        {
            maximum_width = maximumWidth;
            maximum_height = maximumHeight;
            media = new VlcMedia (libvlc, source);
            player = new MediaPlayer (media);

            format_callback = OnVideoFormat;
            lock_callback = OnVideoLock;
            display_callback = OnVideoDisplay;
            player.SetVideoFormatCallbacks (format_callback, null);
            player.SetVideoCallbacks (lock_callback, null, display_callback);

            player.Opening += (_, _) => Report (MediaState.Opening);
            player.Playing += (_, _) => Report (MediaState.Playing);
            player.Paused += (_, _) => Report (MediaState.Paused);
            player.EndReached += (_, _) => Report (MediaState.Ended);
            player.EncounteredError += (_, _) => Report (MediaState.Error);
        }

        public MediaState State { get; private set; }

        public string? ErrorMessage => State == MediaState.Error && !disposed ? $"LibVLC could not play {media.Mrl}." : null;

        public TimeSpan Position {
            get => disposed || player.Time < 0 ? TimeSpan.Zero : TimeSpan.FromMilliseconds (player.Time);
            set {
                if (!disposed && State is MediaState.Playing or MediaState.Paused)
                    player.Time = (long) Math.Max (0, value.TotalMilliseconds);
            }
        }

        public TimeSpan? Duration {
            get {
                if (disposed)
                    return null;

                var length = media.Duration > 0 ? media.Duration : player.Length;
                return length > 0 ? TimeSpan.FromMilliseconds (length) : null;
            }
        }

        public float Volume {
            get => volume;
            set {
                volume = value < 0f ? 0f : value > 1f ? 1f : value;
                ApplySound ();
            }
        }

        public bool Muted {
            get => muted;
            set {
                muted = value;
                ApplySound ();
            }
        }

        public IVideoSink? VideoSink {
            set {
                if (disposed || ReferenceEquals (sink, value))
                    return;

                Stop ();      // returns once the callbacks have finished
                sink = value;
            }
        }

        public event EventHandler? StateChanged;

        public void Play ()
        {
            if (disposed)
                return;

            // libvlc will not restart an ended or failed player without a stop first.
            if (State is MediaState.Ended or MediaState.Error)
                Stop ();

            player.Play ();
        }

        public void Pause ()
        {
            if (!disposed && State is MediaState.Playing or MediaState.Opening)
                player.SetPause (true);
        }

        public void Stop ()
        {
            if (disposed)
                return;

            player.Stop ();
            Interlocked.Increment (ref generation);
            Change (MediaState.Stopped);
        }

        public void Dispose ()
        {
            if (disposed)
                return;

            player.Stop ();
            disposed = true;
            sink = null;
            player.Dispose ();
            media.Dispose ();

            if (discard != IntPtr.Zero) {
                Marshal.FreeHGlobal (discard);
                discard = IntPtr.Zero;
            }
        }

        // A volume set before the audio output exists does not stick, so this runs again on Playing.
        private void ApplySound ()
        {
            if (disposed)
                return;

            player.Volume = (int) Math.Round (volume * 100);
            player.Mute = muted;
        }

        private void Report (MediaState state)
        {
            var raised = Volatile.Read (ref generation);

            Application.RunOnUIThread (() => {
                if (disposed || raised != Volatile.Read (ref generation))
                    return;

                if (state == MediaState.Playing)
                    ApplySound ();

                Change (state);
            });
        }

        private void Change (MediaState state)
        {
            if (State == state)
                return;

            State = state;
            StateChanged?.Invoke (this, EventArgs.Empty);
        }

        private uint OnVideoFormat (ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
        {
            // Little-endian RV32 is B, G, R, X.
            Marshal.Copy ("RV32"u8.ToArray (), 0, chroma, 4);

            var scale = Math.Min (1.0, Math.Min (maximum_width / (double) width, maximum_height / (double) height));
            width = (uint) Math.Max (1, (int) (width * scale));
            height = (uint) Math.Max (1, (int) (height * scale));

            frame_width = (int) width;
            frame_height = (int) height;
            pitches = (uint) VideoFrameLayout.RowBytes (frame_width);
            lines = (uint) VideoFrameLayout.Rows (frame_height);

            return 1;
        }

        private IntPtr OnVideoLock (IntPtr opaque, IntPtr planes)
        {
            Marshal.WriteIntPtr (planes, sink is { } target ? target.Lock (frame_width, frame_height).Pixels : Discard ());
            return IntPtr.Zero;
        }

        private void OnVideoDisplay (IntPtr opaque, IntPtr picture) => sink?.Publish ();

        private IntPtr Discard ()
        {
            var size = VideoFrameLayout.RowBytes (frame_width) * VideoFrameLayout.Rows (frame_height);

            if (size > discard_size) {
                if (discard != IntPtr.Zero)
                    Marshal.FreeHGlobal (discard);

                discard = Marshal.AllocHGlobal (size);
                discard_size = size;
            }

            return discard;
        }
    }
}
