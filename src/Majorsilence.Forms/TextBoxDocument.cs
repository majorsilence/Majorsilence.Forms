using System.Drawing;
using Majorsilence.Forms.Drawing.Rendering;
using SkiaSharp;
using Topten.RichTextKit;

namespace Majorsilence.Forms
{
    internal sealed class TextBoxDocument
    {
        private readonly TextBox textbox;

        private string text = string.Empty;
        private string placeholder = string.Empty;

        // The text laid out, a paragraph at a time (#690). Kept when it is stale, because the next layout reuses what still fits.
        private TextBoxLayout? layout;

        // Whether the text has changed since layout was made. A reset of everything else it is laid out from drops it instead.
        private bool layout_stale;

        // The device font size layout was laid out at. It is built from textbox.CurrentFontSize, which is the logical size
        // times the window's display scale, so it is only valid for the scale it was built at. A control with no window yet (parented
        // to a panel that is not on a form) reads scale 1, so a layout built then stayed at scale 1 for good once the real scale arrived --
        // half the size on a scale-2 display. Text, font and width changes reset it; a scale change does not, so it is keyed here.
        private int layout_font_size;

        private bool enabled = true;
        private int cursor_index;
        private bool read_only;
        private int selection_start = -1;
        private int selection_end = -1;
        private int max_length;     // 0 == no limit, the WinForms convention; see MaxLength
        private bool multiline;
        private char? password_char;
        private int width = -1;
        // An explicit typeface for the document, or null to follow the control's effective (ambient)
        // font. It used to be a fixed Theme.UIFont that nothing ever reassigned, so a TextBox ignored
        // its designer Font entirely: `Font = Microsoft Sans Serif 12pt Bold` laid the text out in the
        // theme's regular UI face (only the size followed the control).
        private RenderTypeface? font_override;

        // The typeface layout was laid out with, so a Font change -- on the box or on an
        // ancestor it inherits from -- rebuilds the layout instead of reusing the stale one.
        private RenderTypeface? layout_font;

        // Whether layout holds the placeholder: it comes and goes with focus (TXT-27), which
        // changes nothing else the layout is keyed on.
        private bool layout_placeholder;

        private RenderTypeface font => font_override ?? textbox.GetEffectiveFont ();
        private TextAlignment alignment = TextAlignment.Left;
        // null until set: the theme's colour, read when used so a later theme or a ThemeScope applies
        private Color? placeholder_font_color;
        private Color? selection_color;

        private static readonly string[] invalid_singleline_characters = ["\r", "\n"];

        // The margin centre- and right-aligned text keeps from the right edge, in logical pixels: what the
        // left edge's padding and the glyph's side bearing leave left-aligned text.
        private const int RightMargin = 2;

        internal TextBoxDocument (TextBox textbox)
        {
            this.textbox = textbox;
            width = textbox.PaddedClientRectangle.Width;
        }

        public TextAlignment Alignment {
            get => alignment;
            set {
                if (alignment != value) {
                    alignment = value;
                    layout = null;
                    Invalidate ();
                }
            }
        }

        public bool AtBeginning => cursor_index == 0;

        public bool AtEnd => cursor_index == text.Length;

        public int CursorIndex => cursor_index;

        public bool DeleteSelection ()
        {
            if (!IsTextSelected || read_only)
                return false;

            BeginSelectionBatch ();

            try {
                var start = Math.Min (selection_start, selection_end);
                var end = Math.Max (selection_start, selection_end);

                SetCursorToCharIndex (start);

                RemoveText (start, end - start);

                Deselect ();
            } finally {
                EndSelectionBatch ();
            }

            return true;
        }

        public bool DeleteText (bool forward, bool wholeWord)
        {
            if (read_only)
                return false;

            BeginSelectionBatch ();

            try {
                if (DeleteSelection ())
                    return true;

                if (forward && !AtEnd) {
                    // TXT-23: Ctrl+Delete takes the rest of the word and the gap after it, the rich edit
                    // control's behaviour (the plain edit control leaves Ctrl+Delete to the caller).
                    var length = wholeWord ? GetWordBoundaryEnd (text, cursor_index) - cursor_index : 1;

                    RemoveText (cursor_index, Math.Max (length, 1));
                    return true;
                }

                if (!forward && !AtBeginning) {
                    // TXT-23: Ctrl+Backspace deletes back to the start of the word, as upstream's
                    // TextBoxBase.ProcessCmdKey does with ClientUtils.GetWordBoundaryStart.
                    var start = wholeWord ? GetWordBoundaryStart (text, cursor_index) : cursor_index - 1;
                    var length = cursor_index - start;

                    SetCursorToCharIndex (start);

                    RemoveText (cursor_index, length);

                    return true;
                }

                return false;
            } finally {
                EndSelectionBatch ();
            }
        }

