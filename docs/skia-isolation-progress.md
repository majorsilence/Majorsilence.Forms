# Skia isolation (#686): progress and decisions

The running log for the epic's stages after the Stage 0 spike (`docs/skia-isolation-spike.md`). Each
stage records what it changed, how it was checked, and any decision taken without review, so the
reviewer can find and overturn them.

## Stage 0b: guardrails

`tests/Majorsilence.Forms.Tests/SkiaIsolationGuardrailTests.cs` checks two lists in
`tests/Majorsilence.Forms.Tests/`:

- `SkiaPackageAllowlist.txt`: every project file that references a Skia-family package directly
  (anything with `skia`, `harfbuzz` or `richtextkit` in its id). A project that gains one fails.
- `SkiaUsageInventory.txt`: the `SK*` types each project's source names, comments excluded. Drawing.Common
  and its test project are left out: Skia is meant to live there.

Both fail on an added entry and on a stale one, so the lists can only shrink, and each removal has to be
written down. Regenerate with `MAJORSILENCE_WRITE_SKIA_BASELINE=1`. Allowlist entries can carry a
`-- reason` note for a documented exception; regeneration keeps it.

Decisions:

- **Source, not assemblies.** The scan reads project files and `.cs`/`.vb` source rather than built
  assemblies, so every CI leg gives the same answer: Windows-only projects are empty placeholders on
  Linux, and the mobile heads are not built there.
- **Every project file in the repo**, not only those in the `.slnx`, so samples and spikes outside the
  solution (`samples/UnoCanvasFocusRepro`, `spikes/media/*`) are counted too. Build output, `generated/`
  (CompatSync copies) and `.claude/` worktrees are skipped.
- **Direct references only** in the allowlist. Once Drawing.Common is the only project that references
  SkiaSharp, every project that references Drawing.Common still receives SkiaSharp as a transitive
  dependency, which is intended. Coupling through that transitive reference shows up in the inventory
  instead.
- **Types, not counts.** The inventory records which types a project uses, not how many files use
  them, so ordinary feature work that reuses a type it already uses doesn't churn the file.

Starting point: 30 package references in 15 project files, and 304 project–type pairs (225 once
Drawing.Common and its tests are left out).

## Stage 1: Skia-free vocabulary in Drawing.Common

In `src/Majorsilence.Forms.Drawing.Common/Skia/`:

- `RenderEnums.cs` gains `RenderStrokeCap`, `RenderStrokeJoin`, `RenderFillRule`, `RenderPixelFormat`,
  `RenderAlphaType`, `RenderImageFormat`, `RenderTextAlign`, `RenderFontWeight`/`Slant`/`Width`,
  `RenderFontEdging`, `RenderFontHinting`, `RenderBlurStyle`, `RenderFilterMode` and `RenderMipmapMode`,
  next to the spike's paint style, clip operation, blend mode and tile mode.
- `RenderSampling` replaces `SKSamplingOptions`: a filter and mipmap pair, or one of the two cubic
  resamplers the library uses (Mitchell, Catmull-Rom).
- `RenderConvert` is the only place the two vocabularies meet: `ToSkia ()` / `ToRender ()` for every
  enum, and conversions between `Color`, `RectangleF`, `Rectangle`, `PointF`, `SizeF`, `Matrix3x2` and
  their Skia twins.

`RenderVocabularyTests` pins every enum's numbers against Skia's (checked by changing two of them: three
tests failed), the sampling presets, and the value round trips.

Decisions:

- **Internal, with `InternalsVisibleTo`.** The vocabulary is internal, like the spike's. The core and the
  in-repo backends reach it the way the core already reaches `GetSKBitmap` and friends. Whether any of it
  becomes public is a Stage 4 question; nothing in Stages 1 to 3 needs it public.
