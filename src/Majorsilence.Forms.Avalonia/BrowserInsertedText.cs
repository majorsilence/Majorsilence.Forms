namespace Majorsilence.Forms
{
    /// <summary>
    /// Picks out the text a browser inserts that nothing else delivers to a control.
    /// </summary>
    /// <remarks>
    /// Avalonia.Browser (12.1.1) takes typed text from two places only: a <c>keydown</c> naming a printable character, and
    /// <c>compositionend</c> (its <c>webapp/modules/avalonia/input.ts</c>: the <c>beforeinput</c> handler passes no data, and
    /// nothing listens for <c>input</c>). Text that arrives as a bare <c>insertText</c> -- an emoji picker, voice dictation, a soft
    /// keyboard that reports "Unidentified" for a digit or punctuation key -- lands in the hidden input element and stops there.
    /// The browser raises that same event after an ordinary key press, which Avalonia has already delivered, so the key just
    /// pressed is remembered and its own insertion is left alone.
    ///
    /// The text is chosen at <c>beforeinput</c> but delivered only at the <c>input</c> that follows it. A page may cancel a
    /// <c>beforeinput</c> to refuse an insertion, and it can do so in any handler after ours; the browser then makes no
    /// insertion and raises no <c>input</c>, so text held for a cancelled event is never delivered. Every <c>input</c> follows a
    /// <c>beforeinput</c> of its own, which replaces whatever was held, so a refused insertion cannot ride on a later one.
    /// </remarks>
    internal sealed class BrowserInsertedText
    {
        private string? key_pressed;
        private string? pending;

        /// <summary>A key went down; <paramref name="key"/> is the event's <c>key</c> value.</summary>
        internal void KeyDown (string? key) => key_pressed = key;

        /// <summary>
        /// A key came up. A press that inserted nothing (a shortcut, an arrow) must not hide the next insertion of the
        /// same character.
        /// </summary>
        internal void KeyUp () => key_pressed = null;

        /// <summary>
        /// Takes a <c>beforeinput</c> event and holds the text the focused control is owed if the insertion goes ahead.
        /// Returns that text, or null when this event is not an insertion or something else already delivers it.
        /// </summary>
        internal string? BeforeInput (string? inputType, string? data, bool isComposing)
        {
            var key = key_pressed;
            key_pressed = null;

            // Composed text arrives through compositionend; paste, deletion and line breaks have their own paths.
            if (inputType != "insertText" || isComposing || string.IsNullOrEmpty (data))
                pending = null;
            else
                pending = key == data ? null : data;

            return pending;
        }

        /// <summary>
        /// Takes an <c>input</c> event: the insertion happened. Returns the text to hand to the focused control, or null
        /// when there is none.
        /// </summary>
        internal string? Input ()
        {
            var text = pending;
            pending = null;
            return text;
        }
    }
}