        // A copy of upstream's ClientUtils.GetWordBoundaryStart (System.Windows.Forms.Primitives,
        // Internals/ClientUtils.cs): walks back over trailing non-word characters, then the word itself.
        // "foo bar" with the caret at the end answers 4; "foo " answers 0.
        internal static int GetWordBoundaryStart (string text, int endIndex)
        {
            var seen_word = false;
            var last_was_word = (bool?)null;
            var index = endIndex - 1;

            for (; index >= 0; index--) {
                var character = text[index];

                if (char.IsSurrogate (character))
                    break;

                var is_word = IsWordCharacter (character);

                if ((is_word && last_was_word == false && seen_word) ||
                    (!is_word && last_was_word == true && index != 0))
                    break;

                seen_word |= is_word;
                last_was_word = is_word;
            }

            return index + 1;
        }

        // The forward counterpart: the rest of the word at the caret, then the non-word run after it.
        internal static int GetWordBoundaryEnd (string text, int startIndex)
        {
            var index = startIndex;

            while (index < text.Length && IsWordCharacter (text[index]))
                index++;

            while (index < text.Length && !IsWordCharacter (text[index]) && !char.IsSurrogate (text[index]))
                index++;

            return index;
        }

        // ClientUtils' definition of a word character.
        internal static bool IsWordCharacter (char character)
            => char.IsLetterOrDigit (character)
            || System.Globalization.CharUnicodeInfo.GetUnicodeCategory (character) == System.Globalization.UnicodeCategory.NonSpacingMark;

        public bool Deselect ()
        {
            if (!IsTextSelected)
                return false;

            selection_start = -1;
            selection_end = -1;
            NotifySelection ();

            return true;
        }

        // TXT-29: the owner is told when the selection MAY have moved, and compares for itself -- the
        // caret and the two selection ends change in several steps per edit, so the mutators below
        // batch their steps and report once at the end, the way one EN_SELCHANGE follows one edit.
        private int selection_batch;

        private void BeginSelectionBatch () => selection_batch++;

        private void EndSelectionBatch ()
        {
            if (--selection_batch == 0)
                NotifySelection ();
        }

        private void NotifySelection ()
        {
            if (selection_batch == 0)
                textbox.OnDocumentSelectionMayHaveChanged ();
        }

        /// <summary>Selects <paramref name="length"/> characters from <paramref name="start"/> in one
        /// step, leaving the caret at the end of the selection (EM_SETSEL).</summary>
        public void Select (int start, int length)
        {
            start = MathCompat.Clamp (start, 0, text.Length);
            var end = MathCompat.Clamp (start + Math.Max (length, 0), start, text.Length);

            SetSelection (start, end);
        }

        /// <summary>Sets the anchor and the moving end of the selection together, with the caret on the
        /// moving end; equal ends mean no selection.</summary>
        public void SetSelection (int anchor, int end)
        {
            BeginSelectionBatch ();

            try {
                anchor = MathCompat.Clamp (anchor, 0, text.Length);
                end = MathCompat.Clamp (end, 0, text.Length);

                SetCursorToCharIndex (end);

                if (anchor == end) {
                    selection_start = -1;
                    selection_end = -1;
                } else {
                    selection_start = anchor;
                    selection_end = end;
                }

                Invalidate ();
            } finally {
                EndSelectionBatch ();
            }
        }

        /// <summary>Moves the caret to <paramref name="index"/>, extending the selection from its
        /// anchor (or from the caret) when <paramref name="select"/> is set.</summary>
        public bool MoveCaretTo (int index, bool select)
        {
            index = MathCompat.Clamp (index, 0, text.Length);

            if (index == cursor_index && (select || !IsTextSelected))
                return false;

            var anchor = IsTextSelected ? selection_start : cursor_index;

            SetSelection (select ? anchor : index, index);

            return true;
        }

        // Win32 edit controls keep a single-level undo buffer that Undo toggles: undo, then undo again
        // to redo. Consecutive edits of the same kind coalesce, so undoing a run of typing reverts the
        // whole run rather than one character -- which is what makes single-level undo usable.
        private enum EditKind { None, Insert, Remove }

        private string? undo_text;
        private EditKind last_edit = EditKind.None;
        private bool suppress_undo_capture;

