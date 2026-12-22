using System.Drawing;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Implemented by a control that is not a <see cref="TextBoxBase"/> but takes typed text, such as a custom editor. While it
    /// has focus the platform's input method is switched on for it (and the on-screen keyboard raised where there is one),
    /// with its candidate window beside the caret. The composed text arrives as ordinary <c>KeyPress</c> events.
    /// </summary>
    public interface ITextInputControl
    {
        /// <summary>Gets whether text can be typed now; false while the control is showing something read-only.</summary>
        bool AcceptsTextInput { get; }

        /// <summary>Gets where the caret is, in the control's client coordinates.</summary>
        Rectangle CaretBounds { get; }
    }
}
