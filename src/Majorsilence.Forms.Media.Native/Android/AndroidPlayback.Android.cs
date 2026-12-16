using System;
using System.Drawing;
using Android.Graphics;
using Android.Media;
using Android.OS;
using Size = System.Drawing.Size;

namespace Majorsilence.Forms.Media
{
    public sealed partial class NativeMediaEngine
    {
        private static string? Probe () => null;

        private Android.AndroidPlayback Create (Uri source) => new (source, OpenTimeout, MaximumFrameSize);
    }
}

namespace Majorsilence.Forms.Media.Android
{
    // MediaPlayer, drawing into an ImageReader whose YUV planes are converted here: the decoder will not produce
    // RGB. Its callbacks are posted, so that everything but the conversion happens on the UI thread.
    internal sealed class AndroidPlayback : MediaPlayback
    {
        private readonly TimeSpan open_timeout;
        private readonly Size maximum;
        private readonly object frame_gate = new ();
        private readonly MediaPlayer? player;
        private HandlerThread? frame_thread;
        private Handler? frame_handler;
        private ImageReader? reader;
        private FrameListener? listener;
        private int[] columns = [];
        private int[] unturned = [];
        private int? quarter_turns;     // read on the frame thread, which may block; MediaPlayer does not say
        private Size video_size;
        private bool prepared;
        private bool wants_play;
        private bool released;

        public AndroidPlayback (Uri source, TimeSpan openTimeout, Size maximumFrameSize) : base (source)
        {
            open_timeout = openTimeout;
            maximum = maximumFrameSize;

            if (FailIfMissing ())
                return;

            player = new MediaPlayer ();

            using (var attributes = new AudioAttributes.Builder ())
                player.SetAudioAttributes (attributes.SetUsage (AudioUsageKind.Media)!.SetContentType (AudioContentType.Movie)!.Build ());

            player.Prepared += (_, _) => Application.RunOnUIThread (OnPrepared);
            player.Completion += (_, _) => Report (MediaState.Ended);
            player.VideoSizeChanged += (_, e) => OnVideoSize (e.Width, e.Height);
            player.Error += (_, e) => {
                e.Handled = true;   // otherwise Completion follows
                Fail (Category ((int) e.Extra), $"MediaPlayer error {(int) e.What}/{(int) e.Extra} playing {Source}.");
            };

            BeginOpening (open_timeout);

            try {
                player.SetDataSource (source.IsFile ? source.LocalPath : source.AbsoluteUri);
                player.PrepareAsync ();
            } catch (Exception ex) when (ex is Java.IO.IOException or Java.Lang.Exception) {
                FailNow (UnexplainedError, ex.Message ?? "MediaPlayer could not open the source.");
            }
        }

        // MEDIA_ERROR_IO -1004, MALFORMED -1007, UNSUPPORTED -1010, TIMED_OUT -110.
        private MediaError Category (int extra) => extra switch {
            -1007 or -1010 => MediaError.Unsupported,
            -1004 or -110 => Source.IsFile ? MediaError.Other : MediaError.Network,
            _ => UnexplainedError,
        };

        private bool Usable => player is not null && !released && prepared && State != MediaState.Error;

        private void OnPrepared ()
        {
            if (player is null || released)
                return;

            prepared = true;
            Opened ();
            ApplySound ();

            if (wants_play)
                Start ();
            else
                SeekTo (TimeSpan.Zero);   // shows the first frame
        }

        private void Start ()
        {
            player!.Start ();
            ApplyRate ();
            Report (MediaState.Playing);
        }

        protected override void OnPlay (bool restart)
        {
            if (player is null)
                return;

            wants_play = true;

            if (!prepared) {
                Report (MediaState.Opening);
                return;
            }

            if (restart)
                SeekTo (TimeSpan.Zero);

            Start ();
        }

        protected override void OnPause ()
        {
            wants_play = false;

            if (Usable && player!.IsPlaying)
                player.Pause ();
        }