        // Snapshots the pre-edit text at an operation boundary. Same-kind edits in a row keep the
        // snapshot they started with, which is what groups a typing run into one undo step.
        private void CaptureUndo (EditKind kind)
        {
            if (suppress_undo_capture)
                return;

            if (last_edit != kind)
                undo_text = text;

            last_edit = kind;
        }

        /// <summary>Gets whether <see cref="Undo"/> has an edit to reverse.</summary>
        public bool CanUndo => undo_text is not null;

        /// <summary>Discards the undo buffer.</summary>
        public void ClearUndo ()
        {
            undo_text = null;
            last_edit = EditKind.None;
        }

        /// <summary>
        /// Reverses the last edit. Calling it again reapplies that edit, matching the toggle behaviour
        /// of the Win32 edit control's single-level buffer.
        /// </summary>
        public bool Undo ()
        {
            if (undo_text is null)
                return false;

            BeginSelectionBatch ();

            try {
                (text, undo_text) = (undo_text, text);
                layout_stale = true;

                // The next edit starts a new group, and the caret may be past the restored end of text.
                last_edit = EditKind.None;
                SetCursorToCharIndex (Math.Min (cursor_index, text.Length));
                Invalidate ();
            } finally {
                EndSelectionBatch ();
            }

            return true;
        }

        // TXT-27: the placeholder is hidden while the box has focus, as upstream's
        // TextBox.ShouldRenderPlaceHolderText requires !Focused -- a hint under the caret reads as text
        // to delete.
        public string DisplayText => text.Length == 0 ? (ShowsPlaceholder ? placeholder : string.Empty) :
                                     password_char.HasValue ? new string (password_char.Value, text.Length) :
                                     text;

        private bool ShowsPlaceholder => !textbox.Focused;

        public bool Enabled {
            get => enabled;
            set {
                if (enabled != value) {
                    enabled = value;
                    layout = null;
                    Invalidate ();
                }
            }
        }

        public RenderTypeface Font {
            get => font;
            set {
                if (font_override != value) {
                    font_override = value;
                    layout = null;
                    Invalidate ();
                }
            }
        }

        /// <summary>The UTF-16 index of the character at the point <paramref name="x"/>, <paramref name="y"/> of the laid-out text.</summary>
        public int GetCharIndexFromPosition (float x, float y)
        {
            var laid_out = GetLayout ();

            return laid_out.IndexMap.ToUtf16 (laid_out.HitTest (x, y));
        }

        // The layout's code-point indices and the document's UTF-16 ones (#689). Both go through GetLayout first, so the
        // map is the one for the layout the index came from or is going to.
        internal int CharIndexFromCodePoint (int codePoint) => GetLayout ().IndexMap.ToUtf16 (codePoint);

        internal int CodePointFromCharIndex (int index) => GetLayout ().IndexMap.ToCodePoint (index);

        // Selection ends are UTF-16 indices; the block paints a selection by code point. -1 is "none" and stays so.
        public TextSelection GetTextSelection ()
            => new TextSelection (selection_start < 0 ? selection_start : CodePointFromCharIndex (selection_start),
                                  selection_end < 0 ? selection_end : CodePointFromCharIndex (selection_end), SelectionColor) {
                TextColor = selection_color is null && FieldUpstreamLook.Applies ? SystemColors.HighlightText : null,
            };

        /// <summary>
        /// The height of one line of this box's text, for when there is no text: an empty text block measures 0,
        /// which would leave nothing to centre a single line on or to size the caret from.
        /// </summary>
        internal int EmptyLineHeight
            => (int)TextMeasurer.CreateTextBlock ("l", font, textbox.CurrentFontSize, TextMeasurer.MaxSize, alignment, PlaceholderFontColor, 1).MeasuredHeight;

        /// <summary>How many times the layout has been rebuilt; for tests of what forces one (#690).</summary>
        internal int LayoutCount { get; private set; }

        /// <summary>How many paragraphs have been laid out, over every rebuild; for tests that an edit lays out only what it touches (#690).</summary>
        internal int ParagraphsLaidOut => paragraphs_laid_out;

        private int paragraphs_laid_out;

