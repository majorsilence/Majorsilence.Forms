using System;
using System.Drawing;
using Majorsilence.Forms.Drawing.Rendering;
using SkiaSharp;

#pragma warning disable CA1711  // WinForms compat: TextFormatFlags is the canonical WinForms name

namespace Majorsilence.Forms
{
    /// <summary>
    /// WinForms compatibility: provides static methods for measuring and rendering text using GDI.
    /// In Majorsilence.Forms, text measurement delegates to <see cref="TextMeasurer"/>.
    /// </summary>
    public static class TextRenderer
    {
        /// <summary>
        /// Measures the size of the specified text when drawn with the specified font.
        /// </summary>
        internal static Size MeasureText (string text, RenderTypeface font, int fontSize = -1)
        {
            var size = fontSize <= 0
                ? TextMeasurer.MeasureText (text, font, Theme.FontSize)
                : TextMeasurer.MeasureText (text, font, fontSize);

            return new Size ((int)Math.Ceiling (size.Width), (int)Math.Ceiling (size.Height));
        }

        /// <summary>
        /// Measures the size of the specified text constrained to the specified bounds.
        /// </summary>
        internal static Size MeasureText (string text, RenderTypeface font, Size proposedSize, int fontSize = -1)
        {
            var size = fontSize <= 0
                ? TextMeasurer.MeasureText (text, font, Theme.FontSize, proposedSize)
                : TextMeasurer.MeasureText (text, font, fontSize, proposedSize);

            return new Size ((int)Math.Ceiling (size.Width), (int)Math.Ceiling (size.Height));
        }

        /// <summary>
        /// Measures the size of the specified text using the control's current font settings.
        /// </summary>
        public static Size MeasureText (string text, Control control)
        {
            var size = TextMeasurer.MeasureText (text, control);
            return new Size ((int)Math.Ceiling (size.Width), (int)Math.Ceiling (size.Height));
        }

        /// <summary>Draws text into a canvas.</summary>
        /// <remarks>Real as of W6 mechanisms: it draws through the same canvas extension the
        /// <see cref="PaintEventArgs"/> overload below uses. It used to do nothing, so the overload a
        /// caller reaches for when they hold a canvas rather than paint args drew no text at all.</remarks>
        internal static void DrawText (RenderCanvas canvas, string text, RenderTypeface font, Rectangle bounds, Color foreColor)
        {
            Guard.ThrowIfNull (canvas);
            canvas.DrawText (text, font, Theme.FontSize, bounds, foreColor, ContentAlignment.MiddleLeft);
        }

        /// <summary>
        /// Draws the specified text on the canvas at the given location. Stub in Majorsilence.Forms.
        /// </summary>
        internal static void DrawText (PaintEventArgs e, string text, RenderTypeface font, Rectangle bounds, Color foreColor)
        {
            e.Render.DrawText (text, font, Theme.FontSize, bounds, foreColor, ContentAlignment.MiddleLeft);
        }

#pragma warning disable CA1416
        /// <summary>Measures text using a Majorsilence.Forms.Drawing.Font. Delegates to SKTypeface approximation.</summary>
        /// <summary>Measures text drawn with the given font. Mirrors the WinForms overload that takes
        /// a device context; measurement here is device-independent so the Graphics is not consulted.</summary>
        public static Size MeasureText (Majorsilence.Forms.Drawing.Graphics g, string text, Majorsilence.Forms.Drawing.Font font)
            => MeasureText (text, font);

        // Both overloads are upstream's MeasureTextInternal with its default flags, TextFormatFlags.Bottom: one line,
        // with GDI's padding either side. They measured the bare string, so "Clear Fields" at 12pt came back 6px
        // narrower than WinForms' 92, and the proposed size wrapped and cut the text where upstream ignores it.
        //
        // The size is the font's PixelSize, not SizeInPoints: the size handed down becomes RichTextKit's
        // Style.FontSize, which is PIXELS. Passing the point size measured a 9pt font at 9px instead of 12px.

