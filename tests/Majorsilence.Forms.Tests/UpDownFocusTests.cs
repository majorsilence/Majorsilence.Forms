using System.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // UpDownBase is a ContainerControl, so it took Panel's TabStop = false and no Selectable style: Tab
    // passed over every NumericUpDown and DomainUpDown, and a click did not focus one, so nothing could be
    // typed into it. Upstream's spin boxes are tab stops.
    [Collection ("Headless")]
    public class UpDownFocusTests
    {
        private static Form Show (params Control[] controls)
        {
            HeadlessRenderer.Use ();
            var form = new Form { Width = 300, Height = 300 };

            for (var i = 0; i < controls.Length; i++) {
                controls[i].SetBounds (10, 10 + i * 40, 120, 24);
                controls[i].TabIndex = i;
                form.Controls.Add (controls[i]);
            }

            form.Show ();
            return form;
        }

        [Fact]
        public void Tab_reaches_a_spin_box_and_moves_on_from_it ()
        {
            var first = new TextBox ();
            var number = new NumericUpDown ();
            var domain = new DomainUpDown ();
            var last = new TextBox ();
            using var form = Show (first, number, domain, last);
            first.Select ();

            HeadlessRenderer.KeyDown (form, Keys.Tab);
            Assert.True (number.Focused);

            HeadlessRenderer.KeyDown (form, Keys.Tab);
            Assert.True (domain.Focused);

            HeadlessRenderer.KeyDown (form, Keys.Tab);
            Assert.True (last.Focused);
        }

        [Fact]
        public void Clicking_a_NumericUpDown_lets_the_arrow_keys_change_it ()
        {
            var first = new TextBox ();
            var number = new NumericUpDown { Value = 5 };
            using var form = Show (first, number);
            first.Select ();

            var at = number.PointToScreen (new Point (20, 12));
            at = form.PointToClient (at);
            HeadlessRenderer.Click (form, at.X, at.Y);
            HeadlessRenderer.KeyDown (form, Keys.Up);

            Assert.True (number.Focused);
            Assert.Equal (6, number.Value);
        }

        [Fact]
        public void A_typed_number_is_in_Value_when_Tab_leaves_the_box_to_be_validated ()
        {
            var number = new NumericUpDown { Value = 5 };
            var last = new TextBox ();
            using var form = Show (number, last);
            number.Select ();
            decimal validated = -1;
            number.Validating += (_, _) => validated = number.Value;

            HeadlessRenderer.TextInput (form, "6");
            HeadlessRenderer.KeyDown (form, Keys.Tab);

            Assert.True (last.Focused);
            Assert.Equal (6, validated);
        }

        [Fact]
        public void The_arrow_keys_move_through_a_focused_DomainUpDown ()
        {
            var domain = new DomainUpDown ();
            domain.Items.Add ("one");
            domain.Items.Add ("two");
            domain.SelectedIndex = 0;
            using var form = Show (domain);
            domain.Select ();

            HeadlessRenderer.KeyDown (form, Keys.Down);
            Assert.Equal (1, domain.SelectedIndex);

            HeadlessRenderer.KeyDown (form, Keys.Up);
            Assert.Equal (0, domain.SelectedIndex);

            domain.InterceptArrowKeys = false;
            HeadlessRenderer.KeyDown (form, Keys.Down);
            Assert.Equal (0, domain.SelectedIndex);
        }
    }
}
