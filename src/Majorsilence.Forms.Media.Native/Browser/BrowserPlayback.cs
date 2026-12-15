using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Majorsilence.Forms.Media.Browser
{
    // One hidden <video>. WebAssembly has one thread, so every callback here is already on the UI thread.
    [SupportedOSPlatform ("browser")]
    internal sealed class BrowserPlayback : MediaPlayback, IHostedVideoPlayback
    {
        private readonly TimeSpan open_timeout;
        private readonly Size maximum;
        private int id;
        private bool wants_play;
        private byte[] frame = [];
        private bool hosted;
        private Action<object>? host_ready;
        private JSObject? element;
        private VideoStretch stretch = VideoStretch.Uniform;

        public BrowserPlayback (Uri source, TimeSpan openTimeout, Size maximumFrameSize) : base (source)
        {
            open_timeout = openTimeout;
            maximum = maximumFrameSize;

            if (FailIfMissing ())
                return;

            BeginOpening (open_timeout);
            OpenWhenLoaded ();
        }

        private async void OpenWhenLoaded ()
        {
            try {
                await BrowserMedia.Load ();

                if (IsDisposed)
                    return;

                id = BrowserMedia.Create (OnReport);
                BrowserMedia.Cap (id, maximum.Width, maximum.Height);
                ApplySound ();
                ApplyRate ();

                if (hosted)
                    ApplyHost ();

                // A file is one in the runtime's own file system, which the element cannot reach by name.
                if (Source.IsFile)
                    BrowserMedia.OpenBytes (id, File.ReadAllBytes (Source.LocalPath));
                else
                    BrowserMedia.Open (id, Source.AbsoluteUri);

                if (wants_play)
                    BrowserMedia.Play (id);
            } catch (Exception ex) {
                Fail (MediaError.Other, ex.Message);
            }
        }

        private unsafe void OnReport (string what, int value)
        {
            if (IsDisposed)
                return;

            switch (what) {
                case "ready":
                    Opened ();
                    break;
                case "playing" when wants_play:
                    Report (MediaState.Playing);
                    break;
                case "ended":
                    wants_play = false;
                    Report (MediaState.Ended);
                    break;
                case "refused":
                    // The page may only start sound from a click; paused is what a Play button can act on.
                    Opened ();
                    wants_play = false;
                    Report (MediaState.Paused);
                    break;
                case "error":
                    // MediaError codes: 2 network, 3 decode, 4 source not supported (also an unreachable one).
                    Fail (value == 2 ? MediaError.Network : value == 3 ? MediaError.Decode : UnexplainedError, $"The browser could not play {Source}.");
                    break;
                case "tainted":
                    Fail (MediaError.Other, "The video is from another origin that does not allow its pixels to be read (CORS).");
                    break;
                case "frame" when Sink is { } sink:
                    var width = value >> 16;
                    var height = value & 0xffff;
                    var length = width * height * 4;

                    if (frame.Length != length)
                        frame = new byte[length];

                    BrowserMedia.Read (id, frame);
                    var target = sink.Lock (width, height);

                    fixed (byte* source = frame)
                        FrameCopy.Rotate ((nint) source, width * 4, width, height, target.Pixels, target.RowBytes, 0);

                    sink.Publish ();
                    break;
            }
        }

        public void Host (Action<object> ready)
        {
            hosted = true;
            host_ready = ready;

            if (id != 0)
                ApplyHost ();
        }

        public void Unhost ()
        {
            if (!hosted)
                return;

            hosted = false;
            host_ready = null;

            if (id != 0)
                BrowserMedia.Hosted (id, false, string.Empty);
        }

        public VideoStretch HostedStretch {
            set {
                stretch = value;

                if (hosted && id != 0)
                    BrowserMedia.Hosted (id, true, ObjectFit);
            }
        }

        private string ObjectFit => stretch switch {
            VideoStretch.Fill => "fill",
            VideoStretch.UniformToFill => "cover",
            VideoStretch.None => "none",
            _ => "contain",
        };

        private void ApplyHost ()
        {
            BrowserMedia.Hosted (id, true, ObjectFit);
            var ready = host_ready;
            host_ready = null;

            if (ready is not null)
                ready (element ??= BrowserMedia.Element (id));
        }

        protected override TimeSpan GetPosition () => id == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds (BrowserMedia.Position (id));

        protected override TimeSpan? GetDuration () => id != 0 && BrowserMedia.Duration (id) is var seconds and >= 0 ? TimeSpan.FromSeconds (seconds) : null;

        protected override Size? GetVideoSize () => id == 0 ? null : new Size (BrowserMedia.Width (id), BrowserMedia.Height (id));

        protected override void Seek (TimeSpan position)
        {
            if (id != 0)
                BrowserMedia.Seek (id, position.TotalSeconds);
        }

        protected override void OnPlay (bool restart)
        {
            wants_play = true;

            if (State == MediaState.Stopped)
                Report (MediaState.Opening);

            if (id != 0)
                BrowserMedia.Play (id);
        }

        protected override void OnPause ()
        {
            wants_play = false;

            if (id != 0)
                BrowserMedia.Pause (id);
        }

        protected override void OnStop ()
        {
            OnPause ();

            if (id != 0)
                BrowserMedia.Seek (id, 0);
        }

        // The element's volume multiplies the signal.
        protected override void ApplySound ()
        {
            if (id != 0)
                BrowserMedia.Sound (id, Amplitude, Muted);
        }

        protected override void ApplyRate ()
        {
            if (id != 0)
                BrowserMedia.Rate (id, Rate);
        }

        protected override void OnFailed () => OnPause ();

        protected override void Dispose (bool disposing)
        {
            if (id != 0)
                BrowserMedia.Close (id);

            id = 0;
            element?.Dispose ();
            element = null;
        }
    }
}
