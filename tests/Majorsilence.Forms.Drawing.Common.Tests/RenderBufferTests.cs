using System;
using System.Runtime.InteropServices;
using Majorsilence.Forms.Drawing.Rendering;
using SkiaSharp;
using Xunit;
using Color = System.Drawing.Color;
using RectangleF = System.Drawing.RectangleF;

namespace Majorsilence.Forms.Drawing.Common.Tests;

// A RenderBuffer keeps one canvas for its lifetime instead of a new one per paint, so each paint must start from
// exactly what a fresh canvas had: identity matrix and no clip, whatever the paint before it left behind.
public class RenderBufferTests
{
    private static uint Pixel (RenderBuffer buffer, int x, int y)
        => (uint) Marshal.ReadInt32 (buffer.Pixels, y * buffer.RowBytes + x * 4);

    private static uint Argb (RenderBuffer buffer, int x, int y)
        => (uint) buffer.Bitmap.GetPixel (x, y);

    [Theory]
    [InlineData (false)]
    [InlineData (true)]
    public void APaint_StartsWithNoClipAndNoTransform_WhateverTheLastOneLeft (bool subpixel)
    {
        using var buffer = new RenderBuffer (20, 20);

        using (var paint = buffer.Open (subpixel)) {
            paint.Canvas.Translate (10, 10);
            paint.Canvas.ClipRect (new SKRect (0, 0, 2, 2));
            paint.Render.Clear (Color.Red);
        }

        using (var paint = buffer.Open (subpixel))
            paint.Render.FillRectangle (Color.Blue, 0, 0, 5, 5);

        // Blue at the origin: had the translate survived, the fill would have landed at (10, 10), and had the clip
        // survived, nothing would have been drawn at all.
        Assert.Equal (0xFF0000FFu, Argb (buffer, 2, 2));
        Assert.Equal (0xFFFF0000u, Argb (buffer, 11, 11));
        Assert.Equal (0u, Argb (buffer, 18, 2));
    }

    [Fact]
    public void Paints_ReuseTheSameRenderCanvas ()
    {
        using var buffer = new RenderBuffer (4, 4);

        RenderCanvas first, second;
        using (var paint = buffer.Open (subpixelText: false))
            first = paint.Render;
        using (var paint = buffer.Open (subpixelText: false))
            second = paint.Render;

        Assert.Same (first, second);
    }

    [Fact]
    public void BothKindsOfPaint_DrawIntoTheSamePixels ()
    {
        using var buffer = new RenderBuffer (4, 4);

        using (var paint = buffer.Open (subpixelText: true))
            paint.Render.FillRectangle (Color.Red, 0, 0, 2, 4);
        using (var paint = buffer.Open (subpixelText: false))
            paint.Render.FillRectangle (Color.Blue, 2, 0, 2, 4);

        Assert.Equal (0xFFFF0000u, Argb (buffer, 0, 0));
        Assert.Equal (0xFF0000FFu, Argb (buffer, 3, 0));
        Assert.Equal (Pixel (buffer, 3, 3), Pixel (buffer, 2, 0));
    }
}
