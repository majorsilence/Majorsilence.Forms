using System.Drawing;
using Majorsilence.Forms.Drawing.Rendering;
using SkiaSharp;
using Topten.RichTextKit;

namespace Majorsilence.Forms
{
    /// <summary>
    /// A collection of extension methods to facilitate text drawing operations.
    /// </summary>
    internal static class SkiaTextExtensions
    {
        private static readonly TextPaintOptions _defaultPaintOptions = TextPainter.DefaultOptions;

        /// <summary>
        /// Narrows a wrapping text box to the whole lines that fit, as upstream's
        /// <c>TextFormatFlags.TextBoxControl</c> does: <c>ControlPaint.CreateTextFormatFlags</c> ORs
        /// <c>WordBreak | TextBoxControl</c> for Label and the whole button family, so a last line that would
        /// only be partly visible is not drawn and the lines that remain are aligned as the control asks.
        /// Returns the box and an alignment re-pinned to its top row, ready for the clip in the draw call to
        /// hide the rest. Text that fits, or a control shorter than a single line (which keeps the
        /// top-clamped path, see <see cref="VerticalTextOrigin"/>), comes back unchanged.
        /// </summary>
        internal static (Rectangle Bounds, ContentAlignment Alignment) WholeLineBox (string text, SKTypeface font, int fontSize, Rectangle bounds, ContentAlignment alignment)
        {
            var wrapped = TextMeasurer.MeasureText (Mnemonics.Strip (text), font, fontSize, new Size (bounds.Width, int.MaxValue)).Height;
            var line = TextMeasurer.MeasureText ("X", font, fontSize).Height;
            var whole_lines = line > 0 ? (int) (bounds.Height / line) : 0;

            if (wrapped <= bounds.Height || whole_lines < 1)
                return (bounds, alignment);

            var visible = (int) (whole_lines * line);
            var top = TextMeasurer.GetVerticalAlign (alignment) switch {
                SKTextAlign.Left => bounds.Top,
                SKTextAlign.Right => bounds.Bottom - visible,
                _ => bounds.Top + ((bounds.Height - visible) / 2),
            };

            var top_row = alignment switch {
                ContentAlignment.MiddleLeft or ContentAlignment.BottomLeft => ContentAlignment.TopLeft,
                ContentAlignment.MiddleRight or ContentAlignment.BottomRight => ContentAlignment.TopRight,
                ContentAlignment.MiddleCenter or ContentAlignment.BottomCenter => ContentAlignment.TopCenter,
                _ => alignment,
            };

            return (new Rectangle (bounds.X, top, bounds.Width, visible), top_row);
        }

        /// <summary>A control's text box narrowed to whole lines, using the control's effective font.</summary>
        internal static (Rectangle Bounds, ContentAlignment Alignment) WholeLineBox (Control control, string text, Rectangle bounds, ContentAlignment alignment)
            => WholeLineBox (text, control.GetEffectiveFont (), control.LogicalToDeviceUnits (control.GetEffectiveFontSize ()), bounds, alignment);

        /// <inheritdoc cref="TextPainter.VerticalTextOrigin"/>
        internal static int VerticalTextOrigin (SKTextAlign vertical, Rectangle bounds, int measuredHeight)
            => TextPainter.VerticalTextOrigin (vertical, bounds, measuredHeight);

        /// <summary>
        /// Draws a string of text.
        /// </summary>
        /// <remarks>The control font's Underline and Strikeout are drawn, as upstream draws a control's text in
        /// an underlined or struck-out font.</remarks>
        public static void DrawText (this RenderCanvas canvas, string text, Rectangle bounds, Control control, ContentAlignment alignment, int selectionStart = -1, int selectionEnd = -1, Color? selectionColor = null, int? maxLines = null, bool ellipsis = false)
            => DrawText (canvas, text, control.GetEffectiveFont (), control.LogicalToDeviceUnits (control.GetEffectiveFontSize ()), bounds, control.Enabled ? control.GetEffectiveForegroundColor () : control.DisabledForeColor, alignment, selectionStart, selectionEnd, selectionColor, maxLines, ellipsis, paintOptions: null, TextMeasurer.DecorationOf (control.Font), TextMeasurer.ReadingDirectionOf (control));

        /// <summary>
        /// Draws a string of text.
        /// </summary>
        public static void DrawText (this RenderCanvas canvas, string text, SKTypeface font, int fontSize, Rectangle bounds, Color color, ContentAlignment alignment, int selectionStart = -1, int selectionEnd = -1, Color? selectionColor = null, int? maxLines = null, bool ellipsis = false)
            => DrawText (canvas, text, font, fontSize, bounds, color, alignment, selectionStart, selectionEnd, selectionColor, maxLines, ellipsis, paintOptions: null);

        /// <summary>
        /// Draws a string of text with caller-chosen glyph rasterisation; null means the library default.
        /// <c>Graphics.TextRenderingHint</c> reaches the text through here (GFX-08).
        /// </summary>
        internal static void DrawText (RenderCanvas canvas, string text, SKTypeface font, int fontSize, Rectangle bounds, Color color, ContentAlignment alignment, int selectionStart, int selectionEnd, Color? selectionColor, int? maxLines, bool ellipsis, TextPaintOptions? paintOptions, int decoration = 0, TextDirection direction = TextDirection.Auto)
        {
            // The theme's selection colour only when there is a selection to paint (TextPainter.DrawBox).
            var selection = selectionStart >= 0 && selectionEnd >= 0 && selectionStart != selectionEnd
                ? selectionColor ?? Theme.TextSelectionBackgroundColor
                : default;

            TextPainter.DrawBox (canvas.SkiaCanvas, text, font, fontSize, bounds, color.ToSKColor (), TextMeasurer.GetTextAlign (alignment), TextMeasurer.GetVerticalAlign (alignment),
                selectionStart, selectionEnd, selection.ToSKColor (), maxLines, ellipsis, paintOptions, decoration, direction);
        }