- **Subset enums for the big Skia enums.** `RenderPixelFormat` and `RenderImageFormat` name only the formats
  the repo uses (8 of Skia's 25 colour types, 7 of its 14 image formats), with Skia's numbers. Skia values
  outside the subset still round-trip, because the number is carried, not mapped.
- **Only two cubic resamplers.** `RenderSampling` names Mitchell and Catmull-Rom rather than carrying B and
  C coefficients, because those are the only cubics the repo uses.
- **The inventory leaves out Drawing.Common and its tests.** That is where Skia is meant to live, so
  listing their types would only churn the file. The inventory now has 225 lines.

## Stage 2: the leaf Skia helpers move to Drawing.Common

What moved, all into `src/Majorsilence.Forms.Drawing.Common/Skia/` (namespace
`Majorsilence.Forms.Drawing.Rendering`, internal):

| From the core | To Drawing.Common | What the core keeps |
|---|---|---|
| The paint pools, dash and blur effects, round rects, shadows, outline ring, disabled-image filter, focus rectangle in `SkiaExtensions` | `SkiaPrimitives` (plus `RenderCornerRadii`, `RenderShadow`) | The public `SkiaExtensions` signatures, forwarding; turning a `ControlStyle` into radii, shadows and colours |
| Shader construction in `ControlGradient` (linear, radial, conic) and `ThemeCssGradient.Render` | `SkiaShaders`, `SkiaPrimitives.ShaderBitmap` | The CSS gradient geometry (angles, sizes, stop fix-up) |
| `GdiTextLayout`, `CachingFontMapper`, `CachingCharacterMatcher` | `Skia/Text/` | Nothing. `SystemFonts.SetDefaultFont` now sets `GdiTextLayout.Applies`, which used to read `SystemFonts` itself. |
| `TextMeasurer`'s layout engine (block and size caches, `LayOut`, synthetic-bold spacing, emoji runs), `TextBlockAppender`, `GenerationCache` | `TextLayoutEngine`, `TextBlockAppender`, `GenerationCache` | `TextMeasurer`'s public API and internal names, forwarding |
| Painting text blocks (centring on GDI's grid, selection options, repainting selected text) in `SkiaTextExtensions` | `TextPainter` | The public `SkiaTextExtensions` signatures and the `Control`-based overloads |

Drawing.Common (and its generated Compat copy) now references `Topten.RichTextKit`. The core still does
too, because its public API (`TextMeasurer.HitTest`, `DrawTextBlock`) and `TextBox` use RichTextKit types
until Stage 4.

In the core: 1,738 → 1,597 uses of `SK*` types, and 11 → 7 files that use RichTextKit. The
inventory loses `SKMaskFilter` and `SKBlurStyle`; the allowlist gains `Topten.RichTextKit` for
Drawing.Common and Compat.Drawing.

Decisions:

- **Bodies moved verbatim.** Every moved method keeps its pooled paint, its comments and its exact Skia
  calls, so the pixels cannot change. No new tests: the main suite's pixel tests (borders, shadows,
  gradients, GDI-grid text, selection repainting) already cover these paths.
- **`SkiaGraphics` stays put until Stage 4.** It is a public type whose contract is "a GDI+-style surface
  over an `SKCanvas`", so it belongs with the public Skia API in `Majorsilence.Forms.Skia`, not in
  Drawing.Common. Moving its insides first would only add a layer.
- **What "leaf helper" means here:** code that calls Skia's factories and draw calls. The core still
  carries Skia values (`SKColor`, `SKRect`, `SKTypeface`) through these helpers' signatures. Changing
  those values is Stages 3 and 4.

## Stage 3: `Graphics` and the paint pipeline on Drawing.Common

### Step 1: back buffers that keep their canvas (`RenderBuffer`)

`RenderBuffer` (Drawing.Common) replaces the `SKBitmap` back buffers of `Control`, `FormHost` and
`MdiChildWindow`, and the per-paint `BufferCanvas.Open`. It keeps one canvas, and one `RenderCanvas`
over it, for its whole life. Each paint saves that canvas and restores it to the same count, so it starts
with an identity matrix and no clip, exactly as a new canvas did. This is option 2 from the spike report
("Stage 3: no allocation per paint at all"): a repaint now makes no canvas and no `RenderCanvas`.
`PaintEventArgs` takes the buffer's `RenderCanvas`, so every `Graphics` in a paint uses the buffer's own.

The subpixel-text surface (opaque buffers on Windows in a ported app) is kept the same way, made the
first time it is needed. `BufferCanvas` is left with only the rule for when a paint uses subpixel text.

Tests: `RenderBufferTests` checks three things. A paint that translates and clips without restoring
doesn't affect the next paint (with both kinds of canvas). Paints reuse one `RenderCanvas`. Both kinds of
canvas draw into the same pixels. Removing the restore fails two of the tests. The main suite has no new
failures, and the allocation gate passes.

Decision: **`GetBackBuffer ()` stays, test-only, returning the `SKBitmap`.** About 40 tests read a
control's pixels through it by reflection. The core itself uses `GetRenderBuffer ()`. The shim goes in
Stage 4, when the tests read `RenderBuffer` instead.

### Step 2: `Graphics` draws through `RenderCanvas`

Every Skia call in `Graphics`' drawing members has moved to `RenderCanvas`, split by topic:

| File | What it holds |
|---|---|
| `RenderCanvas.Shapes.cs` | Brush and pen shapes: rectangles, lines, ellipses, rounded rectangles, arcs, pies, Beziers, curves, polygons, paths and regions. Also the fill and stroke paint pools that used to be private to `Graphics` (`FillPaint`, `StrokePaint`, `IsPooledPen`). |
| `RenderCanvas.State.cs` | Save and restore, rotate, concat, the world transform measured against a baseline, transforming points, clip bounds, and clipping to a path or region. |
| `RenderCanvas.Images.cs` | Image draws: sampling, the shared-pixels shortcut on `FromImage` surfaces, `ImageAttributes` (colour filter, pixel adjustments, wrap modes) and the parallelogram overloads. |
| `RenderCanvas.Text.cs` | Text drawn to a box (with font fallback), runs drawn in a shader brush, mnemonic underlines, and the focus rectangle's dots. |

`Graphics` now passes its state as small value types: `RenderPaintOptions` (antialiasing, blend,
rendering origin), `RenderImageOptions` (adds sampling and the `FromImage` target) and `RenderGlyphs` (the
`TextRenderingHint`). It keeps its world-transform baseline as a `Matrix3x2`. The text-box draw that
`SkiaTextExtensions.DrawText` and `Graphics` share is now `TextPainter.DrawBox`.

`Graphics.cs` names an `SK*` type 68 times, down from 218. What is left is the public Skia surface
(`FromCanvas`, `MeasureString (SKTypeface)`, `DrawString (SKTypeface, SKColor)`) and the internal
`SKBitmap`/`SKColor` helpers the renderers call. Both flip in Stage 4. In the whole core: 1,571 → 1,426
`SK*` uses, and 7 → 6 files that use RichTextKit.

Checks:

- The main suite shows only the 7 known failures, and Drawing.Common's 600 tests pass.
- Mutation check: making `FillPath` ignore the fill mode, and image draws ignore the sampling, failed 9
  existing tests: `FillPath_honors_the_paths_fill_mode`, 4 `A_filtering_mode_blends_between_source_pixels`
  cases and 4 `DrawImageSharedPixels` cases. The moved code is covered.
- The allocation gate passes (63 benchmarks).

Decisions:

- **The world transform is composed in Skia's arithmetic** (`TryGetTransformSince`, `SetTransformSince`),
  not with `Matrix3x2.Invert` and `*`. A float `Matrix3x2` inverse can differ from Skia's in the last bit,
  and `Graphics.Transform` must read back the same values it always did. Converting between `Matrix3x2`
  and `SKMatrix` is an exact copy of six floats.
- **Icons still draw with no paint.** They never honoured the blend or antialiasing, and
  `DrawIconBitmap` keeps that.
- **`Graphics.DrawImage (image, x, y)` draws at the bitmap's pixel size** (`DrawImageAt`), not at
  `Image.Size`, as it did before.

### Step 3: `Graphics` is built on a `RenderCanvas`, and printing moves to the seam

`Graphics` now holds only a `RenderCanvas`. Its constructors take one, and the `SKCanvas` is read
through `RenderCanvas.SkiaCanvas` by the few members that still name Skia until Stage 4. `RenderCanvas`
can own its canvas (`ForImage`, used by `Graphics.FromImage`), and disposing it disposes that canvas.

Printing no longer touches Skia in the core:

- `RenderDocument` (a PDF written page by page), `RenderRecorder` and `RenderPicture` (recorded pages)
  replace `SKDocument`, `SKPictureRecorder` and `SKPicture` in `PrintDocument` and `WinSpool`.
- `WinSpool`'s band raster is a `RenderBuffer` in `Bgra8888`. `RenderBuffer` gained a constructor that
  takes a `RenderPixelFormat`, and a `PixelBytes` span.
- `PrintPageEventArgs` has an internal constructor over the page's `RenderCanvas`. The public one that
  takes a `SkiaGraphics` stays until Stage 4 moves `SkiaGraphics` out.

Checks: the main suite shows only the 7 known failures. Removing the `OriginAtMargins` translate fails
`OriginAtMargins_moves_the_page_origin_to_the_margin_corner`. Skipping the recorded page's playback into
the PDF fails nothing on Linux: that path (`PrintToPdf` with `pageOut`) runs only when spooling to a
Windows printer. `WindowsPrintJobTests` covers it there, behind `MAJORSILENCE_PRINT_TO_PDF_PRINTER=1`.

## Stage 4: the public break

### Step 1: `Majorsilence.Forms.Skia`

A new package, `src/Majorsilence.Forms.Skia`, holds the SkiaSharp-facing API that has no Skia-free
equivalent: `SKControl`, `SKGLControl` and their event args, `SkiaGraphics`, `Graphics.FromCanvas`, the
`SKTypeface`/`SKColor` overloads of `Graphics`, and `PrintPageEventArgs.SkiaGraphics`. The types keep
their names and namespaces. The members that used to be on `Graphics` and `PrintPageEventArgs` are C# 14
extension members, so a call reads the same on C# 14. `docs/skia-isolation-migration.md` lists the
changes for applications.

Other changes in this step:

- **Registration.** The package is in the solution and in `crossPlatformProjects` in `build/build.cs`.
  `Majorsilence.Forms.Telerik` references it (its print exports draw through `SkiaGraphics`). The core
  and Drawing.Common have `InternalsVisibleTo` entries for it.
- **Compat build.** `Majorsilence.Forms.WinFormsShims.Compat.Skia` is its generated copy: a `skia` entry
  in `compat-rules.json` and a `ProjectDriftTests` pair.
- **Migrator.** It adds `Majorsilence.Forms.Skia`, or the Compat one under `--shims`, to a project whose
  source mentions `SkiaSharp`. `SkiaPackageTests` covers it, and disabling the rule fails 2 of its 3 tests.
- **`PrintPageEventArgs`.** Its public constructor is upstream's
  `(Graphics, Rectangle, Rectangle, PageSettings)`, in place of the one that took a `SkiaGraphics`.
- **Stored-only gate.** `StoredOnlyPropertyBaselineTests` now scans the new assembly too.
  `SkiaGraphics.DpiY` is new in its baseline, with a note: `PrintPageEventArgs` read it, and the print
  page now takes its DPI from `Graphics`.

Checks: the solution builds in Release (including netstandard2.0, where the extension members compile
too). The main suite shows only the 7 known failures, and the Compat suite passes. `ApiDiff --check`
reports no new gaps: the moved members are not upstream's, and `PrintPageEventArgs`' constructor now is.

Decisions:

- **Extension members, not a source break.** C# 14 extension members let `Graphics.FromCanvas` and
  `e.SkiaGraphics` keep compiling unchanged once the package is referenced. The static classes are
  public, so older language versions can still call them.
- **`SKControl` keeps the `SkiaSharp.Views.Desktop` namespace.** That is what code written against
  SkiaSharp.Views uses, and the migrator now adds the package such code needs.
- **The Compat build gets its own copy** rather than going without `SKControl`. A Compat application
  cannot reference `Majorsilence.Forms.Skia`, because that would bring in a second `Control`.

### Step 2: theme colours become `Color`, the rest goes internal

The core's public Skia surface shrank from 135 members to 4 (`SkiaPublicSurfaceMatchesTheBaseline`). The 4
left are the backend contracts `IImageClipboardBackend` and `IWindowBackend.SetCustomCursor`, which take
`SKBitmap`. They move with the backends in Stage 5. `docs/skia-isolation-migration.md` lists every change
for applications.

- **A new guardrail.** `SkiaPublicSurface.txt` is generated by reflection over the built core. It lists
  every public or protected member whose signature names a SkiaSharp, HarfBuzzSharp or RichTextKit type,
  including inside generics, arrays and by-refs. Like the other two lists, it may only shrink.
- **Colours.** Theme, scope and style colours change type in place and keep their names. Their storage
  stays `SKColor`, and painting reads an internal twin (`Theme.AccentColorSK`,
  `ControlStyle.BackgroundColorSK`, …). Rendering therefore did not change: no value passes through
  `System.Drawing.Color` on the way to a paint. The twins go when Stage 5 moves the painting code onto
  `RenderCanvas`.
- **How the edit was made.** A compiler-driven script read each conversion error and either pointed the
  read at the twin or added a conversion where no twin applies. It also handled a local inferred as
  `Color`, a ternary that mixes the two types, and an overload that stopped resolving. Then it rebuilt
  until clean. About 1,100 reads changed, in the core, Telerik, the backends, the tests and the
  benchmarks.
- **Everything else became internal under the same name.** The core's own code did not change. A
  public C# 14 extension member of the same name in `Majorsilence.Forms.Skia`
  (`PaintEventArgsSkiaExtensions`, `DrawTreeNodeEventArgsSkiaExtensions`, `StyleSkiaExtensions`) brings
  the Skia-shaped ones back for applications. An assembly that also sees the internals binds the
  instance member first, so the two never compete. The conversion methods are ordinary extension
  methods, which would compete, so they live in their own namespace (`Majorsilence.Forms.Skia`).
- **Internals access.** `Majorsilence.Forms.Theming.Avalonia` and `Majorsilence.Forms.Theming.WinForms`
  gained `InternalsVisibleTo`, as the backends have. Both read the theme's typeface, and Theming.WinForms
  renders gradient layers through `ThemeCssGradient.Render`. `Majorsilence.Forms.Media` references
  `Majorsilence.Forms.Skia` instead, because `VideoView` blits `SKBitmap` frames.
- **Samples.** Outlaw, ThemeStudio, ControlGallery, Explorer, PointOfSale and WinFormsCompatDemo now use
  `Color`. The owner-draw code in Outlaw, ThemeStudio and ControlGallery's FormPaint demo now goes through
  `Graphics` and `TextRenderer` instead of the core's internal `SKCanvas` helpers. PointOfSale and
  ThemeStudio reference `Majorsilence.Forms.Skia` for a bold or monospace typeface on a style (below).
- **A regression the gates caught.** `MeasureItemEventArgs.Graphics` was an `SKCanvas`, which ApiDiff
  counted as present. Making it internal opened a gap, so it is now upstream's `Graphics`, with upstream's
  constructors. The test `A_MeasureItem_handler_measures_with_Graphics` does not compile without it.
- **A second regression, caught by Theming.Avalonia's tests.** `AvaloniaThemeApplier` published the
  theme tokens by reflecting over `Theme` and switching on `SKColor`. Once the properties became `Color`,
  the switch matched nothing and no colour resource was published. The tests found it, which no compile
  check could have. A search found no other reflective `SKColor` switch.

Checks: the solution builds in Release. The Windows-only projects compile on Linux with
`-p:OS=Windows_NT -p:EnableWindowsTargeting=true`: Theming.WinForms and its tests, the WinForms and WPF
backends, WindowsFormsInterop, WindowsUIAutomation and its tests, and the two WinForms samples. That is a
compile check only; their tests need Windows. The suites pass except for failures that also happen at
the previous commit on this machine:

- the main suite's 7;
- two Charting tests that count exact-colour pixels in small text (`axis` and KPI `title`).

That second pair was checked in a worktree at the previous commit. ApiDiff reports no new gaps. The allocation gate
passes (63 benchmarks against the Stage 0 baseline). It is the first run since Stage 3 step 2, so it also
covers Stage 3 step 3 and Stage 4 step 1.

Open items:

- **No Skia-free way to set one style's typeface or weight in code.** `ControlStyle.Font` was an
  `SKTypeface`, and there is no neutral replacement yet. A CSS rule can do it. A
  `Majorsilence.Forms.Drawing.Font`-typed member would need the internal `Font` (typeface) renamed
  first, and it has to agree with `FontSize`, which is a separate pixel size.
- `TextSpanStyle`, `TextSelection` and `ControlBoxShadow` store `Color` now, so painting them converts
  with `ToSKColor ()` on each paint. That allocates nothing, and the allocation gate covers it.

### Step 3: the core's colours are `Color` inside too

Step 2 changed the public colour members to `Color` but kept `SKColor` storage behind internal `…SK` twins.
This step removes the twins, so the core holds every colour as `System.Drawing.Color`. `SKColor` now appears
only where a value is handed to a raw SkiaSharp call. Skia references in the core fell from 1,432 to 799.

- **What is stored.** Theme, scope and style colours hold the *paint colour*: `ToPaintColor ()` runs the
  value through `SystemColorPalette.Resolve` and drops the name, which is the ARGB the `SKColor` storage held.
  Values read back are therefore unchanged, and channel arithmetic never sees a system colour's BCL value.
  `ControlStyle.BackgroundColor` and `ForegroundColor` still return the `Color` that was assigned. Their
  resolved twins stay internal as `BackgroundPaintColor` and `ForegroundPaintColor`. Every other twin
  (`Theme.AccentColorSK`, `ControlStyle.GetBackgroundColorSK ()`, `Border.ColorSK`, …) merged into its
  public member, which already returned the resolved value.
- **How the edit was made.**
  - Every `SKColor` in a type position in the core was swapped for `Color` in one pass, along with the
    literals.
  - The compiler then flagged the boundaries, which a script fixed: a Skia call gets `.ToSKColor ()`, a
    value from Skia gets `.ToDrawingColor ()`, a `.ToSKColor ()` whose target became `Color` turns into
    `.ToPaintColor ()`, channel names change (`Red` to `R`), and `(uint) color` becomes `ToArgb ()`.
  - About 60 sites, mostly mixed ternaries, were fixed by hand.
  - Telerik's overrides and local colours got the same treatment. The tests now compare in `SKColor`
    space, converting the `Color` side, so they compare exactly what they compared before.
- **A value trap, caught by `ThemeCssTests.Tokens_SetThemeProperties`.** SkiaSharp's `SKColors.Transparent`
  is `#00FFFFFF`, transparent *white*, not `#00000000`. The first mapping used `Color.FromArgb (0)` and
  changed the CSS `transparent` token and 16 other sites. Painting would only differ where the colour is
  blended or interpolated, but that is a behaviour change, so every such site now uses
  `Color.FromArgb (0, 255, 255, 255)`. Step 2's sample ports had the same slip in two ControlGallery
  panels, which are fixed here.
- **Allocations.** Converting a gradient's stops for an `SKShader` needs an `SKColor[]`. Where the code
  already built its array on every paint, it now builds the `SKColor[]` instead (GradientStyle, two
  ToolStrip looks). Static stop arrays in Telerik are converted once. Only `MenuUpstreamLook.FillGradient`,
  which takes `params Color[]`, allocates a second array per call; it goes when gradients move onto
  `RenderCanvas.FillLinearGradient`.
- A test from step 2 (`SkiaSurfaceExtensionsTests`) was missing `[Collection ("Headless")]`. It was only
  ever run on its own, so the convention test caught it in the full run. It is fixed here.

Checks: the solution builds in Release, and the Windows-only projects compile with
`-p:OS=Windows_NT -p:EnableWindowsTargeting=true`. The main suite shows only its 7 known failures, and the
other suites pass apart from the 2 known Charting failures. ApiDiff reports no new gaps. The Skia inventory
was regenerated. The allocation gate passes (63 benchmarks against the Stage 0 baseline).

### Step 4: the core's canvas helpers draw on `RenderCanvas`

The core's drawing helpers (`SkiaExtensions` and `SkiaTextExtensions`: `FillRectangle`, `DrawLine`, `DrawText`,
`DrawBackground`, `DrawBorder`, …) now extend `RenderCanvas`, not `SKCanvas`, and their roughly 450 callers
in the core and Telerik pass `e.Render`, not `e.Canvas`.