        protected override void OnStop ()
        {
            OnPause ();

            if (Usable)
                SeekTo (TimeSpan.Zero);
        }

        protected override void Seek (TimeSpan position) => SeekTo (position);

        private void SeekTo (TimeSpan position)
        {
            if (!Usable)
                return;

            if (OperatingSystem.IsAndroidVersionAtLeast (26))
                player!.SeekTo ((long) position.TotalMilliseconds, MediaPlayerSeekMode.Closest);
            else
                player!.SeekTo ((int) position.TotalMilliseconds);
        }

        // After completion MediaPlayer's position is not to be relied on: a silent clip reports almost the start.
        protected override TimeSpan GetPosition () =>
            !Usable ? TimeSpan.Zero
            : State == MediaState.Ended && GetDuration () is { } length ? length
            : TimeSpan.FromMilliseconds (player!.CurrentPosition);

        protected override TimeSpan? GetDuration () => Usable && player!.Duration > 0 ? TimeSpan.FromMilliseconds (player.Duration) : null;

        protected override Size? GetVideoSize () => video_size.IsEmpty ? null : video_size;

        // MediaPlayer's volume multiplies the signal, and it has no mute of its own.
        protected override void ApplySound ()
        {
            if (player is null || released)
                return;

            var level = Muted ? 0f : Amplitude;
            player.SetVolume (level, level);
        }

        // Giving a paused player a speed starts it, so the speed waits until it is playing.
        protected override void ApplyRate ()
        {
            if (!Usable || !player!.IsPlaying || !OperatingSystem.IsAndroidVersionAtLeast (23))
                return;

            using var parameters = new PlaybackParams ();
            parameters.SetSpeed (Rate);
            player.PlaybackParams = parameters;
        }

        protected override void OnSinkChanged (IVideoSink? sink)
        {
            lock (frame_gate) { }   // waits out a frame being written to the old one
        }

        protected override void OnFailed ()
        {
            wants_play = false;

            if (player is not null && !released)
                player.Reset ();   // the only call that is always allowed
        }

        protected override void Dispose (bool disposing)
        {
            released = true;
            player?.Release ();
            player?.Dispose ();

            // The listener is off and the thread gone before the reader it reads is closed.
            reader?.SetOnImageAvailableListener (null, null);
            frame_thread?.QuitSafely ();
            frame_thread?.Join ();
            reader?.Close ();
            reader?.Dispose ();
            listener?.Dispose ();
            frame_handler?.Dispose ();
            frame_thread?.Dispose ();
        }

        // Called before Prepared for a file with a picture; the decoder renders into whatever surface is set.
        private void OnVideoSize (int width, int height)
        {
            if (player is null || released || width <= 0 || height <= 0 || reader is not null)
                return;

            video_size = new Size (width, height);
            frame_thread = new HandlerThread ("media-frames");
            frame_thread.Start ();
            frame_handler = new Handler (frame_thread.Looper!);
            reader = ImageReader.NewInstance (width, height, ImageFormatType.Yuv420888, 3);
            listener = new FrameListener (this);
            reader.SetOnImageAvailableListener (listener, frame_handler);
            player.SetSurface (reader.Surface);
        }

        private sealed class FrameListener (AndroidPlayback owner) : Java.Lang.Object, ImageReader.IOnImageAvailableListener
        {
            public void OnImageAvailable (ImageReader? source)
            {
                using var image = source?.AcquireLatestImage ();

                if (image is null)
                    return;

                var turns = owner.quarter_turns ??= owner.ReadRotation ();

                lock (owner.frame_gate)
                    owner.Convert (image, turns);

                image.Close ();
            }
        }