        /// <summary>
        /// The text laid out, paragraph by paragraph. Brought up to date first: only the paragraphs an edit changed are laid out
        /// again (#690).
        /// </summary>
        internal TextBoxLayout GetLayout ()
        {
            var font_size = textbox.CurrentFontSize;
            var typeface = font;
            var shows_placeholder = text.Length == 0 && ShowsPlaceholder;

            // The width is in device pixels, so it follows the scale as the font size does: a box sized
            // before it had a window was measured at scale 1, and on a scale-2 display its centred and
            // right-aligned text aligned to half the box until something resized it.
            Width = textbox.WrapWidth;
            if (layout != null && !layout_stale && layout_font_size == font_size && ReferenceEquals (layout_font, typeface)
                && layout_placeholder == shows_placeholder)
                return layout;

            var parameters = LayoutParameters ();
            var display = DisplayText;
            var colorizer = textbox.Colorizer;
            var colorized = colorizer is not null && display.HasValue ();
            var styles = colorized ? ColorizerSpans (colorizer!, display) : null;
            var key = new TextBoxLayout.Key (font_size, typeface, parameters.MaxSize, alignment, parameters.Color, multiline, GdiTextLayout.Applies,
                                             shows_placeholder, colorized);

            // A box that is not multiline has the one block, as before. A multiline one is cut into paragraphs, of which an edit
            // lays out only the ones it changed.
            layout = TextBoxLayout.Build (display, key, multiline, styles, layout,
                                          (piece, piece_spans) => piece_spans is null
                                              ? TextMeasurer.CreateUnsharedTextBlock (piece, typeface, font_size, parameters.MaxSize, alignment, parameters.Color, MaxLines)
                                              : LayOutColorized (piece, piece_spans, parameters.MaxSize, parameters.Color),
                                          ref paragraphs_laid_out);
            layout_stale = false;
            layout_font_size = font_size;
            layout_font = typeface;
            layout_placeholder = shows_placeholder;
            LayoutCount++;

            return layout;
        }

        /// <summary>
        /// The whole text as one <c>TextBlock</c>. The box itself works from <see cref="GetLayout"/>, which does not build this
        /// for a document of paragraphs, so it is laid out here once for whoever asks, and again after the next change.
        /// </summary>
        public TextBlock GetTextBlock ()
        {
            var current = GetLayout ();

            if (current.WholeBlock is { } whole)
                return whole;

            if (current.PieceCount == 1)
                return current.WholeBlock = current.FirstBlock;

            var parameters = LayoutParameters ();
            var colorizer = textbox.Colorizer;
            var display = DisplayText;

            return current.WholeBlock = colorizer is not null && display.HasValue ()
                ? LayOutColorized (display, ColorizerSpans (colorizer, display), parameters.MaxSize, parameters.Color)
                : TextMeasurer.CreateUnsharedTextBlock (display, font, textbox.CurrentFontSize, parameters.MaxSize, alignment, parameters.Color, MaxLines);
        }

        // The size the text is laid out in and the colour it is laid out in.
        private (Size MaxSize, Color Color) LayoutParameters ()
        {
            // A single line normally lays out in an unbounded width, so long text scrolls sideways
            // instead of wrapping. Centre/right alignment needs a real right edge to measure from --
            // aligned inside int.MaxValue every glyph lands off the end of the world and the control
            // paints blank -- so bound it to the visible width. MaxLines is 1 here, so bounding the
            // width cannot introduce wrapping.
            // Unbounded width is what lets long lines scroll sideways instead of wrapping. Centre and
            // right alignment need a real right edge to measure from -- aligned inside int.MaxValue
            // every glyph lands off the end of the world and the control paints blank -- so those stay
            // bounded to the visible width even when wrapping is off. For a multiline box that means
            // non-left-aligned text still wraps with WordWrap = false; left-aligned, which is what a
            // log view or a code view uses, does not (TXT-11).
            // The right edge they align to keeps a margin, as the native edit control's does on both sides:
            // right-aligned text (a currency field) ran up against the border.
            var unbounded = alignment == TextAlignment.Left ? TextMeasurer.MaxSize
                          : new Size (Math.Max (width - textbox.LogicalToDeviceUnits (RightMargin), 1), int.MaxValue);
            var max_size = multiline && !textbox.WordWrap ? unbounded
                         : multiline ? new Size (width, int.MaxValue)
                         : unbounded;
            var color = !Enabled ? textbox.DisabledForeColor :
                        Text.HasValue () ? textbox.GetEffectiveForegroundColor () :
                                PlaceholderFontColor;

            return (max_size, color);
        }

        // The spans a colorizer gives for the text that can be used: in order, inside the text, and not overlapping an earlier one.
        // Spans outside [0, text.Length) or that overlap a previous span are skipped defensively -- a buggy colorizer should
        // degrade to partially-colored text, not throw during paint.
        private static List<TextSpanStyle> ColorizerSpans (System.Func<string, System.Collections.Generic.IEnumerable<TextSpanStyle>> colorizer, string text)
        {
            var spans = new List<TextSpanStyle> ();
            var next = 0;

            foreach (var span in colorizer (text)) {
                if (span.Start < next || span.Length <= 0 || span.Start + span.Length > text.Length)
                    continue;

                spans.Add (span);
                next = span.Start + span.Length;
            }

            return spans;
        }

