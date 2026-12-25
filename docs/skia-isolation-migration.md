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

## Theme and style colours are `System.Drawing.Color`

These members keep their names. Their type changes from `SKColor` to `System.Drawing.Color` (`SKColor?` to
`Color?`):

- every colour on `Theme` and `ThemeScope`;
- `ControlStyle.BackgroundColor`, `ForegroundColor` and `OutlineColor`, with `GetBackgroundColor ()`,
  `GetForegroundColor ()` and `GetOutlineColor ()`;
- `TreeView.TreeViewControlStyle.SelectedItemBackgroundColor`;
- `Color` and `GetColor ()` on a border and its sides;
- `ControlBoxShadow.Color`, `TextSelection.Color` and `TextColor`, `TextSpanStyle.Color` and `BackColor`;
- `ThemeCssReference.NamedColors`.

```csharp
Theme.AccentColor = Color.FromArgb (42, 138, 208);   // was new SKColor (42, 138, 208)
button.Style.BackgroundColor = Color.White;          // was SKColors.White
```

Watch for these when porting:

- **Argument order.** `new SKColor (r, g, b, a)` becomes `Color.FromArgb (a, r, g, b)`, with alpha first.
- **`Transparent`.** `SKColors.Transparent` is transparent black, but `Color.Transparent` is transparent
  white. A fill drawn with either is invisible. A transition or gradient that runs through it is not:
  use `Color.FromArgb (0, 0, 0, 0)` where it mattered.
- **Reading values back.** `ControlStyle.BackgroundColor` and `ForegroundColor` hand back the `Color`
  you assigned, so a named colour still compares equal to itself, as `BackColor` and `ForeColor` already
  did. `Theme` and `ThemeScope` store the value as ARGB and return an unnamed `Color`. Compare those with
  `ToArgb ()`, not with `==` against `Color.Red`.

## Members the core no longer exposes

The core keeps these members internally, so they stay reachable from its backends and first-party
packages.

| Was public | Use instead |
|---|---|
| `PaintEventArgs.Canvas`, `Info`, `new PaintEventArgs (SKImageInfo, SKCanvas, double)` | `e.Graphics`. The canvas is an extension property in `Majorsilence.Forms.Skia`, or `PaintEventArgsSkiaExtensions.GetCanvas (e)` before C# 14. |
| `DrawTreeNodeEventArgs.Canvas` | `e.Graphics`, or the `Majorsilence.Forms.Skia` extension |
| `MeasureItemEventArgs.Graphics` as an `SKCanvas` | `e.Graphics`, now a `Graphics` as upstream, with upstream's `(Graphics, int[, int])` constructors |
| `Theme.UIFont`, `UIFontBold`, and the same on `ThemeScope` | The CSS tokens `--ui-font` and `--ui-font-bold`. As `SKTypeface`: `ThemeSkia.UIFont` (`Majorsilence.Forms.Skia` namespace), and on a scope the `UIFont` extension property. |
| `ControlStyle.Font` (`SKTypeface`), `GetFont ()` | The `Font` extension property in `Majorsilence.Forms.Skia`. There is no Skia-free way yet to give one style a different typeface or weight in code, except through a CSS rule (see the progress notes). |
| `SkiaExtensions`, `SkiaTextExtensions` (the `SKCanvas` drawing helpers) | `Graphics` and `TextRenderer`. `samples/Outlaw` and `samples/ThemeStudio` show both ported. |
| `ColorCompatExtensions`, `BitmapCompatExtensions` (`ToSKColor`, `ToDrawingColor`, `ToSKBitmap`) | `Majorsilence.Forms.Skia.SkiaConversions`, which adds `using Majorsilence.Forms.Skia;` |
| `ImageSK` on `Button`, `CheckBox`, `RadioButton` and `Label`; `PictureBox.SetSKImage`; `SKBitmap` overloads of `ImageCollection`, `MenuItem`, `ToolStripButton`, `ToolStripMenuItem`, `NavigationPaneItem` and the item collections | The `Image` overloads, which were already there. `new MenuItem (text)` and `menu.Items.Add (text)` are now explicit overloads. |
| `TextMeasurer` and `TextRenderer` overloads that take `SKTypeface` or return `SKSize`/`TextBlock` | The `Font` and `Control` overloads |
| Renderer hooks that took or returned Skia types (`RenderSortGlyph`, `RenderTabbedText`, `ResolveImage`, `GetTextBlock`, `UpdateScrollBars`, `TreeNodeLayout`) | No replacement yet. They are internal, so only the first-party packages override them. |
| `ThemeCssGradient.Render` | Build the brush from the gradient model (`Stops`, `Angle`, …) |

The extension members are C# 14 extension members. On C# 12 (the default for `net8.0`), call the static
forms the table names.

## Backend contracts take the `Bitmap`

This matters only to code that implements its own backend. The image members of the backend interfaces take
and return `Majorsilence.Forms.Drawing.Bitmap` instead of `SKBitmap`:

| Member | Was | Now |
|---|---|---|
| `IWindowBackend.SetCustomCursor` | `(SKBitmap image, Point hotSpot)` | `(Bitmap image, Point hotSpot)` |
| `IImageClipboardBackend.TrySetImage` | `(SKBitmap image)` | `(Bitmap image)` |
| `IImageClipboardBackend.TryGetImage` | `(out SKBitmap? image)` | `(out Bitmap? image)` |
| `IImageClipboardBackend.GetImageAsync` | `Task<(bool Read, SKBitmap? Image)>` | `Task<(bool Read, Bitmap? Image)>` |

The cursor's image is the one the `Cursor` holds, the same instance on every call. A backend may key a cache on
it and must not dispose it. A bitmap returned from the clipboard belongs to the caller. `HeadlessWindowHost.CustomCursor`
is a `Bitmap` too. `SkiaConversions.ToSKBitmap` (`Majorsilence.Forms.Skia`) gives a copy of a `Bitmap`'s pixels as an `SKBitmap`.

## The backend packages no longer reference SkiaSharp themselves

`Majorsilence.Forms.Headless`, `.Terminal` and `.Gtk4` dropped their direct `SkiaSharp` package reference, and
`Majorsilence.Forms.Media` dropped its reference to `Majorsilence.Forms.Skia`. Each of them still gets SkiaSharp
through `Majorsilence.Forms.Drawing.Common`, so nothing an application restores changes. An application that used
SkiaSharp types while referencing only one of these packages still compiles. If it should name the dependency
itself, it can reference `SkiaSharp` directly, or `Majorsilence.Forms.Skia` for the `SKControl`/`SkiaGraphics` surface.
No public API of these packages changed.

## `Graphics` is in `Majorsilence.Forms.Drawing.Common`

`Majorsilence.Forms.Drawing.Graphics` now ships beside `Bitmap` and `Image`, so drawing on an image needs only
`Majorsilence.Forms.Drawing.Common`. The namespace is unchanged, `Majorsilence.Forms` still depends on that package,
and it forwards the type, so most code needs no change.

The exception is `Graphics.MeasureString (string, Control)`: it is now an extension method in the `Majorsilence.Forms`
namespace (`GraphicsControlExtensions`). Source that calls it still compiles with `using Majorsilence.Forms;` in
scope; an assembly built against an earlier version that calls it must be recompiled.

