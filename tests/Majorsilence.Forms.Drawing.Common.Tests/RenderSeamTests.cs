using System;
using System.Linq;
using Majorsilence.Forms.Drawing.Rendering;
using SkiaSharp;
using Color = System.Drawing.Color;
using PointF = System.Drawing.PointF;
using RectangleF = System.Drawing.RectangleF;

namespace Majorsilence.Forms.Drawing.Common.Tests;

public class RenderSeamTests
{
    // The seam converts a neutral enum to its SkiaSharp twin with a cast. That is only correct while both
    // have the same members with the same numbers, so any reordering on either side must fail here.
    private static void AssertSameLayout<TNeutral, TSkia> ()
        where TNeutral : struct, Enum
        where TSkia : struct, Enum
    {
        var neutral = Enum.GetValues<TNeutral> ()
            .Select (v => (Name: v.ToString (), Value: Convert.ToInt64 (v))).ToList ();
        var skia = Enum.GetValues<TSkia> ()
            .Select (v => (Name: v.ToString (), Value: Convert.ToInt64 (v))).ToList ();

        Assert.Equal (skia.OrderBy (p => p.Value), neutral.OrderBy (p => p.Value));
    }

    [Fact]
    public void PaintStyle_HasSkiaLayout () => AssertSameLayout<RenderPaintStyle, SKPaintStyle> ();

    [Fact]
    public void ClipOp_HasSkiaLayout () => AssertSameLayout<RenderClipOp, SKClipOperation> ();

    [Fact]
    public void TileMode_HasSkiaLayout () => AssertSameLayout<RenderTileMode, SKShaderTileMode> ();

    [Fact]
    public void BlendMode_CoversSkiaWithSkiaLayout ()
    {
        var neutral = Enum.GetValues<RenderBlendMode> ()
            .ToDictionary (v => v.ToString (), v => (int)v);

        // Skia has more blend modes than the seam names; every one the seam names must match Skia's number.
        foreach (var pair in neutral)
            Assert.Equal ((int)Enum.Parse<SKBlendMode> (pair.Key), pair.Value);
    }

    [Fact]
    public void FillRectangle_PaintsTheRectangleAndNothingOutsideIt ()
    {
        using var surface = new RenderSurface (20, 20);
        surface.Canvas.Clear (Color.White);
        surface.Canvas.FillRectangle (Color.Red, 5, 5, 10, 10);

        Assert.Equal (0xFFFF0000u, Pixel (surface, 10, 10));
        Assert.Equal (0xFFFFFFFFu, Pixel (surface, 2, 2));
        Assert.Equal (0xFFFFFFFFu, Pixel (surface, 17, 17));
    }

    // The seam keeps one SKPaint per thread, so a call after another call must draw exactly what it would on a
    // paint nobody has touched. A fresh thread has its own paint, which gives the reference render.
    private static byte[] FillAfterOtherCalls (bool dirtyFirst)
    {
        byte[] result = null!;
        var thread = new System.Threading.Thread (() => {
            using var surface = new RenderSurface (24, 24);
            surface.Canvas.Clear (Color.White);
            if (dirtyFirst) {
                // Leave the shared paint with a stroke style, a wide width, antialiasing and a non-default blend.
                surface.Canvas.DrawLine (Color.Blue, 7, 0, 0, 23, 0, antialias: true);
                surface.Canvas.FillRectangle (Color.Green, 0, 20, 2, 2, antialias: true, blend: RenderBlendMode.Xor);
                // And a shader: a solid fill after a gradient must not come out shaded.
                surface.Canvas.FillLinearGradient (new RectangleF (0, 0, 24, 24), new PointF (0, 0), new PointF (24, 0),
                    Color.Yellow, Color.Purple, RenderTileMode.Mirror);
                surface.Canvas.Clear (Color.White);
            }
            // Fractional edges, so antialiasing shows; plain defaults, so any leaked state shows.
            surface.Canvas.FillRectangle (Color.Red, 4.5f, 6.5f, 10.25f, 9.5f);
            result = surface.PixelSpan.ToArray ();
        });
        thread.Start ();
        thread.Join ();
        return result;
    }

    [Fact]
    public void SharedPaint_DoesNotLeakStateBetweenCalls ()
    {
        var reference = FillAfterOtherCalls (dirtyFirst: false);
        var afterOtherCalls = FillAfterOtherCalls (dirtyFirst: true);

        Assert.True (reference.AsSpan ().SequenceEqual (afterOtherCalls));
    }

