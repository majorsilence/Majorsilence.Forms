using System;
using System.Drawing;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // #775: on a Retina Mac a menu's drop-down opened about a centimetre below its item, and further off still
    // after the window moved between the Retina panel and a 1x monitor. Control.PointToScreen scaled the item's
    // logical offset from the client origin by the window's DISPLAY factor (2), but macOS lays its desktop out
    // in points: Avalonia's native backend answers DesktopScaling 1 and gives PointToScreen, window positions
    // and screen bounds all in points. So every popup -- menu, combo list, context menu, tool tip -- sat twice
    // its offset from the client origin. The headless backend stands in for that desktop through
    // HeadlessWindowHost.DesktopScalingOverride; the display factor is MF_HEADLESS_SCALE, as in the 2x CI leg.
    [Collection ("Headless")]
    public sealed class MenuDropDownDesktopScalingTests : IDisposable
    {
        private readonly string? previous_scale = Environment.GetEnvironmentVariable ("MF_HEADLESS_SCALE");

        public MenuDropDownDesktopScalingTests ()
        {
            HeadlessRenderer.Use ();
            // Big enough that no drop-down here is pulled back onto the screen, unless a test narrows it.
            Headless.Screens = [new ScreenInfo ("Desk", new Rectangle (0, 0, 6000, 4000), new Rectangle (0, 0, 6000, 4000), isPrimary: true)];
        }

        public void Dispose ()
        {
            Headless.Screens = null;
            HeadlessWindowHost.DesktopScalingOverride = null;
            Environment.SetEnvironmentVariable ("MF_HEADLESS_SCALE", previous_scale);
        }

        private static HeadlessPlatformBackend Headless => (HeadlessPlatformBackend) Platform.Backend;

        // Puts the window on a display: its render factor, and the desktop's own factor (null = a desktop in
        // device pixels, as on Windows and X11). Read live by the backend, so this also moves a shown window.
        private static void OnDisplay (double render, double? desktop)
        {
            Environment.SetEnvironmentVariable ("MF_HEADLESS_SCALE", render.ToString (System.Globalization.CultureInfo.InvariantCulture));
            HeadlessWindowHost.DesktopScalingOverride = desktop;
        }

        private static (Form form, ToolStripMenuItem edit) MenuForm ()
        {
            var form = new Form { Location = new Point (300, 200), Size = new Size (600, 400), StartPosition = FormStartPosition.Manual };
            var strip = new MenuStrip ();
            var file = new ToolStripMenuItem ("File");
            file.DropDownItems.Add (new ToolStripMenuItem ("Open"));
            var edit = new ToolStripMenuItem ("Edit");
            edit.DropDownItems.Add (new ToolStripMenuItem ("Cut"));
            edit.DropDownItems.Add (new ToolStripMenuItem ("Copy"));
            strip.Items.Add (file);
            strip.Items.Add (edit);
            form.Controls.Add (strip);
            form.MainMenuStrip = strip;
            form.Show ();
            using var painted = PaintSurface.Render (strip);   // lays the strip out
            return (form, edit);
        }

        // Where the drop-down belongs, worked out without Control.PointToScreen: the client origin the backend
        // reports, plus the item's bottom-left (upstream opens it one pixel in) in logical units, times the
        // desktop's factor -- 1 on a Mac whatever the panel, the display's factor elsewhere.
        private static Point Expected (Form form, ToolStripMenuItem item, double desktop)
        {
            var strip = item.Owner!;
            var logical = new Point (item.Bounds.Left + 1, item.Bounds.Bottom);
            for (Control? c = strip; c is not null && c is not ControlAdapter; c = c.Parent)
                logical.Offset (c.Bounds.Location);

            var origin = form.Backend.PointToScreen (Point.Empty);
            return new Point (origin.X + (int) Math.Round (logical.X * desktop), origin.Y + (int) Math.Round (logical.Y * desktop));
        }

        private static Point OpenAt (ToolStripMenuItem item)
        {
            item.ShowDropDown ();
            try {
                var shown = Assert.IsType<MenuDropDown> (item.OpenDropDown);
                var popup = PopupWindow.ShownPopups[^1];
                Assert.Equal (shown.LastShowLocation, popup.Location);
                return popup.Location;
            } finally {
                item.HideDropDown ();
            }
        }

        [Theory]
        [InlineData (2.0, 1.0)]     // a Retina Mac: the panel is 2x, the desktop is in points
        [InlineData (2.0, null)]    // Windows at 200%: the desktop is in device pixels
        [InlineData (1.0, null)]    // a 1x display anywhere
        public void A_menu_drops_down_from_its_items_bottom_left_in_the_desktops_units (double render, double? desktop)
        {
            OnDisplay (render, desktop);
            var (form, edit) = MenuForm ();
            using var _ = form;

            Assert.Equal (desktop ?? render, form.DesktopScaling);
            Assert.Equal (Expected (form, edit, desktop ?? render), OpenAt (edit));
        }

        // The lid closes and the window moves to a 1x monitor, then back. The factor is read live on every
        // conversion, so the drop-down follows the display the window is on now, not the one it opened on.
        [Fact]
        public void A_menu_drops_down_in_the_right_place_after_the_window_moves_between_displays ()
        {
            OnDisplay (2.0, 1.0);
            var (form, edit) = MenuForm ();
            using var _ = form;
            Assert.Equal (Expected (form, edit, 1.0), OpenAt (edit));

            OnDisplay (1.0, 1.0);   // an external 1x monitor on the same Mac
            Assert.Equal (Expected (form, edit, 1.0), OpenAt (edit));

            OnDisplay (2.0, null);  // a 200% Windows monitor: the desktop is in device pixels again
            Assert.Equal (Expected (form, edit, 2.0), OpenAt (edit));

            OnDisplay (2.0, 1.0);
            Assert.Equal (Expected (form, edit, 1.0), OpenAt (edit));
        }

        // Pulling a drop-down back onto the screen measures its width in the same desktop units the screen's
        // bounds are in. On a Retina Mac taking the width at the display factor pulled it twice its width in
        // from the right edge, leaving a gap the width of the menu.
        [Fact]
        public void A_drop_down_at_the_screens_right_edge_ends_at_the_edge_on_a_retina_mac ()
        {
            OnDisplay (2.0, 1.0);
            var (form, edit) = MenuForm ();
            using var _ = form;

            // A screen ending a few points right of the Edit item, so its drop-down must be pulled back.
            var right = Expected (form, edit, 1.0).X + 20;
            var screen = new Rectangle (0, 0, right, 4000);
            Headless.Screens = [new ScreenInfo ("Narrow", screen, screen, isPrimary: true)];

            edit.ShowDropDown ();
            try {
                var shown = Assert.IsType<MenuDropDown> (edit.OpenDropDown);
                Assert.True (shown.Width > 20, "the drop-down should be wider than the room left of the edge");
                Assert.Equal (right, shown.LastShowLocation.X + shown.Width);
            } finally {
                edit.HideDropDown ();
            }
        }

        // The reporter's second round: with the units fixed, a drop-down still sometimes opened in a corner or
        // against an edge of the display after the lid opened or closed. The screen list can be behind the
        // desktop then (Avalonia's is, on macOS), so the window sits where no reported screen is. The drop-down
        // was clamped into the primary screen regardless, which is nowhere near its item.
        [Theory]
        [InlineData (2.0, 1.0)]
        [InlineData (1.0, null)]
        public void A_drop_down_is_not_carried_off_to_a_screen_it_does_not_open_on (double render, double? desktop)
        {
            OnDisplay (render, desktop);
            var (form, edit) = MenuForm ();
            using var _ = form;

            // Every reported screen is somewhere the window is not.
            var elsewhere = new Rectangle (20000, 9000, 1000, 800);
            Headless.Screens = [new ScreenInfo ("Stale", elsewhere, elsewhere, isPrimary: true)];

            Assert.Equal (Expected (form, edit, desktop ?? render), OpenAt (edit));
        }

        // A drop-down whose corner is just off a screen it otherwise covers is still pulled onto it.
        [Fact]
        public void A_drop_down_starting_just_off_a_screen_it_overlaps_is_pulled_onto_it ()
        {
            OnDisplay (2.0, 1.0);
            var (form, edit) = MenuForm ();
            using var _ = form;

            var anchor = Expected (form, edit, 1.0);
            var screen = new Rectangle (anchor.X + 5, 0, 4000, 4000);
            Headless.Screens = [new ScreenInfo ("Right", screen, screen, isPrimary: true)];

            Assert.Equal (new Point (screen.Left, anchor.Y), OpenAt (edit));
        }

        [Fact]
        public void A_controls_screen_point_round_trips_on_a_retina_mac ()
        {
            OnDisplay (2.0, 1.0);
            var (form, edit) = MenuForm ();
            using var _ = form;
            var strip = edit.Owner!;

            var screen = strip.PointToScreen (new Point (10, 7));
            Assert.Equal (new Point (10, 7), strip.PointToClient (screen));
            Assert.Equal (new Rectangle (screen, new Size (30, 20)), strip.RectangleToScreen (new Rectangle (10, 7, 30, 20)));
        }
    }
}
