using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Majorsilence.Forms.Backends;

namespace Majorsilence.Forms.Headless
{
    /// <summary>
    /// What <see cref="Media.AudioStream"/> plays through on the headless backend: nothing is heard, what was written is
    /// kept, and playback advances only when a test says so.
    /// </summary>
    public sealed class HeadlessAudioStream : IAudioStreamDevice
    {
        private readonly object gate = new ();
        private readonly MemoryStream written = new ();
        private TimeSpan position;

        internal HeadlessAudioStream (int sampleRate, int channels)
        {
            SampleRate = sampleRate;
            Channels = channels;
        }

        /// <summary>Gets the frames per second the stream was opened with.</summary>
        public int SampleRate { get; }

        /// <summary>Gets the channel count the stream was opened with.</summary>
        public int Channels { get; }

        /// <summary>Gets everything written so far.</summary>
        public byte[] Written {
            get {
                lock (gate)
                    return written.ToArray ();
            }
        }

        /// <inheritdoc/>
        public TimeSpan Position {
            get {
                lock (gate)
                    return position;
            }
        }

        /// <summary>Gets whether the stream is paused.</summary>
        public bool IsPaused { get; private set; }

        /// <summary>Gets whether the stream was stopped or disposed.</summary>
        public bool IsStopped { get; private set; }

        /// <summary>Plays for <paramref name="duration"/>: no further than what was written, and not at all while paused or stopped.</summary>
        public void Advance (TimeSpan duration)
        {
            lock (gate) {
                if (IsPaused || IsStopped)
                    return;

                var end = TimeSpan.FromSeconds (written.Length / (double) (SampleRate * Channels * 2));
                position = position + duration < end ? position + duration : end;
            }
        }

        /// <inheritdoc/>
        public Task WriteAsync (ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken)
        {
            lock (gate) {
                var bytes = pcm.ToArray ();
                written.Write (bytes, 0, bytes.Length);
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public void Pause () => IsPaused = true;

        /// <inheritdoc/>
        public void Resume () => IsPaused = false;

        /// <inheritdoc/>
        public void Dispose () => IsStopped = true;
    }

    public sealed partial class HeadlessPlatformBackend : IAudioStreamBackend
    {
        /// <summary>Gets the most recently opened audio stream, or null when none has been.</summary>
        public HeadlessAudioStream? LastAudioStream { get; private set; }

        /// <inheritdoc/>
        public IAudioStreamDevice OpenAudioStream (int sampleRate, int channels)
            => LastAudioStream = new HeadlessAudioStream (sampleRate, channels);
    }
}
