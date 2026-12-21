using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // A ribbon narrower than its groups: the groups that do not fit move behind an overflow button
    // at the right-hand end, which lists their commands as a menu.
    [Collection ("Headless")]
    public sealed class RibbonOverflowTests : IDisposable
    {
        public RibbonOverflowTests () => HeadlessRenderer.Use ();

        public void Dispose () => Application.ClosePopups ();

        private sealed class Fixture
        {
            internal required Ribbon Ribbon { get; init; }
            internal required Form Form { get; init; }
            internal required RibbonItemGroup[] Groups { get; init; }
            internal required ToolStripComboBox Font { get; init; }
        }

        // Four groups of three large items each; the last also hosts a combo box.
        private static Fixture Build (int width)
        {
            // Not docked: a ribbon docks to the top of its parent by default and would take the
            // form's width instead of the one under test.
            var ribbon = new Ribbon { Dock = DockStyle.None, Width = width, Height = 140 };
            var tab = ribbon.TabPages.Add ("Home");
            var groups = new RibbonItemGroup[4];
            ToolStripComboBox? font = null;

            for (var g = 0; g < groups.Length; g++) {
                groups[g] = tab.Groups.Add ($"Group {g}");

                for (var i = 0; i < 3; i++)
                    groups[g].Items.Add (new ToolStripButton { Text = $"Item {g}.{i}" });
            }

            font = new ToolStripComboBox { Size = new Size (100, 22) };
            groups[3].Items.Add (new RibbonItemStack ()).AddRow (font);

            var form = new Form { Width = 900, Height = 300 };
            form.Controls.Add (ribbon);
            form.Show ();

            PaintSurface.Render (ribbon).Dispose ();

            return new Fixture { Ribbon = ribbon, Form = form, Groups = groups, Font = font };
        }

        private static Point Centre (Rectangle r) => new Point (r.Left + r.Width / 2, r.Top + r.Height / 2);

        [Fact]
        public void A_ribbon_wide_enough_for_its_groups_has_no_overflow_button ()
        {
            var f = Build (800);

            try {
                Assert.False (f.Ribbon.ShowsOverflowButton);
                Assert.All (f.Groups, g => Assert.False (g.IsOverflowed));
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void Groups_that_do_not_fit_are_moved_behind_the_overflow_button ()
        {
            var f = Build (300);

            try {
                Assert.True (f.Ribbon.ShowsOverflowButton);

                // From the right-hand end: the first group stays, the last goes.
                Assert.False (f.Groups[0].IsOverflowed);
                Assert.True (f.Groups[3].IsOverflowed);

                var button = f.Ribbon.OverflowButton.Bounds;

                Assert.Equal (f.Ribbon.Width, button.Right);

                // What stays is whole: no group runs under the button or off the edge.
                foreach (var group in f.Groups.Where (g => !g.IsOverflowed))
                    Assert.True (group.Bounds.Right <= button.Left, $"'{group.Text}' at {group.Bounds} runs under the overflow button at {button}");
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void An_overflowed_groups_items_cannot_be_clicked_where_they_used_to_be ()
        {
            var wide = Build (800);
            Point where;

            try {
                where = Centre (wide.Groups[3].Items[0].Bounds);
            } finally {
                wide.Form.Close ();
            }

            var f = Build (300);

            try {
                var clicked = 0;

                foreach (var group in f.Groups)
                    foreach (var item in group.Items)
                        item.Click += (_, _) => clicked++;

                // Off the right-hand edge of the narrow ribbon, and also anywhere a stale rectangle
                // from an earlier layout might still be answering.
                f.Ribbon.DriveClick (where);

                Assert.Equal (0, clicked);
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void The_overflow_menu_lists_the_hidden_commands_and_runs_them ()
        {
            var f = Build (300);

            try {
                var hidden = f.Groups[3].Items[1];
                var clicked = 0;
                hidden.Click += (_, _) => clicked++;

                f.Ribbon.DriveClick (Centre (f.Ribbon.OverflowButton.Bounds));

                Assert.True (f.Ribbon.OverflowButton.IsDropDownOpened);

                var entries = f.Ribbon.OverflowButton.DropDownItems.Cast<MenuItem> ().ToList ();

                // The hidden groups' commands, each under its group's name...
                Assert.Contains (entries, e => e.Text == "Group 3" && !e.Enabled);
                var entry = Assert.Single (entries, e => e.Text == hidden.Text);

                // ...and none of the commands still on the ribbon.
                Assert.DoesNotContain (entries, e => e.Text == f.Groups[0].Items[0].Text);

                ((ToolStripItem)entry).PerformClick ();

                Assert.Equal (1, clicked);
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void An_overflow_entry_mirrors_its_commands_state ()
        {
            var f = Build (300);

            try {
                var disabled = f.Groups[3].Items[0];
                var latched = (ToolStripButton)f.Groups[3].Items[1];
                disabled.Enabled = false;
                latched.Checked = true;

                f.Ribbon.DriveClick (Centre (f.Ribbon.OverflowButton.Bounds));

                var entries = f.Ribbon.OverflowButton.DropDownItems.Cast<MenuItem> ().ToList ();

                Assert.False (entries.Single (e => e.Text == disabled.Text).Enabled);
                Assert.True (entries.Single (e => e.Text == latched.Text).Checked);
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void A_control_hosted_in_an_overflowed_group_is_hidden ()
        {
            var f = Build (300);

            try {
                Assert.True (f.Groups[3].IsOverflowed);
                Assert.False (f.Font.Control.Visible && ReferenceEquals (f.Font.Control.Parent, f.Ribbon),
                    "the combo box of a group that is not shown is still on the ribbon");
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void Widening_the_ribbon_brings_the_groups_back ()
        {
            var f = Build (300);

            try {
                Assert.True (f.Ribbon.ShowsOverflowButton);

                f.Ribbon.Width = 800;
                PaintSurface.Render (f.Ribbon).Dispose ();

                Assert.False (f.Ribbon.ShowsOverflowButton);
                Assert.All (f.Groups, g => Assert.False (g.IsOverflowed));
                Assert.True (f.Font.Control.Visible);

                var clicked = 0;
                f.Groups[3].Items[0].Click += (_, _) => clicked++;
                f.Ribbon.DriveClick (Centre (f.Groups[3].Items[0].Bounds));

                Assert.Equal (1, clicked);

                // And narrow again: the combo box that came back with its group goes with it.
                f.Ribbon.Width = 300;
                PaintSurface.Render (f.Ribbon).Dispose ();

                Assert.True (f.Groups[3].IsOverflowed);
                Assert.False (f.Font.Control.Visible, "the combo box of a group that is not shown is still on the ribbon");
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void A_drop_down_that_fills_itself_when_opening_still_opens ()
        {
            // Not overflow, but the same rule the overflow menu relies on: an empty drop-down button
            // is still a drop-down button.
            var f = Build (800);

            try {
                var lazy = new ToolStripDropDownButton { Text = "Recent" };
                lazy.DropDownOpening += (_, _) => {
                    lazy.DropDownItems.Clear ();
                    lazy.DropDownItems.Add (new ToolStripMenuItem ("report.rdl"));
                };

                f.Groups[0].Items.Add (lazy);
                PaintSurface.Render (f.Ribbon).Dispose ();

                f.Ribbon.DriveClick (Centre (lazy.Bounds));

                Assert.True (lazy.IsDropDownOpened, "an empty drop-down button was treated as a plain button");
            } finally {
                f.Form.Close ();
            }
        }
    }
}