- **Why mixing is safe for now.** `RenderCanvas` is a stateless wrapper over the same `SKCanvas`: it caches no
  matrix, clip or save count. A paint can therefore still mix helper calls on `e.Render` with raw Skia calls
  on `e.Canvas` while the raw calls are converted. Where a helper body or a converted variable still needs
  Skia, it reads `RenderCanvas.SkiaCanvas`. There are 39 such reads, and each is a marked item for the next
  step.
- **How the edit was made.** A compiler-driven script found each helper call that no longer bound. It
  pointed `X.Canvas` at `X.Render`, retyped an `SKCanvas` parameter or local to `RenderCanvas`, and marked
  a raw call left on a converted variable with `.SkiaCanvas`. `WindowBase.RenderFrame` keeps its `SKCanvas`
  parameter, because the backends call it until Stage 5. Tests and benchmarks that make their own `SKCanvas`
  wrap it in a `RenderCanvas`. Where allocation is measured, they create it once (`RenderSeamBenchmarks`,
  `Skia32BitStackTests`).
- **Telerik** gained `InternalsVisibleTo` on Drawing.Common, because its renderers now take `RenderCanvas`
  as the core's do.
- **No new allocations in `src`.** The paint pipeline already passes each `PaintEventArgs` the back
  buffer's `RenderCanvas` (Stage 3), and `e.Render` creates one only when none was passed in. The allocation
  gate passes against the Stage 0 baseline. The suites show only the known failures, and the Windows-only
  projects compile.

