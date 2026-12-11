namespace Majorsilence.Forms.Media
{
    /// <summary>How a <see cref="VideoView"/> fits a frame into its bounds.</summary>
    public enum VideoStretch
    {
        /// <summary>As large as fits whole, keeping the aspect ratio.</summary>
        Uniform,

        /// <summary>Fills the control keeping the aspect ratio, cropping what overflows.</summary>
        UniformToFill,

        /// <summary>Fills the control, ignoring the aspect ratio.</summary>
        Fill,

        /// <summary>One frame pixel per logical unit, centred.</summary>
        None,
    }
}
