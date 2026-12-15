using System;
using System.Drawing;
using System.IO;
using System.Threading;
using Majorsilence.Forms.Backends;
using SkiaSharp;

namespace Majorsilence.Forms.Media
{
    /// <summary>
    /// Plays a video (or audio) source and paints its frames as part of the Majorsilence.Forms scene, so other
    /// controls can overlap it. It has no buttons of its own.
    /// </summary>
    /// <remarks>
    /// Needs an <see cref="IMediaEngine"/>: set <see cref="MediaEngines.Default"/> at startup, or
    /// <see cref="Engine"/> on one control. Without one, setting <see cref="Source"/> ends in
    /// <see cref="MediaState.Error"/> and nothing is thrown. Use it from the UI thread.
    /// </remarks>
    public class VideoView : Control
    {
        private readonly VideoFrameStore frames;
        private readonly Action repaint;
        private int repaint_pending;
        private IMediaEngine? engine;
        private IMediaPlayback? playback;
        private Uri? source;
        private VideoStretch stretch = VideoStretch.Uniform;
        private string? open_error;
        private Stream? stream;
        private float volume = 1f;
        private float rate = 1f;
        private bool muted;
        private VideoPresentation presentation;
        private VideoSurface? surface;
        private IHtmlElementFactory? element_factory;

        /// <summary>Initializes a new instance of the <see cref="VideoView"/> class.</summary>
        public VideoView ()
        {
            frames = new VideoFrameStore (OnFrameReady);
            repaint = Repaint;   // cached: a frame must not allocate
        }

        /// <inheritdoc/>
        protected override Size DefaultSize => new Size (320, 180);

        /// <summary>Gets or sets the engine this control opens sources with; <see cref="MediaEngines.Default"/> when not set.</summary>
        /// <remarks>Takes effect at the next <see cref="Source"/> change.</remarks>
        public IMediaEngine? Engine {
            get => engine ?? MediaEngines.Default;
            set => engine = value;
        }

        /// <summary>Gets or sets what to play. Setting it closes the current source and opens the new one.</summary>
        public Uri? Source {
            get => source;
            set {
                if (IsDisposed || (Equals (source, value) && stream is null))
                    return;

                source = value;
                stream = null;
                Open ();
            }
        }

        /// <summary>Gets or sets whether a source starts playing as soon as it is set.</summary>
        public bool AutoPlay { get; set; }

        /// <summary>Gets or sets whether a source starts again when it ends.</summary>
        public bool Loop { get; set; }

        /// <summary>Gets or sets the volume, from 0 to 1, for this and later sources. See <see cref="IMediaPlayback.Volume"/>.</summary>
        public float Volume {
            get => playback?.Volume ?? volume;
            set {
                volume = float.IsNaN (value) ? 0f : Math.Clamp (value, 0f, 1f);

                if (playback is not null)
                    playback.Volume = volume;
            }
        }

        /// <summary>Gets or sets whether sound is muted, for this and later sources.</summary>
        public bool Muted {
            get => muted;
            set {
                muted = value;

                if (playback is not null)
                    playback.Muted = value;
            }
        }

        /// <summary>Gets or sets the playing speed, for this and later sources. See <see cref="IMediaPlayback.Rate"/>.</summary>
        public float Rate {
            get => playback?.Rate ?? rate;
            set {
                rate = float.IsNaN (value) ? 1f : Math.Clamp (value, 0.25f, 4f);

                if (playback is not null)
                    playback.Rate = rate;
            }
        }

        /// <summary>Gets the size of the picture, or null until known and for sound alone.</summary>
        public Size? VideoSize => playback?.VideoSize;

        /// <summary>Gets or sets how frames are fitted into the control.</summary>
        public VideoStretch Stretch {
            get => stretch;
            set {
                if (stretch == value)
                    return;

                stretch = value;

                if (playback is IHostedVideoPlayback hosted)
                    hosted.HostedStretch = value;

                Invalidate ();
            }
        }

