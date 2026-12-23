using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Majorsilence.Forms
{
    // Click-through for a tool tip's window (#838). Avalonia has no property for it, so each desktop
    // platform is asked in its own terms.
    internal static class AvaloniaPointerTransparency
    {
        /// <summary>Lets the pointer through the window; false where the platform cannot.</summary>
        internal static bool TryApply (Window window)
        {
            try {
                if (window.TryGetPlatformHandle () is not { } platform || platform.Handle == IntPtr.Zero)
                    return false;

                switch (platform.HandleDescriptor) {
                    case "HWND" when OperatingSystem.IsWindows ():
                        // HTTRANSPARENT passes the hit on to the windows beneath on the same thread, which
                        // the tip's owner is. No window style is changed, so composition is untouched.
                        // Removed first: this runs again on each show, and adding twice chains the hook twice.
                        Win32Properties.RemoveWndProcHookCallback (window, HitTestTransparent);
                        Win32Properties.AddWndProcHookCallback (window, HitTestTransparent);
                        return true;

                    case "XID" when OperatingSystem.IsLinux ():
                        return TryEmptyInputShape (platform.Handle);

                    case "NSWindow" when OperatingSystem.IsMacOS ():
                        objc_msgSend (platform.Handle, sel_registerName ("setIgnoresMouseEvents:"), 1);
                        return true;

                    default:
                        return false;
                }
            } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) {
                return false;
            }
        }

        // One delegate instance, so it can be removed again.
        private static readonly Win32Properties.CustomWndProcHookCallback HitTestTransparent = HitTest;

        private static IntPtr HitTest (IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const uint WM_NCHITTEST = 0x0084;
            const int HTTRANSPARENT = -1;

            if (msg != WM_NCHITTEST)
                return IntPtr.Zero;

            handled = true;
            return new IntPtr (HTTRANSPARENT);
        }

        // ── X11: an empty input shape ────────────────────────────────────────────

        // A connection of our own (Avalonia's is not exposed), opened once and kept for the process.
        private static IntPtr display;

        private static bool TryEmptyInputShape (IntPtr xid)
        {
            const int ShapeInput = 2;
            const int ShapeSet = 0;
            const int Unsorted = 0;

            if (display == IntPtr.Zero)
                display = XOpenDisplay (IntPtr.Zero);

            if (display == IntPtr.Zero || XShapeQueryExtension (display, out _, out _) == 0)
                return false;

            // No rectangles: no part of the window takes the pointer.
            XShapeCombineRectangles (display, xid, ShapeInput, 0, 0, IntPtr.Zero, 0, ShapeSet, Unsorted);
            _ = XSync (display, 0);
            return true;
        }

        [DllImport ("libX11.so.6")]
        private static extern IntPtr XOpenDisplay (IntPtr name);

        [DllImport ("libX11.so.6")]
        private static extern int XSync (IntPtr display, int discard);

        [DllImport ("libXext.so.6")]
        private static extern int XShapeQueryExtension (IntPtr display, out int eventBase, out int errorBase);

        [DllImport ("libXext.so.6")]
        private static extern void XShapeCombineRectangles (IntPtr display, IntPtr window, int destKind,
            int xOffset, int yOffset, IntPtr rectangles, int count, int operation, int ordering);

        // ── macOS ────────────────────────────────────────────────────────────────

        [DllImport ("/usr/lib/libobjc.A.dylib", CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
        private static extern IntPtr sel_registerName ([MarshalAs (UnmanagedType.LPStr)] string name);

        [DllImport ("/usr/lib/libobjc.A.dylib")]
        private static extern void objc_msgSend (IntPtr receiver, IntPtr selector, byte argument);
    }
}