Left for the next step: about 180 raw Skia calls in 36 files, chiefly `DrawRect` with a locally built
`SKPaint`, plus `Save`, `Restore`, `DrawRoundRect`, `DrawBitmap` and `DrawPath`. Each has a `RenderCanvas`
counterpart or needs one.

### Step 5: raw Skia drawing in the core moves onto `RenderCanvas`

The renderers' raw Skia drawing, done with a locally built `SKPaint`, now goes through `RenderCanvas` methods
that take a `System.Drawing.Color`. That covers rectangle fills, gradients, rounded rectangles, circles,
paths, check and radio glyphs, message glyphs, layers, and compositing child surfaces. Paints built in core
renderers went from 21 to 2: LinkLabel's per-character text and print preview's page image wait for the text
and bitmap steps. Raw canvas calls in the core went from about 60 to 16.

- **New seam members.** `RenderPath` is a thin owner of the path a renderer builds and disposes, as it did
  the `SKPath`. `RenderStroke` holds width, cap, join and miter; its defaults are a fresh `SKPaint`'s.
  `RenderCanvas` gained these methods:
  - `FillRectangleLTRB`, `StrokeRectangle` and `ClipRectLTRB`;
  - `FillPolygon` and `FillLinearGradient` over a span of colours;
  - `FillPath`, `StrokePath`, `Fill`/`StrokeRoundRectangle`, `Fill`/`StrokeCircle`, `StrokeLine` and
    `DrawPoint`;
  - `Clear ()`, `SaveLayer (byte alpha)`, `DrawBuffer (RenderBuffer, x, y, alpha)`, `ClipWindowRegion` and
    `Scale` about a pivot.

  Each draws with a pooled per-thread paint, set in full for the call.
- **Pixel-identical by construction.** A rectangle built from edges stays edge-based (`…LTRB`), because
  converting to a width can round a fractional scale differently. `Clear ()` keeps transparent black, where
  `Clear (Color.Transparent)` would be transparent white. A clip keeps Skia's default of no antialiasing.
  `StrokeLine` never takes `DrawLine`'s fill-as-rectangle shortcut, which holds for flat caps only. A layer
  paint's colour channels are unused, so `SaveLayer` takes the alpha alone. The tooltip's black and the
  caption buttons' white become the same call.
- **Checked.** Every suite shows only the known failures. Two deliberate breaks of the new methods were
  each caught, by 14 tests between them: `SaveLayer` ignoring its alpha, and `StrokeRoundRectangle` filling.
  The 32-bit stack guardrail caught `FillPolygon` calling `SKPath.LineTo` in a loop, which now goes through
  `SkiaCalls`. The Skia inventory lost five entries and gained none. The allocation gate passes against the
  Stage 0 baseline, and the Windows-only projects compile.

Left in the core: drawing bitmaps (`Control.Compat`'s background image, the menu's resized image, print
preview), LinkLabel's per-character `DrawText`, `PaintEventArgs`'s device matrix, and the print recorder.
Each belongs to the bitmap, text or printing step.

### Step 6: the core holds typefaces as `RenderTypeface`

`RenderTypeface` (Drawing.Common, `Skia/Text`) is a size-less font face, and the core now holds it wherever it held
an `SKTypeface`. That covers `ControlStyle.Font`, `Theme.UIFont`/`UIFontBold`, `ThemeScope`, `TypefaceCache`,
`SystemFonts`, `TextMeasurer`, the renderers' fonts, `TreeNodeLayout.DrawText` and Telerik's overrides.
`Font.GetTypeface ()` gives the handle for a `Font`. Type positions of `SKTypeface` in the core went from about
100 to none.

- **Interned, so identity holds.** `RenderTypeface.From` keeps one handle per engine typeface in a
  `ConditionalWeakTable`. The core's reference comparisons therefore still mean what they meant, for example a
  style's font changing or a cached layout's face. A lookup that finds a handle allocates nothing.
