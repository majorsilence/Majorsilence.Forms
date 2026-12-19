# Skia isolation spike: seam cost

Part of epic #686 (only `Majorsilence.Forms.Drawing.Common` depends on SkiaSharp). Stage 0 asks whether a
Skia-free drawing surface in Drawing.Common costs time or allocations against what the core does today.

**Method.** `RenderCanvas` / `RenderSurface` (internal, `src/Majorsilence.Forms.Drawing.Common/Skia/`) take only BCL and
neutral types and keep the per-thread `SKPaint` inside. `RenderSeamBenchmarks.cs` draws each operation two ways: Raw
(the pooled-paint pattern `Graphics` and `SkiaExtensions` use today, through a paint helper method) and Seam (the same
call through `RenderCanvas`). Linux x64 (Ryzen 5 3600), Release, BenchmarkDotNet default job, machine otherwise idle; .NET 10.0.14 for the first runs, 10.0.16 for the gradient, RichTextKit and framebuffer pairs.

## Seam cost (ratio is Seam / Raw)

| Operation | Raw | Seam | Ratio | Allocated (both) |
|---|---|---|---|---|
| `FillRectangle` x1000 | 344 us | 338 us | 0.98 | 0 B |
| `DrawLine` x1000 | 8.23 ms | 8.28 ms | 1.01 | 0 B |
| `DrawText` x100 | 303 us | 305 us | 1.01 | 16,000 B |
| `DrawBitmap` x100 (200x80) | 901 us | 899 us | 1.00 | 10,400 B |
| `FillRectangle` x1000, 1 thread | 436 us | 430 us | 0.99 | 1.41 KB |
| `FillRectangle` x1000, 8 threads | 667 us | 686 us | 1.03 | about 2.9 KB |
| Enum neutral to Skia: cast vs `switch` | 3.75 us | 3.94 us (switch) | 1.05 | 0 B |
| Linear gradient fill x100 (100x40) | 3.41 ms | 3.43 ms | 1.01 | 25 KB raw, 10.2 KB seam |
| RichTextKit text x100 (Latin, accents, CJK) | 506 us | 512 us | 1.01 | 68.75 KB |

A first version of the concurrent pair wrote the raw side's paint set-up inline in the loop and showed 1.2x. That
raw side was faster than any code in the repository; with the paint set-up in a method, as in `Graphics`, the ratio is 0.99
and 1.03. Run-to-run drift on this machine is a few percent (the 1-thread raw figure moved from 335 to 436 us between
runs), so the 1.03 is within noise.

The gradient pair is `Graphics.FillRectangle (LinearGradientBrush)` as it is today (`CreateFillPaint` builds a new
`SKPaint` and shader per call) against `RenderCanvas.FillLinearGradient`, which builds only the shader, on the
per-thread paint, and takes it off again before returning. Same time, 60% less allocation. The shader itself is still
built per call on both sides; caching it per brush is a separate gain, not a cost of the seam.

The RichTextKit pair is the `Graphics.DrawString` path for a solid brush (font fallback and shaping). RichTextKit is a
core dependency until Stage 2 moves it into Drawing.Common, so the seam side is modelled by what the seam adds: a call
with neutral arguments (`Font`, `Color`, `Rectangle`) that resolves the typeface, size and colour itself, against a
caller already holding the Skia typeface and colour. Text layout dominates; the resolution is lost in it.

## Handoff of a finished frame (900x700 at 1x, 1800x1400 at 2x)

| | 1x | 2x |
|---|---|---|
| Render a reference frame (clear + 200 fills) | 0.19 ms | 0.55 ms |
| Pixel pointer in place | 12 ns | 12 ns |
| Copy into a reused buffer | 0.054 ms | 0.93 ms |
| Copy into a new array | 0.42 ms, 2.5 MB | 3.6 ms, 10 MB |

A seam over the host's own memory, for one frame (lock, wrap, one fill, let go), as the Avalonia presenter and
window host do with `SKSurface.Create` over a `WriteableBitmap` today:

| | 1x | 2x |
|---|---|---|
| `SKSurface.Create` over the framebuffer (today) | 2.64 us, 1,696 B | 2.67 us, 1,696 B |
| `RenderSurface` over the same memory | 1.68 us, 240 B | 1.68 us, 240 B |

The raw side also builds a fresh `SKPaint`, which accounts for some of the difference; either way the wrap is about
1% of a 0.19 ms frame and does not grow with size.

