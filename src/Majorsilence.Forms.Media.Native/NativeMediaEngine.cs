using System;

namespace Majorsilence.Forms.Media
{
    /// <summary>
    /// Plays media with what the platform already has, so an application ships no decoder: Media Foundation on
    /// Windows, AVFoundation on macOS and iOS, GStreamer on Linux, <c>MediaPlayer</c> on Android and the
    /// <c>video</c> element in a browser.
    /// </summary>
    /// <remarks>
    /// Which formats play is the platform's answer, and differs from machine to machine; H.264 with AAC in MP4,
    /// and MP3, are the safe choices. Set it once: <c>MediaEngines.Default = new NativeMediaEngine ();</c>.
    /// </remarks>
    public sealed partial class NativeMediaEngine : MediaEngine
    {
        private readonly object gate = new ();
        private bool probed;
        private string? unavailable;

        // For tests: a GStreamer element to send sound to instead of the default device.
        internal string? GStreamerAudioSink { get; set; }

        /// <summary>
        /// Initializes the engine. <see cref="MediaEngine.MaximumFrameSize"/> starts smaller where frames cost the
        /// processor most: 1280x720 on Android and 640x360 in a browser.
        /// </summary>
        public NativeMediaEngine ()
        {
            if (OperatingSystem.IsBrowser ())
                MaximumFrameSize = new System.Drawing.Size (640, 360);
            else if (OperatingSystem.IsAndroid ())
                MaximumFrameSize = new System.Drawing.Size (1280, 720);
        }

        /// <inheritdoc/>
        public override bool IsAvailable => UnavailableReason is null;

        /// <inheritdoc/>
        public override string? UnavailableReason {
            get {
                lock (gate) {
                    if (!probed) {
                        try {
                            unavailable = Probe ();
                        } catch (Exception ex) {
                            unavailable = $"The platform's media stack could not be loaded: {ex.Message}";
                        }

                        probed = true;
                    }

                    return unavailable;
                }
            }
        }

        /// <inheritdoc/>
        public override IMediaPlayback Open (Uri source)
        {
            ArgumentNullException.ThrowIfNull (source);

            if (UnavailableReason is { } reason)
                return Unplayable (reason);

            try {
                return Create (source);
            } catch (Exception ex) {
                return Unplayable (ex.Message);
            }
        }

#if !ANDROID
        private static string? Probe ()
        {
            if (OperatingSystem.IsBrowser ())
                return Browser.BrowserMedia.Probe ();

            if (OperatingSystem.IsWindows ())
                return MediaFoundation.MfPlayback.Probe ();

            if (OperatingSystem.IsMacOS () || OperatingSystem.IsIOS () || OperatingSystem.IsMacCatalyst ())
                return Apple.AvPlayback.Probe ();

            if (OperatingSystem.IsLinux ())
                return GStreamer.GstPlayback.Probe ();

            return "No native media engine exists for this platform.";
        }

        private IMediaPlayback Create (Uri source)
        {
            if (OperatingSystem.IsBrowser ())
                return new Browser.BrowserPlayback (source, OpenTimeout, MaximumFrameSize);

            if (OperatingSystem.IsWindows ())
                return new MediaFoundation.MfPlayback (source, OpenTimeout, MaximumFrameSize);

            if (OperatingSystem.IsMacOS () || OperatingSystem.IsIOS () || OperatingSystem.IsMacCatalyst ())
                return new Apple.AvPlayback (source, OpenTimeout, MaximumFrameSize);

            return new GStreamer.GstPlayback (source, OpenTimeout, MaximumFrameSize, GStreamerAudioSink);
        }
#endif
    }
}