- **The boundary moved into Drawing.Common.** `TextLayoutEngine` has overloads taking the handle and a
  `System.Drawing.Color`. `RenderCanvas.DrawTextBox` replaces the core's direct `TextPainter.DrawBox` call.
  `PrivateFontRegistry.Add`/`Remove` take the handle. The core's "is this face found by family name" check
  moved to `RenderTypeface.IsFoundByFamilyName`. `TextMeasurer.GetVerticalAlign` returns `RenderTextAlign`.
- **One silent break found and fixed.** `AvaloniaThemeApplier` published the typeface tokens by switching on
  the value's runtime type (`case SKTypeface`). After the swap that branch could never match, and no test
  noticed. The theme hosts cannot see Drawing.Common's internal type, so they now read
  `Theme.TypefaceTokenFamily (propertyName)`; `Theming.WinForms`'s `ThemeRuleSet` does too. A new assertion in
  `Apply_PublishesTokensAndVariablesUnderPascalCaseKeys` checks that `UiFont`/`UiFontBold` are published. It
  fails with the publishing removed and passes with it restored.
- **Public surface unchanged.** `ThemeSkia` and the style extensions in `Majorsilence.Forms.Skia` still take
  and return `SKTypeface`, converting at their boundary. ApiDiff reports no new gaps.
- **Checked.** Every suite shows only the known failures, the allocation gate passes, the Windows-only projects
  compile, and the Skia inventory was regenerated.

Left for the font steps: family-name lookups (`SKTypeface.FromFamilyName` in `TypefaceCache`, `SystemFonts`,
`ThemeCssValues`, `Theme.Xml`, `FontDialog`) together with the `SKFontStyle*` enums. The `SKFont` metrics in
`TextLineHeight` and `LinkLabelRenderer` go with them. `TextBoxDocument`'s RichTextKit style belongs to the
RichTextKit step.

### Step 7: font lookups and font-style enums

The core no longer names `SKTypeface`, `SKFontStyle`, `SKFontStyleWeight`/`Width`/`Slant` or `SKFontManager`. It uses:

- **the neutral enums.** `RenderFontWeight`, `RenderFontWidth` and `RenderFontSlant` have the same member names
  and values as SkiaSharp's, so the rename changed no number, and parsing a theme's XML `weight`/`width`/`slant`
  attributes by name reads the same.
- **lookups on `RenderTypeface`.** These are `FromFamilyName`, `Substitute` (through `FontSubstitution`, for a
  platform without the family), `SystemHasFamily`, `IsFixedPitchFamily`, `SystemFamilies`, `EmbeddedFaces`,
  `GetVerticalMetrics` and `IsFixedPitch`, plus `PrivateFontRegistry.Resolve (family, weight, slant)`. A lookup
  that only checks a family disposes its face inside Drawing.Common, as the core's `using` did, so the core
  never holds a typeface it must dispose.
- **`TypefaceCache.Get (family, SKFontStyle)` removed.** Nothing called it.

Checked: every suite shows only the known failures, the allocation gate passes, the Windows-only projects compile,
the Skia inventory was regenerated, and a grep found no
runtime type checks on the renamed enums.

### Step 8: sizes are `SizeF`

The core's measured sizes (`TextMeasurer.MeasureText`, `Label`'s memo, `ListView`'s item text, the image list's
image size, `LayoutUtils.Align`) are `System.Drawing.SizeF` instead of `SKSize`. The two types have the same members.
`SizeF.ToSize ()` truncates as the removed `SKSize.ToSize` helper did, and `SKSize.ToSizeI ()`'s checked truncation is
written out where `ImageCollection` still needs an `SKSizeI` for a resize. The text engine's handle overload of
`MeasureSize` returns `SizeF`.

`SKRect` and `SKPoint` are not converted in a geometry pass of their own. The remaining uses sit in bitmap drawing, the
gradient shaders, text-block origins and carets, and the backend frame (`WindowBase.RenderFrame`, `PaintEventArgs`'s
device matrix). Each goes with the step that owns it.

Checked: every suite shows only the known failures, the allocation gate passes, and the Skia inventory was
regenerated.

### Step 9: the core holds bitmaps as `Bitmap`

Every `SKBitmap` the core held is now Drawing.Common's own `Bitmap`. That covers the image properties of
controls, menu items, list and tree items and tabs, the image list's frames and streamer, cursors and the
`.cur` codec, the clipboard, and the renderers' parameters. About 140 type positions changed, plus the
compiler-driven fixes at their boundaries. This step also moves the backend contracts that took
`SKBitmap` (`IWindowBackend.SetCustomCursor` and the three `IImageClipboardBackend` members). That empties
`SkiaPublicSurface.txt` of its last four entries: the core's public API names no Skia type.

Decisions:

- **Ownership is explicit.** `Bitmap.Own (SKBitmap?)` takes ownership of pixels the core just made, from a
  copy, a decode or a resize, and keeps null as null. The `Bitmap (SKBitmap?)` constructor turns null into
  1x1. Copy-at-set semantics are unchanged: `ToSKBitmap` still copies and now returns the copy as a `Bitmap`.
  Pixels lent by an `Image` or `Icon` (`GetSKBitmap`) are never wrapped to be stored or disposed. The three
  renderers that draw an icon's own pixels go through `RenderCanvas.DrawPixels`, and the two places that wrap
  a lent bitmap only to copy from it say so.
- **No per-paint allocation.** Drawing a `Bitmap` reads its backing bitmap. Nothing wraps or copies during a
  paint (the allocation gate passes).
- **`Graphics`' internal pixel overloads are renamed.** The internal `DrawImage (SKBitmap, …)` overloads became
  `DrawImage (Bitmap, …)` after the swap, which collided with the public ones. They are now
  `DrawBitmapPixels`/`DrawBitmapPixelsUnscaled`. The public overloads call `PrepareForDraw` (animation frames,
  metafiles) and the internal ones never did, so merging them would change behaviour.
- **`GetBackBuffer` stays `SKBitmap`.** About 35 tests call it by reflection and cast the result. A compile
  check cannot see that, so it is kept until the tests read `RenderBuffer`.
- **Backends get internals access to Drawing.Common.** The seven backends and Theming.WinForms reach the
  `Bitmap`'s pixels (`GetSKBitmap`) the way they already reach the core's internals. Stage 5 needs this anyway
  for `RenderBuffer`. The WinForms and WPF cursor caches are keyed on the cursor's `Bitmap`, because they
  encode it through the core's `CursorFile`. Avalonia and GTK 4 convert pixels natively and still take the
  `SKBitmap` inside, until Stage 5.
- **A silent break caught by the tests.** `HeadlessWindowHost.CustomCursor` still held the `SKBitmap`, so
  `Assert.Same (cursor.Image, host.CustomCursor)` compared a `Bitmap` with an `SKBitmap` and failed. It now
  holds the `Bitmap`. A search for other identity checks on images found none affected.
- **Tests.** Tests that pass their own `SKBitmap` to an internal API wrap it in `Bitmap.Own`. Tests that read
  pixels off a returned `Bitmap` read them through `GetSKBitmap ()` and keep comparing `SKColor`s. The public
  implicit `SKBitmap` to `Image` conversion in Drawing.Common would otherwise bind them to the public `Image`
  overloads.

Checked: the solution builds; every suite shows only the known failures; the allocation gate passes; the Windows-only projects build; the Skia
inventory was regenerated.

### Step 10: CSS gradients build a `RenderShader`

`GradientStyle` works out its geometry in `RectangleF`/`PointF` and builds an internal `RenderShader` (Drawing.Common), which
wraps the engine's shader. `RenderCanvas` gained `FillRectangle (RectangleF, RenderShader)` and
`SaveAndClipRoundRectangle`. `ThemeCssGradient.Render` paints through `RenderShader.ToBitmap`.

