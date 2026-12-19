using System.Drawing;
using SkiaSharp;
using Topten.RichTextKit;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>How glyphs are rasterised: a <c>Graphics.TextRenderingHint</c> other than <c>SystemDefault</c>.</summary>
    internal readonly record struct RenderGlyphs (RenderFontEdging Edging, RenderFontHinting Hinting);

    // Text for Graphics, in Drawing.Common's own types (#686 stage 3). Layout and painting are TextPainter's, which the
    // core's SkiaTextExtensions also draws through, so Graphics and the controls cannot disagree.
    internal sealed partial class RenderCanvas
    {
        // One instance per rasterisation, shared: RichTextKit reads the options during Paint and keeps no reference.
        private static readonly TextPaintOptions?[] glyph_options = new TextPaintOptions?[3 * 4];

        private static TextPaintOptions? PaintOptions (RenderGlyphs? glyphs)
        {
            if (glyphs is not { } g)
                return null;

            ref var slot = ref glyph_options[(int)g.Edging * 4 + (int)g.Hinting];
            return slot ??= new TextPaintOptions { Edging = g.Edging.ToSkia (), Hinting = g.Hinting.ToSkia () };
        }

        /// <summary>
        /// Lays <paramref name="text"/> out to <paramref name="bounds"/>' width and paints it in <paramref name="color"/>,
        /// with font fallback, clipped to the box and aligned in it. The vertical alignment spells top, middle and bottom as
        /// Left, Center and Right.
        /// </summary>
        public void DrawText (string text, Font font, int fontSize, Rectangle bounds, Color color, RenderTextAlign horizontal,
            RenderTextAlign vertical, int? maxLines, bool ellipsis, RenderGlyphs? glyphs)
        {
            var align = horizontal switch {
                RenderTextAlign.Left => TextAlignment.Left,
                RenderTextAlign.Center => TextAlignment.Center,
                _ => TextAlignment.Right,
            };

            TextPainter.DrawBox (canvas, text, font.GetSKTypeface (), fontSize, bounds, SystemColorPalette.ToSKColor (color), align,
                vertical.ToSkia (), -1, -1, default, maxLines, ellipsis, PaintOptions (glyphs), 0, TextDirection.Auto);
        }

        /// <summary>The core's text box: a typeface handle and all of <see cref="TextPainter"/>'s box options.</summary>
        public void DrawTextBox (string text, RenderTypeface font, int fontSize, Rectangle bounds, Color color, RenderTextAlignment horizontal,
            RenderTextAlign vertical, int selectionStart, int selectionEnd, Color selectionColor, int? maxLines, bool ellipsis,
            RenderGlyphs? glyphs, int decoration, RenderTextDirection direction)
            => TextPainter.DrawBox (canvas, text, font.SkiaTypeface, fontSize, bounds, SystemColorPalette.ToSKColor (color), TextLayoutEngine.ToSkia (horizontal),
                vertical.ToSkia (), selectionStart, selectionEnd, SystemColorPalette.ToSKColor (selectionColor), maxLines, ellipsis,
                PaintOptions (glyphs), decoration, TextLayoutEngine.ToSkia (direction));

        [System.ThreadStatic]
        private static SKPaint? t_glyph_paint;

        /// <summary>
        /// Draws <paramref name="text"/> unshaped, left aligned on the baseline at (<paramref name="x"/>, <paramref name="y"/>),
        /// antialiased: a plain run of glyphs, as <c>SKCanvas.DrawText</c> draws it.
        /// </summary>
        public void DrawText (string text, float x, float y, RenderFont font, Color color)
        {
            var paint = t_glyph_paint ??= new SKPaint { IsAntialias = true };
            paint.Color = SystemColorPalette.ToSKColor (color);
            canvas.DrawText (text, x, y, SKTextAlign.Left, font.SkiaFont, paint);
        }

        /// <summary>
        /// Paints a laid-out block at <paramref name="location"/> with the default glyphs; with <paramref name="centreIn"/>,
        /// each line centred in that width on a whole pixel (see <see cref="TextPainter.Paint"/>).
        /// </summary>
        public void PaintTextBlock (RenderTextBlock block, Point location, int? centreIn)
            => TextPainter.Paint (canvas, block.SkiaBlock, location, TextPainter.DefaultOptions, centreIn);

        /// <summary>
        /// Paints a laid-out block at <paramref name="location"/>, a fraction of a pixel down if need be. With
        /// <paramref name="selected"/>, code points <paramref name="selectionStart"/> to <paramref name="selectionEnd"/> get
        /// <paramref name="selectionColor"/> behind them and, when given, are drawn again in <paramref name="selectedTextColor"/>.
        /// </summary>
        public void DrawTextBlock (RenderTextBlock block, PointF location, bool selected, int selectionStart, int selectionEnd,
            Color selectionColor, Color? selectedTextColor)
        {
            var at = new SKPoint (location.X, location.Y);
            var options = selected
                ? TextPainter.SelectionOptions (selectionStart, selectionEnd, SystemColorPalette.ToSKColor (selectionColor))
                : TextPainter.DefaultOptions;

            block.SkiaBlock.Paint (canvas, at, options);

            if (selected && selectedTextColor is { } text_colour)
                TextPainter.RepaintSelected (canvas, block.SkiaBlock, at, selectionStart, selectionEnd, SystemColorPalette.ToSKColor (text_colour));
        }

        /// <summary>
        /// Draws one unwrapped run of <paramref name="text"/> with its top-left at (<paramref name="x"/>, <paramref name="y"/>)
        /// in a shader brush, at <paramref name="scale"/> times the font's pixel size. No font fallback: a gradient or texture
        /// brush has no single colour to hand the layout engine.
        /// </summary>
        public void DrawTextRun (string text, Font font, float scale, Brush brush, float x, float y, RenderGlyphs? glyphs)
        {
            var skFont = scale == 1f ? font.GetSKFont () : font.GetScaledSKFont (font.PixelSize * scale);

            // The cached font belongs to the Font, so a rasterisation other than the default goes on a copy.
            SKFont? owned = null;
            if (glyphs is { } g) {
                skFont = owned = new SKFont (skFont.Typeface, skFont.Size) { Subpixel = skFont.Subpixel };
                skFont.Edging = g.Edging.ToSkia ();
                skFont.Hinting = g.Hinting.ToSkia ();
            }

            using var owned_font = owned;
            using var paint = brush.CreatePaint ();

            // (x, y) is the TOP-LEFT of the text, as in GDI+, but Skia draws from the baseline -- so the baseline sits one
            // ascent below the top, not one em. The two are close enough that the em was not obviously wrong, but it
            // disagreed with the line height MeasureString reports, so text asked to centre vertically landed a few pixels
            // low. Skia's ascent is negative (up from the baseline), hence the negation.
            canvas.DrawText (text, x, y - skFont.Metrics.Ascent, SKTextAlign.Left, skFont, paint);
        }

        /// <summary>Fills <paramref name="rect"/> with <paramref name="brush"/>'s own paint, clipped to <paramref name="clip"/>: a mnemonic's underline.</summary>
        public void FillUnderline (Brush brush, RectangleF rect, RectangleF clip)
        {
            using var paint = brush.CreatePaint ();
            paint.Style = SKPaintStyle.Fill;

            canvas.Save ();
            canvas.ClipRect (clip.ToSkia ());
            canvas.DrawRect (rect.X, rect.Y, rect.Width, rect.Height, paint);
            canvas.Restore ();
        }

        /// <summary>
        /// A dotted 1px outline just inside <paramref name="rect"/> in <paramref name="color"/>, the dash phased from
        /// <c>(X + Y) % 2</c> so adjacent rectangles tile (upstream's focus rectangle).
        /// </summary>
        public void DrawFocusDots (Rectangle rect, Color color)
        {
            using var paint = new SKPaint { Color = SystemColorPalette.ToSKColor (color), Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
            paint.PathEffect = SKPathEffect.CreateDash ([1, 1], (rect.X + rect.Y) % 2);

            // Inside the rectangle, not around it: a 10x10 focus rect strokes 0..9, not 0..10.
            var right = System.Math.Max (rect.Left, rect.Right - 1);
            var bottom = System.Math.Max (rect.Top, rect.Bottom - 1);

            canvas.DrawRect (new SKRect (rect.Left, rect.Top, right, bottom), paint);
        }
    }
}