An in-place pointer is free. A reused-buffer copy is a quarter of a frame's render at 1x and larger than the render at 2x,
so a backend should take pixels in place wherever its host can blit from native memory.

## Answers

- **Baseline:** the checked-in `AllocationBaseline.txt` is the Stage 0 allocation baseline; `-- --alloc-gate` on this
  branch (Linux, .NET 10.0.16) checks all 63 gated benchmarks against it and passes, so the spike changes no
  existing allocation.

- **Concrete call into Drawing.Common at parity?** Yes: 0.98 to 1.03 on every pair (fills, lines, plain text, bitmaps,
  gradients, RichTextKit text), zero extra allocation, single and 8 threads. The gradient seam allocates less than
  today's path.
- **Neutral enums without per-call cost?** Yes, as a cast, provided the layouts match. `RenderSeamTests` pins the layout
  of `RenderPaintStyle`, `RenderClipOp`, `RenderBlendMode` and `RenderTileMode` against Skia's and fails when either
  side reorders.
- **Per-thread paint survives?** Yes; `SharedPaint_DoesNotLeakStateBetweenCalls` fails when style, antialiasing, blend
  mode or the gradient's shader is not reset (both checked by mutation: removing the shader reset fails it).
- **Backend pixel handoff at 1x and 2x?** Free in place. `RenderSurface (IntPtr, width, height, rowBytes)` draws
  straight into memory the host owns (`HostMemory_IsDrawnInPlace`, padded stride included), which is what Avalonia's
  `WriteableBitmap`, Wpf's back buffer and a Cairo image surface hand out. A copy costs a quarter of a frame at 1x and
  more than the frame at 2x, so no backend should copy where it can hand over memory.
- **Avalonia / Uno shared-Skia coupling?**
  - Avalonia desktop (`MajorsilenceFormsPresenter`, `MajorsilenceFormsWindowHost`) already draws into a locked
    `WriteableBitmap` and only uses Skia to put a surface over its address. It needs no shared Skia at all: it can take
    `RenderSurface` over the same address, measured above at no cost.
  - Avalonia single view (mobile, browser: `MajorsilenceFormsSingleViewHost`) records an `SKPicture` and plays it into
    Avalonia's own canvas through `ISkiaSharpApiLeaseFeature`. That is real coupling: the picture must come from the
    same SkiaSharp Avalonia.Skia loads. Avalonia.Skia 12.1.1 pins SkiaSharp 3.119.4, the version we pin, so today it
    works; a bump on either side must move together. Options: keep this host as a documented exception (the picture
    stays a Skia type inside the Avalonia backend, which keeps its SkiaSharp reference), or raster into a
    `WriteableBitmap` like the desktop hosts and pay a full-frame upload per frame on the GPU path. Recommended: the
    documented exception, because the single-view targets are the ones least able to afford the upload.
  - Uno draws in `SKXamlCanvas.PaintSurface` (SkiaSharp.Views.Uno.WinUI 3.119.4; Uno 6.5.237's Skia runtime pins the
    same 3.119.4). The canvas it hands over is Skia's, so the options are the epic's: move the `SKXamlCanvas` host to
    `Majorsilence.Forms.Skia` (same version coupling as Avalonia single view), or a `WriteableBitmap` presenter fed by
    `RenderSurface` (one copy per frame: 0.054 ms at 1x, 0.93 ms at 2x from the table above). Recommended:
    `Forms.Skia`, for the same reason, with the writeable-bitmap presenter as the fallback if version skew bites.
- **AOT?** The seam passes Drawing.Common's trim and AOT analyzers (`IsAotCompatible`, net8.0 and net10.0) with no
  warnings, and `tests/Majorsilence.Forms.AotSmoke` now drives it in a real NativeAOT image (host memory, a solid fill,
  a gradient and text, checked pixel by pixel): published with no IL warnings and exits 0. That needed
  `InternalsVisibleTo` for the smoke project, which should go when the seam becomes the real path in Stage 3.
- **Target frameworks:** builds with no warnings on net8.0, net10.0 and netstandard2.0. net11.0 is not built here: this
  machine has only the .NET 10 SDK, and the row is behind `EnableNet11Target`, which CI turns on with the 11 SDK.