        /// <summary>Gets or sets how the picture reaches the screen. See <see cref="VideoPresentation"/>.</summary>
        public VideoPresentation Presentation {
            get => presentation;
            set {
                if (presentation == value)
                    return;

                presentation = value;
                StopHosting ();
                StartHosting ();
                Invalidate ();
            }
        }

        /// <summary>
        /// Gets whether the picture is in the platform's own element now. False when <see cref="Presentation"/> asks for
        /// that and the backend or the engine cannot, and frames are painted instead.
        /// </summary>
        public bool IsHosted => surface is not null;

        // What turns the engine's element into something a NativeControlHost takes; tests replace it.
        internal IHtmlElementFactory? ElementFactory {
            get => element_factory ?? Platform.ConfiguredBackend as IHtmlElementFactory;
            set => element_factory = value;
        }

        /// <summary>Gets the opened source, for position, duration and volume. Null when there is none.</summary>
        public IMediaPlayback? Playback => playback;

        /// <summary>Gets the state of the current source.</summary>
        public MediaState State => playback?.State ?? (open_error is null ? MediaState.Stopped : MediaState.Error);

        /// <summary>Gets why <see cref="State"/> is <see cref="MediaState.Error"/>, as a category code can act on.</summary>
        public MediaError Error => playback?.Error ?? (open_error is null ? MediaError.None : MediaError.Other);

        /// <summary>Gets why <see cref="State"/> is <see cref="MediaState.Error"/>, where known.</summary>
        public string? ErrorMessage => playback?.ErrorMessage ?? open_error;

        /// <summary>Raised on the UI thread after <see cref="State"/> changes.</summary>
        public event EventHandler? StateChanged;

        /// <summary>Opens a local file.</summary>
        public void Load (string path)
        {
            ArgumentNullException.ThrowIfNull (path);
            Source = new Uri (Path.GetFullPath (path));
        }

        /// <summary>
        /// Opens a stream, read from its current position. <see cref="Source"/> is then null. The view does not
        /// dispose the stream, which has to stay open while it is the source.
        /// </summary>
        public void Load (Stream media)
        {
            ArgumentNullException.ThrowIfNull (media);

            if (IsDisposed)
                return;

            source = null;
            stream = media;
            Open ();
        }

        /// <summary>Starts or resumes playing.</summary>
        public void Play () => playback?.Play ();

        /// <summary>Pauses.</summary>
        public void Pause () => playback?.Pause ();

        /// <summary>Stops and returns to the start.</summary>
        public void Stop () => playback?.Stop ();

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            ArgumentNullException.ThrowIfNull (e);
            base.OnPaint (e);

            // A stopped source shows the background; paused and ended ones keep their last frame.
            if (State is MediaState.Stopped or MediaState.Error)
                return;

            var bitmap = frames.Acquire (out var width, out var height);

            if (bitmap is null || width <= 0 || height <= 0)
                return;

            e.Canvas.Save ();
            e.Canvas.ClipRect (new SKRect (0, 0, Width, Height));
            e.Canvas.DrawBitmap (bitmap, new SKRect (0, 0, width, height), Fit (width, height, Width, Height, stretch), VideoFrameStore.SwapRedAndBlue);
            e.Canvas.Restore ();
        }

        // Where a frame of the given size lands in a control of the given size.
        internal static SKRect Fit (int frameWidth, int frameHeight, int width, int height, VideoStretch stretch)
        {
            if (stretch == VideoStretch.Fill)
                return new SKRect (0, 0, width, height);

            var horizontal = width / (float) frameWidth;
            var vertical = height / (float) frameHeight;
            var scale = stretch switch {
                VideoStretch.Uniform => Math.Min (horizontal, vertical),
                VideoStretch.UniformToFill => Math.Max (horizontal, vertical),
                _ => 1f,
            };

            var fitted_width = frameWidth * scale;
            var fitted_height = frameHeight * scale;
            var left = (width - fitted_width) / 2;
            var top = (height - fitted_height) / 2;

            return new SKRect (left, top, left + fitted_width, top + fitted_height);
        }

