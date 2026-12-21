using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Automation;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // Reaching a Ribbon without a mouse: the arrow keys along its items, shortcut keys on the
    // entries of its menus, and its items in the automation tree.
    [Collection ("Headless")]
    public sealed class RibbonKeyboardTests : IDisposable
    {
        public RibbonKeyboardTests () => HeadlessRenderer.Use ();

        public void Dispose () => Application.ClosePopups ();

        private sealed class Fixture
        {
            internal required Ribbon Ribbon { get; init; }
            internal required Form Form { get; init; }
            internal required ToolStripButton New { get; init; }
            internal required ToolStripButton Disabled { get; init; }
            internal required ToolStripDropDownButton More { get; init; }
            internal required ToolStripSplitButton Paste { get; init; }
            internal required ToolStripButton Cut { get; init; }
        }

        // New | (disabled) | More v | Paste (split) | [ Cut ]      and a second tab
        private static Fixture Build ()
        {
            var ribbon = new Ribbon { Name = "ribbon", Width = 600, Height = 140 };
            var group = ribbon.TabPages.Add ("Home").Groups.Add ("Actions");

            var @new = new ToolStripButton { Name = "newButton", Text = "New" };
            var disabled = new ToolStripButton { Text = "Off", Enabled = false };
            var more = new ToolStripDropDownButton { Text = "More" };
            more.DropDownItems.Add (new ToolStripMenuItem ("First"));
            var paste = new ToolStripSplitButton { Text = "Paste" };
            paste.DropDownItems.Add (new ToolStripMenuItem ("Paste special"));
            var cut = new ToolStripButton { Name = "cutButton", Text = "Cut" };

            group.Items.Add (@new);
            group.Items.Add (disabled);
            group.Items.Add (more);
            group.Items.Add (paste);
            group.Items.Add (new RibbonItemStack ()).AddRow (cut);

            var other = ribbon.TabPages.Add ("Insert").Groups.Add ("Shapes");
            var shapes = new ToolStripDropDownButton { Text = "Shapes" };
            shapes.DropDownItems.Add (new ToolStripMenuItem ("Line") { Name = "lineItem", ShortcutKeys = Keys.Control | Keys.L });
            other.Items.Add (shapes);

            var form = new Form { Width = 700, Height = 300 };
            form.Controls.Add (ribbon);
            form.Show ();

            PaintSurface.Render (ribbon).Dispose ();

            return new Fixture { Ribbon = ribbon, Form = form, New = @new, Disabled = disabled, More = more, Paste = paste, Cut = cut };
        }

        private static void Press (Ribbon ribbon, Keys key) => ribbon.RaiseKeyDown (new KeyEventArgs (key));

        [Fact]
        public void The_arrow_keys_move_along_the_items_and_skip_a_disabled_one ()
        {
            var f = Build ();

            try {
                Press (f.Ribbon, Keys.Right);
                Assert.Same (f.New, f.Ribbon.FocusedItem);

                Press (f.Ribbon, Keys.Right);
                Assert.Same (f.More, f.Ribbon.FocusedItem);

                Press (f.Ribbon, Keys.End);
                Assert.Same (f.Cut, f.Ribbon.FocusedItem);

                // No wrapping: the end is the end.
                Press (f.Ribbon, Keys.Right);
                Assert.Same (f.Cut, f.Ribbon.FocusedItem);

                Press (f.Ribbon, Keys.Left);
                Assert.Same (f.Paste, f.Ribbon.FocusedItem);

                Press (f.Ribbon, Keys.Home);
                Assert.Same (f.New, f.Ribbon.FocusedItem);
            } finally {
                f.Form.Close ();
            }
        }

        [Theory]
        [InlineData (Keys.Enter)]
        [InlineData (Keys.Space)]
        public void Enter_and_Space_run_the_focused_item (Keys key)
        {
            var f = Build ();

            try {
                var clicked = 0;
                f.New.Click += (_, _) => clicked++;

                Press (f.Ribbon, Keys.Home);
                Press (f.Ribbon, key);

                Assert.Equal (1, clicked);
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void Down_opens_a_drop_down_and_Escape_closes_it ()
        {
            var f = Build ();

            try {
                Press (f.Ribbon, Keys.Home);
                Press (f.Ribbon, Keys.Right);
                Assert.Same (f.More, f.Ribbon.FocusedItem);

                Press (f.Ribbon, Keys.Down);
                Assert.True (f.More.IsDropDownOpened);

                Press (f.Ribbon, Keys.Escape);
                Assert.False (f.More.IsDropDownOpened);
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void On_a_split_button_Enter_is_the_button_and_Down_is_the_menu ()
        {
            var f = Build ();

            try {
                var button_clicks = 0;
                f.Paste.ButtonClick += (_, _) => button_clicks++;

                Press (f.Ribbon, Keys.End);
                Press (f.Ribbon, Keys.Left);
                Assert.Same (f.Paste, f.Ribbon.FocusedItem);

                Press (f.Ribbon, Keys.Enter);

                Assert.Equal (1, button_clicks);
                Assert.False (f.Paste.IsDropDownOpened);

                Press (f.Ribbon, Keys.Down);

                Assert.Equal (1, button_clicks);
                Assert.True (f.Paste.IsDropDownOpened);
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void A_shortcut_key_on_a_ribbon_menu_entry_runs_it_whichever_tab_is_showing ()
        {
            var f = Build ();

            try {
                var line = 0;
                var open = 0;

                // On the Insert tab, which is not the selected one...
                var entry = f.Ribbon.TabPages[1].Groups[0].Items[0].Items[0];
                entry.Click += (_, _) => line++;

                // ...and in the application menu.
                var open_entry = new ToolStripMenuItem ("Open...") { ShortcutKeys = Keys.Control | Keys.O };
                open_entry.Click += (_, _) => open++;
                f.Ribbon.ApplicationButton.DropDownItems.Add (open_entry);

                Assert.True (KeyboardShortcuts.TryInvokeMenuShortcut (f.Form, Keys.Control | Keys.L));
                Assert.True (KeyboardShortcuts.TryInvokeMenuShortcut (f.Form, Keys.Control | Keys.O));

                Assert.Equal (1, line);
                Assert.Equal (1, open);

                // A disabled entry's shortcut does nothing, as on a menu bar.
                open_entry.Enabled = false;

                Assert.False (KeyboardShortcuts.TryInvokeMenuShortcut (f.Form, Keys.Control | Keys.O));
                Assert.Equal (1, open);
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void The_automation_tree_contains_the_ribbons_items_where_they_are ()
        {
            var f = Build ();

            try {
                var all = AutomationProvider.BuildTree (f.Form).Self ().ToList ();
                var ribbon = Assert.Single (all, e => e.AutomationId == "ribbon");

                var large = Assert.Single (all, e => e.AutomationId == "newButton");
                var small = Assert.Single (all, e => e.AutomationId == "cutButton");

                Assert.Equal ("New", large.Name);
                Assert.Equal (f.New.Bounds.Size, large.Bounds.Size);
                Assert.Equal (ribbon.Bounds.X + f.New.Bounds.X, large.Bounds.X);
                Assert.Equal (ribbon.Bounds.Y + f.New.Bounds.Y, large.Bounds.Y);

                Assert.Equal (f.Cut.Bounds.Size, small.Bounds.Size);
                Assert.Equal (ribbon.Bounds.Y + f.Cut.Bounds.Y, small.Bounds.Y);

                // Not the items of a tab that is not showing: they have no place on screen.
                Assert.DoesNotContain (all, e => e.AutomationId == "lineItem");
            } finally {
                f.Form.Close ();
            }
        }
    }
}