        // The decoder leaves the recording's rotation to the display surface, which an ImageReader ignores.
        private int ReadRotation ()
        {
            try {
                using var reader_of_metadata = new MediaMetadataRetriever ();

                if (Source.IsFile)
                    reader_of_metadata.SetDataSource (Source.LocalPath);
                else
                    reader_of_metadata.SetDataSource (Source.AbsoluteUri, new System.Collections.Generic.Dictionary<string, string> ());

                var degrees = reader_of_metadata.ExtractMetadata (MetadataKey.VideoRotation);
                reader_of_metadata.Release ();
                return int.TryParse (degrees, System.Globalization.CultureInfo.InvariantCulture, out var value) ? (value / 90) & 3 : 0;
            } catch (Exception ex) when (ex is Java.Lang.Exception or Java.IO.IOException) {
                return 0;
            }
        }

        // YUV 4:2:0, limited range, to BGRX, sampling down to the cap as it goes so that only pixels that will be
        // shown are converted. BT.709 for HD and BT.601 below, which is what untagged video means.
        private unsafe void Convert (global::Android.Media.Image image, int turns)
        {
            if (Sink is not { } sink)
                return;

            using var crop = image.CropRect!;
            var visible = new Size (crop.Width (), crop.Height ());

            if (visible.Width <= 0 || visible.Height <= 0)
                return;

            var sideways = (turns & 1) != 0;
            var natural = sideways ? new Size (visible.Height, visible.Width) : visible;
            video_size = natural;

            var shown = VideoFrameLayout.Fit (natural, maximum);
            var size = sideways ? new Size (shown.Height, shown.Width) : shown;   // as decoded
            var planes = image.GetPlanes ()!;
            using var y_buffer = planes[0].Buffer!;
            using var u_buffer = planes[1].Buffer!;
            using var v_buffer = planes[2].Buffer!;
            var y_plane = (byte*) global::Android.Runtime.JNIEnv.GetDirectBufferAddress (y_buffer.Handle);
            var u_plane = (byte*) global::Android.Runtime.JNIEnv.GetDirectBufferAddress (u_buffer.Handle);
            var v_plane = (byte*) global::Android.Runtime.JNIEnv.GetDirectBufferAddress (v_buffer.Handle);
            int y_row = planes[0].RowStride, uv_row = planes[1].RowStride, uv_step = planes[1].PixelStride;

            if (columns.Length != size.Width)
                columns = new int[size.Width];

            for (var i = 0; i < columns.Length; i++)
                columns[i] = crop.Left + (int) ((long) i * visible.Width / size.Width);

            var hd = visible.Height >= 720;
            int red_v = hd ? 459 : 409, green_u = hd ? 55 : 100, green_v = hd ? 136 : 208, blue_u = hd ? 541 : 516;
            var frame = sink.Lock (shown.Width, shown.Height);
            var target = frame.Pixels;
            var target_row = (nint) frame.RowBytes;

            // A turned picture is converted as it was decoded, then turned.
            if (turns != 0) {
                if (unturned.Length != size.Width * size.Height)
                    unturned = GC.AllocateArray<int> (size.Width * size.Height, pinned: true);

                target = System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement (unturned, 0);
                target_row = size.Width * 4;
            }

            for (var row = 0; row < size.Height; row++) {
                var line = crop.Top + (int) ((long) row * visible.Height / size.Height);
                var y = y_plane + line * y_row;
                var u = u_plane + (line >> 1) * uv_row;
                var v = v_plane + (line >> 1) * uv_row;
                var pixel = (uint*) (target + row * target_row);

                for (var i = 0; i < columns.Length; i++) {
                    var column = columns[i];
                    var chroma = (column >> 1) * uv_step;
                    var c = 298 * (y[column] - 16) + 128;
                    var d = u[chroma] - 128;
                    var e = v[chroma] - 128;
                    var red = Math.Clamp ((c + red_v * e) >> 8, 0, 255);
                    var green = Math.Clamp ((c - green_u * d - green_v * e) >> 8, 0, 255);
                    var blue = Math.Clamp ((c + blue_u * d) >> 8, 0, 255);
                    pixel[i] = (uint) (blue | green << 8 | red << 16);
                }
            }

            if (turns != 0)
                FrameCopy.Rotate (target, target_row, size.Width, size.Height, frame.Pixels, frame.RowBytes, turns);

            sink.Publish ();
        }
    }
}
