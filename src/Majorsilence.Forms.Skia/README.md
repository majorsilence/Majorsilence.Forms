# Majorsilence.Forms.Skia

The SkiaSharp surface of [Majorsilence.Forms](https://github.com/majorsilence/Majorsilence.Forms). The core
`Majorsilence.Forms` package exposes no SkiaSharp types. Reference this package when your application draws
with SkiaSharp itself.

It contains:

- `SKControl` and `SKGLControl` (namespace `SkiaSharp.Views.Desktop`): a control that raises `PaintSurface`
  with an `SKSurface` sized to its client area, as the SkiaSharp.Views WinForms controls do.
- `SkiaGraphics` (namespace `Majorsilence.Forms.Drawing`): a GDI+-style drawing surface over an `SKCanvas`.
- `Graphics.FromCanvas (SKCanvas, float dpi)`: a `Graphics` that draws onto a canvas you made, such as an
  `SKSvgCanvas`, a PDF page or a picture recorder.
- The SkiaSharp overloads of `Graphics`: `MeasureString (string, SKTypeface, …)` and
  `DrawString (string, SKTypeface, SKColor, …)`.
- `PrintPageEventArgs.SkiaGraphics`: the print page as a `SkiaGraphics`.

`Graphics.FromCanvas` and `PrintPageEventArgs.SkiaGraphics` are C# 14 extension members. On an older
language version, call them as `GraphicsSkiaExtensions.FromCanvas (canvas)` and
`PrintPageSkiaExtensions.GetSkiaGraphics (e)`.