        /// <inheritdoc/>
        protected override void Dispose (bool disposing)
        {
            if (disposing) {
                // The order matters: closing stops the decoder writing before the bitmaps it writes into are freed.
                Close ();
                frames.Dispose ();
            }

            base.Dispose (disposing);
        }

        private void Open ()
        {
            var previous = State;

            Close ();

            if (source is not null || stream is not null) {
                var opener = Engine;

                if (opener is null) {
                    open_error = "No media engine. Set MediaEngines.Default or VideoView.Engine.";
                } else if (!opener.IsAvailable) {
                    open_error = opener.UnavailableReason ?? "The media engine is not available.";
                } else {
                    playback = stream is not null ? opener.Open (stream) : opener.Open (source!);
                    playback.Volume = volume;
                    playback.Muted = muted;
                    playback.Rate = rate;
                    playback.StateChanged += OnPlaybackStateChanged;
                    playback.VideoSink = frames;
                    StartHosting ();
                }
            }

            Invalidate ();

            if (State != previous)
                StateChanged?.Invoke (this, EventArgs.Empty);

            if (AutoPlay)
                Play ();
        }

        private void Close ()
        {
            open_error = null;
            StopHosting ();   // before the playback takes its element away

            if (playback is not null) {
                playback.StateChanged -= OnPlaybackStateChanged;
                playback.Dispose ();
                playback = null;
            }

            frames.Clear ();
        }

        private void OnPlaybackStateChanged (object? sender, EventArgs e)
        {
            if (IsDisposed || !ReferenceEquals (sender, playback))
                return;

            if (surface is not null)
                surface.Visible = ShowsPicture;

            Invalidate ();
            StateChanged?.Invoke (this, EventArgs.Empty);

            // Asked again after the event, which may have changed the source or stopped it.
            if (Loop && playback is { State: MediaState.Ended } ended && ReferenceEquals (sender, ended))
                ended.Play ();
        }

        // A stopped source shows the background, hosted or painted.
        private bool ShowsPicture => State is not (MediaState.Stopped or MediaState.Error);

        private void StartHosting ()
        {
            if (presentation != VideoPresentation.Hosted || playback is not IHostedVideoPlayback hosted || ElementFactory is not { } factory)
                return;

            hosted.HostedStretch = stretch;

            // The engine may not have made its element yet, and the source may have changed by the time it has.
            hosted.Host (element => {
                if (IsDisposed || surface is not null || presentation != VideoPresentation.Hosted || !ReferenceEquals (playback, hosted))
                    return;

                if (factory.CreateNativeControl (element) is not { } native) {
                    hosted.Unhost ();
                    return;
                }

                surface = new VideoSurface { Dock = DockStyle.Fill, Visible = ShowsPicture };
                Controls.Add (surface);
                surface.NativeControl = native;
            });
        }

        private void StopHosting ()
        {
            if (surface is { } shown) {
                surface = null;
                shown.NativeControl = null;
                Controls.Remove (shown);
                shown.Dispose ();
            }

            (playback as IHostedVideoPlayback)?.Unhost ();
        }

        // Where the element goes. It takes no mouse input, so clicks on the picture stay the view's.
        private sealed class VideoSurface : NativeControlHost
        {
            public VideoSurface ()
            {
                SetControlBehavior (ControlBehaviors.ReceivesMouseEvents, false);
                TabStop = false;
            }
        }

        // Decoder thread. One repaint is queued at a time, however many frames arrive before it runs.
        private void OnFrameReady ()
        {
            if (Interlocked.Exchange (ref repaint_pending, 1) == 0)
                Application.RunOnUIThread (repaint);
        }

        private void Repaint ()
        {
            Volatile.Write (ref repaint_pending, 0);

            if (!IsDisposed)
                Invalidate ();
        }
    }
}
