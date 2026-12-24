using System;

namespace Majorsilence.Forms.Tests
{
    internal static class TestFonts
    {
        // The font upstream was measured with, where there is one. Elsewhere a family that is missing falls back to
        // whatever the machine's default is, and line heights differ between machines: DejaVu Sans is 19px at 12pt,
        // Noto Sans 22px. Arial, or the Liberation Sans that stands in for it on Linux, is the same everywhere.
        public static string SansSerif { get; } = OperatingSystem.IsWindows () ? "Microsoft Sans Serif" : "Arial";
    }
}
