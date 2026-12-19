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
