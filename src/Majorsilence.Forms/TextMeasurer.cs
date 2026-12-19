using System.Collections.Concurrent;
using System.Drawing;
using Majorsilence.Forms.Drawing.Rendering;
using SkiaSharp;
using Topten.RichTextKit;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Provides functions for measuring text and related operations.
    /// </summary>
    public static class TextMeasurer
    {
        // The layout engine (the block and size caches, LayOut, synthetic-bold spacing, emoji runs) is Drawing.Common's
        // TextLayoutEngine (#686 stage 2); these keep the names the core and its tests use.

        internal static float GdiBoldSpacing (SKTypeface font, int fontSize) => TextLayoutEngine.GdiBoldSpacing (font, fontSize);

        internal const int DecorationUnderline = TextLayoutEngine.DecorationUnderline;
        internal const int DecorationStrikeout = TextLayoutEngine.DecorationStrikeout;

        internal static int DecorationOf (Majorsilence.Forms.Drawing.Font? font) => TextLayoutEngine.DecorationOf (font);

        internal static TextBlock CreateTextBlock (string text, SKTypeface font, int fontSize, Size maxSize, TextAlignment alignment = TextAlignment.Auto, Color color = default, int? maxLines = null, bool ellipsis = false, int mnemonicIndex = -1, int rasterisation = -1, int decoration = 0, TextDirection direction = TextDirection.Auto)
            => TextLayoutEngine.CreateTextBlock (text, font, fontSize, maxSize, alignment, color.ToSKColor (), maxLines, ellipsis, mnemonicIndex, rasterisation, decoration, direction);

        internal static TextBlock CreateUnsharedTextBlock (string text, SKTypeface font, int fontSize, Size maxSize, TextAlignment alignment, Color color, int? maxLines)
            => TextLayoutEngine.CreateUnsharedTextBlock (text, font, fontSize, maxSize, alignment, color.ToSKColor (), maxLines);

        internal static int CachedBlockCount => TextLayoutEngine.CachedBlockCount;

        internal static int CachedLayoutCount => TextLayoutEngine.CachedLayoutCount;

        internal static void ClearTextBlockCache () => TextLayoutEngine.ClearTextBlockCache ();

        /// <summary>
        /// Finds the next word separator in the specified text.
        /// </summary>
        public static int FindNextSeparator (string text, int start, bool forward)
        {
            var len = text.Length;

            if (forward) {
                for (var i = start + 1; i < len; i++) {
                    if (IsWordSeparator (text[i]))
                        return i + 1;
                }

                return len;
            } else {
                for (var i = start - 1; i > 0; i--) {
                    if (IsWordSeparator (text[i - 1]))
                        return i;
                }

                return 0;
            }
        }

        /// <summary>
        /// Gets the cursor location at the specified code point.
        /// </summary>
        internal static Rectangle GetCursorLocation (string text, Rectangle bounds, SKTypeface font, int fontSize, Size maxSize, ContentAlignment alignment, int codePoint, int? maxLines = null)
        {
            // If there isn't any text the cursor height will be 0, so put a dummy character here
            if (string.IsNullOrWhiteSpace (text))
                text = "l";

            var tb = CreateTextBlock (text, font, fontSize, bounds.Size, GetTextAlign (alignment), maxLines: maxLines);

            try {
                var caret_rect = tb.GetCaretInfo (new CaretPosition (codePoint)).CaretRectangle;

                // We need to offset the caret to client bounds
                var vertical = GetVerticalAlign (alignment);

                if (vertical == SKTextAlign.Left)
                    return new Rectangle (bounds.X + (int)caret_rect.Left, bounds.Y + (int)caret_rect.Top, (int)caret_rect.Width, (int)caret_rect.Height);
                else if (vertical == SKTextAlign.Right)
                    return new Rectangle (bounds.X + (int)caret_rect.Left, bounds.Y + bounds.Bottom - (int)caret_rect.Height, (int)caret_rect.Width, (int)caret_rect.Height);

                // Centered
                return new Rectangle (bounds.X + (int)caret_rect.Left, bounds.Y + (int)caret_rect.Top + ((bounds.Height - (int)caret_rect.Height) / 2), (int)caret_rect.Width, (int)caret_rect.Height);
            } catch (ArgumentOutOfRangeException) {
                return Rectangle.Empty;
            }
        }

        /// <summary>
        /// Gets the cursor location at the specified code point.
        /// </summary>
        internal static Rectangle GetCursorLocation (TextBlock block, Point location, int codePoint, int fontSize)
            => GetCursorLocation (block, location, codePoint, fontSize, emptyLineHeight: 0);

        /// <summary>
        /// Gets the cursor location at the specified code point. With no text there is nothing to measure, so
        /// <paramref name="emptyLineHeight"/> (the height one line of this text would have) sizes the cursor the way a
        /// cursor on text is sized; zero falls back to a guess from <paramref name="fontSize"/>.
        /// </summary>
        internal static Rectangle GetCursorLocation (TextBlock block, Point location, int codePoint, int fontSize, int emptyLineHeight)
        {
            // If there isn't any text the cursor height will be 0, so size it from one line of text, or failing that from the font size
            if (block.MeasuredHeight == 0)
                return EmptyCursor (location, fontSize, emptyLineHeight);

            try {
                return CursorRectangle (block.GetCaretInfo (new CaretPosition (codePoint)).CaretRectangle, location);
            } catch (ArgumentOutOfRangeException) {
                return Rectangle.Empty;
            }
        }

        // The cursor of a text with nothing in it: sized from one line of its text, or failing that from the font size.
        internal static Rectangle EmptyCursor (Point location, int fontSize, int emptyLineHeight)
            => new Rectangle (location.X, location.Y + 1, 0, emptyLineHeight > 0 ? emptyLineHeight - 2 : fontSize + 2);

        // A caret rectangle of a block drawn at location, as a cursor: a pixel in from the line's top and bottom.
        internal static Rectangle CursorRectangle (SKRect caret_rect, Point location)
            => new Rectangle (location.X + (int)caret_rect.Left, location.Y + (int)caret_rect.Top + 1, (int)caret_rect.Width, (int)caret_rect.Height - 2);

        /// <summary>
        /// Gets the maximum carent index of the specified text.
        /// </summary>
        public static int GetMaxCaretIndex (string text)
        {
            var tb = new TextBlock ();

            tb.AddText (text, new Style ());

            return tb.CaretIndicies[tb.CaretIndicies.Count - 1];
        }

        /// <summary>
        /// The reading order a control's text is laid out in. A ported app's control reads as upstream's does: right to
        /// left when <see cref="Control.RightToLeft"/> is Yes (<c>DT_RTLREADING</c>), else left to right whatever its
        /// first letter. Elsewhere the first strong character decides, as it always has.
        /// </summary>
        /// <remarks>
        /// Measured on WinForms (.NET 10), 8.25pt labels: with RightToLeft.Yes ":Cheque Total" shows "Cheque Total:" at the
        /// right (the colon, a neutral before the first letter, takes the paragraph's direction), "-5.00" shows "5.00-" and
        /// "#1 Fee" shows "Fee #1", each pixel for pixel the reordered caption drawn left to right. With RightToLeft.No a
        /// caption beginning in Hebrew (":שלום") is still a left-to-right paragraph: the colon stays at the left.
        /// </remarks>
        internal static TextDirection ReadingDirectionOf (Control control)
        {
            if (!ControlPaint.UsesUpstreamGlyphs)
                return TextDirection.Auto;

            return control.RightToLeft == RightToLeft.Yes ? TextDirection.RTL : TextDirection.LTR;
        }

        internal static TextAlignment GetTextAlign (ContentAlignment alignment)
        {
            switch (alignment) {
                case ContentAlignment.TopLeft:
                case ContentAlignment.MiddleLeft:
                case ContentAlignment.BottomLeft:
                    return TextAlignment.Left;
                case ContentAlignment.TopCenter:
                case ContentAlignment.MiddleCenter:
                case ContentAlignment.BottomCenter:
                    return TextAlignment.Center;
                default:
                    return TextAlignment.Right;
            }
        }

        /// <summary>
        /// <paramref name="alignment"/> split into the seam's horizontal alignment and its vertical one, which spells top,
        /// middle and bottom as Left, Center and Right, as <see cref="GetVerticalAlign"/> does.
        /// </summary>
        internal static (Majorsilence.Forms.Drawing.Rendering.RenderTextAlign Horizontal, Majorsilence.Forms.Drawing.Rendering.RenderTextAlign Vertical) RenderAlignment (ContentAlignment alignment)
        {
            var horizontal = GetTextAlign (alignment) switch {
                TextAlignment.Left => Majorsilence.Forms.Drawing.Rendering.RenderTextAlign.Left,
                TextAlignment.Center => Majorsilence.Forms.Drawing.Rendering.RenderTextAlign.Center,
                _ => Majorsilence.Forms.Drawing.Rendering.RenderTextAlign.Right,
            };

            return (horizontal, (Majorsilence.Forms.Drawing.Rendering.RenderTextAlign)(int)GetVerticalAlign (alignment));
        }

        internal static SKTextAlign GetVerticalAlign (ContentAlignment alignment)
        {
            // We are reusing Left, Center, Right as Top, Center, Bottom
            switch (alignment) {
                case ContentAlignment.TopLeft:
                case ContentAlignment.TopCenter:
                case ContentAlignment.TopRight:
                    return SKTextAlign.Left;
                case ContentAlignment.MiddleLeft:
                case ContentAlignment.MiddleCenter:
                case ContentAlignment.MiddleRight:
                    return SKTextAlign.Center;
                default:
                    return SKTextAlign.Right;
            }
        }

        /// <summary>
        /// Gets the character element closest to the specified point.
        /// </summary>
        internal static HitTestResult HitTest (string text, Rectangle bounds, SKTypeface font, int fontSize, Size maxSize, ContentAlignment alignment, Point location, int? maxLines = null)
        {
            var tb = CreateTextBlock (text, font, fontSize, bounds.Size, GetTextAlign (alignment), maxLines: maxLines);

            // We need to offset the requested location to fit the desired bounds
            var x = location.X + bounds.X;
            var y = location.Y + bounds.Y;

            return tb.HitTest (x, y);
        }

        /// <summary>
        /// Determines if the specified character is a word separator.
        /// </summary>
        public static bool IsWordSeparator (char c)
        {
            switch (c) {
                case ' ':
                case '\t':
                case '(':
                case ')':
                case '\r':
                case '\n':
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Represents the maximum size of a text area.
        /// </summary>
        public static Size MaxSize = new Size (int.MaxValue, int.MaxValue);

        // One line of text at the control's font, in LOGICAL pixels. MeasureText (text, control) measures at the
        // DEVICE font size, so a PreferredHeight built straight from it came out doubled at scale 2 and then laid a
        // logical box out at that device height (a ToolStripTextBox 42px tall in a 40px row on Windows).
        internal static int LogicalLineHeight (Control control)
            => control.DeviceToLogicalUnits ((int)Math.Ceiling (MeasureText ("Wg", control).Height));

        /// <summary>
        /// Measures the specified text using font characteristics from the provided control.
        /// </summary>
        internal static SKSize MeasureText (string text, Control control)
            => MeasureText (text, control, new Size (1000, 1000));

        /// <summary>
        /// Measures the specified text using font characteristics from the provided control.
        /// </summary>
        internal static SKSize MeasureText (string text, Control control, Size maxSize)
            => MeasureText (text, control.CurrentStyle.GetFont (), control.LogicalToDeviceUnits (control.CurrentStyle.GetFontSize ()), maxSize);

        /// <summary>
        /// Measures the specified text using the provided font characteristics.
        /// </summary>
        internal static SKSize MeasureText (string text, SKTypeface font, int fontSize)
            => MeasureText (text, font, fontSize, new Size (1000, 1000));

        /// <summary>
        /// Measures the specified text using the provided font characteristics.
        /// </summary>
        internal static SKSize MeasureText (string text, SKTypeface font, int fontSize, Size maxSize)
            => TextLayoutEngine.MeasureSize (text, font, fontSize, maxSize);
    }
}