Decisions:

- **Stops are collected seam-side.** `Resolve` fills a `RenderGradientStops`, which converts each `Color` to the engine's
  colour as it is added (through `SystemColorPalette`, as `ToSKColor` did). Building the shader therefore makes the same
  two arrays the old colour and position lists did. Converting a `Color[]` afterwards would have added an array to every
  paint of a gradient background. The allocation gate does not measure CSS gradients (only `LinearGradientBrush`), so this
  was checked by reading the code, not measured.
- **Same geometry, bit for bit.** The centre is computed as `SKRect.MidX`/`MidY` compute it (`Left + Width / 2`), and the
  degenerate-line check still compares exact floats.

Checked: changing `RenderGradientStops.Add` to drop positions turns 4 gradient tests red; restored, every suite shows only
the known failures. Skia inventory regenerated.

### Step 11: the styled shapes and Telerik's raw drawing go through the seam

`SkiaExtensions`, the core's CSS-shape helpers (borders, corner radii, shadows, outline rings, the focus rectangle),
reached `canvas.SkiaCanvas` to call `SkiaPrimitives`. They now call `RenderPrimitives`, a facade in Drawing.Common
with the same names and arguments, taking `RenderCanvas` and `Color`. It converts colours through `SystemColorPalette`,
as the core's `ToSKColor` did. The facade is generated one-for-one from `SkiaPrimitives`, so no shape changed.
`RenderShadow` carries a `Color`, and `DrawPath` takes a `RenderPath` (`ControlPaint`'s window glyph, the TextBox
spelling squiggle).

Telerik's explorer bar and appointment styles drew rectangles, gradients, hatching and an image on the raw canvas. They
use `FillLinearGradientLTRB` (new: edges plus optional stop positions), `StrokeRectangle`, `FillRectangleLTRB`,
`StrokeLine` and `RenderPrimitives.DrawBitmapLTRB`, keeping their paints' settings (no antialiasing, miter 4, butt caps).

Decisions:

- **Edges stay edges.** Every rectangle built from four edges goes to an LTRB method, never through
  `RectangleF.FromLTRB`, whose `Right` is recomputed from a width.
- **`RenderPath` calls Skia through `SkiaCalls`.** Its `MoveTo`/`LineTo` are small enough to inline into a caller's loop
  (the squiggle builds one point per period), which is the 32-bit stack leak `Skia32BitStackTests` guards against.

Checked: ignoring the stop positions in `FillLinearGradientLTRB` turns the explorer bar's paint test red; restored, every
suite shows only the known failures. Skia inventory regenerated.

### Step 12: the core holds laid-out text as `RenderTextBlock`

The core and Telerik no longer name RichTextKit. A laid-out paragraph is an internal `RenderTextBlock` (Drawing.Common),
with `RenderCaret` and `RenderHitTest` for its caret and hit test. The alignment and reading order are `RenderTextAlignment`
and `RenderTextDirection`. Painting goes through `RenderCanvas.PaintTextBlock`/`DrawTextBlock`, and the core-facing
`DrawTextBox` takes `RenderGlyphs?` instead of the engine's paint options (the core only ever passed none).
`TextBoxDocument`'s colorized layout, the one place the core built engine styles, moved to `TextLayoutEngine.LayOutRuns`
unchanged. It takes `RenderTextRun`s, a copy of `TextSpanStyle`'s fields.

Decisions:

