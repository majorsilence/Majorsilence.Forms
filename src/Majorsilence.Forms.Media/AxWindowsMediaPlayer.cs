// Stand-ins for the types of the Windows Media Player ActiveX control's interop assemblies, under their own names
// and casing, so that a migrated form compiles. Only the members here exist; anything else is a compile error
// rather than something that silently does nothing.
#pragma warning disable IDE1006, CA1707, CA1710

using System;
using System.ComponentModel;

namespace WMPLib
{
    /// <summary>The states Windows Media Player reports, with its numbers, which applications compare against.</summary>
    public enum WMPPlayState
    {
        /// <summary>Nothing has happened yet.</summary>
        wmppsUndefined = 0,

        /// <summary>Stopped.</summary>
        wmppsStopped = 1,

        /// <summary>Paused.</summary>
        wmppsPaused = 2,

        /// <summary>Playing.</summary>
        wmppsPlaying = 3,

        /// <summary>Scanning forward. Never reported.</summary>
        wmppsScanForward = 4,

        /// <summary>Scanning backward. Never reported.</summary>
        wmppsScanReverse = 5,

        /// <summary>Buffering. Never reported.</summary>
        wmppsBuffering = 6,

        /// <summary>Waiting. Never reported.</summary>
        wmppsWaiting = 7,

        /// <summary>The end of the media was reached.</summary>
        wmppsMediaEnded = 8,

        /// <summary>Opening.</summary>
        wmppsTransitioning = 9,

        /// <summary>Ready, which is also where a source that could not be played is left.</summary>
        wmppsReady = 10,

        /// <summary>Reconnecting. Never reported.</summary>
        wmppsReconnecting = 11,
    }

    /// <summary>The player's transport, <c>Ctlcontrols</c>.</summary>
    public interface IWMPControls
    {
        /// <summary>Starts or resumes playing.</summary>
        void play ();

        /// <summary>Pauses.</summary>
        void pause ();

        /// <summary>Stops.</summary>
        void stop ();

        /// <summary>Gets or sets the position in seconds.</summary>
        double currentPosition { get; set; }

        /// <summary>Gets the position as minutes and seconds.</summary>
        string currentPositionString { get; }
    }

    /// <summary>The player's <c>settings</c>.</summary>
    public interface IWMPSettings
    {
        /// <summary>Gets or sets the volume, from 0 to 100.</summary>
        int volume { get; set; }

        /// <summary>Gets or sets whether sound is muted.</summary>
        bool mute { get; set; }

        /// <summary>Gets or sets the playing speed.</summary>
        double rate { get; set; }

        /// <summary>Gets or sets whether setting a URL starts it.</summary>
        bool autoStart { get; set; }

        /// <summary>Turns a mode on or off. Only <c>"loop"</c> exists.</summary>
        void setMode (string mode, bool value);

        /// <summary>Gets whether a mode is on. Only <c>"loop"</c> exists.</summary>
        bool getMode (string mode);
    }

    /// <summary>The player's <c>currentMedia</c>.</summary>
    public interface IWMPMedia
    {
        /// <summary>Gets the length in seconds, or 0 until known.</summary>
        double duration { get; }

        /// <summary>Gets the length as minutes and seconds.</summary>
        string durationString { get; }

        /// <summary>Gets the URL.</summary>
        string sourceURL { get; }

        /// <summary>Gets the file name without its extension.</summary>
        string name { get; }

        /// <summary>Gets the width of the picture, or 0.</summary>
        int imageSourceWidth { get; }

        /// <summary>Gets the height of the picture, or 0.</summary>
        int imageSourceHeight { get; }
    }
}

namespace AxWMPLib
{
    using Majorsilence.Forms.Media;
    using WMPLib;

    /// <summary>The argument of <see cref="AxWindowsMediaPlayer.PlayStateChange"/>.</summary>
    public class _WMPOCXEvents_PlayStateChangeEvent : EventArgs
    {
        /// <summary>Initializes the event.</summary>
        public _WMPOCXEvents_PlayStateChangeEvent (int newState) => this.newState = newState;

        /// <summary>The new <see cref="WMPPlayState"/>, as its number.</summary>
        public int newState { get; }
    }

    /// <summary>Handles <see cref="AxWindowsMediaPlayer.PlayStateChange"/>.</summary>
    public delegate void _WMPOCXEvents_PlayStateChangeEventHandler (object sender, _WMPOCXEvents_PlayStateChangeEvent e);

    /// <summary>
    /// A <see cref="MediaPlayerControl"/> with the members of the Windows Media Player ActiveX control that forms
    /// most often use. Like any media control it needs <see cref="MediaEngines.Default"/> set.
    /// </summary>
    public class AxWindowsMediaPlayer : MediaPlayerControl, ISupportInitialize, IWMPControls, IWMPSettings, IWMPMedia
    {
        private string url = string.Empty;
        private string ui_mode = "full";
        private bool auto_start = true;
        private WMPPlayState state = WMPPlayState.wmppsUndefined;

