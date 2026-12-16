using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // #775, the reporter's third round: with a menu OPEN, closing the laptop's lid moved the window to the
    // external display and left the drop-down behind, well outside the window. A drop-down is its own
    // top-level window placed once in screen coordinates, so nothing carried it along when the platform
    // moved the window it was opened for. It now follows: every popup shown for the window is put back where
    // it was relative to it. The headless backend raises nothing when a window's Location is written, so "the
    // platform moved it" is the write followed by the notification a real backend sends.
    [Collection ("Headless")]
    public sealed class MenuDropDownWindowMovedTests : IDisposable
    {
        private readonly string? previous_scale = Environment.GetEnvironmentVariable ("MF_HEADLESS_SCALE");

        public MenuDropDownWindowMovedTests ()
        {
            HeadlessRenderer.Use ();
            Headless.Screens = [new ScreenInfo ("Desk", new Rectangle (0, 0, 6000, 4000), new Rectangle (0, 0, 6000, 4000), isPrimary: true)];

            // Process-wide, and a context menu only takes the slot when it is free.
            Application.ActiveMenu = null;
        }

        public void Dispose ()
        {
            Application.ClosePopups ();
            Headless.Screens = null;
            HeadlessWindowHost.DesktopScalingOverride = null;
            Environment.SetEnvironmentVariable ("MF_HEADLESS_SCALE", previous_scale);
        }

        private static HeadlessPlatformBackend Headless => (HeadlessPlatformBackend) Platform.Backend;

        private static void PlatformMoves (WindowBase window, Point to)
        {
            window.Backend.Location = to;
            window.OnBackendMoved ();
        }

        private static (Form form, MenuStrip strip, ToolStripMenuItem edit, ToolStripMenuItem paste) MenuForm (Point location)
        {
            var form = new Form { Location = location, Size = new Size (600, 400), StartPosition = FormStartPosition.Manual };
            var strip = new MenuStrip ();
            var file = new ToolStripMenuItem ("File");
            file.DropDownItems.Add (new ToolStripMenuItem ("Open"));
            var edit = new ToolStripMenuItem ("Edit");
            edit.DropDownItems.Add (new ToolStripMenuItem ("Cut"));
            var paste = new ToolStripMenuItem ("Paste");
            paste.DropDownItems.Add (new ToolStripMenuItem ("As text"));
            edit.DropDownItems.Add (paste);
            strip.Items.Add (file);
            strip.Items.Add (edit);
            form.Controls.Add (strip);
            form.MainMenuStrip = strip;
            form.Show ();
            HeadlessRenderer.CapturePng (form, 600, 400);   // lays the strip out
            return (form, strip, edit, paste);
        }

        // A real press and release on the item, so the strip is the application's active menu as it is
        // when a user opens it.
        private static void Click (Form form, MenuStrip strip, ToolStripMenuItem item)
        {
            var at = WindowPoint.In (strip, item.Bounds.X + 5, item.Bounds.Y + 5);
            HeadlessRenderer.MouseDown (form, at.X, at.Y);
            HeadlessRenderer.MouseUp (form, at.X, at.Y);
            Platform.Backend.DoEvents ();
        }

        private static PopupWindow[] PopupsOf (WindowBase window)
            => PopupWindow.ShownPopups.Where (p => {
                WindowBase owner = p;
                while (owner is PopupWindow popup)
                    owner = popup.ParentWindow;
                return ReferenceEquals (owner, window);
            }).ToArray ();

        private static void OnDisplay (double render, double? desktop)
        {
            Environment.SetEnvironmentVariable ("MF_HEADLESS_SCALE", render.ToString (System.Globalization.CultureInfo.InvariantCulture));
            HeadlessWindowHost.DesktopScalingOverride = desktop;
        }

        // Where the drop-down opens when it is opened fresh with the window where it is now: the place a
        // drop-down that followed the window has to be in as well.
        private static Point FreshlyOpenedAt (Form form, MenuStrip strip, ToolStripMenuItem item)
        {
            Application.ClosePopups ();
            Assert.Empty (PopupsOf (form));
            Click (form, strip, item);
            return Assert.Single (PopupsOf (form)).Location;
        }

        // The reporter's steps: the lid closes with the menu open, and the window goes from the Retina panel
        // to somewhere else on a 1x monitor; then the lid opens and it comes back.
        [Fact]
        public void An_open_drop_down_follows_its_window_to_the_other_display_of_a_mac ()
        {
            OnDisplay (2.0, 1.0);
            var (form, strip, edit, _) = MenuForm (new Point (300, 200));
            using var _f = form;

            Click (form, strip, edit);
            var opened_at = Assert.Single (PopupsOf (form)).Location;

            OnDisplay (1.0, 1.0);
            PlatformMoves (form, new Point (1470, 552));

            Assert.True (edit.IsDropDownOpened);
            var followed = Assert.Single (PopupsOf (form)).Location;
            Assert.Equal (new Point (opened_at.X + (1470 - 300), opened_at.Y + (552 - 200)), followed);
            Assert.Equal (followed, FreshlyOpenedAt (form, strip, edit));

            OnDisplay (2.0, 1.0);
            PlatformMoves (form, new Point (373, 297));

            Assert.True (edit.IsDropDownOpened);
            followed = Assert.Single (PopupsOf (form)).Location;
            Assert.Equal (followed, FreshlyOpenedAt (form, strip, edit));
        }

        // Where the desktop is in device pixels the drop-down's distance from the window's origin scales with
        // the display, and the factor can change after the move that caused it.
        [Theory]
        [InlineData (true)]
        [InlineData (false)]
        public void An_open_drop_down_follows_its_window_to_a_display_of_another_scale (bool scale_arrives_after_the_move)
        {
            OnDisplay (2.0, null);
            var (form, strip, edit, _) = MenuForm (new Point (300, 200));
            using var _f = form;

            Click (form, strip, edit);
            var opened_at = Assert.Single (PopupsOf (form)).Location;
            var origin = form.Backend.PointToScreen (Point.Empty);

            if (scale_arrives_after_the_move) {
                PlatformMoves (form, new Point (2900, 500));
                OnDisplay (1.0, null);
                form.OnBackendScalingChanged ();
            } else {
                OnDisplay (1.0, null);
                PlatformMoves (form, new Point (2900, 500));
            }

            var moved_origin = form.Backend.PointToScreen (Point.Empty);
            var followed = Assert.Single (PopupsOf (form)).Location;

            // Half as far from the window's origin as it was at 2x.
            Assert.Equal (new Point (moved_origin.X + (opened_at.X - origin.X) / 2, moved_origin.Y + (opened_at.Y - origin.Y) / 2), followed);
            Assert.True (edit.IsDropDownOpened);
            Assert.Equal (followed, FreshlyOpenedAt (form, strip, edit));
        }

        // The pull-back that keeps a drop-down on screen belongs to the screen position, not to the menu: a
        // drop-down that follows its window to an edge is pulled in there, and hangs straight off its item
        // again when the window comes back to where there is room.
        [Fact]
        public void A_drop_down_that_follows_its_window_to_the_screens_edge_is_kept_on_the_screen ()
        {
            var screen = new Rectangle (0, 0, 2000, 1200);
            Headless.Screens = [new ScreenInfo ("Desk", screen, screen, isPrimary: true)];

            var (form, strip, edit, _) = MenuForm (new Point (300, 200));
            using var _f = form;

            Click (form, strip, edit);
            var drop_down = Assert.Single (PopupsOf (form));
            var with_room = drop_down.Location;
            // In the desktop's units, as the screen and the window's position are.
            var width = (int) Math.Ceiling (edit.OpenDropDown!.Width * form.DesktopScaling);

            // Far enough right that the item is still on the screen but its drop-down no longer fits beside
            // the edge. (One wholly off every screen is left where it is: see KeepOnScreen.)
            var offset = with_room.X - 300;
            var left = screen.Right - offset - width / 2;
            PlatformMoves (form, new Point (left, 200));

            Assert.True (left + offset < screen.Right && left + offset + width > screen.Right);
            Assert.Equal (screen.Right - width, drop_down.Location.X);
            Assert.Equal (with_room.Y, drop_down.Location.Y);
            Assert.Equal (drop_down.Location, FreshlyOpenedAt (form, strip, edit));

            drop_down = Assert.Single (PopupsOf (form));
            PlatformMoves (form, new Point (300, 200));

            Assert.Equal (with_room, drop_down.Location);
        }

        // Each is placed from the window, not from the drop-down it opened from, so the submenu keeps its
        // place beside its parent whichever of them is moved first.
        [Fact]
        public void A_submenu_follows_with_the_drop_down_it_opened_from ()
        {
            var (form, strip, edit, paste) = MenuForm (new Point (300, 200));
            using var _f = form;

            Click (form, strip, edit);
            paste.ShowDropDown ();
            var before = PopupsOf (form).Select (p => p.Location).ToArray ();
            Assert.Equal (2, before.Length);

            PlatformMoves (form, new Point (900, 500));

            var after = PopupsOf (form).Select (p => p.Location).ToArray ();
            Assert.Equal (before.Select (p => new Point (p.X + 600, p.Y + 300)), after);
            Assert.True (paste.IsDropDownOpened);
            Assert.True (edit.IsDropDownOpened);
        }

        // A notification sliding in, a second form being placed: not this menu's window, so not its business.
        [Fact]
        public void Another_window_moving_leaves_the_drop_down_where_it_is ()
        {
            var (form, strip, edit, _) = MenuForm (new Point (300, 200));
            using var _f = form;
            using var other = new Form { Location = new Point (1500, 100), Size = new Size (200, 100), StartPosition = FormStartPosition.Manual };
            other.Show ();

            Click (form, strip, edit);
            var opened_at = Assert.Single (PopupsOf (form)).Location;

            PlatformMoves (other, new Point (1500, 300));

            Assert.True (edit.IsDropDownOpened);
            Assert.Equal (opened_at, Assert.Single (PopupsOf (form)).Location);
        }

        // A window manager may open a popup somewhere other than where it was asked to (kept below a panel,
        // say). That is the popup's own move with its window at rest, and is not undone.
        [Fact]
        public void A_drop_down_the_platform_placed_elsewhere_is_left_there_while_its_window_is_at_rest ()
        {
            var (form, strip, edit, _) = MenuForm (new Point (300, 200));
            using var _f = form;

            Click (form, strip, edit);
            var drop_down = Assert.Single (PopupsOf (form));
            var adjusted = new Point (drop_down.Location.X, drop_down.Location.Y + 40);

            PlatformMoves (drop_down, adjusted);

            Assert.Equal (adjusted, drop_down.Location);
        }

        // macOS relocates every window of a display that went away, in no promised order: the drop-down can
        // be moved by the platform after it was already put back for its window's new position.
        [Fact]
        public void A_drop_down_the_platform_moves_after_its_window_is_put_back_on_its_item ()
        {
            var (form, strip, edit, _) = MenuForm (new Point (300, 200));
            using var _f = form;

            Click (form, strip, edit);
            var drop_down = Assert.Single (PopupsOf (form));

            PlatformMoves (form, new Point (1470, 552));
            var followed = drop_down.Location;

            PlatformMoves (drop_down, new Point (40, 60));

            Assert.Equal (followed, drop_down.Location);
        }

        // ...but not forever: a platform that insists on its own position has it after a couple of tries.
        [Fact]
        public void A_platform_that_keeps_moving_the_drop_down_wins_in_the_end ()
        {
            var (form, strip, edit, _) = MenuForm (new Point (300, 200));
            using var _f = form;

            Click (form, strip, edit);
            var drop_down = Assert.Single (PopupsOf (form));
            PlatformMoves (form, new Point (1470, 552));

            var insisted = new Point (40, 60);
            for (var i = 0; i < 10; i++)
                PlatformMoves (drop_down, insisted);

            Assert.Equal (insisted, drop_down.Location);
        }

        [Fact]
        public void An_open_combo_box_list_follows_its_window ()
        {
            using var form = new Form { Location = new Point (300, 200), Size = new Size (400, 300), StartPosition = FormStartPosition.Manual };
            var combo = new ComboBox { Left = 20, Top = 20, Width = 150 };
            combo.Items.Add ("One");
            combo.Items.Add ("Two");
            form.Controls.Add (combo);
            form.Show ();
            HeadlessRenderer.CapturePng (form, 400, 300);

            combo.DroppedDown = true;
            var opened_at = Assert.Single (PopupsOf (form)).Location;

            PlatformMoves (form, new Point (900, 500));

            Assert.True (combo.DroppedDown);
            Assert.Equal (new Point (opened_at.X + 600, opened_at.Y + 300), Assert.Single (PopupsOf (form)).Location);
            combo.DroppedDown = false;
        }

        [Fact]
        public void A_context_menu_follows_its_window ()
        {
            using var form = new Form { Location = new Point (300, 200), Size = new Size (400, 300), StartPosition = FormStartPosition.Manual };
            form.Show ();
            using var menu = new ContextMenuStrip ();
            menu.Items.Add (new ToolStripMenuItem ("Bold"));
            menu.Show (form.ContentRoot, new Point (10, 10));

            try {
                var opened_at = Assert.Single (PopupsOf (form)).Location;

                PlatformMoves (form, new Point (900, 500));

                Assert.True (menu.Visible);
                Assert.Equal (new Point (opened_at.X + 600, opened_at.Y + 300), Assert.Single (PopupsOf (form)).Location);
            } finally {
                menu.Close ();
            }
        }

        // A form shown inside another has no platform window of its own: its menu belongs to the window its
        // host is in, and that is the one the platform moves.
        [Fact]
        public void A_hosted_forms_drop_down_follows_the_window_it_is_hosted_in ()
        {
            using var shell = new Form { Location = new Point (300, 200), Size = new Size (600, 400), StartPosition = FormStartPosition.Manual };
            var body = new Panel { Dock = DockStyle.Fill };
            shell.Controls.Add (body);

            var page = new Form { TopLevel = false, Dock = DockStyle.Fill };
            var strip = new MenuStrip ();
            var edit = new ToolStripMenuItem ("Edit");
            edit.DropDownItems.Add (new ToolStripMenuItem ("Cut"));
            strip.Items.Add (edit);
            page.Controls.Add (strip);
            body.Controls.Add (page);

            try {
                shell.Show ();
                page.Show ();
                HeadlessRenderer.CapturePng (shell, 600, 400);

                // The item within the page, and the page's host within the shell's window.
                var at = WindowPoint.In (strip, edit.Bounds.X + 5, edit.Bounds.Y + 5);
                at.Offset (WindowPoint.In (page.PanelHost!, Point.Empty));
                HeadlessRenderer.MouseDown (shell, at.X, at.Y);
                HeadlessRenderer.MouseUp (shell, at.X, at.Y);
                Platform.Backend.DoEvents ();
                Assert.True (edit.IsDropDownOpened);
                var drop_down = PopupWindow.ShownPopups[^1];
                var opened_at = drop_down.Location;

                PlatformMoves (shell, new Point (900, 500));

                Assert.True (edit.IsDropDownOpened);
                Assert.Equal (new Point (opened_at.X + 600, opened_at.Y + 300), drop_down.Location);
            } finally {
                Application.ClosePopups ();
                page.Close ();
                Application.OpenForms.Remove (page);
            }
        }
    }
}
