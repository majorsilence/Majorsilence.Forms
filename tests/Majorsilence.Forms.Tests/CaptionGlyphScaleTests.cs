using System.Drawing;
using Majorsilence.Forms.Drawing.Rendering;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests;

// The caption glyphs are laid out in device pixels and were drawn one of those thick at every scale, so the close button all but
// vanished on a phone.
public class CaptionGlyphScaleTests
{
    // The ink on a row through the middle of the glyph, as a number of solid pixels.
    private static double InkAcross (Action<PaintEventArgs, Rectangle> draw, int scale, bool vertical = false)
    {
        var info = new SKImageInfo (40 * scale, 40 * scale, SKImageInfo.PlatformColorType, SKAlphaType.Premul);
        using var bitmap = new SKBitmap (info);
        using (var canvas = new SKCanvas (bitmap)) {
            canvas.Clear (SKColors.Transparent);
            draw (new PaintEventArgs (RenderSurfaceInfo.FromSkia (info), new RenderCanvas (canvas), scale),
                new Rectangle (10 * scale, 10 * scale, 20 * scale, 20 * scale));
        }

        // Off the centre, where the two strokes of the cross meet.
        var at = 15 * scale;
        var ink = 0.0;
        for (var i = 0; i < 40 * scale; i++)
            ink += (vertical ? bitmap.GetPixel (at, i) : bitmap.GetPixel (i, at)).Alpha / 255.0;
        return ink;
    }

    [Fact]
    public void The_close_glyph_is_thicker_on_a_dense_screen ()
        => Assert.True (InkAcross (ControlPaint.DrawCloseGlyph, 3) / InkAcross (ControlPaint.DrawCloseGlyph, 1) >= 2);

    [Fact]
    public void The_maximize_glyph_is_thicker_on_a_dense_screen ()
        => Assert.True (InkAcross (ControlPaint.DrawMaximizeGlyph, 3) / InkAcross (ControlPaint.DrawMaximizeGlyph, 1) >= 2);

    [Fact]
    public void The_minimize_glyph_is_thicker_on_a_dense_screen ()
        => Assert.True (InkAcross (ControlPaint.DrawMinimizeGlyph, 3, vertical: true) / InkAcross (ControlPaint.DrawMinimizeGlyph, 1, vertical: true) >= 2);
}
