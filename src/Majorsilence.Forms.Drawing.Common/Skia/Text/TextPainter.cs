using System;
using System.Drawing;
using SkiaSharp;
using Topten.RichTextKit;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// Paints laid-out text blocks: on GDI's grid when centred, with a selection, and with selected text repainted in
    /// the selection's own colour. Moved from the core's <c>SkiaTextExtensions</c> (#686 stage 2).
    /// </summary>
    internal static class TextPainter
    {
        /// <summary>Subpixel antialiasing, no selection: how text is painted unless a caller asks otherwise.</summary>
        internal static readonly TextPaintOptions DefaultOptions = new () { Edging = SKFontEdging.SubpixelAntialias };

        /// <summary>The default options with the characters from <paramref name="start"/> to <paramref name="end"/> highlighted.</summary>
        internal static TextPaintOptions SelectionOptions (int start, int end, SKColor background) => new () {
            Edging = SKFontEdging.SubpixelAntialias,
            Selection = new TextRange (start, end),
            SelectionColor = background
        };

        /// <summary>
        /// Lays <paramref name="text"/> out to <paramref name="bounds"/>' width and paints it there, clipped to the box and
        /// aligned in it; the core's <c>SkiaTextExtensions.DrawText</c> and <c>Graphics</c> both draw text through here.
        /// The vertical alignment spells top, middle and bottom as Left, Center and Right (see
        /// <see cref="VerticalTextOrigin"/>); the selection colour is read only when there is a selection.
        /// </summary>
        /// <remarks>
        /// Layout height is deliberately unconstrained (bounds.Height is not passed through): a control shorter than one
        /// line's natural height (a common WinForms designer default -- an 8.25pt-font Label is typically 13px tall, a
        /// couple pixels short of that font's own line height) must still draw its text, matching real WinForms/GDI+
        /// (which draws and lets it overflow slightly rather than refusing to draw at all). RichTextKit's TextBlock treats
        /// MaxHeight as a hard layout budget: if even the first line doesn't fit, it lays out zero lines rather than the
        /// first line and would-be overflow, so passing the control's real (short) height here silently produced
        /// completely invisible text. The clip to bounds below still constrains what's actually visible to bounds, so
        /// nothing paints outside the control regardless.
        /// </remarks>
        internal static void DrawBox (SKCanvas canvas, string text, SKTypeface font, int fontSize, Rectangle bounds, SKColor color,
            TextAlignment horizontal, SKTextAlign vertical, int selectionStart, int selectionEnd, SKColor selectionColor,
            int? maxLines, bool ellipsis, TextPaintOptions? paintOptions, int decoration, TextDirection direction)
        {
            if (string.IsNullOrWhiteSpace (text))
                return;

            var align = GridAlignment (horizontal, out var centre);
            var tb = TextLayoutEngine.CreateTextBlock (text, font, fontSize, new Size (bounds.Width, int.MaxValue), align, color, maxLines, ellipsis,
                rasterisation: paintOptions is null ? -1 : ((int)paintOptions.Edging << 4) | (int)paintOptions.Hinting, decoration: decoration, direction: direction).SkiaBlock;
            var location = bounds.Location;

            location.Y = VerticalTextOrigin (vertical, bounds, (int)tb.MeasuredHeight);

            TextPaintOptions options;
            if (selectionStart >= 0 && selectionEnd >= 0 && selectionStart != selectionEnd) {
                options = SelectionOptions (selectionStart, selectionEnd, selectionColor);
            } else {
                options = paintOptions ?? DefaultOptions;
            }

            canvas.Save ();
            canvas.ClipRect (bounds.ToSkia ());
            Paint (canvas, tb, location, options, centre ? bounds.Width : null);
            canvas.Restore ();
        }

        /// <summary>
        /// Computes the Y coordinate at which a text block of the given measured height should be painted so that it is
        /// vertically aligned within <paramref name="bounds"/>, never pushing the top of the text above
        /// <paramref name="bounds"/>.Top.
        /// </summary>
        /// <remarks>
        /// The clamp matters when the text's natural line height exceeds the control height: a common WinForms designer
        /// default is a control a couple of pixels shorter than its font's line box (e.g. a 12pt selected item in a ~28px
        /// DropDownList), and RichTextKit can report a more generous, leading-inclusive line height than GDI. Without the
        /// clamp, centering (or bottom-aligning) produces a negative offset that paints the glyph caps above the top edge,
        /// where the clip to bounds shaves them off -- the visible symptom being a selected item whose letters are sliced
        /// along the top. Real WinForms/GDI+ never top-clips: it keeps the caps and lets the descenders overflow the
        /// bottom. Clamping to bounds.Top reproduces that -- the text top-aligns when it cannot fit, so the caps stay fully
        /// visible and only the bottom overflows (and is clipped, as before).
        /// </remarks>
        internal static int VerticalTextOrigin (SKTextAlign vertical, Rectangle bounds, int measuredHeight)
        {
            // Top, middle and bottom are spelled Left, Center and Right (the core's TextMeasurer.GetVerticalAlign).
            if (vertical == SKTextAlign.Right)                                   // bottom-aligned
                return Math.Max (bounds.Top, bounds.Bottom - measuredHeight);
            if (vertical == SKTextAlign.Center)                                 // middle-aligned
                return bounds.Top + Math.Max (0, (bounds.Height - measuredHeight) / 2);
            return bounds.Top;                                                  // top-aligned
        }

        // A ported app's text is on GDI's pixel grid (GdiTextLayout), where every line is a whole number of pixels wide.
        // GDI centres each line on a whole pixel, rounding odd slack down (DT_CENTER halves it in integer arithmetic);
        // RichTextKit centres by halving it exactly, so a line with odd slack sat half a pixel right, every stem smeared
        // across two columns. So centred text is laid out left aligned and each line painted where GDI centres it.
        internal static RenderTextAlignment GridAlignment (RenderTextAlignment alignment, out bool centre)
        {
            centre = alignment == RenderTextAlignment.Center && GdiTextLayout.Applies;
            return centre ? RenderTextAlignment.Left : alignment;
        }

        internal static TextAlignment GridAlignment (TextAlignment alignment, out bool centre)
        {
            centre = alignment == TextAlignment.Center && GdiTextLayout.Applies;
            return centre ? TextAlignment.Left : alignment;
        }

        /// <summary>
        /// Paints <paramref name="tb"/> at <paramref name="location"/>; with <paramref name="centreIn"/>, each line
        /// centred in that width on a whole pixel.
        /// </summary>
        /// <remarks>
        /// A ported app's text is on GDI's pixel grid (<see cref="GdiTextLayout"/>), where every line is a whole number
        /// of pixels wide. GDI centres each line on a whole pixel, rounding odd slack down (DT_CENTER halves it in
        /// integer arithmetic); RichTextKit centres by halving it exactly, so a line with odd slack sat half a pixel
        /// right, every stem smeared across two columns. So centred text is laid out left aligned and each line is
        /// painted where GDI centres it.
        /// </remarks>
        internal static void Paint (SKCanvas canvas, TextBlock tb, Point location, TextPaintOptions options, int? centreIn)
        {
            if (centreIn is not int width || tb.Lines.Count == 0) {
                tb.Paint (canvas, new SKPoint (location.X, location.Y), options);
                return;
            }

            var lines = tb.Lines;

            for (var i = 0; i < lines.Count; i++) {
                var line = lines[i];
                var slack = width - (int) Math.Round (line.Width);
                var offset = slack >= 0 ? slack / 2 : -(-slack / 2);

                // Each line's own band; the first and last are open above and below, so no ink is lost there.
                var top = i == 0 ? float.MinValue / 4 : location.Y + line.YCoord;
                var bottom = i == lines.Count - 1 ? float.MaxValue / 4 : location.Y + line.YCoord + line.Height;

                canvas.Save ();
                canvas.ClipRect (new SKRect (float.MinValue / 4, top, float.MaxValue / 4, bottom));
                tb.Paint (canvas, new SKPoint (location.X + offset, location.Y), options);
                canvas.Restore ();
            }
        }

        /// <summary>
        /// Draws the characters from <paramref name="start"/> to <paramref name="end"/> again in <paramref name="colour"/>,
        /// clipped to them.
        /// </summary>
        /// <remarks>
        /// Upstream's edit control draws selected text in HighlightText: on a Highlight background the text's own (dark)
        /// colour all but vanished. The block is repainted through a colour filter, so each glyph keeps its antialiasing.
        /// </remarks>
        internal static void RepaintSelected (SKCanvas canvas, TextBlock block, SKPoint location, int start, int end, SKColor colour)
        {
            if (end < start)
                (start, end) = (end, start);

            using var region = new SKPath ();

            foreach (var line in block.Lines) {
                var line_start = line.Start;
                var line_end = line.Start + line.Length;

                if (line_end <= start || line_start >= end)
                    continue;

                var from = block.GetCaretInfo (new CaretPosition (Math.Max (start, line_start))).CaretXCoord;
                var to = block.GetCaretInfo (new CaretPosition (Math.Min (end, line_end))).CaretXCoord;

                if (to < from)
                    (from, to) = (to, from);

                SkiaCalls.AddRect (region, new SKRect (location.X + from, location.Y + line.YCoord, location.X + to, location.Y + line.YCoord + line.Height));
            }

            if (region.IsEmpty)
                return;

            using var paint = new SKPaint { ColorFilter = SKColorFilter.CreateBlendMode (colour, SKBlendMode.SrcIn) };

            canvas.Save ();
            canvas.ClipPath (region, antialias: false);
            canvas.SaveLayer (paint);
            block.Paint (canvas, location, DefaultOptions);
            canvas.Restore ();
            canvas.Restore ();
        }
    }
}
