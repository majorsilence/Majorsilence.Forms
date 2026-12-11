using System;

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

        /// <summary>Could not play. <see cref="IMediaPlayback.ErrorMessage"/> says why where the engine knows.</summary>
        Error,
    }

    /// <summary>A decoder that can open media sources.</summary>
    public interface IMediaEngine : IDisposable
    {
        /// <summary>Gets whether the engine can play anything here, i.e. its libraries were found. Never throws.</summary>
        bool IsAvailable { get; }

        /// <summary>Gets why <see cref="IsAvailable"/> is false, or null when it is true.</summary>
        string? UnavailableReason { get; }

        /// <summary>
        /// Opens a source without starting it. Never throws because the platform cannot play it: the returned
        /// playback is then in <see cref="MediaState.Error"/>.
        /// </summary>
        IMediaPlayback Open (Uri source);
    }

    /// <summary>One opened media source.</summary>
    public interface IMediaPlayback : IDisposable
    {
        /// <summary>Gets the current state.</summary>
        MediaState State { get; }

        /// <summary>Gets why <see cref="State"/> is <see cref="MediaState.Error"/>, where known.</summary>
        string? ErrorMessage { get; }

        /// <summary>Gets or sets the position. Setting it has no effect on a source that cannot seek, or one that is not playing or paused.</summary>
        TimeSpan Position { get; set; }

        /// <summary>Gets the length of the source, or null until known (and for live streams).</summary>
        TimeSpan? Duration { get; }

        /// <summary>Gets or sets the volume, from 0 (silent) to 1 (full). Values outside that range are clamped.</summary>
        float Volume { get; set; }

        /// <summary>Gets or sets whether sound is muted.</summary>
        bool Muted { get; set; }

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

        private static int Align (int value) => (value + Alignment - 1) / Alignment * Alignment;
    }

    /// <summary>Receives video frames. Called from the engine's own thread, never from the UI thread.</summary>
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
