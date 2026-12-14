using System;
using System.Drawing;
using System.Runtime.InteropServices;
using LibVLCSharp.Shared;
using VlcMedia = LibVLCSharp.Shared.Media;

namespace Majorsilence.Forms.Media
{
    // One libvlc media player. LibVLC raises its events and frame callbacks on its own threads and deadlocks if
    // they call back into it, so events are only posted to the UI thread and everything else happens there.
    internal sealed class LibVlcPlayback : MediaPlayback
    {
        private readonly VlcMedia media;
        private readonly MediaPlayer player;
        private readonly Size maximum;
        private readonly TimeSpan open_timeout;

        // Held so the garbage collector does not free what native code calls.
        private readonly MediaPlayer.LibVLCVideoFormatCb format_callback;
        private readonly MediaPlayer.LibVLCVideoLockCb lock_callback;
        private readonly MediaPlayer.LibVLCVideoDisplayCb display_callback;

        private IntPtr discard;          // where frames go with no sink, so libvlc never opens a window of its own
        private int discard_size;
        private int frame_width;
        private int frame_height;
        private Size natural_size;

        public LibVlcPlayback (LibVLC libvlc, Uri source, Size maximumFrameSize, TimeSpan openTimeout) : base (source)
        {
            maximum = maximumFrameSize;
            open_timeout = openTimeout;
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
            player.EncounteredError += (_, _) => Fail (UnexplainedError, $"LibVLC could not play {media.Mrl}.");

            // Reads the headers without playing, so the length is known before Play.
            if (!FailIfMissing ())
                _ = media.Parse (MediaParseOptions.ParseLocal | MediaParseOptions.ParseNetwork);
        }

        protected override TimeSpan GetPosition () => TimeSpan.FromMilliseconds (player.Time);

        protected override void Seek (TimeSpan position) => player.Time = (long) position.TotalMilliseconds;

        protected override TimeSpan? GetDuration ()
        {
            var length = media.Duration > 0 ? media.Duration : player.Length;
            return length > 0 ? TimeSpan.FromMilliseconds (length) : null;
        }

        protected override Size? GetVideoSize () => natural_size.IsEmpty ? TrackSize () : natural_size;

        // The visible size from the container, turned as the picture will be shown.
        private Size? TrackSize ()
        {
            foreach (var track in media.Tracks)
                if (track.TrackType == TrackType.Video && track.Data.Video.Width > 0) {
                    var video = track.Data.Video;
                    var turned = video.Orientation is VideoOrientation.LeftTop or VideoOrientation.LeftBottom
                        or VideoOrientation.RightTop or VideoOrientation.RightBottom;

                    return turned ? new Size ((int) video.Height, (int) video.Width) : new Size ((int) video.Width, (int) video.Height);
                }

            return null;
        }

        protected override void OnPlay (bool restart)
        {
            // libvlc will not restart an ended player without a stop first.
            if (restart)
                player.Stop ();

            if (State is MediaState.Stopped or MediaState.Ended)
                BeginOpening (open_timeout);

            player.Play ();
        }

        protected override void OnPause ()
        {
            Opened ();
            player.SetPause (true);
        }

        protected override void OnStop ()
        {
            Opened ();
            player.Stop ();   // returns once the callbacks have finished
        }

        protected override void OnFailed () => player.Stop ();

        // libvlc's percentage is already cubic in amplitude, which is the scale Volume promises. A volume set
        // before the audio output exists does not stick, so the base class applies it again on Playing.
        protected override void ApplySound ()
        {
            player.Volume = (int) Math.Round (Volume * 100);
            player.Mute = Muted;
        }

        protected override void ApplyRate () => player.SetRate (Rate);

        protected override void Dispose (bool disposing)
        {
            player.Stop ();
            player.Dispose ();
            media.Dispose ();

            if (discard != IntPtr.Zero) {
                Marshal.FreeHGlobal (discard);
                discard = IntPtr.Zero;
            }
        }

        private uint OnVideoFormat (ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
        {
            // Little-endian RV32 is B, G, R, X.
            Marshal.Copy ("RV32"u8.ToArray (), 0, chroma, 4);

            natural_size = VisibleSize (new Size ((int) width, (int) height));
            var delivered = VideoFrameLayout.Fit (natural_size, maximum);
            width = (uint) delivered.Width;
            height = (uint) delivered.Height;

            frame_width = delivered.Width;
            frame_height = delivered.Height;
            pitches = (uint) VideoFrameLayout.RowBytes (frame_width);
            lines = (uint) VideoFrameLayout.Rows (frame_height);

            return 1;
        }

        // What libvlc offers is the decoder's buffer, padded to whole macroblocks and more: 642x362 arrives as
        // 656x386. Asking for the visible size crops the padding. The track is believed only where it differs from
        // the buffer by no more than padding does, so a file whose header lies keeps the decoder's size.
        private Size VisibleSize (Size buffer)
        {
            const int Padding = 64;

            return TrackSize () is { } visible
                && buffer.Width - visible.Width is >= 0 and < Padding
                && buffer.Height - visible.Height is >= 0 and < Padding
                ? visible : buffer;
        }

        private IntPtr OnVideoLock (IntPtr opaque, IntPtr planes)
        {
            Marshal.WriteIntPtr (planes, Sink is { } target ? target.Lock (frame_width, frame_height).Pixels : Discard ());
            return IntPtr.Zero;
        }

        private void OnVideoDisplay (IntPtr opaque, IntPtr picture) => Sink?.Publish ();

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