- **A class, cached, not a struct.** `TextLayoutEngine`'s block cache stores the handle, so a cached layout is one object
  with one identity (`Assert.Same` on cache hits still holds) and drawing it allocates nothing. A struct wrapper would
  have cost nothing to make, but `ReferenceEquals`, `is null` or a cache keyed on it would compile against a boxed copy
  and silently never match. An uncached layout (a text box's document) makes one small object beside the many a
  `TextBlock` makes.
- **Engine enums are converted, not cast.** `TextLayoutEngine.ToSkia` spells out each value, so the seam's numbering is
  its own.
- **Carets keep the engine's arithmetic.** `RenderCaret.Shifted` moves a piece's caret into the whole text's coordinates
  in the engine's rectangle before converting it, and `CaretMidY` is the engine's `MidY`, so a text box's caret and its
  up/down movement are computed as before.
- **Tests that inspect the engine keep doing so.** Tests that check runs, lines and styles reach `RenderTextBlock.SkiaBlock`
  through their internals access, so their assertions are unchanged.

Checked: dropping the caret's vertical offset in `Shifted` turns 21 text box tests red; giving every run the default
colour in `LayOutRuns` turns a colorizer test red; restored, every suite shows only the known failures. Skia inventory
regenerated.

### Step 13: the link label measures and draws through `RenderFont`

`LinkLabelRenderer` drew each character with an `SKFont` and a paint on the raw canvas. It now uses an internal
`RenderFont` (a typeface at a pixel size, with its ascent, descent, leading and an unshaped `MeasureText`) and
`RenderCanvas.DrawText (string, x, y, RenderFont, Color)`. That draw paints with a pooled antialiased paint whose only
setting is the colour, as the renderer's own paint had. The underline is drawn in the link colour the glyph was given,
not that colour sent through a Skia round trip, which converts to the same pixels.

A new test, `LinkLabelPaintTests`, checks that the link's glyphs are drawn in the link colour and the rest in the text
colour. No test covered those colours: drawing every glyph black left all 59 link label tests green. The test turns off
the underline, which is also drawn in the link colour and was hiding the break. With the break it fails; restored, it passes.

### Step 14: paint events carry a `RenderCanvas`; Telerik draws through the seam

`PaintEventArgs` held an `SKCanvas` and an `SKImageInfo`, made a `RenderCanvas` over the canvas on first use, and
kept the device matrix as an `SKMatrix`. It now holds the `RenderCanvas` itself (`Render`), a new
`RenderSurfaceInfo` (width, height, `RenderPixelFormat`) in place of the `SKImageInfo`, and the device matrix as a
`Matrix3x2`. The affine round trip through `Matrix3x2` is exact, and a paint surface has no perspective.
`ClipRectangle` is `RenderCanvas.DeviceClipInLocalUnits`, which keeps the old computation unchanged. The internal `Canvas`
member is gone, and so are `Graphics (SKCanvas)`, `Graphics.Canvas` and the unused `DrawItemEventArgs (SKCanvas, …)`.
Decisions:

- **Info keeps its pixel format.** The window frame painted with an explicit `Bgra8888` and controls with the
  platform format. They are the same on desktop but not on WebAssembly, so `RenderSurfaceInfo` records the format and
  `Majorsilence.Forms.Skia`'s `GetInfo` rebuilds the same `SKImageInfo` from it.
- **`WindowBase.RenderFrame` takes a `RenderCanvas`.** Every backend wraps its surface's canvas at the call. Before, the
  first `e.Render` made one per frame, so the count of allocations is unchanged. `CapturePng` renders into a
  `RenderBuffer` and encodes it with the new `RenderBuffer.EncodePng`. It encodes through an image of the pixels, as
  the surface snapshot did. A shaped window clips with `ClipWindowRegion (region, scale, 0, 0)`, which was already the
  same code.
- **The fast-scroll blit** of ListBox and TreeView copies through the new `RenderBuffer.Copy` (a deep copy, as both
  made one) and draws it back with `DrawBuffer`, which draws a full-alpha buffer with no paint, as before.
- **Bitmaps the core resized or cut**: `Bitmap.ResizedCopy` (the Mitchell resize at the source's own format, as the
  `SKSizeI` overload did) and `Bitmap.FrameOf` (one frame of an image strip). The menu's MDI icon, the image list and
  `AddStrip` use them. The print preview's page draw moved whole into `RenderCanvas.DrawImageMipmapped`. The
  background-image layouts use `RenderPrimitives.DrawBitmapLTRB`, whose paint is a default one, the same as none.
  The measuring canvases are `RenderCanvas.ForMeasuring ()`.
- **Telerik**: RadGridView's renderer (current-cell border, pager face gradient, arrows, sort glyph, group expander,
  drag pills, funnel), RadDockingLayout, RadDockAutoHide and RadPageViewStripLook draw through `RenderCanvas`, and
  RadGridView measures with `RenderFont`. Each paint's settings were mapped one for one: antialiasing (off in a fresh
  `SKPaint`), hairline strokes (width 0), butt caps and miter 4 (`RenderStroke`'s defaults). `SKCanvas.DrawRect (x, y, w, h)`
  became LTRB with the same sums. The strip look's frame is kept as four edges, not a `RectangleF`, whose `Right` is
  recomputed. `RenderPath` gained `ArcTo` and `RenderCanvas` gained `ClipPath (RenderPath, bool)`.

Checks: the build has no errors, and the Windows-only projects compile. All suites show only the known failures. The inventory
lost 23 lines. Break tests: filling the strip look's content with the strip colour, and swapping the docked caption's
gradient stops, turned RadPageViewTelerikLook and RadDockCaptionFill tests red; restored, they pass.

### Step 15: the core and Telerik name no SkiaSharp type

The remaining SK* names left the core:

- **Decode and encode.** `Bitmap.Decode (byte[] | Stream)` is `SKBitmap.Decode` wrapped. It is used by the cursor
  file and PictureBox's `Load`/`LoadAsync`. `Bitmap.WritePng (Stream)` is the quality-100 PNG encode that `Form.Icon`
  and `NotifyIcon` hand their backends.
- **Colour keys.** `ColorKeyedBitmaps.Build` moved to `Bitmap.ColorKeyed`. Its body is unchanged, and it still reads
  through `SkiaCalls` for the 32-bit stack.
- **Colours.** Every `ToSKColor ().…ToDrawingColor ()` round trip in the core and Telerik is now the existing
  `ToPaintColor ()`. Both give the palette-resolved ARGB with no name, and `WithAlpha` is `Color.FromArgb (alpha, …)`.
  The core's `ToSKColor`, `ToSKColors` and `ToDrawingColor` extensions are gone. The tests that compared pixels with
  them have their own copies (`TestColorExtensions`). `Majorsilence.Forms.Skia` calls the palette directly. The
  theme XML's `#hex` colours parse through `SystemColorPalette.TryParseHex`, which is `SKColor.TryParse`.
- **Lent pixels** (an Icon's or Image's own) draw through the internal `RenderCanvas.DrawPixels`. The unused
  `TryLineAsRect`, `ToBitmap (SKImage)`, `ToRectangle (SKRect)` and `ToSKRect (Rectangle)` helpers were removed.
  `PictureBox`/`FormTitleBar`'s internal `SKImage`/`SetSKImage` (a `Bitmap` for some time now) are
  `DisplayImage`/`SetDisplayImage`.
- Every `using SkiaSharp;` in the core and Telerik is gone (94 files).

What the inventory still lists for the core, both on purpose:

- **`SKBitmap`** in `Control.GetBackBuffer`, the test hook that 37 tests reach by reflection and cast to `SKBitmap`.
  Changing it would turn compile-checked tests into runtime cast failures for no product benefit. It stays until the
  tests read `RenderBuffer`.
- **`SKControl`**, which is a string: the name of the `SkiaSharp.Views` control type in the theme CSS reference.

Avalonia's and Uno's `MajorsilenceFormsTheme` build the accent colour from the `SKColor` they already hold, now that
the core's `ToDrawingColor` is gone (Stage 5 moves the backends anyway).

Checks: the build has no errors, and the Windows-only projects compile. All suites show only the known failures. Break tests:
`TryParseHex` returning false turned three ThemeXml tests red. `AddStrip` had no test of what it cuts. The new
`AddStrip_cuts_one_image_per_frame_from_left_to_right` fails when every frame is cut from the strip's start, and passes restored.

### Step 16: the core references no Skia package

`Majorsilence.Forms.csproj` dropped its `SkiaSharp`, `SkiaSharp.NativeAssets.Linux` and `Topten.RichTextKit`
references, and its generated Compat twin dropped the same three. They now come only through
`Majorsilence.Forms.Drawing.Common`, which references them without `PrivateAssets`. The packed `Majorsilence.Forms`
nuspec therefore depends on `Majorsilence.Forms.Drawing.Common` and no Skia package of its own, and an application gets
the same SkiaSharp, natives and RichTextKit it had through that package. Nothing changes for applications, so the
migration guide has no entry. `SkiaPackageAllowlist.txt` lost the six core and Compat lines.

Checks: the build has no errors, and the Windows-only projects compile. All suites show only the known failures. The core packs. No assembly changed,
only the package graph, so the allocation gate was not rerun (it passed on Step 15's identical binaries).

That finishes Stage 4's goal for the core: it names no SkiaSharp type, apart from the `GetBackBuffer` test hook and the
`SKControl` string recorded in Step 15, and it references no Skia package.

## Stage 5: backends, Telerik, theming

Telerik went onto the seam in Stage 4 (Steps 14 and 15); it names no SK* type and references no Skia package.

### Step 1: the pixel-handoff backends draw through `RenderTarget` and `RenderBuffer`

A new internal `RenderTarget` is a `RenderCanvas` over pixel memory the host owns (BGRA, premultiplied, a row stride).
`RenderTarget.OverBgra (pointer, width, height, rowBytes)` is the `SKSurface.Create` every backend made itself, and it
returns null where that did.

- **Headless.** `HeadlessWindowHost.Render` renders into a `RenderBuffer` (BGRA, as before) instead of a surface
  snapshot. `CapturePng` encodes it with `RenderBuffer.EncodePng`, which encodes through an image of the pixels as the
  snapshot did. The clipboard holds a `Bitmap`. `PixelComparison` works on plain RGBA arrays from the new
  `RenderPixels.DecodeRgba`/`EncodeRgbaPng`, which keep the old decode (`CopyTo` with a canvas fallback) and encode.
  Its public API is unchanged.
- **Terminal.** The shared screen is a `RenderBuffer`, and each window's `RenderInto` takes the `RenderCanvas`. The sixel
  presenter reads `PixelBytes`/`RowBytes`.
- **Gtk4** (the cairo image surface), **WinForms** (the locked GDI+ bitmap), **Wpf** (the `WriteableBitmap` back
  buffer) and **Avalonia's window host and embedded presenter** (the framebuffer) all render through `RenderTarget`.
  The clear colours are `System.Drawing.Color` by value, the channels the `SKColor` held. The transparent clear is
  `FromArgb (0, 255, 255, 255)`, which is `SKColors.Transparent`.
- **Custom cursors** (Gtk4, Avalonia) cache on the `Bitmap` the core hands back each time, as the contract says, and
  encode it with `Bitmap.WritePng`. Avalonia's clipboard encodes and decodes through `Bitmap.WritePng`/`Bitmap.Decode`.
  The Avalonia and Uno theme accents are `System.Drawing.Color` from the start.
- Headless, Terminal and Gtk4 dropped their `SkiaSharp` package reference. WinForms and Wpf never had one.
  `SystemColorPaletteTests`' exemptions for the four host colour files were removed: none of them builds an `SKColor` now.

Decisions, the issue's open questions:

- **Avalonia: a documented exception for the single-view host only.** `MajorsilenceFormsSingleViewHost` (Android, iOS,
  browser) records each frame as an `SKPicture` and hands it to Avalonia's own Skia on the compositor thread. A pixel
  blit there would put a full-frame copy on the GPU path of every mobile frame, so it keeps `Avalonia.Skia`.
  `SharedPicture` goes with it. The desktop window host and the embedded presenter, which blit a framebuffer, no
  longer name Skia.
- **Uno: keep `SKXamlCanvas`.** Uno's presenter and window host paint inside `SkiaSharp.Views.Uno.WinUI`'s canvas,
  which is Uno's own Skia renderer. A writeable-bitmap presenter would be a new present path that can only be checked
  on Uno's heads, which this run cannot launch, so the canvas stays as a documented exception. It is the same kind as
  Avalonia's, and `SkiaPackageAllowlist.txt` already lists the package.

Not checked by running: `RenderTarget` reaches no test, because the only backend the suite runs is Headless, which uses
`RenderBuffer`. The Gtk4, WinForms, Wpf and Avalonia paths are a one-for-one swap of the surface they created, and they compile
(the Windows-only projects with `-p:OS=Windows_NT`). They need a run on each host before release.

### Step 2: Media and Theming.Avalonia

- **Media.** `VideoFrameStore`'s three bitmaps are now `RenderVideoFrame`s, a new internal Drawing.Common type. It is the
  same `Rgb888x`/opaque bitmap and the same red/blue swapping paint, moved unchanged, so the decoder still writes through
  `Pixels`/`RowBytes` and nothing per frame is new. `VideoView` paints it with `RenderCanvas.DrawVideoFrame`, clipped
  with `ClipRectLTRB`. `VideoView.Fit` returns edges as a tuple instead of an `SKRect`. Media dropped its reference to
  `Majorsilence.Forms.Skia`, and Drawing.Common and the core gave it (and its tests) `InternalsVisibleTo`, as Telerik
  has. A new test, `A_red_frame_is_painted_red_not_blue`, covers the swap. The existing frame tests deliver magenta,
  which is the same either way round, and they passed with the swap matrix turned into the identity. The new test fails
  with it.
- **Theming.Avalonia.** The unused `ToColor (SKColor)` overload was removed.

### Step 3: Theming.WinForms

`EffectRenderer` draws CSS shadows and gradients into bitmaps that real System.Windows.Forms controls paint. Its Skia
calls moved into a new `RenderCanvas.Effects.cs` partial without change: `ClipRoundRectangle` (antialiased,
intersect or difference), `FillRoundRectangleBlurred` and `FillFrameBlurred` (the even-odd frame an inset shadow is cast
by). Each takes `RenderCornerRadii`, and the blur radius is still halved into a Gaussian sigma. The geometry stays in
`EffectRenderer`, the same arithmetic as before:

- Negative radii are clamped first, so `RenderCornerRadii.Grow` has the same rule as the old `Box` (`radius <= 0 ? 0 : max (0, radius + grow)`).
- A collapsed hole goes to `Left + Width / 2`, which is `SKRect.MidX`.
- Buffers are premultiplied BGRA `RenderBuffer`s, cleared to transparent white (all zeros), as `Erase (SKColors.Transparent)` left them.
- The gradient background clears to the colour by value.

The `ToBitmap` row copy reads `RenderBuffer.Pixels`/`RowBytes`. The unused `ThemeRuleSet.ToColor (SKColor)` was removed.
The project never referenced a Skia package itself, so its Skia came through the core.

Not checked by running: the project is Windows-only. It compiles with `-p:OS=Windows_NT`, but no suite on this machine
exercises `EffectRenderer`, so the shadows and gradients need a look on Windows (the Theming.WinForms gallery) before release.

### Stage 5 checks

- `dotnet build Majorsilence.Forms.slnx -c Release`: clean. The Windows-only projects (WinForms, Wpf, Theming.WinForms,
  WindowsUIAutomation.Tests) build with `-p:OS=Windows_NT -p:EnableWindowsTargeting=true`.
- All suites: only the 9 failures known from before the epic.
- Allocation gate: passed (63 benchmarks, against the unchanged baseline).
- Inventory: the SK* names left outside Drawing.Common are the core's two (the `GetBackBuffer` test hook and the
  `SKControl` name in a string), `Majorsilence.Forms.Skia` (the opt-in SkiaSharp package, which is its purpose),
  Avalonia's single-view host (`SKPicture`, `SharedPicture`) and Uno's `SKXamlCanvas` presenter.
- No public API changed in Stage 5; `docs/skia-isolation-migration.md` notes the package-reference change.

## Stage 6: lock it in

- **Allowlist.** `SkiaPackageAllowlist.txt` now holds Drawing.Common's three packages and documented exceptions, each
  with a `-- reason`: `Majorsilence.Forms.Skia` (the opt-in SkiaSharp surface), Avalonia's `Avalonia.Skia` (the
  single-view host's `SKPicture`), Uno's `SkiaSharp.Views.Uno.WinUI` (`SKXamlCanvas`), the generated Compat mirrors of
  those, Drawing.Common's tests, ApiDiff (metadata only, to resolve signatures) and the Uno sample heads (Uno's Skia
  runtime is the host). A new test, `EveryAllowlistedProjectOutsideDrawingCommonSaysWhy`, fails on an entry outside
  Drawing.Common with no reason, so a new Skia reference cannot be waved through by regenerating. It went red with
  ApiDiff's reason removed.
