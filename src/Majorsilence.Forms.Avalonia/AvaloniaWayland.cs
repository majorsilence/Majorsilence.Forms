#if !SINGLEVIEW
using Avalonia.Controls;

namespace Majorsilence.Forms
{
    // Whether Avalonia is running on Wayland, read off the first top level seen: the host application may have
    // configured Avalonia itself, and Wayland gives no window handle to tell by.
    internal static class AvaloniaWayland
    {
        internal static bool InUse { get; private set; }

        internal static void Note (TopLevel? top)
        {
            if (top?.PlatformImpl?.GetType ().Assembly.GetName ().Name == "Avalonia.Wayland")
                InUse = true;
        }
    }
}
#endif
