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