        // Builds a TextBlock from multiple styled runs, instead of TextMeasurer's single-style cache (per-instance colorizer
        // output isn't safe to share across controls/keys the way the plain-text cache is). The spans are those of this text,
        // in order and inside it (see ColorizerSpans); the gaps between them take the default style.
        private TextBlock LayOutColorized (string text, IReadOnlyList<TextSpanStyle> spans, Size max_size, Color defaultColor)
        {
            var tb = TextBlockAppender.CreateBlock (text.Length);
            tb.MaxWidth = max_size.Width;
            tb.MaxHeight = max_size.Height == int.MaxValue ? (int?)null : max_size.Height;
            tb.Alignment = alignment;
            tb.MaxLines = MaxLines;

            // A colorized document is thousands of runs, which RichTextKit lays out in quadratic time unless they
            // are appended through this (#683).
            var appender = new TextBlockAppender (tb, text);

            var defaultStyle = new Style { FontFamily = font.FamilyName, FontSize = textbox.CurrentFontSize, TextColor = defaultColor.ToSKColor (), FontWeight = font.SkiaTypeface.FontWeight, LetterSpacing = TextMeasurer.GdiBoldSpacing (font, textbox.CurrentFontSize) };
            var next = 0;

            foreach (var span in spans) {
                if (span.Start > next)
                    appender.Add (text.AsSpan (next, span.Start - next), defaultStyle);

                var spanStyle = new Style {
                    FontFamily = font.FamilyName,
                    FontSize = textbox.CurrentFontSize,
                    TextColor = span.Color.ToSKColor (),
                    FontWeight = span.Bold ? (int)SkiaSharp.SKFontStyleWeight.Bold : font.SkiaTypeface.FontWeight,
                    Underline = span.Underline ? UnderlineStyle.Solid : UnderlineStyle.None,
                    // Italic and a run background are what RichTextBox.SelectionItalic and
                    // SelectionBackColor need to reach the paint (TXT-17); a transparent BackColor is
                    // the "unset" value and paints nothing.
                    FontItalic = span.Italic,
                    BackgroundColor = span.BackColor.ToSKColor (),
                    // CharOffset: superscript above the baseline, subscript below (W6 mechanisms).
                    FontVariant = span.CharOffset > 0 ? FontVariant.SuperScript
                                : span.CharOffset < 0 ? FontVariant.SubScript
                                : FontVariant.Normal,
                };
                appender.Add (text.AsSpan (span.Start, span.Length), spanStyle);
                next = span.Start + span.Length;
            }

            if (next < text.Length)
                appender.Add (text.AsSpan (next), defaultStyle);

            return tb;
        }

        /// <summary>
        /// Discards the cached text layout so it is rebuilt on the next paint. The foreground colour is
        /// baked into the cached <see cref="TextBlock"/>, so this must be called when the colour changes
        /// out-of-band (e.g. a theme change) for the new colour to take effect without a text edit.
        /// </summary>
        internal void InvalidateTextBlock () => layout = null;

        /// <summary>
        /// Replaces <c>[start, start + length)</c> with <paramref name="value"/> as ONE document edit,
        /// leaving the caret after the inserted text.
        /// </summary>
        /// <remarks>
        /// The primitive every text-mutating verb should use instead of assigning <see cref="Text"/>.
        /// That setter is DEFINED to reset the caret to 0, clear the undo buffer and drop Modified,
        /// which is right for a programmatic assignment and wrong for an append or a replace: routing
        /// AppendText through it made a log window scroll to its oldest line on every append, and a
        /// following ScrollToCaret went to the top as well, because the caret was at 0 (TXT-02, P0).
        /// <para>
        /// <paramref name="ignoreLimits"/> is EM_REPLACESEL's behaviour, which upstream's AppendText
        /// brackets with EM_LIMITTEXT 0: an append is not user input, so neither ReadOnly nor MaxLength
        /// applies to it.
        /// </para>
        /// </remarks>
        internal bool ReplaceRange (int start, int length, string value, bool ignoreLimits = false, bool captureUndo = true)
        {
            if (read_only && !ignoreLimits)
                return false;

            start = MathCompat.Clamp (start, 0, text.Length);
            length = MathCompat.Clamp (length, 0, text.Length - start);
            value = ApplyCasing (StripInvalidCharacters (value ?? string.Empty));

            if (!ignoreLimits && max_length > 0) {
                // The replaced run frees room, so the limit applies to what the text will BE.
                var room = max_length - (text.Length - length);

                if (room <= 0)
                    return false;

                if (value.Length > room)
                    value = value.Substring (0, room);
            }

            if (length == 0 && value.Length == 0)
                return false;

            if (captureUndo)
                CaptureUndo (EditKind.Insert);

            BeginSelectionBatch ();

            try {
                // One undo step for the whole replacement, as Win32 reverses a replace-selection in one.
                suppress_undo_capture = true;

                try {
                    text = text.Remove (start, length).Insert (start, value);
                } finally {
                    suppress_undo_capture = false;
                }

                layout_stale = true;

                // The caret ends AFTER the new text and the selection collapses -- EM_REPLACESEL again.
                Deselect ();
                SetCursorToCharIndex (start + value.Length);

                // Notifies exactly once, and only because the content changed; see Invalidate.
                Invalidate ();
            } finally {
                EndSelectionBatch ();
            }

            return true;
        }

