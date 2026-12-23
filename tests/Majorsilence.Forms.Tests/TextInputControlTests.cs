using System.Drawing;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    /// <summary>A custom control that takes text gets the input method switched on for it, with its own caret position.</summary>
    public class TextInputControlTests
    {
        private sealed class Editor : Control, ITextInputControl
        {
            public Editor () => SetStyle (ControlStyles.Selectable, true);

            public bool AcceptsTextInput { get; set; } = true;

            public Rectangle CaretBounds => new Rectangle (30, 40, 1, 12);
        }

        [Fact]
        public void Focusing_it_switches_text_input_on_and_reports_the_caret_in_window_coordinates ()
        {
            using var form = new Form { Width = 300, Height = 200 };
            var panel = new Panel { Bounds = new Rectangle (10, 20, 200, 150) };
            var editor = new Editor { Bounds = new Rectangle (5, 6, 150, 100) };
            var button = new Button { Bounds = new Rectangle (0, 120, 80, 24) };
            panel.Controls.Add (editor);
            panel.Controls.Add (button);
            form.Controls.Add (panel);
            form.Show ();
            var backend = (HeadlessWindowHost)form.Backend;

            editor.Focus ();

            Assert.True (backend.TextInputActive);
            Assert.Equal (TextInputKind.Multiline, backend.LastTextInputKind);
            // Window coordinates take in whatever the form puts above its controls (its own title bar).
            var above = 0;
            for (Control? c = panel.Parent; c is not null and not ControlAdapter; c = c.Parent)
                above += c.Top;
            Assert.Equal (new Rectangle (45, 66 + above, 1, 12), form.TryGetCaretRectangleLogical ());

            button.Focus ();

            Assert.False (backend.TextInputActive);
        }
    }
}
