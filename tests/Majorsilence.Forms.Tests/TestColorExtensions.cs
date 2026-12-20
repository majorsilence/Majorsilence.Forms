using System.Drawing;
using SkiaSharp;

namespace Majorsilence.Forms.Tests
{
    // The colour conversions the tests compare painted pixels with. The core had these as its own extensions until it
    // stopped naming SkiaSharp (#686 stage 4); they forward to the palette the renderers paint with.
    internal static class TestColorExtensions
    {
        internal static SKColor ToSKColor (this Color color) => Majorsilence.Forms.Drawing.SystemColorPalette.ToSKColor (color);

        internal static Color ToDrawingColor (this SKColor color) => Color.FromArgb (color.Alpha, color.Red, color.Green, color.Blue);
    }
}