        /// <summary>Initializes a new instance of the <see cref="AxWindowsMediaPlayer"/> class.</summary>
        public AxWindowsMediaPlayer ()
        {
            AutoPlay = true;
            StateChanged += (_, _) => Follow ();
        }

        /// <summary>Gets or sets the path or address of what to play.</summary>
        public string URL {
            get => url;
            set {
                url = value ?? string.Empty;
                Source = null;   // setting the same URL again plays it again

                if (url.Length == 0)
                    return;

                if (Uri.TryCreate (url, UriKind.Absolute, out var address))
                    Source = address;
                else
                    Load (url);
            }
        }

        /// <summary>Gets the transport.</summary>
        public IWMPControls Ctlcontrols => this;

        /// <summary>Gets the settings.</summary>
        public IWMPSettings settings => this;

        /// <summary>Gets what is loaded.</summary>
        public IWMPMedia currentMedia => this;

        /// <summary>Gets the state.</summary>
        public WMPPlayState playState => state;

        /// <summary>Gets or sets which parts show: <c>"none"</c>, <c>"mini"</c>, <c>"full"</c> or <c>"invisible"</c>.</summary>
        public string uiMode {
            get => ui_mode;
            set {
                ui_mode = value ?? "full";
                ShowTransport = !ui_mode.Equals ("none", StringComparison.OrdinalIgnoreCase);
                Visible = !ui_mode.Equals ("invisible", StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>Gets or sets whether the picture is scaled to the control.</summary>
        public bool stretchToFit {
            get => View.Stretch == VideoStretch.Uniform;
            set => View.Stretch = value ? VideoStretch.Uniform : VideoStretch.None;
        }

        /// <summary>Raised when <see cref="playState"/> changes.</summary>
        public event _WMPOCXEvents_PlayStateChangeEventHandler? PlayStateChange;

        /// <summary>Does nothing: designer code calls it, and there is nothing to defer.</summary>
        void ISupportInitialize.BeginInit () { }

        void ISupportInitialize.EndInit () { }

        void IWMPControls.play () => Play ();

        void IWMPControls.pause () => Pause ();

        void IWMPControls.stop () => Stop ();

        double IWMPControls.currentPosition {
            get => Playback?.Position.TotalSeconds ?? 0;
            set {
                if (Playback is { } playback)
                    playback.Position = TimeSpan.FromSeconds (double.IsFinite (value) ? Math.Max (0, value) : 0);
            }
        }

        string IWMPControls.currentPositionString => Format (Playback?.Position ?? TimeSpan.Zero);

        int IWMPSettings.volume {
            get => (int) Math.Round (Volume * 100);
            set => Volume = value / 100f;
        }

        bool IWMPSettings.mute {
            get => Muted;
            set => Muted = value;
        }

        double IWMPSettings.rate {
            get => Rate;
            set => Rate = (float) value;
        }

        bool IWMPSettings.autoStart {
            get => auto_start;
            set {
                auto_start = value;
                AutoPlay = value;
            }
        }

        void IWMPSettings.setMode (string mode, bool value) => Loop = IsLoop (mode) ? value : Loop;

        bool IWMPSettings.getMode (string mode) => IsLoop (mode) && Loop;

        double IWMPMedia.duration => Playback?.Duration?.TotalSeconds ?? 0;

        string IWMPMedia.durationString => Format (Playback?.Duration ?? TimeSpan.Zero);

        string IWMPMedia.sourceURL => url;

        string IWMPMedia.name => System.IO.Path.GetFileNameWithoutExtension (url);

        int IWMPMedia.imageSourceWidth => View.VideoSize?.Width ?? 0;

        int IWMPMedia.imageSourceHeight => View.VideoSize?.Height ?? 0;

        private static bool IsLoop (string mode) => string.Equals (mode, "loop", StringComparison.OrdinalIgnoreCase)
            ? true : throw new ArgumentException ($"Only the \"loop\" mode exists here, not \"{mode}\".", nameof (mode));

        private void Follow ()
        {
            var playback = Playback;

            switch (State) {
                case MediaState.Opening:
                    Become (WMPPlayState.wmppsTransitioning);
                    break;
                case MediaState.Playing:
                    Become (WMPPlayState.wmppsPlaying);
                    break;
                case MediaState.Paused:
                    Become (WMPPlayState.wmppsPaused);
                    break;
                case MediaState.Stopped:
                    Become (WMPPlayState.wmppsStopped);
                    break;
                case MediaState.Error:
                    Become (WMPPlayState.wmppsReady);
                    break;
                case MediaState.Ended:
                    Become (WMPPlayState.wmppsMediaEnded);

                    // Windows Media Player goes on to Stopped, unless the handler started something else.
                    if (!Loop && ReferenceEquals (playback, Playback) && State == MediaState.Ended)
                        Become (WMPPlayState.wmppsStopped);

                    break;
            }
        }

        private void Become (WMPPlayState next)
        {
            if (state == next)
                return;

            state = next;
            PlayStateChange?.Invoke (this, new _WMPOCXEvents_PlayStateChangeEvent ((int) next));
        }
    }
}
