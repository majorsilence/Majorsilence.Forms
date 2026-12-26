using System;
using System.Threading;
using System.Threading.Tasks;

namespace Majorsilence.Forms.Backends
{
    /// <summary>
    /// Optional capability implemented by a platform backend that can play streamed PCM itself. Where the backend does
    /// not, or answers null, <see cref="Media.AudioStream"/> uses the desktop operating system's own output.
    /// </summary>
    public interface IAudioStreamBackend
    {
        /// <summary>
        /// Opens an output for signed 16-bit little-endian PCM, interleaved by channel. Returns null if this backend
        /// cannot play it -- never throws.
        /// </summary>
        IAudioStreamDevice? OpenAudioStream (int sampleRate, int channels);
    }

    /// <summary>One open PCM output, used by <see cref="Media.AudioStream"/>. Disposing stops it at once.</summary>
    public interface IAudioStreamDevice : IDisposable
    {
        /// <summary>
        /// Queues whole frames to play after what is already queued. Throws <see cref="System.IO.IOException"/> when the
        /// output has failed.
        /// </summary>
        Task WriteAsync (ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken);

        /// <summary>How much of the queued audio has been heard.</summary>
        TimeSpan Position { get; }

        /// <summary>Holds playback where it is.</summary>
        void Pause ();

        /// <summary>Carries on after <see cref="Pause"/>.</summary>
        void Resume ();
    }
}
