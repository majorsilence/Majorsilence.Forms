using System;
using System.Drawing;
using System.IO;

namespace Majorsilence.Forms.Media
{
    /// <summary>Where a playback is in its life.</summary>
    public enum MediaState
    {
        /// <summary>Not playing and positioned at the start: newly opened, or stopped.</summary>
        Stopped,

        /// <summary>Asked to play; the source is still being opened.</summary>
        Opening,

        /// <summary>Playing.</summary>
        Playing,

        /// <summary>Paused, keeping its position.</summary>
        Paused,

        /// <summary>Reached the end of the source on its own.</summary>
        Ended,

        /// <summary>Could not play. This is final for a playback: open the source again to retry.</summary>
        Error,
    }

    /// <summary>Why a playback is in <see cref="MediaState.Error"/>.</summary>
    public enum MediaError
    {
        /// <summary>There is no error.</summary>
        None,

        /// <summary>The file does not exist.</summary>
        NotFound,

        /// <summary>The platform cannot play this container or codec, or the file is not media at all.</summary>
        Unsupported,

        /// <summary>A remote source could not be reached, or did not open in time.</summary>
        Network,

        /// <summary>The source opened and then could not be decoded.</summary>
        Decode,

        /// <summary>Anything else, including a missing engine.</summary>
        Other,
    }

    /// <summary>A decoder that can open media sources.</summary>
    public interface IMediaEngine : IDisposable
    {
        /// <summary>Gets whether the engine can play anything here, i.e. its libraries were found. Never throws.</summary>
        bool IsAvailable { get; }

        /// <summary>Gets why <see cref="IsAvailable"/> is false, or null when it is true.</summary>
        string? UnavailableReason { get; }

        /// <summary>
        /// Gets or sets how long a source may take to open before it ends in <see cref="MediaState.Error"/>.
        /// Zero or <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> waits as long as the platform does.
        /// </summary>
        TimeSpan OpenTimeout { get; set; }

        /// <summary>Gets or sets the largest frame to deliver; larger video is scaled down, keeping its shape.</summary>
        Size MaximumFrameSize { get; set; }

        /// <summary>
        /// Opens a source without starting it. Never throws because the platform cannot play it: the returned
        /// playback is then in <see cref="MediaState.Error"/>.
        /// </summary>
        IMediaPlayback Open (Uri source);

        /// <summary>
        /// Opens a stream without starting it. The stream is read from its current position. An engine that cannot
        /// read a stream itself copies it to a temporary file, deleted when the playback is disposed, so this blocks
        /// for as long as the stream takes to read.
        /// </summary>
        IMediaPlayback Open (Stream source);
    }

    /// <summary>One opened media source. Use it from the UI thread.</summary>
    public interface IMediaPlayback : IDisposable
    {
        /// <summary>Gets the current state.</summary>
        MediaState State { get; }

        /// <summary>Gets why <see cref="State"/> is <see cref="MediaState.Error"/>, as a category code can act on.</summary>
        MediaError Error { get; }

        /// <summary>Gets why <see cref="State"/> is <see cref="MediaState.Error"/>, in words, where known.</summary>
        string? ErrorMessage { get; }

        /// <summary>
        /// Gets or sets the position; zero while stopped. Setting it has no effect on a source that cannot seek,
        /// or one that is not playing or paused.
        /// </summary>
        TimeSpan Position { get; set; }

        /// <summary>Gets the length of the source, or null until known (and for live streams).</summary>
        TimeSpan? Duration { get; }

        /// <summary>Gets the size of the picture as it should be shown, or null until known and for sound alone.</summary>
        Size? VideoSize { get; }

        /// <summary>
        /// Gets or sets the volume, from 0 (silent) to 1 (full). Values outside that range are clamped. The scale
        /// follows loudness as a volume slider should: the signal is multiplied by the cube of this value, so 0.5
        /// sounds about half as loud. Every engine uses the same scale.
        /// </summary>
        float Volume { get; set; }

        /// <summary>Gets or sets whether sound is muted.</summary>
        bool Muted { get; set; }

        /// <summary>Gets or sets the playing speed, 1 being normal. Values are clamped to 0.25 through 4.</summary>
        float Rate { get; set; }

        /// <summary>Starts or resumes playing. Restarts a playback that has ended.</summary>
        void Play ();

        /// <summary>Pauses, keeping the position.</summary>
        void Pause ();

        /// <summary>Stops and returns to the start.</summary>
        void Stop ();

        /// <summary>Raised on the UI thread after <see cref="State"/> changes.</summary>
        event EventHandler? StateChanged;

        /// <summary>
        /// Sets where decoded video frames go; null discards them. Changing it stops playback. When the setter or
        /// <see cref="IDisposable.Dispose"/> returns, the engine no longer calls or writes to the previous sink.
        /// </summary>
        IVideoSink? VideoSink { set; }
    }

    /// <summary>Memory an engine writes one video frame into.</summary>
    /// <param name="Pixels">The first byte of the top row.</param>
    /// <param name="RowBytes">The distance in bytes between rows: <see cref="VideoFrameLayout.RowBytes"/>.</param>
    public readonly record struct VideoFrameBuffer (IntPtr Pixels, int RowBytes);

    /// <summary>
    /// The size of a frame buffer, which an engine has to know before the first frame arrives. Pixels are 32-bit
    /// B, G, R, X in memory order; the fourth byte is ignored.
    /// </summary>
    public static class VideoFrameLayout
    {
        // Decoders write whole macroblocks, so both dimensions are padded; 32 is what libvlc asks of vmem callers.
        private const int Alignment = 32;

        /// <summary>Gets the bytes per row of a buffer for frames of the given width.</summary>
        public static int RowBytes (int width) => Align (width) * 4;

        /// <summary>Gets the number of rows in a buffer for frames of the given height.</summary>
        public static int Rows (int height) => Align (height);

        /// <summary>Gets the size to deliver a picture at so that it fits within a maximum, keeping its shape.</summary>
        public static Size Fit (Size picture, Size maximum)
        {
            var scale = 1.0;

            if (maximum.Width > 0 && picture.Width > maximum.Width)
                scale = maximum.Width / (double) picture.Width;

            if (maximum.Height > 0 && picture.Height * scale > maximum.Height)
                scale = maximum.Height / (double) picture.Height;

            return new Size (Math.Max (1, (int) Math.Round (picture.Width * scale)), Math.Max (1, (int) Math.Round (picture.Height * scale)));
        }

        private static int Align (int value) => (value + Alignment - 1) / Alignment * Alignment;
    }

    /// <summary>
    /// Receives video frames. Called from whichever thread the engine decodes on; that is the UI thread only where
    /// the platform has a single one, as WebAssembly does.
    /// </summary>
    public interface IVideoSink
    {
        /// <summary>
        /// Gets the buffer to write the next frame into, sized as <see cref="VideoFrameLayout"/> describes.
        /// It stays valid until the next call to this method.
        /// </summary>
        VideoFrameBuffer Lock (int width, int height);

        /// <summary>Says the buffer from the last <see cref="Lock"/> holds a complete frame.</summary>
        void Publish ();
    }
}
