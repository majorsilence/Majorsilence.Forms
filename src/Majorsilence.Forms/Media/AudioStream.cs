using System;
using System.Threading;
using System.Threading.Tasks;
using Majorsilence.Forms.Backends;

namespace Majorsilence.Forms.Media
{
    /// <summary>
    /// Plays signed 16-bit PCM as it is produced: each <see cref="WriteAsync"/> follows the one before with no gap, and
    /// <see cref="Position"/> says how far playback has got. For speech synthesis, decoders and generated sound;
    /// <see cref="AudioPlayer"/> and <see cref="SoundPlayer"/> are for files.
    /// </summary>
    /// <remarks>
    /// <para>Not upstream. The desktop needs nothing to be shipped: Windows uses <c>waveOut</c>, Linux pipes into
    /// <c>pw-cat</c>, <c>pacat</c> or <c>aplay</c>, and macOS runs <c>afplay</c> on each queued segment. A backend
    /// that implements <see cref="IAudioStreamBackend"/> is used first; the headless backend does, so tests make no
    /// sound. No Android, iOS or browser output exists yet: there <see cref="IsSupported"/> is false.</para>
    /// <para><see cref="Position"/> is exact on Windows. Elsewhere the player cannot be asked, so it follows the clock,
    /// less the player's buffer, and never passes what was written.</para>
    /// </remarks>
    public sealed class AudioStream : IDisposable
    {
        private readonly object gate = new ();
        private IAudioStreamDevice? device;
        private long written;
        private bool paused;
        private bool disposed;

        /// <summary>Initializes a stream for PCM of the given rate and channel count. Nothing is opened until the first write.</summary>
        public AudioStream (int sampleRate, int channels = 1)
        {
#if NET8_0_OR_GREATER
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero (sampleRate);
#else
            if (sampleRate <= 0)
                throw new ArgumentOutOfRangeException (nameof (sampleRate));
#endif
            if (channels is < 1 or > 2)
                throw new ArgumentOutOfRangeException (nameof (channels));

            SampleRate = sampleRate;
            Channels = channels;
        }

        /// <summary>Gets whether anything can be played here.</summary>
        public static bool IsSupported => Platform.ConfiguredBackend is IAudioStreamBackend || NativeAudioStreams.IsAvailable;

        /// <summary>Gets the frames per second.</summary>
        public int SampleRate { get; }

        /// <summary>Gets the number of interleaved channels.</summary>
        public int Channels { get; }

        /// <summary>Gets the length of the audio queued since the stream started or was last stopped.</summary>
        public TimeSpan Written {
            get {
                lock (gate)
                    return TimeSpan.FromSeconds (written / (double) (SampleRate * Channels * 2));
            }
        }

        /// <summary>
        /// Gets how much of that has been heard. When it reaches <see cref="Written"/> the stream has run dry.
        /// </summary>
        public TimeSpan Position {
            get {
                lock (gate)
                    return device?.Position ?? TimeSpan.Zero;
            }
        }

        /// <summary>Gets whether <see cref="Pause"/> is in effect.</summary>
        public bool IsPaused {
            get {
                lock (gate)
                    return paused;
            }
        }

        /// <summary>
        /// Queues 16-bit little-endian samples, interleaved by channel. Where nothing can be played
        /// (<see cref="IsSupported"/> is false) they are discarded. The task may not finish until the output has room.
        /// </summary>
        /// <exception cref="ArgumentException">The length is not a whole number of frames.</exception>
        /// <exception cref="System.IO.IOException">The output failed.</exception>
        public Task WriteAsync (ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken = default)
        {
            if (pcm.Length % (Channels * 2) != 0)
                throw new ArgumentException ("The buffer must hold whole frames.", nameof (pcm));

            IAudioStreamDevice? target;

            lock (gate) {
#if NET8_0_OR_GREATER
                ObjectDisposedException.ThrowIf (disposed, this);
#else
                if (disposed)
                    throw new ObjectDisposedException (nameof (AudioStream));
#endif
                if (pcm.Length == 0)
                    return Task.CompletedTask;

                if (device is null) {
                    device = (Platform.ConfiguredBackend as IAudioStreamBackend)?.OpenAudioStream (SampleRate, Channels)
                        ?? NativeAudioStreams.Open (SampleRate, Channels);

                    if (paused)
                        device?.Pause ();
                }

                target = device;
                if (target is null)
                    return Task.CompletedTask;

                written += pcm.Length;
            }

            return target.WriteAsync (pcm, cancellationToken);
        }

        /// <summary>Holds playback; <see cref="Position"/> stops advancing. Writes are still accepted.</summary>
        public void Pause ()
        {
            lock (gate) {
                paused = true;
                device?.Pause ();
            }
        }

        /// <summary>Carries on after <see cref="Pause"/>.</summary>
        public void Resume ()
        {
            lock (gate) {
                paused = false;
                device?.Resume ();
            }
        }

        /// <summary>Stops at once, drops what was queued and returns <see cref="Position"/> to zero. The stream can be written again.</summary>
        public void Stop ()
        {
            lock (gate) {
                device?.Dispose ();
                device = null;
                written = 0;
                paused = false;
            }
        }

        /// <summary>Stops and releases the output.</summary>
        public void Dispose ()
        {
            lock (gate) {
                Stop ();
                disposed = true;
            }
        }
    }
}