        public bool InsertText (string str)
        {
            if (read_only)
                return false;

            BeginSelectionBatch ();

            try {
                return InsertTextCore (str);
            } finally {
                EndSelectionBatch ();
            }
        }

        private bool InsertTextCore (string str)
        {
            // One undo step for the whole operation: replacing a selection is a delete plus an insert
            // and Win32 reverses it in a single Undo, so the RemoveText inside DeleteSelection must not
            // open a step of its own.
            CaptureUndo (EditKind.Insert);

            // Delete any currently selected text
            suppress_undo_capture = true;
            try {
                DeleteSelection ();
            } finally {
                suppress_undo_capture = false;
            }

            str = StripInvalidCharacters (str);

            // MaxLength limits USER INPUT and does not affect text already present -- upstream's
            // EM_LIMITTEXT says so explicitly -- so input at or past the limit is simply rejected.
            // Computing the substring length as `max_length - text.Length` went NEGATIVE the moment the
            // existing text was longer than the limit, and threw ArgumentOutOfRangeException out of
            // OnKeyPress: `Text = <value from the database>` followed by `MaxLength = 10` (or the
            // designer setting the limit before binding fills the box -- the normal order) crashed the
            // application on the next keystroke (TXT-05).
            if (max_length > 0) {
                var room = max_length - text.Length;

                if (room <= 0)
                    return false;

                if (str.Length > room)
                    str = str.Substring (0, room);
            }

            // TXT-12: upstream applies ES_UPPERCASE/ES_LOWERCASE in the edit control itself, so typed,
            // pasted and programmatically assigned text is all converted.
            str = ApplyCasing (str);

            text = text.Insert (cursor_index, str);
            layout_stale = true;

            // TODO: Need to properly handle code points
            SetCursorToCharIndex (cursor_index + str.Length);

            // The two low-level mutators (this and RemoveText) are what make the "every text mutation
            // funnels through Invalidate()" contract above true. Neither used to call it, so typing,
            // Enter and Backspace all changed the text without ever raising TextChanged -- only a
            // programmatic `Text = ...` did. A migrated editor's dirty flag is set from that event, so
            // it stayed false no matter what was typed and the save-on-close prompt never appeared.
            Invalidate ();

            return true;
        }

        // Tracks the text last reported to the owner so a content change raises TextChanged exactly once,
        // regardless of which mutation site produced it. Every text mutation funnels through Invalidate();
        // caret/selection/scroll invalidates leave `text` unchanged and so raise nothing.
        private string _lastNotifiedText = string.Empty;

        public void Invalidate ()
        {
            if (text != _lastNotifiedText) {
                _lastNotifiedText = text;
                // Raise the WinForms TextChanged event on the owning control (matches WinForms, which fires
                // TextChanged on every content change -- each keystroke and each programmatic Text set).
                textbox.OnDocumentTextChanged ();
            }

            textbox.Invalidate ();
            NotifySelection ();
        }

        public bool IsMultiline {
            get => multiline;
            set {
                if (multiline != value) {
                    multiline = value;
                    layout = null;
                    Invalidate ();
                }
            }
        }

        public bool IsTextSelected => selection_start >= 0 && selection_end >= 0 && SelectionLength != 0;

        // 0 means "no limit", the WinForms convention. Stored AS GIVEN, because a caller that sets
        // int.MaxValue has to read int.MaxValue back: representing "unlimited" as int.MaxValue made the
        // two indistinguishable, so `MaxLength = int.MaxValue` reported 0 -- "no limit" -- instead of
        // the value that was set. Surfaced by ComboBox.MaxLength forwarding here (W5.10).
        public int MaxLength {
            get => max_length;
            set => max_length = value < 0 ? 0 : value;
        }