        /// <summary>Measures text drawn with the given font.</summary>
        public static Size MeasureText (string text, Majorsilence.Forms.Drawing.Font font)
            => MeasureText (text, font, Size.Empty, TextFormatFlags.Bottom);

        /// <summary>Measures text using a Majorsilence.Forms.Drawing.Font with size constraints.</summary>
        public static Size MeasureText (string text, Majorsilence.Forms.Drawing.Font font, Size proposedSize)
            => MeasureText (text, font, proposedSize, TextFormatFlags.Bottom);

        // TextRenderer's whole public surface is declared in terms of IDeviceContext upstream, not
        // Graphics -- so these take the interface. A caller passing a Graphics is unaffected (it
        // implements the interface), and a caller who declared a helper taking an IDeviceContext now
        // compiles too, which was the point.
        //
        // The backColor overloads fill the text's box before drawing, which is what WinForms does and
        // what makes them worth having rather than silently ignoring the argument.

        /// <summary>Draws text inside the given rectangle.</summary>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, string text, Majorsilence.Forms.Drawing.Font font, Rectangle bounds, System.Drawing.Color foreColor)
            => DrawText (dc, text, font, bounds, foreColor, System.Drawing.Color.Empty, TextFormatFlags.Left);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,Rectangle,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, string text, Majorsilence.Forms.Drawing.Font font, Rectangle bounds, System.Drawing.Color foreColor, TextFormatFlags flags)
            => DrawText (dc, text, font, bounds, foreColor, System.Drawing.Color.Empty, flags);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,Rectangle,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, string text, Majorsilence.Forms.Drawing.Font font, Rectangle bounds, System.Drawing.Color foreColor, System.Drawing.Color backColor)
            => DrawText (dc, text, font, bounds, foreColor, backColor, TextFormatFlags.Left);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,Rectangle,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, string text, Majorsilence.Forms.Drawing.Font font, Rectangle bounds, System.Drawing.Color foreColor, System.Drawing.Color backColor, TextFormatFlags flags)
        {
            var g = GraphicsOf (dc);
            if (font is null)
                return;

            if (!backColor.IsEmpty && backColor != System.Drawing.Color.Transparent) {
                using var background = new Majorsilence.Forms.Drawing.SolidBrush (backColor);
                g.FillRectangle (background, bounds);
            }

            if (string.IsNullOrEmpty (text))
                return;

            var display = DisplayText (text, flags, out var mnemonic);

            var box = new RectangleF (bounds.X, bounds.Y, bounds.Width, bounds.Height);
            var origin = g.AlignTextInBounds (display, font, box, HorizontalFactor (flags), VerticalFactor (flags));
            var clip = flags.HasFlag (TextFormatFlags.NoClipping) ? (RectangleF?)null : box;

            using var brush = new Majorsilence.Forms.Drawing.SolidBrush (foreColor);

            // WordBreak wraps and the ellipsis flags truncate; both need the block layout rather than
            // the single-run path below, which draws one unbounded line. Kept as a separate branch so
            // the ordinary case kept its existing alignment and mnemonic behaviour untouched.
            //
            // EndEllipsis is the one users see: it is what Label.AutoEllipsis, ToolStripItem, ListView
            // and every truncating cell renderer ask for. Without it the text was hard-clipped
            // mid-glyph, so truncated text was indistinguishable from text that merely ends oddly
            // (finding GFX-28).
            var wraps = flags.HasFlag (TextFormatFlags.WordBreak);

            // PathEllipsis is middle truncation: it keeps the file name, which is the only part of a
            // shortened path that mattered, and end truncation clipped exactly that away. A pass of its
            // own; anything still too wide afterwards (a file name longer than the box) end-ellipsises.
            if (flags.HasFlag (TextFormatFlags.PathEllipsis) && !wraps) {
                var shortened = PathEllipsize (g, display, font, bounds.Width);
                if (!ReferenceEquals (shortened, display)) {
                    display = shortened;
                    mnemonic = -1;      // the index no longer points into the text being drawn
                    origin = g.AlignTextInBounds (display, font, box, HorizontalFactor (flags), VerticalFactor (flags));
                }
            }

            var ellipsis = flags.HasFlag (TextFormatFlags.EndEllipsis)
                || flags.HasFlag (TextFormatFlags.WordEllipsis)
                || flags.HasFlag (TextFormatFlags.PathEllipsis);

            if ((wraps || ellipsis) && !flags.HasFlag (TextFormatFlags.PrefixOnly)) {
                g.DrawTextBlock (display, font, foreColor, bounds, BlockAlignment (flags),
                    maxLines: wraps ? null : 1, ellipsis: ellipsis);

                if (mnemonic >= 0 && mnemonic < display.Length)
                    g.DrawMnemonicUnderline (display, mnemonic, font, brush, origin, clip ?? box);

                return;
            }

            // PrefixOnly draws the underline and nothing else -- it is how a control paints in the accelerator
            // cue after the fact, when the caption was already drawn without one.
            if (!flags.HasFlag (TextFormatFlags.PrefixOnly))
                g.DrawStringClipped (display, font, brush, origin, clip);

            if (mnemonic >= 0 && mnemonic < display.Length)
                g.DrawMnemonicUnderline (display, mnemonic, font, brush, origin, clip ?? box);
        }

        /// <summary>The graphics a device context draws through.</summary>
        /// <remarks>
        /// GFX-29: anything but a <see cref="Graphics"/> used to draw nothing, with no error -- so a
        /// wrapper implementing <see cref="Majorsilence.Forms.Drawing.IDeviceContext"/> (how Krypton and
        /// several commercial suites interpose on painting) got invisible text, and so did
        /// <see cref="ControlPaint.DrawStringDisabled(Majorsilence.Forms.Drawing.IDeviceContext, string, Majorsilence.Forms.Drawing.Font, System.Drawing.Color, Rectangle, TextFormatFlags)"/>
        /// through it. Upstream asks the context for an HDC and throws <c>InvalidOperationException</c>
        /// ("Null HDC") when there is none (<c>DeviceContextHdcScope.cs</c>); here the context hands
        /// over its graphics through <see cref="Majorsilence.Forms.Drawing.IGraphicsDeviceContext"/>,
        /// and one that cannot is the same error rather than a silent no-op.
        /// </remarks>
        private static Graphics GraphicsOf (Majorsilence.Forms.Drawing.IDeviceContext dc)
        {
            Guard.ThrowIfNull (dc);

            if (dc is Graphics graphics)
                return graphics;

            if (dc is Majorsilence.Forms.Drawing.IGraphicsDeviceContext provider)
                return provider.GetGraphics ()
                    ?? throw new InvalidOperationException ($"The device context {dc.GetType ().Name} returned no Graphics to draw through.");

            throw new InvalidOperationException (
                $"TextRenderer cannot draw on {dc.GetType ().Name}: a device context reaches a canvas only by being a Graphics " +
                $"or by implementing {nameof (Majorsilence.Forms.Drawing.IGraphicsDeviceContext)}, as there is no HDC behind a Skia canvas.");
        }

        private const string Ellipsis = "...";

        /// <summary>
        /// Shortens <paramref name="text"/> the way <c>DT_PATH_ELLIPSIS</c> does: characters are removed
        /// from the middle and replaced with an ellipsis, keeping as much as possible of what follows the
        /// last path separator. Returns the same instance when it already fits.
        /// </summary>
        internal static string PathEllipsize (Graphics g, string text, Majorsilence.Forms.Drawing.Font font, int width)
        {
            if (width <= 0 || g.MeasureRun (text, font).Width <= width)
                return text;

            var separator = Math.Max (text.LastIndexOf ('\\'), text.LastIndexOf ('/'));
            if (separator <= 0)
                return text;    // nothing to keep but the whole: end truncation handles it

            // Longest head that fits, by binary search over its length.
            int low = 0, high = separator;
            while (low < high) {
                var mid = (low + high + 1) / 2;
                if (g.MeasureRun (Shortened (text, mid, separator), font).Width <= width)
                    low = mid;
                else
                    high = mid - 1;
            }

            return Shortened (text, low, separator);
        }

        // The first headLength characters, the ellipsis, then everything from the separator on.
        private static string Shortened (string text, int headLength, int separator)
            => text.Remove (headLength, separator - headLength).Insert (headLength, Ellipsis);

        /// <summary>
        /// Applies the flags' hotkey-prefix handling, returning the text to draw and the index within it of
        /// the character to underline (-1 for none).
        /// </summary>
        /// <remarks>
        /// Processing prefixes is the DEFAULT, as in WinForms: it is <see cref="TextFormatFlags.NoPrefix"/>
        /// that turns it off, not a flag that turns it on. Krypton reaches this method for every piece of
        /// solid-coloured text it draws and never sets any prefix flag, so "&amp;Open in explorer" was
        /// rendering its ampersand literally on every button and check box in the suite. Callers with text
        /// that genuinely contains an ampersand have to pass NoPrefix -- again matching WinForms, where the
        /// same requirement applies.
        /// </remarks>
        private static string DisplayText (string text, TextFormatFlags flags, out int mnemonic)
        {
            mnemonic = -1;

            if (flags.HasFlag (TextFormatFlags.NoPrefix))
                return text;

            var display = Mnemonics.Parse (text, out mnemonic);

            if (flags.HasFlag (TextFormatFlags.HidePrefix))
                mnemonic = -1;   // Prefix removed, but no accelerator cue drawn.

            return display;
        }

        // TextFormatFlags.Left and .Top are both 0, so they are the absence of the other flags
        // rather than values to test for; HorizontalCenter/Right and VerticalCenter/Bottom are the
        // only bits that move anything.
        // The six alignment bits as the ContentAlignment the block layout takes.
        private static ContentAlignment BlockAlignment (TextFormatFlags flags)
        {
            var centre = flags.HasFlag (TextFormatFlags.HorizontalCenter);
            var right = flags.HasFlag (TextFormatFlags.Right);

            if (flags.HasFlag (TextFormatFlags.Bottom))
                return centre ? ContentAlignment.BottomCenter : right ? ContentAlignment.BottomRight : ContentAlignment.BottomLeft;

            if (flags.HasFlag (TextFormatFlags.VerticalCenter))
                return centre ? ContentAlignment.MiddleCenter : right ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;

            return centre ? ContentAlignment.TopCenter : right ? ContentAlignment.TopRight : ContentAlignment.TopLeft;
        }

        private static float HorizontalFactor (TextFormatFlags flags)
            => flags.HasFlag (TextFormatFlags.HorizontalCenter) ? 0.5f
             : flags.HasFlag (TextFormatFlags.Right) ? 1f
             : 0f;

        private static float VerticalFactor (TextFormatFlags flags)
            => flags.HasFlag (TextFormatFlags.VerticalCenter) ? 0.5f
             : flags.HasFlag (TextFormatFlags.Bottom) ? 1f
             : 0f;

        /// <summary>Draws text with its top-left corner at the given point.</summary>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, string text, Majorsilence.Forms.Drawing.Font font, System.Drawing.Point pt, System.Drawing.Color foreColor)
            => DrawText (dc, text, font, AtPoint (pt, text, font), foreColor, System.Drawing.Color.Empty, TextFormatFlags.Left | TextFormatFlags.NoClipping);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,System.Drawing.Point,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, string text, Majorsilence.Forms.Drawing.Font font, System.Drawing.Point pt, System.Drawing.Color foreColor, TextFormatFlags flags)
            => DrawText (dc, text, font, AtPoint (pt, text, font), foreColor, System.Drawing.Color.Empty, flags | TextFormatFlags.NoClipping);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,System.Drawing.Point,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, string text, Majorsilence.Forms.Drawing.Font font, System.Drawing.Point pt, System.Drawing.Color foreColor, System.Drawing.Color backColor)
            => DrawText (dc, text, font, AtPoint (pt, text, font), foreColor, backColor, TextFormatFlags.Left | TextFormatFlags.NoClipping);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,System.Drawing.Point,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, string text, Majorsilence.Forms.Drawing.Font font, System.Drawing.Point pt, System.Drawing.Color foreColor, System.Drawing.Color backColor, TextFormatFlags flags)
            => DrawText (dc, text, font, AtPoint (pt, text, font), foreColor, backColor, flags | TextFormatFlags.NoClipping);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,Rectangle,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font, Rectangle bounds, System.Drawing.Color foreColor)
            => DrawText (dc, text.ToString (), font, bounds, foreColor);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,Rectangle,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font, Rectangle bounds, System.Drawing.Color foreColor, TextFormatFlags flags)
            => DrawText (dc, text.ToString (), font, bounds, foreColor, flags);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,Rectangle,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font, Rectangle bounds, System.Drawing.Color foreColor, System.Drawing.Color backColor)
            => DrawText (dc, text.ToString (), font, bounds, foreColor, backColor);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,Rectangle,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font, Rectangle bounds, System.Drawing.Color foreColor, System.Drawing.Color backColor, TextFormatFlags flags)
            => DrawText (dc, text.ToString (), font, bounds, foreColor, backColor, flags);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,System.Drawing.Point,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font, System.Drawing.Point pt, System.Drawing.Color foreColor)
            => DrawText (dc, text.ToString (), font, pt, foreColor);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,System.Drawing.Point,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font, System.Drawing.Point pt, System.Drawing.Color foreColor, TextFormatFlags flags)
            => DrawText (dc, text.ToString (), font, pt, foreColor, flags);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,System.Drawing.Point,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font, System.Drawing.Point pt, System.Drawing.Color foreColor, System.Drawing.Color backColor)
            => DrawText (dc, text.ToString (), font, pt, foreColor, backColor);

        /// <inheritdoc cref="DrawText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font,System.Drawing.Point,System.Drawing.Color)"/>
        public static void DrawText (Majorsilence.Forms.Drawing.IDeviceContext dc, ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font, System.Drawing.Point pt, System.Drawing.Color foreColor, System.Drawing.Color backColor, TextFormatFlags flags)
            => DrawText (dc, text.ToString (), font, pt, foreColor, backColor, flags);

        /// <summary>Measures text drawn on the given surface.</summary>
        public static Size MeasureText (Majorsilence.Forms.Drawing.IDeviceContext dc, string text, Majorsilence.Forms.Drawing.Font font)
            => MeasureText (text, font);

        /// <inheritdoc cref="MeasureText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font)"/>
        public static Size MeasureText (Majorsilence.Forms.Drawing.IDeviceContext dc, string text, Majorsilence.Forms.Drawing.Font font, Size proposedSize)
            => MeasureText (text, font, proposedSize);

        /// <inheritdoc cref="MeasureText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font)"/>
        public static Size MeasureText (Majorsilence.Forms.Drawing.IDeviceContext dc, string text, Majorsilence.Forms.Drawing.Font font, Size proposedSize, TextFormatFlags flags)
            => MeasureText (text, font, proposedSize, flags);

        /// <inheritdoc cref="MeasureText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font)"/>
        public static Size MeasureText (Majorsilence.Forms.Drawing.IDeviceContext dc, ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font)
            => MeasureText (text.ToString (), font);

        /// <inheritdoc cref="MeasureText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font)"/>
        public static Size MeasureText (Majorsilence.Forms.Drawing.IDeviceContext dc, ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font, Size proposedSize)
            => MeasureText (text.ToString (), font, proposedSize);

        /// <inheritdoc cref="MeasureText(Majorsilence.Forms.Drawing.IDeviceContext,string,Majorsilence.Forms.Drawing.Font)"/>
        public static Size MeasureText (Majorsilence.Forms.Drawing.IDeviceContext dc, ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font, Size proposedSize, TextFormatFlags flags)
            => MeasureText (text.ToString (), font, proposedSize, flags);

        /// <inheritdoc cref="MeasureText(string,Majorsilence.Forms.Drawing.Font)"/>
        public static Size MeasureText (ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font)
            => MeasureText (text.ToString (), font);

        /// <inheritdoc cref="MeasureText(string,Majorsilence.Forms.Drawing.Font)"/>
        public static Size MeasureText (ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font, Size proposedSize)
            => MeasureText (text.ToString (), font, proposedSize);

        /// <inheritdoc cref="MeasureText(string,Majorsilence.Forms.Drawing.Font)"/>
        public static Size MeasureText (ReadOnlySpan<char> text, Majorsilence.Forms.Drawing.Font font, Size proposedSize, TextFormatFlags flags)
            => MeasureText (text.ToString (), font, proposedSize, flags);

        /// <summary>Measures text within the given bounds, honouring the single-line and wrapping flags.</summary>
        public static Size MeasureText (string text, Majorsilence.Forms.Drawing.Font font, Size proposedSize, TextFormatFlags flags)
        {
            // Measure what will be DRAWN: with prefix processing on (the default) the ampersand disappears,
            // so measuring the raw string sizes a control for a character that never appears -- which both
            // widens it and knocks centred text off-centre by the same amount.
            text = DisplayText (text, flags, out _);

            // Wrapping is OPT-IN, via WordBreak (or WordEllipsis, which wraps then ellipsises the last
            // line) -- not opt-out via SingleLine. Upstream's default flag set is TextFormatFlags.Bottom
            // and the underlying DrawTextEx only wraps when DT_WORDBREAK is present.
            //
            // This was inverted: the proposed width constrained the answer unless SingleLine was set, so
            // the standard "how big is this in my column" call --
            // MeasureText (text, font, new Size (columnWidth, 0)) -- wrapped and reported a tall
            // multi-line box where WinForms reports one long line. Auto-fit column sizing, "does this
            // need a tooltip" truncation checks and GetPreferredSize all got the wrong answer, and rows
            // laid out at the wrong height.
            var wraps = flags.HasFlag (TextFormatFlags.WordBreak)
                || flags.HasFlag (TextFormatFlags.WordEllipsis);

            // The height never cuts the measurement short: upstream measures with DT_CALCRECT, which grows the
            // rectangle to the text. Passed through, a proposed height of 0 -- Size.Empty, the usual "no
            // constraint" -- measured no lines at all, and MeasureText (s, font, Size.Empty, NoPadding) came back 0.
            var constraint = wraps
                ? new Size (proposedSize.Width, int.MaxValue)
                : new Size (int.MaxValue, int.MaxValue);

            var measured = MeasureText (text, TypefaceCache.Resolve (font), constraint, (int) Math.Round (font.PixelSize));

            return new Size (measured.Width + HorizontalPadding (font, flags), measured.Height);
        }

        /// <summary>
        /// The horizontal slack GDI adds around a measured string, which is why
        /// <see cref="MeasureText(string, Majorsilence.Forms.Drawing.Font)"/> returns a wider result
        /// than <c>Graphics.MeasureString</c> for the same text.
        /// </summary>
        /// <remarks>
        /// Upstream hands <c>DrawTextEx</c> a <c>DRAWTEXTPARAMS</c> whose margins come from the padding
        /// option: the default <see cref="TextFormatFlags.GlyphOverhangPadding"/> adds
        /// <c>ceil(fontHeight / 6)</c> before the text and <c>ceil(fontHeight / 4)</c> after it,
        /// <see cref="TextFormatFlags.LeftAndRightPadding"/> twice the overhang each side, and only <see cref="TextFormatFlags.NoPadding"/> gives zero
        /// (<c>TextExtensions.cs</c>). Layout code is calibrated against that slack -- roughly 6px for a
        /// 15px font -- so without it AutoSize labels and buttons come out that much too narrow, italic
        /// text has its last glyph shaved, and any control whose preferred size is MeasureText clips its
        /// own caption. It stacks with the point-vs-pixel bug above, both in the same direction.
        /// </remarks>
        internal static int HorizontalPadding (Majorsilence.Forms.Drawing.Font font, TextFormatFlags flags = TextFormatFlags.GlyphOverhangPadding)
        {
            if (flags.HasFlag (TextFormatFlags.NoPadding))
                return 0;

            // Upstream's margins: [overhang][text][overhang][italic], the italic slack half an overhang and added
            // whether or not the font is italic. Measured with TextRenderer on Windows: 7px for 13px and 16px fonts,
            // 9px for 19px, 10px for 21px -- not twice ceil(h / 6), which is a pixel short for each of them.
            var overhang = font.Height / 6f;

            if (flags.HasFlag (TextFormatFlags.LeftAndRightPadding))
                return (int) Math.Ceiling (2 * overhang) + (int) Math.Ceiling (overhang * 2.5f);

            return (int) Math.Ceiling (overhang) + (int) Math.Ceiling (overhang * 1.5f);
        }

        // WinForms' point-based DrawText measures the text and draws it in that box, rather than
        // passing a zero-sized rectangle through to the renderer -- which is what the previous
        // implementation did, so nothing was drawn.
        //
        // The box is exactly text-sized, so the alignment flags have no slack to work with and the
        // point stays the top-left corner. That matches the documented WinForms contract for this
        // overload; callers who want alignment need to pass a rectangle. The callers above add
        // NoClipping because a text-tight clip would shave antialiased edges and glyph overhang,
        // and WinForms does not clip point-positioned text at all.
        private static Rectangle AtPoint (System.Drawing.Point pt, string text, Majorsilence.Forms.Drawing.Font font)
        {
            var size = MeasureText (text, font);
            return new Rectangle (pt.X, pt.Y, size.Width, size.Height);
        }

