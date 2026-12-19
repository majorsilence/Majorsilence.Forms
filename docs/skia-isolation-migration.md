# Moving to a core without SkiaSharp (#686)

Majorsilence.Forms is moving every SkiaSharp type out of the public API of the core `Majorsilence.Forms`
package, so that only `Majorsilence.Forms.Drawing.Common` (internally) and the packages built for SkiaSharp
code depend on SkiaSharp. This page lists what changes for an application, as each part lands.
`docs/skia-isolation-progress.md` records how it was done.

## The SkiaSharp surface is a separate package

| Was in `Majorsilence.Forms` | Now in `Majorsilence.Forms.Skia` |
|---|---|
| `SkiaSharp.Views.Desktop.SKControl`, `SKGLControl`, `SKPaintSurfaceEventArgs`, `SKPaintGLSurfaceEventArgs` | Same names and namespace |
| `Majorsilence.Forms.Drawing.SkiaGraphics`, `SkiaGraphicsState`, `FontGraphicsExtensions` | Same names and namespace |
| `Graphics.FromCanvas (SKCanvas, float)` | An extension member of `Graphics` (`GraphicsSkiaExtensions`) |
| `Graphics.MeasureString (string, SKTypeface, …)`, `Graphics.DrawString (string, SKTypeface, SKColor, …)` | Extension members of `Graphics` |
| `PrintPageEventArgs.SkiaGraphics` | An extension property (`PrintPageSkiaExtensions`) |

What to do: add a reference to `Majorsilence.Forms.Skia`, or `Majorsilence.Forms.WinFormsShims.Compat.Skia`
on the `System.Windows.Forms`-namespace build. The migrator adds it to any project whose source mentions
`SkiaSharp`.

The moved `Graphics` and `PrintPageEventArgs` members are C# 14 extension members, so on C# 14 the calls are
spelled as before. They need `using Majorsilence.Forms.Drawing;` (for `Graphics`) or
`using Majorsilence.Forms.Printing;` (for `PrintPageEventArgs`) in scope. On an older language version, call
the static forms: `GraphicsSkiaExtensions.FromCanvas (canvas)` and
`PrintPageSkiaExtensions.GetSkiaGraphics (e)`.

## `PrintPageEventArgs` has upstream's constructor

`new PrintPageEventArgs (SkiaGraphics, RectangleF, RectangleF, PageSettings)` is gone. The constructor is now
System.Drawing's: `new PrintPageEventArgs (Graphics, Rectangle marginBounds, Rectangle pageBounds, PageSettings)`.
To build one over a canvas of your own, pass `Graphics.FromCanvas (canvas, dpi)`.
