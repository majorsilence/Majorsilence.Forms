using System.Drawing;
using SkiaSharp;

namespace Majorsilence.Forms.Theming.Avalonia.Tests
{
    // The conversion the core had as its own extension until it stopped naming SkiaSharp (#686 stage 4): the colour
    // this library paints (a system colour resolved through its palette) as an SKColor.
    internal static class TestColorExtensions
    {
        internal static SKColor ToSKColor (this Color color)
        {
            var paint = color.ToPaintColor ();
            return new SKColor (paint.R, paint.G, paint.B, paint.A);
        }
    }
}