    [Fact]
    public void FillRectangle_HasHardEdgesWithoutAntialiasingAndSoftEdgesWith ()
    {
        using var surface = new RenderSurface (24, 24);
        surface.Canvas.Clear (Color.White);
        surface.Canvas.FillRectangle (Color.Black, 4.5f, 4.5f, 10, 10);
        var hard = Pixel (surface, 4, 8);

        surface.Canvas.Clear (Color.White);
        surface.Canvas.FillRectangle (Color.Black, 4.5f, 4.5f, 10, 10, antialias: true);
        var soft = Pixel (surface, 4, 8);

        // Without antialiasing a pixel is wholly in or out; with it the half-covered column is grey.
        Assert.True (hard == 0xFF000000u || hard == 0xFFFFFFFFu);
        Assert.NotEqual (hard, soft);
        Assert.NotEqual (0xFF000000u, soft);
        Assert.NotEqual (0xFFFFFFFFu, soft);
    }

    [Fact]
    public void ClipRect_ConfinesDrawing ()
    {
        using var surface = new RenderSurface (20, 20);
        surface.Canvas.Clear (Color.White);

        var state = surface.Canvas.Save ();
        surface.Canvas.ClipRect (new RectangleF (0, 0, 10, 20));
        surface.Canvas.FillRectangle (Color.Black, 0, 0, 20, 20);
        surface.Canvas.RestoreToCount (state);

        Assert.Equal (0xFF000000u, Pixel (surface, 5, 5));
        Assert.Equal (0xFFFFFFFFu, Pixel (surface, 15, 5));
    }

    [Fact]
    public void CopyPixelsTo_MatchesThePixelsInPlace ()
    {
        using var surface = new RenderSurface (16, 8);
        surface.Canvas.Clear (Color.White);
        surface.Canvas.FillRectangle (Color.Red, 2, 2, 4, 4);

        var copy = new byte[surface.RowBytes * surface.Height];
        surface.CopyPixelsTo (copy);

        Assert.True (surface.PixelSpan.SequenceEqual (copy));
        Assert.NotEqual (IntPtr.Zero, surface.PixelsPointer);
    }

    [Fact]
    public void FillLinearGradient_RunsFromTheFirstColourToTheSecond ()
    {
        using var surface = new RenderSurface (100, 10);
        surface.Canvas.Clear (Color.White);
        surface.Canvas.FillLinearGradient (new RectangleF (0, 0, 100, 10), new PointF (0, 0), new PointF (100, 0),
            Color.Red, Color.Blue);

        var left = Pixel (surface, 0, 5);
        var middle = Pixel (surface, 50, 5);
        var right = Pixel (surface, 99, 5);

        // Red falls and blue rises across the rectangle; the middle is a mix, not either end.
        Assert.True (((left >> 16) & 0xFF) > 0xF0 && (left & 0xFF) < 0x10);
        Assert.True (((right >> 16) & 0xFF) < 0x10 && (right & 0xFF) > 0xF0);
        Assert.InRange ((middle >> 16) & 0xFF, 0x60u, 0xA0u);
        Assert.InRange (middle & 0xFF, 0x60u, 0xA0u);
        Assert.Equal (0xFFu, middle >> 24);
    }

    // A host-owned framebuffer, as Avalonia's WriteableBitmap.Lock () hands one out: the seam draws into that memory,
    // not a copy, and disposing the surface leaves the memory to the host.
    [Fact]
    public void HostMemory_IsDrawnInPlace ()
    {
        const int Width = 16, Height = 8, RowBytes = Width * 4 + 16;   // a padded stride, as hosts often use
        var host = new byte[RowBytes * Height];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc (host, System.Runtime.InteropServices.GCHandleType.Pinned);
        try {
            using (var surface = new RenderSurface (handle.AddrOfPinnedObject (), Width, Height, RowBytes)) {
                Assert.Equal (RowBytes, surface.RowBytes);
                surface.Canvas.Clear (Color.White);
                surface.Canvas.FillRectangle (Color.Red, 2, 2, 4, 4);
                Assert.Equal (handle.AddrOfPinnedObject (), surface.PixelsPointer);
            }

            Assert.Equal (0xFFFF0000u, BitConverter.ToUInt32 (host, 3 * RowBytes + 3 * 4));
            Assert.Equal (0xFFFFFFFFu, BitConverter.ToUInt32 (host, 0));
            // The stride padding is not part of a row, so nothing draws there.
            Assert.Equal (0u, BitConverter.ToUInt32 (host, Width * 4));
        } finally {
            handle.Free ();
        }
    }

    [Fact]
    public void HostMemory_RefusesRowBytesShorterThanARow ()
    {
        var host = new byte[64];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc (host, System.Runtime.InteropServices.GCHandleType.Pinned);
        try {
            Assert.Throws<ArgumentException> (() => new RenderSurface (handle.AddrOfPinnedObject (), 8, 2, 8));
        } finally {
            handle.Free ();
        }
    }

    // BGRA premultiplied, so a pixel reads back as a little-endian uint 0xAARRGGBB.
    private static uint Pixel (RenderSurface surface, int x, int y)
        => BitConverter.ToUInt32 (surface.PixelSpan.Slice (y * surface.RowBytes + x * 4, 4).ToArray (), 0);
}