#pragma warning restore CA1416
    }

    /// <summary>Specifies how text is formatted and aligned.</summary>
    [System.Flags]
    public enum TextFormatFlags
    {
        /// <summary>Applies the default formatting.</summary>
        Default = 0,
        /// <summary>Expands tab characters.</summary>
        ExpandTabs = 64,
        /// <summary>Includes the font's external leading in the line height.</summary>
        ExternalLeading = 512,
        /// <summary>Adds padding for glyphs that overhang their cell.</summary>
        GlyphOverhangPadding = 0,
        /// <summary>Reserved.</summary>
        Internal = 4096,
        /// <summary>Modifies the supplied string to match the text drawn.</summary>
        ModifyString = 65536,
        /// <summary>Does not break on a double-width character.</summary>
        NoFullWidthCharacterBreak = 524288,
        /// <summary>Trims the middle of the path, keeping the file name.</summary>
        PathEllipsis = 16384,
        /// <summary>Draws only the mnemonic underline, not the text.</summary>
        PrefixOnly = 2097152,
        /// <summary>Lays the text out right to left.</summary>
        RightToLeft = 131072,
        /// <summary>Uses the text box control's line-height rules.</summary>
        TextBoxControl = 8192,
        /// <summary>Text is left-aligned.</summary>
        Left = 0,
        /// <summary>Text is centered horizontally.</summary>
        HorizontalCenter = 1,
        /// <summary>Text is right-aligned.</summary>
        Right = 2,
        /// <summary>Text is top-aligned.</summary>
        Top = 0,
        /// <summary>Text is centered vertically.</summary>
        VerticalCenter = 4,
        /// <summary>Text is bottom-aligned.</summary>
        Bottom = 8,
        /// <summary>Words are wrapped.</summary>
        WordBreak = 16,
        /// <summary>Text is trimmed with ellipsis.</summary>
        EndEllipsis = 32768,
        /// <summary>Modify string to word-break to match ellipsis.</summary>
        WordEllipsis = 262144,
        /// <summary>Do not clip.</summary>
        NoClipping = 256,
        /// <summary>Single line only.</summary>
        SingleLine = 32,
        /// <summary>Prefix characters are not underlined.</summary>
        NoPrefix = 2048,
        /// <summary>Remove mnemonic prefix character.</summary>
        HidePrefix = 1048576,
        /// <summary>Glyphs are not passed through the font mapper.</summary>
        NoPadding = 268435456,
        /// <summary>GlyphOverhangPadding is removed from the left and right.</summary>
        LeftAndRightPadding = 536870912,
        /// <summary>Preserve internal leading.</summary>
        PreserveGraphicsTranslateTransform = 33554432,
        /// <summary>Preserve clipping.</summary>
        PreserveGraphicsClipping = 16777216,
    }
}
