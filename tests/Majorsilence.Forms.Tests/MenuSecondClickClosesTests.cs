using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // Issue #737: a second click on a MenuStrip's open top-level item "blinked" its drop-down -- closed
    // it and opened it again -- instead of closing it, as upstream's does.
    //
    // The drop-down is its own activating popup window. Clicking back on the menu bar activates the
    // form, so the popup deactivates and Application.ScheduleClosePopupsOnDeactivate posts a close
    // (AppFocusChange). That close ran before the click reached the strip, so the strip saw a closed menu
    // and treated the click as "open it". Which side of the press the close lands on depends on the
    // host's event ordering, so both are driven here.
    [Collection ("Headless")]
    public class MenuSecondClickClosesTests
    {
        public enum Dismissal
        {
            // No activation traffic at all: the strip's own toggle decides.
            None,
            // The posted close runs before the press reaches the strip.
            BeforePress,
            // The posted close runs between the press and the release.
            BetweenPressAndRelease,
        }

        public enum Owner
        {
            MenuStripItem,
            ToolStripDropDownButton,
            // Pressed on its arrow half, the only half that opens the drop-down.
            ToolStripSplitButtonArrow,
        }

        [Theory]
        [InlineData (Owner.MenuStripItem, Dismissal.None)]
        [InlineData (Owner.MenuStripItem, Dismissal.BeforePress)]
        [InlineData (Owner.MenuStripItem, Dismissal.BetweenPressAndRelease)]
        [InlineData (Owner.ToolStripDropDownButton, Dismissal.None)]
        [InlineData (Owner.ToolStripDropDownButton, Dismissal.BeforePress)]
        [InlineData (Owner.ToolStripDropDownButton, Dismissal.BetweenPressAndRelease)]
        [InlineData (Owner.ToolStripSplitButtonArrow, Dismissal.None)]
        [InlineData (Owner.ToolStripSplitButtonArrow, Dismissal.BeforePress)]
        [InlineData (Owner.ToolStripSplitButtonArrow, Dismissal.BetweenPressAndRelease)]
        public void SecondClick_OnOpenTopLevelItem_ClosesItsDropDown (Owner owner, Dismissal mode)
        {
            HeadlessRenderer.Use ();

            var form = new Form ();
            ToolStrip strip = owner == Owner.MenuStripItem ? new MenuStrip () : new ToolStrip ();
            ToolStripDropDownItem file = owner switch {
                Owner.MenuStripItem => new ToolStripMenuItem ("&File"),
                Owner.ToolStripDropDownButton => new ToolStripDropDownButton ("&File"),
                _ => new ToolStripSplitButton ("&File"),
            };
            file.DropDownItems.Add (new ToolStripMenuItem ("&New"));
            file.DropDownItems.Add (new ToolStripMenuItem ("&Open"));
            strip.Items.Add (file);
            form.Controls.Add (strip);
            form.Show ();
            HeadlessRenderer.CapturePng (form, 500, 200);

            var x = file is ToolStripSplitButton split
                ? file.Bounds.X + split.DropDownButtonBounds.X + split.DropDownButtonBounds.Width / 2
                : file.Bounds.X + 5;
            var loc = WindowPoint.In (strip, x, file.Bounds.Y + 5);

            void ClickFile ()
            {
                // The popup open now (if any) is the one the click takes activation away from.
                var popup = file.OpenDropDown?.FindWindow ();

                if (popup is not null && mode != Dismissal.None) {
                    form.OnBackendActivated ();
                    popup.OnBackendDeactivated ();
                }

                if (mode == Dismissal.BeforePress)
                    Backends.Platform.Backend.DoEvents ();

                HeadlessRenderer.MouseDown (form, loc.X, loc.Y);

                if (mode == Dismissal.BetweenPressAndRelease)
                    Backends.Platform.Backend.DoEvents ();

                HeadlessRenderer.MouseUp (form, loc.X, loc.Y);
                Backends.Platform.Backend.DoEvents ();

                // A drop-down that opened takes activation, as the real popup does.
                file.OpenDropDown?.FindWindow ()?.OnBackendActivated ();
            }

            bool first, second, second_settled, third;

            try {
                ClickFile ();
                first = file.IsDropDownOpened;

                ClickFile ();
                second = file.IsDropDownOpened;
                Backends.Platform.Backend.DoEvents ();
                second_settled = file.IsDropDownOpened;

                ClickFile ();
                third = file.IsDropDownOpened;
            } finally {
                // Close before asserting: a leaked shown form becomes a later test's modal owner.
                form.Close ();
            }

            Assert.True (first, "the first click should open File's drop-down");
            Assert.False (second, "the second click on File should close its drop-down, not re-open it");
            Assert.False (second_settled, "File's drop-down should stay closed after the second click");
            Assert.True (third, "a third click on File should open its drop-down again");
        }
    }
}
