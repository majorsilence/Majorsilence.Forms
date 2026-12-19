using System;
using System.Drawing;
using System.Linq;
using System.Numerics;
using Majorsilence.Forms.Drawing.Rendering;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Drawing.Common.Tests;

// RenderConvert turns each neutral enum into its Skia twin with a cast, which is only right while the numbers
// line up. A full twin must match Skia member for member; a subset twin (the formats this library uses) must
// give every member it names Skia's number for that name.
public class RenderVocabularyTests
{
    private static void AssertSameLayout<TNeutral, TSkia> ()
        where TNeutral : struct, Enum
        where TSkia : struct, Enum
    {
        var neutral = Enum.GetValues<TNeutral> ().Select (v => (Name: v.ToString (), Value: Convert.ToInt64 (v)));
        var skia = Enum.GetValues<TSkia> ().Select (v => (Name: v.ToString (), Value: Convert.ToInt64 (v)));

        Assert.Equal (skia.OrderBy (p => p.Value), neutral.OrderBy (p => p.Value));
    }

    private static void AssertSubsetOf<TNeutral, TSkia> ()
        where TNeutral : struct, Enum
        where TSkia : struct, Enum
    {
        foreach (var value in Enum.GetValues<TNeutral> ())
            Assert.Equal (Convert.ToInt64 (Enum.Parse<TSkia> (value.ToString ())), Convert.ToInt64 (value));
    }

    [Fact] public void StrokeCap () => AssertSameLayout<RenderStrokeCap, SKStrokeCap> ();
    [Fact] public void StrokeJoin () => AssertSameLayout<RenderStrokeJoin, SKStrokeJoin> ();
    [Fact] public void FillRule () => AssertSameLayout<RenderFillRule, SKPathFillType> ();
    [Fact] public void AlphaType () => AssertSameLayout<RenderAlphaType, SKAlphaType> ();
    [Fact] public void TextAlign () => AssertSameLayout<RenderTextAlign, SKTextAlign> ();
    [Fact] public void FontWeight () => AssertSameLayout<RenderFontWeight, SKFontStyleWeight> ();
    [Fact] public void FontSlant () => AssertSameLayout<RenderFontSlant, SKFontStyleSlant> ();
    [Fact] public void FontWidth () => AssertSameLayout<RenderFontWidth, SKFontStyleWidth> ();
    [Fact] public void FontEdging () => AssertSameLayout<RenderFontEdging, SKFontEdging> ();
    [Fact] public void FontHinting () => AssertSameLayout<RenderFontHinting, SKFontHinting> ();
    [Fact] public void BlurStyle () => AssertSameLayout<RenderBlurStyle, SKBlurStyle> ();
    [Fact] public void FilterMode () => AssertSameLayout<RenderFilterMode, SKFilterMode> ();
    [Fact] public void MipmapMode () => AssertSameLayout<RenderMipmapMode, SKMipmapMode> ();
    [Fact] public void PixelFormat () => AssertSubsetOf<RenderPixelFormat, SKColorType> ();
    [Fact] public void ImageFormat () => AssertSubsetOf<RenderImageFormat, SKEncodedImageFormat> ();

    // A conversion helper that cast to the wrong Skia type would still compile when the two enums share an
    // underlying type, so check each helper lands on the member with the same name.
    [Fact]
    public void EnumHelpers_MapByName ()
    {
        Assert.Equal (SKStrokeJoin.Bevel, RenderStrokeJoin.Bevel.ToSkia ());
        Assert.Equal (SKPathFillType.EvenOdd, RenderFillRule.EvenOdd.ToSkia ());
        Assert.Equal (SKColorType.Bgra8888, RenderPixelFormat.Bgra8888.ToSkia ());
        Assert.Equal (RenderPixelFormat.Gray8, SKColorType.Gray8.ToRender ());
        Assert.Equal (SKEncodedImageFormat.Webp, RenderImageFormat.Webp.ToSkia ());
        Assert.Equal (RenderFontWeight.SemiBold, SKFontStyleWeight.SemiBold.ToRender ());
        Assert.Equal (SKFontStyleSlant.Oblique, RenderFontSlant.Oblique.ToSkia ());
        Assert.Equal (SKFontStyleWidth.Condensed, RenderFontWidth.Condensed.ToSkia ());
        Assert.Equal (SKFontHinting.Full, RenderFontHinting.Full.ToSkia ());
        Assert.Equal (SKBlurStyle.Outer, RenderBlurStyle.Outer.ToSkia ());
    }

