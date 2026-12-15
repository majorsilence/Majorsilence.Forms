using System;
using System.Drawing;
using System.IO;
using System.Threading;

namespace Majorsilence.Forms.Media
{
    /// <summary>
    /// The part of <see cref="IMediaPlayback"/> every engine shares: the state and its events on the UI thread,
    /// dropping news that arrives after a stop, the open timeout, and clamping. An engine derives from this and
    /// reports what its decoder does with <see cref="Report"/>, <see cref="Fail"/> and <see cref="Opened"/>.
    /// </summary>
    public abstract class MediaPlayback : IMediaPlayback
    {
        private readonly Action<Action> post;
        private System.Threading.Timer? timeout;
        private int generation;          // moves on Stop and Pause, so news already queued from before them is dropped
        private float volume = 1f;
        private float rate = 1f;
        private bool muted;
        private string? temporary_file;

        /// <summary>Initializes a playback of the given source.</summary>
        protected MediaPlayback (Uri source)
        {
            Source = source ?? throw new ArgumentNullException (nameof (source));
            post = Application.RunOnUIThread;
        }

        /// <summary>Gets what is being played.</summary>
        protected Uri Source { get; }

        /// <summary>Gets whether <see cref="Dispose()"/> has been called.</summary>
        protected bool IsDisposed { get; private set; }

        /// <inheritdoc/>
        public MediaState State { get; private set; }

        /// <inheritdoc/>
        public MediaError Error { get; private set; }

        /// <inheritdoc/>
        public string? ErrorMessage { get; private set; }

        /// <inheritdoc/>
        public event EventHandler? StateChanged;

        /// <inheritdoc/>
        public TimeSpan Position {
            get {
                if (IsDisposed || State is MediaState.Stopped or MediaState.Error)
                    return TimeSpan.Zero;

                var position = GetPosition ();
                return position > TimeSpan.Zero ? position : TimeSpan.Zero;
            }
            set {
                if (!IsDisposed && State is MediaState.Playing or MediaState.Paused)
                    Seek (value > TimeSpan.Zero ? value : TimeSpan.Zero);
            }
        }

        /// <inheritdoc/>
        public TimeSpan? Duration => !IsDisposed && GetDuration () is { } length && length > TimeSpan.Zero ? length : null;

        /// <inheritdoc/>
        public Size? VideoSize => !IsDisposed && GetVideoSize () is { Width: > 0, Height: > 0 } size ? size : null;

        /// <inheritdoc/>
        public float Volume {
            get => volume;
            set {
                volume = float.IsNaN (value) ? 0f : Math.Clamp (value, 0f, 1f);

                if (!IsDisposed)
                    ApplySound ();
            }
        }

        /// <inheritdoc/>
        public bool Muted {
            get => muted;
            set {
                muted = value;

                if (!IsDisposed)
                    ApplySound ();
            }
        }

        /// <inheritdoc/>
        public float Rate {
            get => rate;
            set {
                var clamped = float.IsNaN (value) ? 1f : Math.Clamp (value, 0.25f, 4f);

                if (rate == clamped)
                    return;

                rate = clamped;

                if (!IsDisposed)
                    ApplyRate ();
            }
        }

        /// <summary>Gets <see cref="Volume"/> as the factor to multiply the signal by.</summary>
        protected float Amplitude => volume * volume * volume;

        /// <inheritdoc/>
        public IVideoSink? VideoSink {
            set {
                if (IsDisposed || ReferenceEquals (Sink, value))
                    return;

                Stop ();
                SetSink (value);
            }
        }

        /// <summary>Gets where frames go, or null. Read it on the decoder thread under the engine's own lock.</summary>
        protected IVideoSink? Sink { get; private set; }

        /// <inheritdoc/>
        public void Play ()
        {
            if (IsDisposed || State == MediaState.Error)
                return;

            OnPlay (State == MediaState.Ended);
        }

        /// <inheritdoc/>
        public void Pause ()
        {
            if (IsDisposed || State is not (MediaState.Playing or MediaState.Opening))
                return;

            Interlocked.Increment (ref generation);
            OnPause ();
            Interlocked.Increment (ref generation);   // as for Stop
            Change (MediaState.Paused);
        }

        /// <inheritdoc/>
        public void Stop ()
        {
            if (IsDisposed || State == MediaState.Error)
                return;

            Interlocked.Increment (ref generation);
            OnStop ();
            Interlocked.Increment (ref generation);   // whatever stopping itself raised
            Change (MediaState.Stopped);
        }

        /// <inheritdoc/>
        public void Dispose ()
        {
            if (IsDisposed)
                return;

            IsDisposed = true;
            Opened ();
            Dispose (true);
            Sink = null;

            if (temporary_file is not null) {
                try {
                    File.Delete (temporary_file);
                } catch (IOException) {
                } catch (UnauthorizedAccessException) {
                }
            }

            GC.SuppressFinalize (this);
        }

