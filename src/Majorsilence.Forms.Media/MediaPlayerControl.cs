using System;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace Majorsilence.Forms.Media
{
    /// <summary>
    /// A <see cref="VideoView"/> with a transport bar: play and pause, stop, a seek bar, the time, mute and volume.
    /// The bar is made of ordinary controls, so it follows the theme.
    /// </summary>
    public class MediaPlayerControl : Control
    {
        private const int BarHeight = 40;
        private const int Gap = 6;
        private const int SeekSteps = 1000;

        private readonly Panel bar = new () { Dock = DockStyle.Bottom, Height = BarHeight };
        private readonly Button play = new () { AccessibleName = "Play or pause" };
        private readonly Button stop = new () { Text = "Stop" };
        private readonly TrackBar seek = new () { Maximum = SeekSteps, TickStyle = TickStyle.None, AutoSize = false, AccessibleName = "Position" };
        private readonly Label time = new () { TextAlign = ContentAlignment.MiddleCenter, AccessibleName = "Time" };
        private readonly Button mute = new ();
        private readonly TrackBar volume = new () { Maximum = 100, Value = 100, TickStyle = TickStyle.None, AutoSize = false, AccessibleName = "Volume" };
        private readonly Timer clock = new () { Interval = 250 };
        private long seeked_at = -1000;

        /// <summary>Initializes a new instance of the <see cref="MediaPlayerControl"/> class.</summary>
        public MediaPlayerControl ()
        {
            View = new VideoView { Dock = DockStyle.Fill };
            Controls.Add (View);
            Controls.Add (bar);

            foreach (var child in new Control[] { play, stop, seek, time, mute, volume })
                bar.Controls.Add (child);

            bar.SizeChanged += (_, _) => LayOutBar ();
            play.Click += (_, _) => PlayOrPause ();
            stop.Click += (_, _) => Stop ();
            mute.Click += (_, _) => Muted = !Muted;
            volume.Scroll += (_, _) => Volume = volume.Value / 100f;
            seek.Scroll += (_, _) => SeekToBar ();
            clock.Tick += (_, _) => UpdateTransport ();
            View.StateChanged += OnViewStateChanged;

            LayOutBar ();
            UpdateTransport ();
        }

        /// <inheritdoc/>
        protected override Size DefaultSize => new Size (480, 310);

        /// <summary>Gets the view that shows the picture.</summary>
        public VideoView View { get; }

        /// <summary>Gets or sets the engine; see <see cref="VideoView.Engine"/>.</summary>
        public IMediaEngine? Engine {
            get => View.Engine;
            set => View.Engine = value;
        }

        /// <summary>Gets or sets what to play.</summary>
        public Uri? Source {
            get => View.Source;
            set {
                View.Source = value;
                UpdateTransport ();
            }
        }

        /// <summary>Gets or sets whether a source starts playing as soon as it is set.</summary>
        public bool AutoPlay {
            get => View.AutoPlay;
            set => View.AutoPlay = value;
        }

        /// <summary>Gets or sets whether a source starts again when it ends.</summary>
        public bool Loop {
            get => View.Loop;
            set => View.Loop = value;
        }

        /// <summary>Gets or sets whether the transport bar is shown.</summary>
        public bool ShowTransport {
            get => bar.Visible;
            set {
                bar.Visible = value;
                PerformLayout ();
            }
        }

        /// <summary>Gets or sets the volume, from 0 to 1.</summary>
        public float Volume {
            get => View.Volume;
            set {
                View.Volume = value;
                volume.Value = (int) Math.Round (View.Volume * 100);
            }
        }

        /// <summary>Gets or sets whether sound is muted.</summary>
        public bool Muted {
            get => View.Muted;
            set {
                View.Muted = value;
                UpdateTransport ();
            }
        }

        /// <summary>Gets or sets the playing speed.</summary>
        public float Rate {
            get => View.Rate;
            set => View.Rate = value;
        }

        /// <summary>Gets the opened source. Null when there is none.</summary>
        public IMediaPlayback? Playback => View.Playback;

        /// <summary>Gets the state of the current source.</summary>
        public MediaState State => View.State;

        /// <summary>Gets why <see cref="State"/> is <see cref="MediaState.Error"/>, where known.</summary>
        public string? ErrorMessage => View.ErrorMessage;

        /// <summary>Raised on the UI thread after <see cref="State"/> changes.</summary>
        public event EventHandler? StateChanged;

        /// <summary>Opens a local file.</summary>
        public void Load (string path)
        {
            View.Load (path);
            UpdateTransport ();
        }

        /// <summary>Opens a stream; see <see cref="VideoView.Load(Stream)"/>.</summary>
        public void Load (Stream media)
        {
            View.Load (media);
            UpdateTransport ();
        }

        /// <summary>Starts or resumes playing.</summary>
        public void Play () => View.Play ();

        /// <summary>Pauses.</summary>
        public void Pause () => View.Pause ();

        /// <summary>Stops and returns to the start.</summary>
        public void Stop () => View.Stop ();

        /// <inheritdoc/>
        protected override void Dispose (bool disposing)
        {
            if (disposing)
                clock.Dispose ();

            base.Dispose (disposing);
        }

        private void PlayOrPause ()
        {
            if (State is MediaState.Playing or MediaState.Opening)
                Pause ();
            else
                Play ();
        }

        private void SeekToBar ()
        {
            if (Playback is not { Duration: { } length } playback)
                return;

            seeked_at = Environment.TickCount64;
            playback.Position = TimeSpan.FromTicks (length.Ticks / SeekSteps * seek.Value);
        }

        private void OnViewStateChanged (object? sender, EventArgs e)
        {
            UpdateTransport ();
            StateChanged?.Invoke (this, EventArgs.Empty);
        }

        private void UpdateTransport ()
        {
            if (IsDisposed)
                return;

            var state = State;
            var playing = state is MediaState.Playing or MediaState.Opening;
            var position = Playback?.Position ?? TimeSpan.Zero;
            var length = Playback?.Duration;

            clock.Enabled = playing;
            play.Text = playing ? "Pause" : "Play";
            play.Enabled = Playback is not null && state != MediaState.Error;
            stop.Enabled = state is not (MediaState.Stopped or MediaState.Error);
            seek.Enabled = length is not null && state is MediaState.Playing or MediaState.Paused;
            mute.Text = Muted ? "Unmute" : "Mute";
            time.Text = state == MediaState.Error ? "Cannot play" : length is { } total ? $"{Format (position)} / {Format (total)}" : Format (position);

            // Left alone just after a drag, while the engine is still catching up with it.
            if (Environment.TickCount64 - seeked_at > 500)
                seek.Value = length is { } end ? (int) Math.Clamp (position.Ticks * (double) SeekSteps / end.Ticks, 0, SeekSteps) : 0;
        }

        // The seek bar takes what the fixed widths leave.
        private void LayOutBar ()
        {
            const int button = 64;
            const int label = 104;
            const int slider = 90;
            const int top = 4;
            const int height = BarHeight - 2 * top;
            var left = Gap;

            void Place (Control control, int width)
            {
                control.SetBounds (left, top, Math.Max (0, width), height);
                left += Math.Max (0, width) + Gap;
            }

            Place (play, button);
            Place (stop, button);
            Place (seek, bar.Width - 3 * button - label - slider - 7 * Gap);
            Place (time, label);
            Place (mute, button);
            Place (volume, slider);
        }

        internal static string Format (TimeSpan time) => time.ToString (time.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
    }
}
