using Majorsilence.Forms.Drawing.Rendering;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Skia;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests;

// Majorsilence.Forms.Skia hands back the SkiaSharp members the core stopped exposing (#686 stage 4). This assembly
// sees the core's internals, so `e.Canvas` here binds the internal member; the static forms below are what an
// application on C# 12 calls, and must reach the very same objects.
[Collection ("Headless")]
public class SkiaSurfaceExtensionsTests
{
    [Fact]
    public void The_paint_canvas_is_the_one_the_control_paints_on ()
    {
        HeadlessRenderer.Use ();
        using var panel = new Panel { Size = new System.Drawing.Size (40, 30) };
        SKCanvas? seen = null, internal_canvas = null;
        panel.Paint += (_, e) => {
            seen = PaintEventArgsSkiaExtensions.GetCanvas (e);
            internal_canvas = e.Render.SkiaCanvas;
            Assert.Equal (e.Info.ToSkia (), PaintEventArgsSkiaExtensions.GetInfo (e));
        };

        using var _ = PaintSurface.Render (panel);

        Assert.NotNull (seen);
        Assert.Same (internal_canvas, seen);
    }

    [Fact]
    public void Theme_typefaces_round_trip_through_ThemeSkia ()
    {
        var before = ThemeSkia.UIFontBold;
        try {
            var face = SKTypeface.FromFamilyName (before.FamilyName, SKFontStyle.Italic);
            ThemeSkia.UIFontBold = face;
            Assert.Same (RenderTypeface.From (face), Theme.UIFontBold);
            Assert.Same (face, ThemeSkia.UIFontBold);
            Assert.NotSame (face, ThemeSkia.UIFont);
        } finally {
            ThemeSkia.UIFontBold = before;
        }
    }

    [Fact]
    public void A_style_typeface_set_through_the_static_form_is_the_style_s ()
    {
        using var button = new Button ();
        var style = button.Style;
        var face = SKTypeface.FromFamilyName ("monospace");

        StyleSkiaExtensions.SetFont (style, face);

        Assert.Same (RenderTypeface.From (face), style.Font);
        Assert.Same (face, StyleSkiaExtensions.GetFont (style));
    }

    [Fact]
    public void Colours_convert_both_ways_without_loss ()
    {
        var sk = new SKColor (0x12, 0x34, 0x56, 0x78);

        var color = SkiaConversions.ToDrawingColor (sk);

        Assert.Equal ((0x78, 0x12, 0x34, 0x56), (color.A, color.R, color.G, color.B));
        Assert.Equal (sk, SkiaConversions.ToSKColor (color));
    }
}
