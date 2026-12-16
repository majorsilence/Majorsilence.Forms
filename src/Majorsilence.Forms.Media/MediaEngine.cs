using System;
using System.Drawing;
using System.IO;

namespace Majorsilence.Forms.Media
{
    /// <summary>The part of <see cref="IMediaEngine"/> every engine shares.</summary>
    public abstract class MediaEngine : IMediaEngine
    {
        /// <inheritdoc/>
        public abstract bool IsAvailable { get; }

        /// <inheritdoc/>
        public abstract string? UnavailableReason { get; }

        /// <inheritdoc/>
        public TimeSpan OpenTimeout { get; set; } = TimeSpan.FromSeconds (15);

        /// <inheritdoc/>
        public Size MaximumFrameSize { get; set; } = new Size (1920, 1080);

        /// <inheritdoc/>
        public abstract IMediaPlayback Open (Uri source);

        /// <inheritdoc/>
        public virtual IMediaPlayback Open (Stream source)
        {
            ArgumentNullException.ThrowIfNull (source);

            if (!IsAvailable)
                return Unplayable (UnavailableReason);

            var path = Path.Combine (Path.GetTempPath (), $"majorsilence-media-{Guid.NewGuid ():N}");

            try {
                using (var file = File.Create (path))
                    source.CopyTo (file);

                // AVFoundation tells a file's type by its name, and will not open one without an extension.
                if (ExtensionFor (path) is { } extension) {
                    File.Move (path, path + extension);
                    path += extension;
                }
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ObjectDisposedException) {
                File.Delete (path);
                return Unplayable ($"The stream could not be copied: {ex.Message}");
            }

            var playback = Open (new Uri (path));

            if (playback is MediaPlayback copy)
                copy.DeleteWhenDisposed (path);

            return playback;
        }

        // From the first bytes, for the containers a system player is likely to be given.
        private static string? ExtensionFor (string path)
        {
            Span<byte> head = stackalloc byte[12];

            using (var file = File.OpenRead (path))
                head = head[..file.ReadAtLeast (head, head.Length, throwOnEndOfStream: false)];

            if (head.Length < 12)
                return null;

            if (head[4..8].SequenceEqual ("ftyp"u8))
                return head[8..12].SequenceEqual ("qt  "u8) ? ".mov" : head[8..11].SequenceEqual ("M4A"u8) ? ".m4a" : ".mp4";

            if (head[..4].SequenceEqual ("RIFF"u8))
                return head[8..12].SequenceEqual ("WAVE"u8) ? ".wav" : head[8..12].SequenceEqual ("AVI "u8) ? ".avi" : null;

            if (head[..4].SequenceEqual ("OggS"u8))
                return ".ogg";

            if (head[..4].SequenceEqual ("fLaC"u8))
                return ".flac";

            if (head[..4].SequenceEqual ((ReadOnlySpan<byte>) [0x1A, 0x45, 0xDF, 0xA3]))
                return ".webm";

            if (head[..4].SequenceEqual ((ReadOnlySpan<byte>) [0x30, 0x26, 0xB2, 0x75]))
                return ".wmv";

            // AAC in ADTS and MPEG audio both begin with a run of set bits; the two bits of the layer tell them apart.
            if (head[0] == 0xFF && (head[1] & 0xF6) == 0xF0)
                return ".aac";

            return head[..3].SequenceEqual ("ID3"u8) || (head[0] == 0xFF && (head[1] & 0xE0) == 0xE0) ? ".mp3" : null;
        }

        /// <summary>Gets a playback that is in <see cref="MediaState.Error"/> from the start.</summary>
        public static IMediaPlayback Unplayable (string? reason) => new FailedPlayback (reason);

        /// <inheritdoc/>
        public void Dispose ()
        {
            Dispose (true);
            GC.SuppressFinalize (this);
        }

        /// <summary>Releases what the engine holds. Dispose its playbacks first.</summary>
        protected virtual void Dispose (bool disposing) { }

        private sealed class FailedPlayback (string? reason) : IMediaPlayback
        {
            public MediaState State => MediaState.Error;
            public MediaError Error => MediaError.Other;
            public string? ErrorMessage => reason;
            public TimeSpan Position { get => TimeSpan.Zero; set { } }
            public TimeSpan? Duration => null;
            public Size? VideoSize => null;
            public float Volume { get; set; } = 1f;
            public bool Muted { get; set; }
            public float Rate { get; set; } = 1f;
            public IVideoSink? VideoSink { set { } }
            public event EventHandler? StateChanged { add { } remove { } }
            public void Play () { }
            public void Pause () { }
            public void Stop () { }
            public void Dispose () { }
        }
    }
}