    // A format Skia has but the subset does not name still round-trips: the number is carried, not mapped.
    [Fact]
    public void UnnamedPixelFormat_RoundTrips ()
        => Assert.Equal (SKColorType.Rgba1010102, SKColorType.Rgba1010102.ToRender ().ToSkia ());

    public static TheoryData<string> Samplings => new () { "Nearest", "Linear", "LinearMipmapLinear", "Mitchell", "CatmullRom" };

    [Theory]
    [MemberData (nameof (Samplings))]
    public void Sampling_GivesTheSkiaOptionItNames (string name)
    {
        var (neutral, skia) = name switch {
            "Nearest" => (RenderSampling.Nearest, new SKSamplingOptions (SKFilterMode.Nearest, SKMipmapMode.None)),
            "Linear" => (RenderSampling.Linear, new SKSamplingOptions (SKFilterMode.Linear, SKMipmapMode.None)),
            "LinearMipmapLinear" => (RenderSampling.LinearMipmapLinear, new SKSamplingOptions (SKFilterMode.Linear, SKMipmapMode.Linear)),
            "Mitchell" => (RenderSampling.Mitchell, new SKSamplingOptions (SKCubicResampler.Mitchell)),
            _ => (RenderSampling.CatmullRom, new SKSamplingOptions (SKCubicResampler.CatmullRom)),
        };

        Assert.Equal (skia, neutral.ToSkia ());
    }

    [Fact]
    public void Sampling_DefaultIsNearestAndCubicsDiffer ()
    {
        Assert.Equal (RenderSampling.Nearest, default);
        Assert.NotEqual (RenderSampling.Mitchell, RenderSampling.CatmullRom);
        Assert.True (RenderSampling.Mitchell.IsCubic);
        Assert.False (RenderSampling.LinearMipmapLinear.IsCubic);
    }

    [Fact]
    public void Matrix_MapsPointsLikeSkia ()
    {
        var m = Matrix3x2.CreateRotation (0.5f) * Matrix3x2.CreateScale (2, 3) * Matrix3x2.CreateTranslation (7, -4);
        var p = new Vector2 (5, 11);

        var expected = Vector2.Transform (p, m);
        var actual = m.ToSkia ().MapPoint (p.X, p.Y);

        Assert.Equal (expected.X, actual.X, 4);
        Assert.Equal (expected.Y, actual.Y, 4);
        Assert.Equal (m, m.ToSkia ().ToMatrix3x2 ());
    }

    [Fact]
    public void Values_RoundTrip ()
    {
        var r = new RectangleF (1.5f, 2.5f, 10, 20);
        Assert.Equal (new SKRect (1.5f, 2.5f, 11.5f, 22.5f), r.ToSkia ());
        Assert.Equal (r, r.ToSkia ().ToRectangleF ());
        Assert.Equal (new Rectangle (3, 4, 5, 6), new Rectangle (3, 4, 5, 6).ToSkiaI ().ToRectangle ());
        Assert.Equal (new PointF (1, 2), new PointF (1, 2).ToSkia ().ToPointF ());
        Assert.Equal (new SizeF (3, 4), new SizeF (3, 4).ToSkia ().ToSizeF ());
        Assert.Equal (Color.FromArgb (10, 20, 30, 40), Color.FromArgb (10, 20, 30, 40).ToSkia ().ToColor ());
    }
}
