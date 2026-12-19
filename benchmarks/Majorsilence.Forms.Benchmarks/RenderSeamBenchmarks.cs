using System.Drawing;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Order;
using Majorsilence.Forms.Drawing.Drawing2D;
using Majorsilence.Forms.Drawing.Rendering;
using SkiaSharp;

namespace Majorsilence.Forms.Benchmarks;

// Skia-isolation spike (docs: epic "only Drawing.Common depends on SkiaSharp"). Each pair draws the same thing
// two ways: Raw is what Graphics and SkiaExtensions do today (the per-thread pooled SKPaint, a call on an
// SKCanvas), Seam is the same call through RenderCanvas, the Skia-free surface the core would use. The ratio
// column is the cost of the seam. Neither side allocates a paint per call; if the seam side shows bytes, the
// pooling did not survive the move.
[MemoryDiagnoser]
[GroupBenchmarksBy (BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
[Orderer (SummaryOrderPolicy.FastestToSlowest)]
public class RenderSeamBenchmarks
{
    private const int Size = 512;
    private const int Iterations = 1000;

    private SKBitmap rawBitmap = null!;
    private SKCanvas rawCanvas = null!;
    // The core's text helper takes a RenderCanvas since #686 stage 4: one over rawCanvas, made once.
    private RenderCanvas rawRender = null!;
    private RenderSurface surface = null!;
    private Font font = null!;
    private Bitmap logo = null!;
    private readonly Color color = Color.CornflowerBlue;
    private readonly RenderBlendMode[] modes = Enum.GetValues<RenderBlendMode> ();
    private LinearGradientBrush gradient = null!;

    [ThreadStatic]
    private static SKPaint? t_rawPaint;

    // The shape of Graphics.GetSolidFillPaint / PlainPaint: set every property a call can change, on one paint.
    private static SKPaint RawPaint (Color color, SKPaintStyle style, float width, bool antialias, SKBlendMode blend)
    {
        var paint = t_rawPaint ??= new SKPaint ();
        paint.Color = SystemColorPalette.ToSKColor (color);
        paint.Style = style;
        paint.StrokeWidth = width;
        paint.IsAntialias = antialias;
        paint.BlendMode = blend;
        return paint;
    }

    [GlobalSetup]
    public void Setup ()
    {
        rawBitmap = new SKBitmap (new SKImageInfo (Size, Size, SKColorType.Bgra8888, SKAlphaType.Premul));
        rawCanvas = new SKCanvas (rawBitmap);
        rawRender = new RenderCanvas (rawCanvas);
        surface = new RenderSurface (Size, Size);
        font = new Font ("Arial", 12);
        gradient = new LinearGradientBrush (new RectangleF (0, 0, 100, 40), Color.SteelBlue, Color.White, 0f);
        logo = new Bitmap (200, 80);
        using (var g = Graphics.FromImage (logo))
            g.Clear (Color.SteelBlue);
    }

    [GlobalCleanup]
    public void Cleanup ()
    {
        rawCanvas.Dispose ();
        rawBitmap.Dispose ();
        surface.Dispose ();
        logo.Dispose ();
        gradient.Dispose ();
    }

    [Benchmark (Baseline = true), BenchmarkCategory ("FillRectangle")]
    public void FillRectangle_Raw ()
    {
        for (var i = 0; i < Iterations; i++)
            rawCanvas.DrawRect (i % Size, (i * 2) % Size, 4, 4, RawPaint (color, SKPaintStyle.Fill, 1, false, SKBlendMode.SrcOver));
    }

    [Benchmark, BenchmarkCategory ("FillRectangle")]
    public void FillRectangle_Seam ()
    {
        for (var i = 0; i < Iterations; i++)
            surface.Canvas.FillRectangle (color, i % Size, (i * 2) % Size, 4, 4);
    }

    [Benchmark (Baseline = true), BenchmarkCategory ("DrawLine")]
    public void DrawLine_Raw ()
    {
        for (var i = 0; i < Iterations; i++)
            rawCanvas.DrawLine (0, 0, i % Size, (i * 3) % Size, RawPaint (color, SKPaintStyle.Stroke, 2, false, SKBlendMode.SrcOver));
    }

    [Benchmark, BenchmarkCategory ("DrawLine")]
    public void DrawLine_Seam ()
    {
        for (var i = 0; i < Iterations; i++)
            surface.Canvas.DrawLine (color, 2, 0, 0, i % Size, (i * 3) % Size);
    }

    [Benchmark (Baseline = true), BenchmarkCategory ("DrawText")]
    public void DrawText_Raw ()
    {
        var skFont = font.GetSKFont ();
        for (var i = 0; i < Iterations / 10; i++)
            rawCanvas.DrawText ("Customer 4821", i % Size, 20 + (i * 7) % Size, SKTextAlign.Left, skFont,
                RawPaint (color, SKPaintStyle.Fill, 1, true, SKBlendMode.SrcOver));
    }

    [Benchmark, BenchmarkCategory ("DrawText")]
    public void DrawText_Seam ()
    {
        for (var i = 0; i < Iterations / 10; i++)
            surface.Canvas.DrawText ("Customer 4821", font, color, i % Size, 20 + (i * 7) % Size);
    }

    [Benchmark (Baseline = true), BenchmarkCategory ("DrawBitmap")]
    public void DrawBitmap_Raw ()
    {
        var sk = logo.GetSKBitmap ()!;
        for (var i = 0; i < Iterations / 10; i++)
            rawCanvas.DrawBitmap (sk, i % 300, (i * 5) % 400);
    }

    [Benchmark, BenchmarkCategory ("DrawBitmap")]
    public void DrawBitmap_Seam ()
    {
        for (var i = 0; i < Iterations / 10; i++)
            surface.Canvas.DrawBitmap (logo, i % 300, (i * 5) % 400);
    }

    // A gradient fill as Graphics.FillRectangle (LinearGradientBrush) does it today: CreateFillPaint builds a new
    // SKPaint and shader from the brush per call. The seam builds only the shader, on the per-thread paint.
    [Benchmark (Baseline = true), BenchmarkCategory ("LinearGradient")]
    public void LinearGradient_Raw ()
    {
        for (var i = 0; i < Iterations / 10; i++) {
            using var paint = gradient.CreatePaint ();
            paint.IsAntialias = true;
            paint.BlendMode = SKBlendMode.SrcOver;
            rawCanvas.DrawRect (i % 400, (i * 3) % 450, 100, 40, paint);
        }
    }

    [Benchmark, BenchmarkCategory ("LinearGradient")]
    public void LinearGradient_Seam ()
    {
        for (var i = 0; i < Iterations / 10; i++)
            surface.Canvas.FillLinearGradient (new RectangleF (i % 400, (i * 3) % 450, 100, 40),
                new PointF (0, 0), new PointF (100, 0), Color.SteelBlue, Color.White);
    }

    // Text through RichTextKit, the path Graphics.DrawString takes for a solid brush (font fallback, shaping). RichTextKit
    // is a core dependency until Stage 2 moves it, so the seam side cannot live in Drawing.Common yet; it is modelled by
    // what the seam adds: a call with neutral arguments (Font, Color, Rectangle) that resolves the typeface, size and
    // colour itself before the same RichTextKit call. Raw is a caller that already holds the Skia typeface and colour.
    [Benchmark (Baseline = true), BenchmarkCategory ("RichText")]
    public void RichText_Raw ()
    {
        var typeface = font.GetTypeface ();
        var skColor = SystemColorPalette.ToSKColor (color);
        for (var i = 0; i < Iterations / 10; i++)
            rawRender.DrawText ("Customer 4821 \u00e9t\u00e9 \u65e5\u672c", typeface, 16,
                new System.Drawing.Rectangle (i % 300, (i * 7) % 450, 1 << 20, 1 << 20), System.Drawing.Color.FromArgb (skColor.Alpha, skColor.Red, skColor.Green, skColor.Blue), ContentAlignment.TopLeft);
    }

    [Benchmark, BenchmarkCategory ("RichText")]
    public void RichText_Seam ()
    {
        for (var i = 0; i < Iterations / 10; i++)
            SeamTextBlock (rawRender, "Customer 4821 \u00e9t\u00e9 \u65e5\u672c", font, color,
                new System.Drawing.Rectangle (i % 300, (i * 7) % 450, 1 << 20, 1 << 20));
    }

    [System.Runtime.CompilerServices.MethodImpl (System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void SeamTextBlock (RenderCanvas canvas, string text, Font font, Color color, System.Drawing.Rectangle bounds)
        => canvas.DrawText (text, font.GetTypeface (), (int)Math.Round (font.PixelSize), bounds,
            SystemColorPalette.Resolve (color), ContentAlignment.TopLeft);

    // Neutral enum to SkiaSharp enum: a cast (same layout, pinned by RenderSeamTests) against the switch a
    // differently numbered neutral enum would need. The sum keeps the JIT from discarding the loop.
    [Benchmark (Baseline = true), BenchmarkCategory ("EnumConvert")]
    public int Enum_Cast ()
    {
        var sum = 0;
        for (var i = 0; i < Iterations; i++)
            sum += (int)(SKBlendMode)modes[i % modes.Length];
        return sum;
    }

    [Benchmark, BenchmarkCategory ("EnumConvert")]
    public int Enum_Switch ()
    {
        var sum = 0;
        for (var i = 0; i < Iterations; i++)
            sum += (int)MapBlend (modes[i % modes.Length]);
        return sum;
    }

    private static SKBlendMode MapBlend (RenderBlendMode mode) => mode switch {
        RenderBlendMode.Clear => SKBlendMode.Clear,
        RenderBlendMode.Src => SKBlendMode.Src,
        RenderBlendMode.Dst => SKBlendMode.Dst,
        RenderBlendMode.SrcOver => SKBlendMode.SrcOver,
        RenderBlendMode.DstOver => SKBlendMode.DstOver,
        RenderBlendMode.SrcIn => SKBlendMode.SrcIn,
        RenderBlendMode.DstIn => SKBlendMode.DstIn,
        RenderBlendMode.SrcOut => SKBlendMode.SrcOut,
        RenderBlendMode.DstOut => SKBlendMode.DstOut,
        RenderBlendMode.SrcATop => SKBlendMode.SrcATop,
        RenderBlendMode.DstATop => SKBlendMode.DstATop,
        RenderBlendMode.Xor => SKBlendMode.Xor,
        RenderBlendMode.Plus => SKBlendMode.Plus,
        RenderBlendMode.Modulate => SKBlendMode.Modulate,
        RenderBlendMode.Screen => SKBlendMode.Screen,
        RenderBlendMode.Overlay => SKBlendMode.Overlay,
        RenderBlendMode.Darken => SKBlendMode.Darken,
        RenderBlendMode.Lighten => SKBlendMode.Lighten,
        RenderBlendMode.ColorDodge => SKBlendMode.ColorDodge,
        RenderBlendMode.ColorBurn => SKBlendMode.ColorBurn,
        RenderBlendMode.HardLight => SKBlendMode.HardLight,
        RenderBlendMode.SoftLight => SKBlendMode.SoftLight,
        RenderBlendMode.Difference => SKBlendMode.Difference,
        RenderBlendMode.Exclusion => SKBlendMode.Exclusion,
        RenderBlendMode.Multiply => SKBlendMode.Multiply,
        RenderBlendMode.Hue => SKBlendMode.Hue,
        RenderBlendMode.Saturation => SKBlendMode.Saturation,
        RenderBlendMode.Color => SKBlendMode.Color,
        _ => SKBlendMode.Luminosity,
    };
}

// The same fill from 1 and 8 threads at once, one surface per thread: the per-thread paint is a [ThreadStatic] on
// both sides, so the seam must not add a lock or a shared object that the raw side does not have.
[MemoryDiagnoser]
[GroupBenchmarksBy (BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class RenderSeamConcurrentBenchmarks
{
    private const int Size = 512;
    private const int Iterations = 1000;

    [Params (1, 8)]
    public int Threads { get; set; }

    private readonly Color color = Color.CornflowerBlue;

    private SKBitmap[] rawBitmaps = null!;
    private SKCanvas[] rawCanvases = null!;
    private RenderSurface[] surfaces = null!;

    [ThreadStatic]
    private static SKPaint? t_rawPaint;

    [GlobalSetup]
    public void Setup ()
    {
        rawBitmaps = new SKBitmap[Threads];
        rawCanvases = new SKCanvas[Threads];
        surfaces = new RenderSurface[Threads];
        for (var i = 0; i < Threads; i++) {
            rawBitmaps[i] = new SKBitmap (new SKImageInfo (Size, Size, SKColorType.Bgra8888, SKAlphaType.Premul));
            rawCanvases[i] = new SKCanvas (rawBitmaps[i]);
            surfaces[i] = new RenderSurface (Size, Size);
        }
    }

    [GlobalCleanup]
    public void Cleanup ()
    {
        for (var i = 0; i < Threads; i++) {
            rawCanvases[i].Dispose ();
            rawBitmaps[i].Dispose ();
            surfaces[i].Dispose ();
        }
    }

    // The paint set-up is a method, as Graphics.GetSolidFillPaint and the seam's own Paint are, not written inline in
    // the loop: an inline version is faster than anything in the codebase and would overstate the seam's cost.
    private static SKPaint RawPaint (Color color, SKPaintStyle style, float width, bool antialias, SKBlendMode blend)
    {
        var paint = t_rawPaint ??= new SKPaint ();
        paint.Color = SystemColorPalette.ToSKColor (color);
        paint.Style = style;
        paint.StrokeWidth = width;
        paint.IsAntialias = antialias;
        paint.BlendMode = blend;
        return paint;
    }

    [Benchmark (Baseline = true), BenchmarkCategory ("ConcurrentFill")]
    public void Fill_Raw ()
        => Parallel.For (0, Threads, new ParallelOptions { MaxDegreeOfParallelism = Threads }, t => {
            var canvas = rawCanvases[t];
            for (var i = 0; i < Iterations; i++)
                canvas.DrawRect (i % Size, (i * 2) % Size, 4, 4, RawPaint (color, SKPaintStyle.Fill, 1, false, SKBlendMode.SrcOver));
        });

    [Benchmark, BenchmarkCategory ("ConcurrentFill")]
    public void Fill_Seam ()
        => Parallel.For (0, Threads, new ParallelOptions { MaxDegreeOfParallelism = Threads }, t => {
            var canvas = surfaces[t].Canvas;
            for (var i = 0; i < Iterations; i++)
                canvas.FillRectangle (color, i % Size, (i * 2) % Size, 4, 4);
        });
}

// What a backend would pay to take a finished frame from the seam, at 1x and 2x scale. Today a backend is handed
// a Skia surface and presents it; without Skia in the host's view it needs pixels, in place or copied. RenderFrame
// is a reference (clear plus 200 small fills) so the copy can be read against a frame's own cost.
[MemoryDiagnoser]
public class RenderHandoffBenchmarks
{
    [Params (1, 2)]
    public int Scale { get; set; }

    private RenderSurface surface = null!;
    private byte[] buffer = null!;

    [GlobalSetup]
    public void Setup ()
    {
        surface = new RenderSurface (900 * Scale, 700 * Scale);
        buffer = new byte[surface.RowBytes * surface.Height];
        Draw ();
    }

    [GlobalCleanup]
    public void Cleanup () => surface.Dispose ();

    private void Draw ()
    {
        surface.Canvas.Clear (Color.White);
        for (var i = 0; i < 200; i++)
            surface.Canvas.FillRectangle (Color.SteelBlue, (i * 13) % 800 * Scale, (i * 7) % 600 * Scale, 40 * Scale, 24 * Scale);
    }

    [Benchmark]
    public void RenderFrame () => Draw ();

    // No copy: the address of the pixels, for a host that blits from native memory.
    [Benchmark]
    public IntPtr InPlacePointer () => surface.PixelsPointer;

    // One copy into a buffer the host keeps and reuses.
    [Benchmark]
    public void CopyToReusedBuffer () => surface.CopyPixelsTo (buffer);

    // One copy into a fresh array: what a host that cannot hold a buffer pays, and the allocation with it.
    [Benchmark]
    public byte[] CopyToNewArray ()
    {
        var copy = new byte[surface.RowBytes * surface.Height];
        surface.CopyPixelsTo (copy);
        return copy;
    }
}

// Wrapping a host's framebuffer for one frame, as the Avalonia presenter and window host do today: lock the
// WriteableBitmap, put a Skia surface over its address, draw, let go. Raw is SKSurface.Create over the memory, Seam is
// RenderSurface over the same memory. The frame itself is one small fill, so the wrap is what is measured.
[MemoryDiagnoser]
public class RenderHostFramebufferBenchmarks
{
    [Params (1, 2)]
    public int Scale { get; set; }

    private IntPtr pixels;
    private int width, height, rowBytes;

    [GlobalSetup]
    public void Setup ()
    {
        width = 900 * Scale;
        height = 700 * Scale;
        rowBytes = width * 4;
        pixels = System.Runtime.InteropServices.Marshal.AllocHGlobal (rowBytes * height);
    }

    [GlobalCleanup]
    public void Cleanup () => System.Runtime.InteropServices.Marshal.FreeHGlobal (pixels);

    [Benchmark (Baseline = true)]
    public void Wrap_Raw ()
    {
        var info = new SKImageInfo (width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create (info, pixels, rowBytes);
        using var paint = new SKPaint { Color = SKColors.SteelBlue };
        surface.Canvas.DrawRect (10, 10, 40, 24, paint);
    }

    [Benchmark]
    public void Wrap_Seam ()
    {
        using var surface = new RenderSurface (pixels, width, height, rowBytes);
        surface.Canvas.FillRectangle (Color.SteelBlue, 10, 10, 40, 24);
    }
}