- **Docs.** `docs/backends.md` describes the render seam (`RenderFrame (RenderCanvas, …)`, `RenderTarget`,
  `RenderBuffer`), the two Skia-canvas exceptions, and the extra `InternalsVisibleTo` a new backend needs. The readme
  says Drawing.Common is the only assembly that draws with SkiaSharp, and points SkiaSharp-drawing apps at
  `Majorsilence.Forms.Skia` and the migration notes.
- **Allocations.** No re-baseline was needed. The gate passed against the unchanged `AllocationBaseline.txt` after every
  stage, the last time after Stage 5.
- **TFMs.** The Release solution build compiles netstandard2.0, net8.0 and net10.0 (and net48 for the WinForms/Wpf
  rows) with warnings as errors. This machine has only the .NET 10 SDK, so the net11.0 row, which `Directory.Build.props`
  adds when a .NET 11 SDK resolves, is left to CI.
- **NativeAOT.** `tests/Majorsilence.Forms.AotSmoke` published for linux-x64 with no ILC trim or AOT warnings, and the
  native binary ran: "AOT smoke OK: … drew through the render seam". The `AotSmoke` Cake target itself stops early on
  this machine because its `clang --version` probe finds no clang on the PATH, so the publish and run were done by hand
  with the same commands.

### What is left for review

- Hosts no suite exercises need a run before release: Gtk4, WinForms, Wpf and Avalonia desktop (now `RenderTarget`),
  and Theming.WinForms' shadows and gradients (Windows). Each change is a one-for-one swap, documented above.
- Two Skia-canvas exceptions stay by decision (Avalonia single-view, Uno). Each could become a pixel blit later if
  the cost proves acceptable.
- The core still names `SkiaSharp.SKBitmap` in one internal test hook (`Control.GetBackBuffer`) and the string
  `"SKControl"`. Neither is public, and the core has no Skia package reference.