- **`SK*` families with no neutral form?** Outside Drawing.Common there are about 2,300 uses of 61 `SK*` types. They
  fall into four groups:

  | Group | Types (uses outside Drawing.Common) | Neutral form |
  |---|---|---|
  | Values with a BCL twin | `SKColor`/`SKColors` (857), `SKRect`/`SKRectI` (206), `SKPoint` (44), `SKSize`/`SKSizeI` (26), `SKMatrix` (11) | `Color`, `RectangleF`/`Rectangle`, `PointF`, `SizeF`, `Matrix3x2`. `SKMatrix` has perspective terms `Matrix3x2` lacks; the one place that reads them (`SkiaExtensions`, line 458) only checks they are identity. |
  | Enums | `SKPaintStyle`, `SKClipOperation`, `SKBlendMode`, `SKShaderTileMode`, `SKAlphaType`, `SKColorType`, `SKFontStyle*`, `SKTextAlign`, `SKPathFillType`, `SKStrokeCap/Join`, `SKFilterMode`, `SKMipmapMode`, `SKFontEdging`, `SKFontHinting`, `SKEncodedImageFormat`, `SKBlurStyle` (about 260) | Layout-matched neutral enums cast for free (Stage 1). |
  | Resources Drawing.Common already wraps | `SKBitmap`/`SKImage`/`SKPixmap` (283), `SKTypeface`/`SKFont`/`SKFontStyle` (178), `SKPath` (40), `SKShader` (21), `SKRegion` (1) | `Bitmap`, `Font`, `GraphicsPath`, the `Brush` family, `Region`. |
  | No neutral form today | `SKCanvas` (104), `SKPaint` (122), `SKSurface` (19), `SKImageInfo` (41), `SKSamplingOptions`/`SKCubicResampler` (15), `SKPicture`/`SKPictureRecorder` (16), `SKColorFilter` (6), `SKMaskFilter` (5), `SKPathEffect` (4), `SKRoundRect` (6), `SKFontManager` (5), `SKTextBlob` (1), `SKDocument`/`SKSvgCanvas` (3) | Canvas, paint, surface and image info become `RenderCanvas`/`RenderSurface` (this spike). Sampling, colour filters, mask filters (blur), path effects (dashes) and round rects become `RenderCanvas` parameters or small neutral records. Pictures are used by printing and the Avalonia single-view host: printing can record through the seam; the host is the exception above. `SKFontManager` and `SKTextBlob` are font enumeration and measurement, which move with the text code in Stage 2. `SKDocument`/`SKSvgCanvas` (PDF and SVG export) stay behind Drawing.Common. |
  | Public API | `SKControl`, `SKGLControl`, `SKPaintSurfaceEventArgs`, `SKPaintGLSurfaceEventArgs` (30), `SKXamlCanvas` (14, Uno backend) | Move to `Majorsilence.Forms.Skia` (Stage 4); `SKXamlCanvas` as under Uno above. |

  Nothing found needs a Skia type in the core's own signatures once the groups above have their neutral forms.

## The seam inside `Graphics`

`Graphics.FillRectangle` with a `SolidBrush` and `Graphics.DrawLine` with a plain pen (`IsPooledPen`: solid, miter
join, flat caps, solid colour) now draw through `RenderCanvas`, which every `Graphics` over a canvas holds. To carry
them, `RenderCanvas.DrawLine` gained the blend mode and miter limit, and the line-as-rectangle shortcut for horizontal
and vertical lines without antialiasing (`TryLineAsRect` moved into `RenderCanvas`; `SkiaExtensions.TryLineAsRect`
forwards to it). Shader brushes and dashed, capped or brush pens still build their own paint in `Graphics`.

**One paint per thread was 10% too slow; two are not.** With the single shared paint, which set style, width and
miter on every call, `TableBorders` (2,000 grid lines, all of them the shortcut) read 2.45 and 2.38 ms against
2.15 and 2.19 ms on `main` in runs alternated between the two trees, and `FillRectangle` 2 to 4% slower.
Every `SKPaint` setter is a native call, and a grid line is only a few of them plus one `DrawRect`. `RenderCanvas`
now keeps a fill paint and a stroke paint per thread, each with its style set once when it is made: a fill sets
colour, antialiasing and blend mode, a stroke adds width and miter. Alternated against `main` on the same machine
(Linux x64, Ryzen 5 3600, .NET 10, default job):

| Benchmark | `main` | Spike |
|---|---:|---:|
| `DrawingBenchmarks.FillRectangle` | 363 / 350 µs | 344 / 353 µs |
| `DrawingBenchmarks.DrawLine` | 8.55 / 8.56 ms | 8.42 / 8.44 ms |
| `GraphicsAllocationBenchmarks.TableBorders` | 2.16 / 2.04 ms | 2.10 / 1.69 ms |
| `GraphicsAllocationBenchmarks.GradientFill` (not moved) | 10.82 / 10.48 ms | 10.54 / 10.63 ms |
| `DataGridViewScrollBenchmarks` (single run each) | 3.77 ms ± 0.53 | 3.62 ms ± 0.42 |
| `ChartPaintBenchmarks.Repaint` (single run each) | 3.61 ms | 3.64 ms |

