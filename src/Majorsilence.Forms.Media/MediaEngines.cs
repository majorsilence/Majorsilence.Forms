namespace Majorsilence.Forms.Media
{
    /// <summary>The engine controls use when none is given to them.</summary>
    public static class MediaEngines
    {
        /// <summary>
        /// Gets or sets the engine a <see cref="VideoView"/> opens sources with unless it has its own. Null until an
        /// application sets one, for example <c>MediaEngines.Default = new LibVlcEngine ();</c>.
        /// </summary>
        public static IMediaEngine? Default { get; set; }
    }
}
