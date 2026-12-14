namespace Majorsilence.Forms.Backends
{
    /// <summary>
    /// Optional window-backend capability: how many desktop units -- the units of
    /// <see cref="IWindowBackend.Location"/>, <see cref="IWindowBackend.PointToScreen"/> and the screens'
    /// bounds -- one logical unit of the window spans.
    /// </summary>
    /// <remarks>
    /// Not always <see cref="IWindowBackend.Scaling"/>. On Windows and X11 the desktop is laid out in device
    /// pixels, so the two agree. On macOS the desktop is laid out in points: Avalonia's native backend
    /// answers <c>DesktopScaling</c> 1 while <c>RenderScaling</c> is 2 on a Retina display, and its window
    /// positions, <c>PointToScreen</c> and <c>Screen.Bounds</c> are all in points. Taking the render factor
    /// for the desktop one there put every drop-down twice its offset from the window's client origin
    /// (#775). A backend without this capability is taken to have a desktop in device pixels.
    /// </remarks>
    internal interface IDesktopScalingBackend
    {
        /// <summary>Gets the desktop units per logical unit, read live: it changes as the window moves between displays.</summary>
        double DesktopScaling { get; }
    }
}
