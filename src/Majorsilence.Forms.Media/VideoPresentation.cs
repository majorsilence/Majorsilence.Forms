using System;

namespace Majorsilence.Forms.Media
{
    /// <summary>How <see cref="VideoView"/> gets the picture to the screen.</summary>
    public enum VideoPresentation
    {
        /// <summary>
        /// Decoded frames are painted into the Majorsilence.Forms scene, so other controls can overlap the picture.
        /// </summary>
        Frames,

        /// <summary>
        /// The platform's own video element is placed over the view: today a browser's <c>&lt;video&gt;</c>, with
        /// <c>Majorsilence.Forms.Media.Native</c> on the Avalonia browser backend. Large video costs nothing to show this
        /// way, but it is drawn above everything, so a menu, tooltip or dialog that overlaps it is hidden behind it.
        /// Elsewhere frames are painted as for <see cref="Frames"/>.
        /// </summary>
        Hosted,
    }

    /// <summary>
    /// A playback that can show its picture in an element of its own instead of writing frames. Implemented by an
    /// engine; <see cref="VideoView"/> uses it for <see cref="VideoPresentation.Hosted"/>.
    /// </summary>
    public interface IHostedVideoPlayback : IMediaPlayback
    {
        /// <summary>
        /// Stops writing frames and calls <paramref name="ready"/> on the UI thread with the element, at once or when it
        /// exists. The element stays the playback's, and goes with it.
        /// </summary>
        void Host (Action<object> ready);

        /// <summary>Goes back to writing frames. Does nothing when not hosted.</summary>
        void Unhost ();

        /// <summary>Sets how the picture is fitted into the element while hosted.</summary>
        VideoStretch HostedStretch { set; }
    }
}