**Allocation: one `RenderCanvas` per paint, not per `Graphics`.** `RenderCanvas` stays a class: it is the type
Stage 3 will move `Graphics`' painting state into (clip depth, baseline matrix), which a struct's copies would split
silently, and only a class can be invalidated in one place when its canvas goes away. A class is an allocation, so it
is made once per paint canvas and shared: `PaintEventArgs.Render` creates it on first use, and every `Graphics` built
during that paint draws through it -- `e.Graphics`, the one rebuilt for a `DeviceSpace`/`LogicalSpace` scope, a
`PaintEventArgs` built from a `Graphics`, and the `Graphics` a DataGridView builds for each row pre-paint, row
post-paint and cell event. `RenderCanvas` holds no state of its own (its paints are per thread), so sharing is safe.
`RenderSeamSharingTests` checks each of those sites (each fails when its site makes its own).

`-- --alloc-gate` passes against `AllocationBaseline.txt`. Against a baseline written from `main` on the same machine,
every gated benchmark is within a few bytes, the same as the drift in benchmarks this change does not touch.
`ChartPaintBenchmarks.Repaint` reads 40,525 B on `main` and 40,542 B here: the one `RenderCanvas` (about 24 B) its
single paint still makes, within the gate's 64 B tolerance. (Before the sharing, with one per `Graphics`, it was
40,558 B.)

**Stage 3: no allocation per paint at all.** The paint canvas itself is new every paint: `BufferCanvas.Open`
(`Control.cs`, `FormHost.cs`, `MdiChildWindow.cs`) makes an `SKCanvas` (or an `SKSurface`, for subpixel text) over the
control's back buffer each time, and the `RenderCanvas` follows it. Keeping one canvas, and its `RenderCanvas`, per back
buffer -- made with the buffer, reset to its saved state at the start of each paint, remade on resize -- removes both
objects from every paint, which `main` allocates today too. That touches the paint pipeline, so it belongs with
Stage 3's `Control`/`PaintEventArgs`/`BufferCanvas` sub-PR, under that stage's benchmarks.

**Tests.** `RenderSeamTests` adds: no paint state leaks into a stroke (blend, antialiasing, width, miter left by
earlier calls), the shortcut gives Skia's own stroke byte for byte (widths 1 to 3, horizontal and vertical, a
half-pixel position), the blend mode reaches both the shortcut and the stroke, and a stroke is aliased or antialiased as asked.
Checked by mutation: removing the blend-mode, antialiasing or stroke-width assignment from either paint turns a test
red. The main suite gives the same result as `main` in the Debug, Release, `MF_HEADLESS_SCALE=2` and
`MF_FORCE_CUSTOM_CHROME=1` shapes (on this machine, the same 7 failures in each, all in font-dependent sizing, none in
drawing), and the AOT smoke still publishes with no IL warnings and draws through the seam. Not run here: the net11.0
shape (no .NET 11 SDK on this machine) and the Windows-only suites.

**Tooling.** BenchmarkDotNet's out-of-process toolchain refuses to run from a checkout that holds another copy of
`Majorsilence.Forms.Benchmarks.csproj` below it (a `.claude/worktrees/` folder, for one): "Found more than one
matching project file". Run from a clean worktree; `--alloc-gate` runs in process and is not affected.

## Recommendation

Go. Every measured call through the seam is within run-to-run noise of today's code, with equal or less allocation,
on one thread and eight; the frame handoff is free for every backend that owns its framebuffer; and the seam works in a
NativeAOT image. The two hosts that share Skia with their platform (Avalonia single view, Uno) are a version-coupling
decision rather than a performance one, and the numbers above give the cost of the alternative.

## Not measured here

- The seam inside the renderers and the rest of `Graphics` (rectangles, ellipses, the internal `SKColor` helpers,
  text). Solid fills and plain-pen lines are measured above; the rest is Stage 3's own gate: benchmarks and
  `--alloc-gate` re-run against the Stage 0 baseline on each sub-PR.
- The Avalonia single-view and Uno hosts running on the seam (both need their platform heads; the cost of their
  fallback is the copy measured above).
- net11.0, for want of the SDK on this machine.
