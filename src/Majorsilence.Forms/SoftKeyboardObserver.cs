using System;
using Majorsilence.Forms.Backends;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Watches a window's keyboard-focus choke-point and tells the backend when a text-editing control
    /// gains or loses focus, so a single-view backend (browser / Android / iOS) can raise or dismiss the
    /// platform's on-screen keyboard. One subscription covers the whole window — focus is observed at
    /// the framework's single choke-point, <see cref="ControlAdapter.SelectedControlChanged"/> (the same
    /// hook <see cref="Automation.AutomationObserver"/> uses).
    ///
    /// On desktop the Avalonia backend uses it to switch the input method on for the focused control; other
    /// backends leave <see cref="IWindowBackend.SetTextInputActive"/> as a no-op. Created and disposed by <see cref="WindowBase"/>.
    /// </summary>
    internal sealed class SoftKeyboardObserver : IDisposable
    {
        private readonly WindowBase _window;
        private bool _active;
        private bool _disposed;

        internal SoftKeyboardObserver (WindowBase window)
        {
            _window = window ?? throw new ArgumentNullException (nameof (window));
            _window.adapter.SelectedControlChanged += OnSelectedControlChanged;
        }

        private void OnSelectedControlChanged (object? sender, Control? control)
        {
            var editable = control as TextBoxBase;
            var active = editable is { ReadOnly: false, Enabled: true } || control is { Enabled: true } and ITextInputControl { AcceptsTextInput: true };

            if (active == _active && !active)
                return;

            _active = active;
            try {
                _window.Backend.SetTextInputActive (active, !active ? TextInputKind.Normal : KindOf (control));
            } catch (Exception) {
                // A backend that can't drive its IME is not a framework error; never let it break focus.
            }
        }

        private static TextInputKind KindOf (Control? control) => control switch {
            TextBoxBase box => KindOf (box),
            NumericUpDown number => number.KeyboardKind,
            _ => TextInputKind.Multiline,   // a custom editor
        };

        // Multiline outranks everything (the return key is a newline). A masked box is Password, or Pin when it also asked for a number pad.
        // Otherwise the control's own request is what is asked for.
        private static TextInputKind KindOf (TextBoxBase box) => box switch {
            { Multiline: true } => TextInputKind.Multiline,
            TextBox { PasswordChar: not '\0' } => box.InputKind is TextInputKind.Number or TextInputKind.Phone or TextInputKind.Pin
                ? TextInputKind.Pin
                : TextInputKind.Password,
            _ => box.InputKind,
        };

        public void Dispose ()
        {
            if (_disposed)
                return;
            _disposed = true;

            _window.adapter.SelectedControlChanged -= OnSelectedControlChanged;

            // Focus is going away with the window; make sure a lingering keyboard goes too.
            if (_active) {
                try { _window.Backend.SetTextInputActive (false, TextInputKind.Normal); }
                catch (Exception) { }
            }
        }
    }
}
