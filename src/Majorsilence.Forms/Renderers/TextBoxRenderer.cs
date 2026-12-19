using System.Drawing;
using Majorsilence.Forms.SpellCheck;
using Majorsilence.Forms.Drawing.Rendering;
using SkiaSharp;
using Topten.RichTextKit;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Represents a class that can render a TextBox.
    /// </summary>
    public class TextBoxRenderer : Renderer<TextBox>
    {
        // Wavy underline geometry, in logical pixels - a shallow sine-like zig-zag reminiscent of the
        // squiggle most word processors and browsers use for spelling errors.
        private const float SquiggleAmplitude = 1.5f;
        private const float SquigglePeriod = 4f;
        private static readonly Color SquiggleColor = Color.FromArgb (0xE8, 0x1E, 0x1E);

        /// <inheritdoc/>
        protected override void Render (TextBox control, PaintEventArgs e)
        {
            // What the document lays out: the placeholder only while unfocused (TXT-27), so a focused
            // empty box draws its caret and nothing under it.
            var text = control.document.DisplayText;

            // Bail early if we don't need to draw anything
            if (text.Length == 0 && !control.Selected)
                return;

            // Laid out a paragraph at a time, and only the paragraphs in view are drawn (#690).
            var laid_out = control.document.GetLayout ();

            control.UpdateScrollBars (laid_out.MeasuredWidth, laid_out.MeasuredHeight);

            e.Canvas.Save ();
            e.Render.Clip (control.PaddedClientRectangle);

            if (text.Length > 0)
                laid_out.Paint (e.Render, GetTextOrigin (control), GetTextSelection (control));

            // Only tokenizes/looks up misspellings when a checker is attached to this control (the
            // attachment dictionary lookup is the only cost otherwise) - see TextBoxSpellCheck.
            if (control.Text.Length > 0 && TextBoxSpellCheck.GetSpellChecker (control) != null)
                DrawMisspellingSquiggles (control, e.Render);

            if (control.Selected) {
                var caret = control.CaretRectangle (GetCursorIndex (control));
                e.Render.DrawRectangle (caret, Theme.ForegroundColor);
            }

            e.Canvas.Restore ();
        }

        // Draws a wavy red underline beneath each misspelled word currently in the TextBox's text.
        private static void DrawMisspellingSquiggles (TextBox control, RenderCanvas canvas)
        {
            var ranges = TextBoxSpellCheck.GetMisspelledRanges (control);

            if (ranges.Count == 0)
                return;

            foreach (var range in ranges) {
                // The ranges are UTF-16 indices of the text, which CaretRectangle takes and lays the caret out from.
                var startRect = control.CaretRectangle (range.Start);
                var endRect = control.CaretRectangle (range.End);

                // A word that wraps across lines would have a start Y above the end Y; skip drawing a
                // (visually wrong) single straight span in that rare case rather than drawing garbage.
                if (startRect.IsEmpty || endRect.IsEmpty || startRect.Top != endRect.Top)
                    continue;

                var left = startRect.Left;
                var right = endRect.Left;

                if (right <= left)
                    continue;

                var baseline = startRect.Bottom;

                using var path = BuildSquigglePath (left, right, baseline);
                canvas.DrawPath (path, SquiggleColor, thickness: 1);
            }
        }

        // Builds a horizontal zig-zag SKPath between x=left and x=right at the given baseline y.
        private static SKPath BuildSquigglePath (float left, float right, float baseline)
        {
            var path = new SKPath ();
            SkiaCalls.MoveTo (path, left, baseline);

            var x = left;
            var up = true;

            while (x < right) {
                var nextX = Math.Min (x + SquigglePeriod, right);
                var y = baseline + (up ? -SquiggleAmplitude : SquiggleAmplitude);

                SkiaCalls.LineTo (path, nextX, y);

                x = nextX;
                up = !up;
            }

            return path;
        }

        /// <summary>
        /// Gets the TextBox's font size.
        /// </summary>
        protected int GetCurrentFontSize (TextBox control) => control.CurrentFontSize;

        /// <summary>
        /// Gets the current index of the TextBox cursor.
        /// </summary>
        protected int GetCursorIndex (TextBox control) => control.document.CursorIndex;

        /// <summary>
        /// Gets the TextBox's text block.
        /// </summary>
        internal TextBlock GetTextBlock (TextBox control) => control.document.GetTextBlock ();

        /// <summary>
        /// Gets the TextBox's text origin.
        /// </summary>
        protected Point GetTextOrigin (TextBox control) => control.TextOrigin;

        /// <summary>
        /// Gets the TextBox's text seleection.
        /// </summary>
        /// <remarks>An unfocused box with <see cref="TextBoxBase.HideSelection"/> set paints no
        /// highlight, while keeping the selection itself (finding <c>TXT-07</c>) -- that property is
        /// the absence of ES_NOHIDESEL, which controls the painting and nothing else. An editor that
        /// sets <c>HideSelection = false</c> to keep the highlight visible now gets it.</remarks>
        protected TextSelection GetTextSelection (TextBox control)
            => !control.ShowsSelection ? TextSelection.Empty : control.document.GetTextSelection ();

        /// <summary>
        /// Updates the TextBox's scroll bars.
        /// </summary>
        internal void UpdateScrollBars (TextBox control, TextBlock block) => control.UpdateScrollBars (block.MeasuredWidth, block.MeasuredHeight);
    }
}
