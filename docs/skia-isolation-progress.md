# Skia isolation (#686): progress and decisions

The running log for the epic's stages after the Stage 0 spike (`docs/skia-isolation-spike.md`). Each
stage records what it changed, how it was checked, and any decision taken without review, so the
reviewer can find and overturn them.

## Stage 0b: guardrails

`tests/Majorsilence.Forms.Tests/SkiaIsolationGuardrailTests.cs` checks two lists in
`tests/Majorsilence.Forms.Tests/`:

- `SkiaPackageAllowlist.txt`: every project file that references a Skia-family package directly
  (anything with `skia`, `harfbuzz` or `richtextkit` in its id). A project that gains one fails.
- `SkiaUsageInventory.txt`: the `SK*` types each project's source names, comments excluded.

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

Starting point: 30 package references in 15 project files, and 304 project–type pairs.
