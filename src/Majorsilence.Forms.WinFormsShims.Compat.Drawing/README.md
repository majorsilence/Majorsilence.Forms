# Majorsilence.Forms.WinFormsShims.Compat.Drawing

The `System.Drawing` half of [Majorsilence.Forms.WinFormsShims.Compat](https://www.nuget.org/packages/Majorsilence.Forms.WinFormsShims.Compat):
[Majorsilence.Forms.Drawing.Common](https://www.nuget.org/packages/Majorsilence.Forms.Drawing.Common) generated
at build time with its namespaces rewritten to `System.Drawing`, `System.Drawing.Drawing2D`,
`System.Drawing.Imaging` and `System.Drawing.Text`. `Font`, `Brush`, `Pen`, `Bitmap`, `Graphics`,
`GraphicsPath`, `StringFormat` and the rest are SkiaSharp-backed and run on Windows, macOS and Linux.

You normally get it as a dependency of `Majorsilence.Forms.WinFormsShims.Compat`; reference it directly only
for drawing code with no forms in it.

- The value types (`Color`, `Point`, `Size`, `Rectangle`, …) and `SystemColors`, `ColorTranslator`,
  `ColorConverter` are the .NET framework's own (`System.Drawing.Primitives`), not copies.
- Do not reference it alongside `System.Drawing.Common`: both declare `System.Drawing.Bitmap`.
- Targets `net8.0` and `net10.0`.

How it is generated: `tools/CompatSync` in the [repository](https://github.com/majorsilence/Majorsilence.Forms).