        private static TextAlignment GridAlignment (TextAlignment alignment, out bool centre)
            => TextPainter.GridAlignment (alignment, out centre);

        /// <summary>
        /// Draws a string of text, interpreting WinForms mnemonic prefixes, resolving the font and
        /// colour from the control (matching the control-based <see cref="DrawText(RenderCanvas, string, Rectangle, Control, ContentAlignment, int, int, System.Drawing.Color?, int?, bool)"/> overload).
        /// </summary>
        /// <remarks>The access key is underlined only while the control's form shows keyboard cues
        /// (<see cref="Control.ShowKeyboardCues"/>).</remarks>
        public static void DrawMnemonicText (this RenderCanvas canvas, string text, Rectangle bounds, Control control, ContentAlignment alignment, int? maxLines = null, bool ellipsis = false)
            => canvas.DrawMnemonicText (text, control.GetEffectiveFont (), control.LogicalToDeviceUnits (control.GetEffectiveFontSize ()), bounds, control.Enabled ? control.GetEffectiveForegroundColor () : control.DisabledForeColor, alignment, maxLines, ellipsis, control.ShowKeyboardCues, TextMeasurer.DecorationOf (control.Font), TextMeasurer.ReadingDirectionOf (control));

        /// <summary>
        /// Draws a string of text, interpreting WinForms mnemonic prefixes: an ampersand marks the
        /// following character as the access key (drawn underlined), and a doubled ampersand is a
        /// literal ampersand.
        /// </summary>
        public static void DrawMnemonicText (this RenderCanvas canvas, string text, SKTypeface font, int fontSize, Rectangle bounds, Color color, ContentAlignment alignment, int? maxLines = null, bool ellipsis = false)
            => canvas.DrawMnemonicText (text, font, fontSize, bounds, color, alignment, maxLines, ellipsis, underline: true);

        // As above; with underline false the access key is drawn like the rest of the text, as upstream
        // draws it while keyboard cues are hidden. The ampersands are still interpreted.
        internal static void DrawMnemonicText (this RenderCanvas canvas, string text, SKTypeface font, int fontSize, Rectangle bounds, Color color, ContentAlignment alignment, int? maxLines, bool ellipsis, bool underline, int decoration = 0, TextDirection direction = TextDirection.Auto)
        {
            if (string.IsNullOrWhiteSpace (text))
                return;

            var display = Mnemonics.Parse (text, out var mnemonicIndex);

            if (!underline)
                mnemonicIndex = -1;

            if (string.IsNullOrEmpty (display))
                return;

            // See the matching comment in DrawText above: height is deliberately unconstrained so a
            // control shorter than one line's natural text height still draws (clipped by
            // canvas.Clip(bounds) below, not by refusing to lay out any text at all).
            var align = GridAlignment (TextMeasurer.GetTextAlign (alignment), out var centre);
            var tb = TextMeasurer.CreateTextBlock (display, font, fontSize, new Size (bounds.Width, int.MaxValue), align, color, maxLines, ellipsis, mnemonicIndex, decoration: decoration, direction: direction);
            var location = bounds.Location;
            var vertical = TextMeasurer.GetVerticalAlign (alignment);

            location.Y = VerticalTextOrigin (vertical, bounds, (int)tb.MeasuredHeight);

            canvas.Save ();
            canvas.Clip (bounds);
            TextPainter.Paint (canvas.SkiaCanvas, tb, location, _defaultPaintOptions, centre ? bounds.Width : null);
            canvas.Restore ();
        }

        /// <summary>
        /// Draws a block of text.
        /// </summary>
        public static void DrawTextBlock (this RenderCanvas canvas, TextBlock block, Point location, TextSelection selection)
            => DrawTextBlock (canvas, block, new SKPoint (location.X, location.Y), selection);

        // The location is a float: a paragraph of a text box's layout starts at a fraction of a pixel down the text, and the one
        // block it replaces drew its lines there (#690).
        internal static void DrawTextBlock (this RenderCanvas canvas, TextBlock block, SKPoint location, TextSelection selection)
        {
            TextPaintOptions options;

            if (!selection.IsEmpty ()) {
                options = TextPainter.SelectionOptions (selection.Start, selection.End, selection.Color.ToSKColor ());
            } else {
                options = _defaultPaintOptions;
            }

            block.Paint (canvas.SkiaCanvas, location, options);

            if (!selection.IsEmpty () && selection.TextColor is { } text_colour)
                TextPainter.RepaintSelected (canvas.SkiaCanvas, block, location, selection.Start, selection.End, text_colour.ToSKColor ());
        }

        /// <summary>
        /// Draws a single line of text.
        /// </summary>
        public static void DrawTextLine (this RenderCanvas canvas, string text, Rectangle bounds, Control control, ContentAlignment alignment, bool ellipsis = false)
            => DrawText (canvas, text, control.GetEffectiveFont (), control.LogicalToDeviceUnits (control.GetEffectiveFontSize ()), bounds, control.Enabled ? control.GetEffectiveForegroundColor () : control.DisabledForeColor, alignment, -1, -1, null, 1, ellipsis, paintOptions: null, direction: TextMeasurer.ReadingDirectionOf (control));
    }
}