        /// <summary>Releases the decoder. No callback may run, and no sink be written, after this returns.</summary>
        protected abstract void Dispose (bool disposing);

        /// <summary>Starts or resumes the decoder; <paramref name="restart"/> says it had reached the end.</summary>
        protected abstract void OnPlay (bool restart);

        /// <summary>Pauses the decoder.</summary>
        protected abstract void OnPause ();

        /// <summary>Stops the decoder and returns it to the start.</summary>
        protected abstract void OnStop ();

        /// <summary>Moves to a position. Called only while playing or paused.</summary>
        protected abstract void Seek (TimeSpan position);

        /// <summary>Gets the decoder's position.</summary>
        protected abstract TimeSpan GetPosition ();

        /// <summary>Gets the length of the source, or null.</summary>
        protected abstract TimeSpan? GetDuration ();

        /// <summary>Gets the size of the picture, rotation applied, or null.</summary>
        protected abstract Size? GetVideoSize ();

        /// <summary>Gives the decoder <see cref="Amplitude"/> (or <see cref="Volume"/>) and <see cref="Muted"/>.</summary>
        protected abstract void ApplySound ();

        /// <summary>Gives the decoder <see cref="Rate"/>.</summary>
        protected abstract void ApplyRate ();

        /// <summary>Starts using a new sink. Playback is already stopped.</summary>
        protected virtual void OnSinkChanged (IVideoSink? sink) { }

        /// <summary>Called on the UI thread when the playback enters <see cref="MediaState.Error"/>, to silence the decoder.</summary>
        protected virtual void OnFailed () { }

        private void SetSink (IVideoSink? sink)
        {
            Sink = sink;
            OnSinkChanged (sink);
        }

        /// <summary>
        /// Says the decoder reached a state. From any thread; it takes effect on the UI thread, unless a stop or a
        /// pause happens first.
        /// </summary>
        protected void Report (MediaState state)
        {
            var raised = Volatile.Read (ref generation);

            post (() => {
                if (IsDisposed || State == MediaState.Error || raised != Volatile.Read (ref generation))
                    return;

                if (state == MediaState.Playing) {
                    Opened ();
                    ApplySound ();   // some decoders forget a volume set before the audio output exists
                }

                // Only a source that has not started can be opening.
                if (state == MediaState.Opening && State != MediaState.Stopped)
                    return;

                Change (state);
            });
        }

        /// <summary>Says the source cannot be played. From any thread.</summary>
        protected void Fail (MediaError error, string message)
        {
            post (() => FailNow (error, message));
        }

        /// <summary>As <see cref="Fail"/>, but at once; for a failure found on the UI thread, such as while opening.</summary>
        protected void FailNow (MediaError error, string message)
        {
            if (IsDisposed || State == MediaState.Error)
                return;

            Opened ();
            Error = error == MediaError.None ? MediaError.Other : error;
            ErrorMessage = message;
            OnFailed ();
            Change (MediaState.Error);
        }

        /// <summary>
        /// Fails with <see cref="MediaError.NotFound"/> if the source is a file that is not there, which most
        /// decoders report no better than any other error. Returns whether it did.
        /// </summary>
        protected bool FailIfMissing ()
        {
            if (!Source.IsFile || File.Exists (Source.LocalPath))
                return false;

            FailNow (MediaError.NotFound, $"There is no file {Source.LocalPath}.");
            return true;
        }

        /// <summary>Gets the likeliest category for a failure a decoder gives no reason for.</summary>
        protected MediaError UnexplainedError => Source.IsFile ? MediaError.Unsupported : MediaError.Network;

        /// <summary>Starts the open timeout, if it is not already running. <see cref="Opened"/> ends it.</summary>
        protected void BeginOpening (TimeSpan limit)
        {
            if (IsDisposed || timeout is not null || limit <= TimeSpan.Zero)
                return;

            timeout = new System.Threading.Timer (_ => Fail (Source.IsFile ? MediaError.Other : MediaError.Network,
                $"{Source} did not open within {limit.TotalSeconds:0.#} seconds."), null, limit, System.Threading.Timeout.InfiniteTimeSpan);
        }

        /// <summary>Says the source has opened, or is no longer being opened. From any thread.</summary>
        protected void Opened () => Interlocked.Exchange (ref timeout, null)?.Dispose ();

        /// <summary>Names a file to delete when this playback is disposed: the copy of a stream.</summary>
        public void DeleteWhenDisposed (string path) => temporary_file = path;

        private void Change (MediaState state)
        {
            if (State == state)
                return;

            State = state;
            StateChanged?.Invoke (this, EventArgs.Empty);
        }
    }
}
