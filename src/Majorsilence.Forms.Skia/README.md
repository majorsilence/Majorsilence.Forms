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
- `PaintEventArgs.Canvas` and `Info`, and `DrawTreeNodeEventArgs.Canvas`: the `SKCanvas` a control is painted
  onto.
- The theme's and a style's typefaces as `SKTypeface`: `ThemeSkia.UIFont` and `UIFontBold`, and the `UIFont`,
  `UIFontBold` and `Font` properties on `ThemeScope` and `ControlStyle`.
- `SkiaConversions` (namespace `Majorsilence.Forms.Skia`): `ToSKColor`, `ToDrawingColor`, `ToSKBitmap` and
  `ToBitmap` between the System.Drawing types the core uses and SkiaSharp's.

The members added to `Graphics`, `PrintPageEventArgs`, `PaintEventArgs`, `DrawTreeNodeEventArgs`, `ThemeScope`
and `ControlStyle` are C# 14 extension members, so code written against them reads as it did when they were
part of the core. On an older language version (C# 12 is the default for `net8.0`), call the static forms:
`GraphicsSkiaExtensions.FromCanvas (canvas)`, `PrintPageSkiaExtensions.GetSkiaGraphics (e)`,
`PaintEventArgsSkiaExtensions.GetCanvas (e)`, `StyleSkiaExtensions.SetFont (style, typeface)` and so on.
