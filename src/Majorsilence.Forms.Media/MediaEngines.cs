namespace Majorsilence.Forms.Media
{
    /// <summary>The engine controls use when none is given to them.</summary>
    public static class MediaEngines
    {
        private static IMediaEngine? default_engine;

        /// <summary>
        /// Gets or sets the engine a <see cref="VideoView"/> opens sources with unless it has its own. Null until an
        /// application sets one, for example <c>MediaEngines.Default = new NativeMediaEngine ();</c>. Setting it
        /// also lets <see cref="AudioPlayer"/> play through it where the backend cannot.
        /// </summary>
        public static IMediaEngine? Default {
            get => default_engine;
            set {
                default_engine = value;

                // Leaves alone a factory an application registered itself.
                if (AudioPlayer.FallbackTrackFactory is null or MediaAudioTracks)
                    AudioPlayer.FallbackTrackFactory = value is null ? null : new MediaAudioTracks (value);
            }
        }
    }
}
