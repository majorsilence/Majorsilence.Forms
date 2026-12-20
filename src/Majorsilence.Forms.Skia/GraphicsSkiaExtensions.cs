using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using Majorsilence.Forms.Drawing.Rendering;
using Majorsilence.Forms.Printing;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing
{
    /// <summary>
    /// The SkiaSharp members of <see cref="Graphics"/>: making one over a canvas you own, and measuring and drawing with an
    /// <see cref="SKTypeface"/> and <see cref="SKColor"/>. They were members of <see cref="Graphics"/> until the core stopped
    /// exposing SkiaSharp types (#686 stage 4); as C# 14 extension members they keep their spelling.
    /// </summary>
    public static class GraphicsSkiaExtensions
    {
        extension (Graphics)
        {
            /// <summary>
            /// Creates a Graphics object that draws onto an existing SkiaSharp canvas, such as an <c>SKSvgCanvas</c>, an
            /// <c>SKDocument</c> page or an <c>SKPictureRecorder</c>'s canvas. A Majorsilence.Forms extension;
            /// System.Drawing has no equivalent.
            /// </summary>
            /// <param name="canvas">The canvas to draw onto. The caller keeps ownership: disposing the Graphics does not
            /// dispose the canvas. Disposing it undoes the clip it set, but not a <see cref="Graphics.Transform"/> or
            /// <see cref="Graphics.PageUnit"/> it applied, so wrap the drawing in <c>canvas.Save ()</c>/<c>canvas.RestoreToCount ()</c>
            /// if the canvas is used again afterwards.</param>
            /// <param name="dpi">How many canvas units make an inch. It sets <see cref="Graphics.DpiX"/> and
            /// <see cref="Graphics.DpiY"/>, the size fonts are drawn at, and the scale <see cref="Graphics.PageUnit"/> applies.
            /// The default, 96, is the figure a screen and <see cref="Font.PixelSize"/> use.</param>
            /// <remarks>The canvas's current matrix is taken as the device origin, as a control's client origin is:
            /// <see cref="Graphics.Transform"/> starts as identity relative to it.</remarks>
            /// <exception cref="ArgumentNullException"><paramref name="canvas"/> is null.</exception>
            /// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is not a positive, finite number.</exception>
            public static Graphics FromCanvas (SKCanvas canvas, float dpi = 96f)
            {
                Guard.ThrowIfNull (canvas);
                if (!(dpi > 0f) || float.IsInfinity (dpi))
                    throw new ArgumentOutOfRangeException (nameof (dpi), dpi, "The resolution must be a positive, finite number.");

                return new Graphics (new RenderCanvas (canvas), ownsCanvas: false) { UnitsPerInch = dpi };
            }
        }

        extension (Graphics graphics)
        {
            /// <summary>Measures the size of the specified string using the given typeface and size.</summary>
            /// <remarks>A <paramref name="fontSize"/> of zero or less means the theme's font size.</remarks>
            public SizeF MeasureString (string text, SKTypeface font, int fontSize = -1)
            {
                if (string.IsNullOrEmpty (text)) return SizeF.Empty;
                var sz = fontSize <= 0
                    ? TextMeasurer.MeasureText (text, RenderTypeface.From (font), Theme.FontSize)
                    : TextMeasurer.MeasureText (text, RenderTypeface.From (font), fontSize);
                return new SizeF (sz.Width, sz.Height);
            }

            /// <summary>Measures the string constrained to a maximum width.</summary>
            /// <remarks>
            /// A <paramref name="maxWidth"/> of zero or less means UNBOUNDED, not "wrap at zero". That is GDI+'s convention,
            /// and callers rely on it: <c>Graphics.MeasureString (text, font)</c> is itself specified as passing a layout
            /// area of <c>SizeF (0, 0)</c>, so any library that funnels its measurement through one constrained overload
            /// passes 0 to mean "no limit". Taking the 0 literally wrapped every string to one grapheme per line, which
            /// turned auto-sized controls into tall narrow slivers rather than merely mis-measuring them.
            /// </remarks>
            public SizeF MeasureString (string text, SKTypeface font, int maxWidth, int fontSize = -1)
            {
                if (string.IsNullOrEmpty (text)) return SizeF.Empty;
                var proposed = new Size (maxWidth > 0 ? maxWidth : int.MaxValue, int.MaxValue);
                var sz = fontSize <= 0
                    ? TextMeasurer.MeasureText (text, RenderTypeface.From (font), Theme.FontSize, proposed)
                    : TextMeasurer.MeasureText (text, RenderTypeface.From (font), fontSize, proposed);
                return new SizeF (sz.Width, sz.Height);
            }

            /// <summary>Draws a string with the given typeface, at the theme's font size, and colour.</summary>
            public void DrawString (string text, SKTypeface font, SKColor color, float x, float y)
            {
                if (graphics.Render?.SkiaCanvas is not { } canvas || string.IsNullOrEmpty (text)) return;
                using var skFont = new SKFont (font, Theme.FontSize);
                using var paint = new SKPaint { Color = color };
                canvas.DrawText (text, x, y + Theme.FontSize, SKTextAlign.Left, skFont, paint);
            }

            /// <summary>Draws a string within bounds with the given typeface and colour, clipped to them.</summary>
            public void DrawString (string text, SKTypeface font, SKColor color, RectangleF bounds)
            {
                if (graphics.Render is not { } render || string.IsNullOrEmpty (text)) return;
                var saved = render.Save ();
                render.ClipRect (bounds);
                graphics.DrawString (text, font, color, bounds.Left, bounds.Top);
                render.RestoreToCount (saved);
            }
        }
    }
}

namespace Majorsilence.Forms.Printing
{
    /// <summary>The SkiaSharp view of a print page (#686 stage 4).</summary>
    public static class PrintPageSkiaExtensions
    {
        // One per page, so a handler that reads the property twice gets the same surface and DPI.
        private static readonly ConditionalWeakTable<PrintPageEventArgs, Majorsilence.Forms.Drawing.SkiaGraphics> surfaces = new ();

        extension (PrintPageEventArgs e)
        {
            /// <summary>Gets the page as a <see cref="Majorsilence.Forms.Drawing.SkiaGraphics"/>, at the page's resolution.</summary>
            /// <remarks>
            /// The lower-level surface behind <see cref="PrintPageEventArgs.Graphics"/>, for callers that want Skia directly.
            /// Both draw onto the same canvas.
            /// </remarks>
            public Majorsilence.Forms.Drawing.SkiaGraphics SkiaGraphics => GetSkiaGraphics (e);
        }

        /// <summary>The page as a <see cref="Majorsilence.Forms.Drawing.SkiaGraphics"/>; the same as the <c>SkiaGraphics</c> extension property.</summary>
        public static Majorsilence.Forms.Drawing.SkiaGraphics GetSkiaGraphics (PrintPageEventArgs e)
        {
            Guard.ThrowIfNull (e);

            return surfaces.GetValue (e, static args => {
                var canvas = args.Graphics.Render?.SkiaCanvas
                    ?? throw new InvalidOperationException ("The page has no drawing surface.");
                var dpi = args.Graphics.UnitsPerInch;
                return new Majorsilence.Forms.Drawing.SkiaGraphics (canvas) { DpiX = dpi, DpiY = dpi };
            });
        }
    }
}