        private int? MaxLines => multiline ? (int?)null : 1;

        public bool MoveCursor (ArrowDirection direction, bool select, bool wholeWord, bool end)
        {
            BeginSelectionBatch ();

            try {
                return MoveCursorCore (direction, select, wholeWord, end);
            } finally {
                EndSelectionBatch ();
            }
        }

        private bool MoveCursorCore (ArrowDirection direction, bool select, bool wholeWord, bool end)
        {
            if (!select)
                Deselect ();

            // Nothing to move through, and the block the movement would be derived from is the
            // placeholder rather than the content (TXT-06).
            if (text.Length == 0)
                return false;

            var new_index = -1;
            var laid_out = GetLayout ();
            // The layout is addressed by code point and the caret is a UTF-16 index; every index crosses the map here (#689).
            var current_caret = laid_out.GetCaretInfo (laid_out.IndexMap.ToCodePoint (cursor_index));

            switch (direction) {
                case ArrowDirection.Left:

                    // Ctrl-Home - Go to the beginning of the document
                    if (end && wholeWord)
                        new_index = laid_out.IndexMap.ToUtf16 (laid_out.FirstStop);
                    // Home - Go to the beginning of the current line
                    else if (end)
                        new_index = GetCharIndexFromPosition (0, current_caret.CaretRectangle.MidY);
                    // Ctrl-Left - Go left one word
                    else if (wholeWord)
                        new_index = TextMeasurer.FindNextSeparator (text, cursor_index, false);
                    // Left - Go left one character
                    else
                        new_index = StepCaret (laid_out, -1);

                    break;

                case ArrowDirection.Up:

                    // Multiline - Go up one line
                    if (multiline)
                        new_index = GetCharIndexFromPosition ((int)current_caret.CaretXCoord, (int)current_caret.CaretRectangle.MidY - textbox.CurrentFontSize);
                    // Single line - Go left one character
                    else
                        new_index = StepCaret (laid_out, -1);

                    break;

                case ArrowDirection.Right:

                    // Ctrl-End - Go to the end of the document
                    if (end && wholeWord)
                        new_index = laid_out.IndexMap.ToUtf16 (laid_out.LastStop);
                    // End - Go to the end of the current line
                    else if (end)
                        new_index = GetCharIndexFromPosition (int.MaxValue, current_caret.CaretRectangle.MidY);
                    // Ctrl-Right - Go right one word
                    else if (wholeWord)
                        new_index = TextMeasurer.FindNextSeparator (text, cursor_index, true);
                    // Right - Go right one character
                    else
                        new_index = StepCaret (laid_out, 1);

                    break;

                case ArrowDirection.Down:

                    // Multiline - Go down one line
                    if (multiline)
                        new_index = GetCharIndexFromPosition ((int)current_caret.CaretXCoord, (int)current_caret.CaretRectangle.MidY + textbox.CurrentFontSize);
                    // Single line - Go left one character
                    else
                        new_index = StepCaret (laid_out, 1);

                    break;
            }

            if (new_index != -1 && new_index != cursor_index) {
                var prev_index = cursor_index;
                SetCursorToCharIndex (new_index);

                if (!select || CursorIndex == SelectionStart) {
                    SelectionStart = -1;
                    SelectionEnd = -1;
                } else {
                    SelectionStart = (SelectionStart < 0 ? prev_index : SelectionStart);
                    SelectionEnd = new_index;
                }

                return true;
            }

            return false;
        }

        // The UTF-16 index of the caret stop one step from the caret, in the layout's own list of stops: a CRLF, a surrogate
        // pair and a combining sequence are each one step. A caret inside one (which SetSelection can leave it) steps to the
        // stop that starts it going left, and to the next going right.
        private int StepCaret (TextBoxLayout laid_out, int step)
            => laid_out.IndexMap.ToUtf16 (laid_out.StepCaret (laid_out.IndexMap.ToCodePoint (cursor_index), step));

        public char? PasswordCharacter {
            get => password_char;
            set {
                if (password_char != value) {
                    password_char = value;
                    layout = null;
                    Invalidate ();
                }
            }
        }

        public string Placeholder {
            get => placeholder;
            set {
                if (placeholder != value) {
                    placeholder = value;
                    layout = null;
                    Invalidate ();
                }
            }
        }

