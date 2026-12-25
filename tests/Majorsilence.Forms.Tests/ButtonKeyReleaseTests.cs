using System.Linq;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // Issue #863: a MessageBox shown from CellEndEdit flashed and closed. The Enter that committed the
    // cell was still down when the box opened, and its release reached the box's focused button, which
    // clicked on any Enter or Space release. Upstream's ButtonBase clicks on a release only when it saw
    // the press (FlagMouseDown), and Enter is the form's dialog key, acted on at the press.
    //
    // Keys go through Form.HandleKeyDown/HandleKeyUp, the backend entry.
    [Collection ("Headless")]
    public class ButtonKeyReleaseTests
    {
        [Fact]
        public void A_message_box_opened_from_CellEndEdit_by_Enter_survives_the_release ()
        {
            HeadlessRenderer.Use ();
            using var form = new Form { Width = 520, Height = 340 };
            var grid = new DataGridView { Width = 400, Height = 200 };
            grid.Columns.Add (new DataGridViewColumn { HeaderText = "C0", Width = 80 });
            grid.Rows.Add ("a");
            form.Controls.Add (grid);
            form.Show ();

            MessageBoxForm? box = null;
            grid.CellEndEdit += (_, _) => {
                _ = MessageBox.ShowAsync ("---->> 1");
                box = Application.OpenForms.OfType<MessageBoxForm> ().Single ();
            };

            grid.CurrentCell = grid.Rows[0].Cells[0];
            Assert.True (grid.BeginEdit (false));

            form.HandleKeyDown (Keys.Enter);
            Assert.NotNull (box);

            try {
                box!.HandleKeyUp (Keys.Enter);

                Assert.True (box.Visible);
                Assert.Equal (DialogResult.None, box.DialogResult);
            } finally {
                box!.Close ();
            }
        }

        public static TheoryData<Keys> ActivationKeys => new () { Keys.Enter, Keys.Space };

        private static (Form Form, T Control) Focused<T> () where T : Control, new ()
        {
            HeadlessRenderer.Use ();
            var form = new Form { Width = 300, Height = 200 };
            var control = new T ();
            form.Controls.Add (control);
            form.Show ();
            control.Select ();

            return (form, control);
        }

        [Theory]
        [MemberData (nameof (ActivationKeys))]
        public void A_button_clicks_once_for_a_press_and_release_and_not_for_a_release_alone (Keys key)
        {
            var (form, button) = Focused<Button> ();
            using var _f = form;
            var clicks = 0;
            button.Click += (_, _) => clicks++;

            form.HandleKeyUp (key);
            Assert.Equal (0, clicks);

            form.HandleKeyDown (key);
            form.HandleKeyUp (key);
            Assert.Equal (1, clicks);
        }

        [Theory]
        [MemberData (nameof (ActivationKeys))]
        public void A_check_box_ignores_a_release_it_saw_no_press_for (Keys key)
        {
            var (form, check) = Focused<CheckBox> ();
            using var _f = form;

            form.HandleKeyUp (key);
            Assert.False (check.Checked);

            form.HandleKeyDown (key);
            form.HandleKeyUp (key);
            Assert.True (check.Checked);
        }

        [Theory]
        [MemberData (nameof (ActivationKeys))]
        public void A_radio_button_ignores_a_release_it_saw_no_press_for (Keys key)
        {
            var (form, radio) = Focused<RadioButton> ();
            using var _f = form;
            radio.Checked = false;
            var clicks = 0;
            radio.Click += (_, _) => clicks++;

            form.HandleKeyUp (key);
            Assert.Equal (0, clicks);

            form.HandleKeyDown (key);
            form.HandleKeyUp (key);
            Assert.Equal (1, clicks);
        }

        [Fact]
        public void A_press_is_forgotten_when_the_button_loses_focus ()
        {
            var (form, button) = Focused<Button> ();
            using var _f = form;
            var other = new TextBox { Top = 60 };
            form.Controls.Add (other);
            var clicks = 0;
            button.Click += (_, _) => clicks++;

            form.HandleKeyDown (Keys.Space);
            other.Select ();
            button.Select ();
            form.HandleKeyUp (Keys.Space);

            Assert.Equal (0, clicks);
        }

        [Fact]
        public void Space_and_Enter_held_together_each_complete_their_own_press ()
        {
            var (form, check) = Focused<CheckBox> ();
            using var _f = form;
            var clicks = 0;
            check.Click += (_, _) => clicks++;

            form.HandleKeyDown (Keys.Space);
            form.HandleKeyDown (Keys.Enter);
            form.HandleKeyUp (Keys.Space);
            form.HandleKeyUp (Keys.Enter);

            Assert.Equal (2, clicks);
        }

        // A dialog opened by the press takes the window's activation, not the control's focus, so the
        // release that closes it must not find that press still pending.
        [Fact]
        public void A_press_is_forgotten_when_the_window_is_deactivated ()
        {
            var (form, check) = Focused<CheckBox> ();
            using var _f = form;

            form.HandleKeyDown (Keys.Enter);
            form.OnBackendDeactivated ();
            form.HandleKeyUp (Keys.Enter);

            Assert.False (check.Checked);
        }

        [Fact]
        public void Enter_presses_the_focused_button_rather_than_the_AcceptButton ()
        {
            var (form, button) = Focused<Button> ();
            using var _f = form;
            var accept = new Button { Top = 60 };
            form.Controls.Add (accept);
            form.AcceptButton = accept;
            var focused_clicks = 0;
            var accept_clicks = 0;
            button.Click += (_, _) => focused_clicks++;
            accept.Click += (_, _) => accept_clicks++;

            form.HandleKeyDown (Keys.Enter);
            form.HandleKeyUp (Keys.Enter);

            Assert.Equal ((1, 0), (focused_clicks, accept_clicks));
        }
    }
}