        public Color PlaceholderFontColor {
            get => placeholder_font_color ?? Theme.ForegroundDisabledColor;
            set {
                if (placeholder_font_color != value) {
                    placeholder_font_color = value;
                    layout = null;
                    Invalidate ();
                }
            }
        }

        public bool ReadOnly {
            get => read_only;
            set {
                if (read_only != value) {
                    read_only = value;
                    Invalidate ();
                }
            }
        }

        private void RemoveText (int start, int length)
        {
            CaptureUndo (EditKind.Remove);

            text = text.Remove (start, length);
            layout_stale = true;

            Invalidate ();
        }

        public void Reset () => layout = null;

        public void SelectAll ()
        {
            selection_start = 0;
            selection_end = text.Length;

            Invalidate ();
        }

        public string SelectedText => IsTextSelected ? text.Substring (Math.Min (selection_start, selection_end), SelectionLength) : string.Empty;

        // Under the upstream look (an app that chose its font) a box selects as upstream's edit control does: Highlight
        // behind HighlightText. It was the theme's pale blue behind the text's own colour.
        public Color SelectionColor {
            get => selection_color ?? (FieldUpstreamLook.Applies ? SystemColors.Highlight.ToPaintColor () : Theme.TextSelectionBackgroundColor);
            set {
                if (selection_color != value) {
                    selection_color = value;
                    Invalidate ();
                }
            }
        }

        public int SelectionEnd {
            get => selection_end;
            set {
                if (selection_end != value) {
                    selection_end = value;
                    Invalidate ();
                }
            }
        }

        public int SelectionLength => Math.Abs (selection_end - selection_start);

        public int SelectionStart {
            get => selection_start;
            set {
                if (selection_start != value) {
                    selection_start = value;
                    Invalidate ();
                }
            }
        }

        public bool SetCursorToCharIndex (int index)
        {
            // Clamped to the REAL text. The laid-out block is the placeholder while the text is empty
            // (see DisplayText), so Right/End/Down in an empty box with PlaceholderText = "Search"
            // moved the caret to index 1..6 -- inside a string that is not the content -- and the next
            // insert did text.Insert (6, "a") on an empty string and threw (TXT-06).
            index = MathCompat.Clamp (index, 0, text.Length);

            if (cursor_index == index)
                return false;

            cursor_index = index;
            NotifySelection ();

            return true;
        }

        // TXT-12. The culture is the thread's, as upstream: ES_UPPERCASE is a Win32 edit-control flag
        // and CharUpper follows the current locale, so a Turkish user's dotless-i behaves as it does in
        // WinForms rather than invariantly.
        internal string ApplyCasing (string value)
        {
            if (value.Length == 0)
                return value;

            return textbox.CharacterCasing switch {
                CharacterCasing.Upper => value.ToUpper (System.Globalization.CultureInfo.CurrentCulture),
                CharacterCasing.Lower => value.ToLower (System.Globalization.CultureInfo.CurrentCulture),
                _ => value,
            };
        }

        private string StripInvalidCharacters (string text)
        {
            if (multiline)
                return text;

            foreach (var c in invalid_singleline_characters)
                text = text.Replace (c, string.Empty);

            return text;
        }

        public string Text {
            get => text;
            set {
                // Backstop for the same WinForms coercion TextBox.Text applies: DisplayText and
                // StripInvalidCharacters both dereference this field, so it must never hold null.
                value ??= string.Empty;

                // Programmatic assignment is cased too: upstream's flag is on the edit control, so it
                // converts WM_SETTEXT the same as typing. A code field marked Upper therefore reads
                // back upper case whether the user typed it or the binding filled it (TXT-12).
                value = ApplyCasing (value);

                if (text != value) {
                    BeginSelectionBatch ();

                    try {
                        SetTextCore (value);
                    } finally {
                        EndSelectionBatch ();
                    }
                }
            }
        }

        private void SetTextCore (string value)
        {
            // WM_SETTEXT resets the Win32 edit control's undo buffer, so a programmatic
            // assignment discards the step rather than becoming one.
            ClearUndo ();

            text = value;
            layout_stale = true;

            // WM_SETTEXT also empties the selection. Keeping it left a selection that could
            // reach past the end of the new text, and the next character typed deleted
            // through it -- ArgumentOutOfRangeException out of a keystroke (found by the
            // SendKeys tests, W6 mechanisms: select all, assign "", type).
            Deselect ();

            // If the Text property is changed, we need to reset the cursor to the top
            SetCursorToCharIndex (0);
            Invalidate ();
        }

        public int Width {
            get => width;
            set {
                if (width != value) {
                    width = value;
                    layout = null;
                    Invalidate ();
                }
            }
        }
    }
}
