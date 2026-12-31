using System;
using System.Linq;
using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // What a Ribbon item does beyond being clicked: latching, opening a drop-down, the two halves of a
    // split button, tooltips and DisplayStyle. The toolbar has had all of these for a long time; the
    // Ribbon drew every item as the same plain button and acted on none of them.
    [Collection ("Headless")]
    public sealed class RibbonItemBehaviourTests : IDisposable
    {
        private readonly double original = Application.UiScale;

        public RibbonItemBehaviourTests () => HeadlessRenderer.Use ();

        public void Dispose ()
        {
            Application.ClosePopups ();
            Application.UiScale = original;
        }

        private static Ribbon Build (out Form form, params MenuItem[] items)
        {
            var ribbon = new Ribbon { Width = 600, Height = 140 };
            var group = ribbon.TabPages.Add ("Home").Groups.Add ("Actions");
            ribbon.TabPages.Add ("Insert").Groups.Add ("Shapes").Items.Add ("Line");

            foreach (var item in items)
                group.Items.Add (item);

            form = new Form { Width = 700, Height = 300 };
            form.Controls.Add (ribbon);
            form.Show ();

            PaintSurface.Render (ribbon).Dispose ();

            return ribbon;
        }

        private static Point Centre (Rectangle r) => new Point (r.Left + r.Width / 2, r.Top + r.Height / 2);

        private static ToolStripDropDownButton DropDown (string text)
        {
            var button = new ToolStripDropDownButton { Text = text };
            button.DropDownItems.Add (new ToolStripMenuItem ("First"));
            button.DropDownItems.Add (new ToolStripMenuItem ("Second"));

            return button;
        }

        [Fact]
        public void A_checked_item_is_painted_differently ()
        {
            var bold = new ToolStripButton { Text = "Bold" };
            var ribbon = Build (out var form, bold, new ToolStripButton { Text = "Italic" });

            try {
                using var plain = PaintSurface.Render (ribbon);
                bold.Checked = true;
                using var latched = PaintSurface.Render (ribbon);

                var painted = Diff (plain, latched);

                Assert.True (bold.Bounds.Contains (painted), $"the checked look at {painted} is outside the item at {bold.Bounds}");
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void A_CheckOnClick_item_latches_when_clicked ()
        {
            var bold = new ToolStripButton { Text = "Bold", CheckOnClick = true };
            var ribbon = Build (out var form, bold);

            try {
                var seen_by_handler = false;
                bold.Click += (_, _) => seen_by_handler = bold.Checked;

                ribbon.DriveClick (Centre (bold.Bounds));

                Assert.True (bold.Checked);
                Assert.True (seen_by_handler, "Checked must already be set when Click is raised");

                ribbon.DriveClick (Centre (bold.Bounds));

                Assert.False (bold.Checked);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void Clicking_an_item_with_a_drop_down_opens_it_under_the_item ()
        {
            var more = DropDown ("More");
            var ribbon = Build (out var form, new ToolStripButton { Text = "Paste" }, more);

            try {
                ribbon.DriveClick (Centre (more.Bounds));

                Assert.True (more.IsDropDownOpened, "the drop-down did not open");
                Assert.True (more.OpenDropDown!.Visible);

                // Under the item, at its left edge -- where a toolbar's drop-down opens. Shown at
                // Point.Empty, which is what an owner MenuItem.ShowDropDown does not know gets, it
                // appeared at the top-left corner of the screen.
                var expected = ribbon.PointToScreen (new Point (more.Bounds.Left + 1, more.Bounds.Bottom));

                Assert.Equal (expected, more.OpenDropDown.LastShowLocation);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void Clicking_an_open_item_again_closes_its_drop_down ()
        {
            var more = DropDown ("More");
            var ribbon = Build (out var form, more);

            try {
                ribbon.DriveClick (Centre (more.Bounds));
                Assert.True (more.IsDropDownOpened);

                ribbon.DriveClick (Centre (more.Bounds));

                Assert.False (more.IsDropDownOpened);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void Opening_a_second_drop_down_closes_the_first ()
        {
            var one = DropDown ("One");
            var two = DropDown ("Two");
            var ribbon = Build (out var form, one, two);

            try {
                ribbon.DriveClick (Centre (one.Bounds));
                ribbon.DriveClick (Centre (two.Bounds));

                Assert.False (one.IsDropDownOpened);
                Assert.True (two.IsDropDownOpened);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void A_drop_down_closed_from_outside_can_be_opened_again ()
        {
            var more = DropDown ("More");
            var ribbon = Build (out var form, more);

            try {
                ribbon.DriveClick (Centre (more.Bounds));
                Assert.True (more.IsDropDownOpened);

                // What choosing an entry does: the popup is closed by the application, not by the
                // ribbon. The item has to notice, or it stays "open" for ever and the next click
                // closes a drop-down that is not there instead of opening one.
                Application.ClosePopups (reason: ToolStripDropDownCloseReason.ItemClicked);

                Assert.False (more.IsDropDownOpened);

                ribbon.DriveClick (Centre (more.Bounds));

                Assert.True (more.IsDropDownOpened);
            } finally {
                form.Close ();
            }
        }

        // A ribbon's drop-down with a submenu open, as after hovering its first entry.
        private static ToolStripMenuItem OpenSubmenu (Ribbon ribbon, ToolStripDropDownButton more)
        {
            ribbon.DriveClick (Centre (more.Bounds));
            var first = (ToolStripMenuItem)more.DropDownItems[0];
            first.ShowDropDown ();
            Assert.True (more.OpenDropDown!.Visible);
            Assert.True (first.OpenDropDown!.Visible);
            return first;
        }

        private static MouseEventArgs Press (Point at) => new MouseEventArgs (MouseButtons.Left, 1, at.X, at.Y, Point.Empty);

        private static ToolStripDropDownButton DropDownWithSubmenu ()
        {
            var more = DropDown ("More");
            ((ToolStripMenuItem)more.DropDownItems[0]).DropDownItems.Add (new ToolStripMenuItem ("Nested"));
            return more;
        }

        // In a browser no window is deactivated, so the click is all there is to close them. It closed the
        // submenu, the newest popup, and left the drop-down on screen.
        [Theory]
        [InlineData (true)]
        [InlineData (false)]
        public void A_click_elsewhere_closes_the_drop_down_and_its_submenu (bool submenu_still_open)
        {
            var more = DropDownWithSubmenu ();
            var ribbon = Build (out var form, more);
            var elsewhere = new Panel { Top = 200, Width = 100, Height = 50 };
            form.Controls.Add (elsewhere);

            try {
                var first = OpenSubmenu (ribbon, more);
                var popups = new[] { more.OpenDropDown!, first.OpenDropDown! };

                // Moving on to another entry closes the submenu by itself.
                if (!submenu_still_open)
                    first.HideDropDown ();

                elsewhere.RaiseMouseDown (Press (new Point (10, 10)));

                Assert.All (popups, popup => Assert.False (popup.FindWindow ()!.Visible));
                Assert.False (more.IsDropDownOpened);
                Assert.False (first.IsDropDownOpened);
                Assert.Null (Application.ActivePopupWindow);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void Choosing_an_entry_of_a_submenu_closes_the_drop_down_too ()
        {
            var more = DropDownWithSubmenu ();
            var ribbon = Build (out var form, more);

            try {
                var first = OpenSubmenu (ribbon, more);
                var clicks = 0;
                first.DropDownItems[0].Click += (sender, e) => clicks++;
                var submenu = first.OpenDropDown!;
                PaintSurface.Render (submenu).Dispose ();

                submenu.RaiseClick (Press (Centre (first.DropDownItems[0].Bounds)));

                Assert.Equal (1, clicks);
                Assert.False (more.IsDropDownOpened);
                Assert.Null (Application.ActivePopupWindow);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void A_press_on_the_drop_down_leaves_its_submenu_open ()
        {
            var more = DropDownWithSubmenu ();
            var ribbon = Build (out var form, more);

            try {
                var first = OpenSubmenu (ribbon, more);
                PaintSurface.Render (more.OpenDropDown!).Dispose ();

                more.OpenDropDown!.RaiseMouseDown (Press (Centre (first.Bounds)));
                more.OpenDropDown!.RaiseClick (Press (Centre (first.Bounds)));

                Assert.True (more.IsDropDownOpened);
                Assert.True (first.OpenDropDown!.FindWindow ()!.Visible);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void A_press_on_a_control_hosted_in_the_drop_down_leaves_its_submenu_open ()
        {
            var more = DropDownWithSubmenu ();
            var hosted = new Panel { Size = new Size (80, 20) };
            more.DropDownItems.Add (new ToolStripControlHost (hosted));
            var ribbon = Build (out var form, more);

            try {
                var first = OpenSubmenu (ribbon, more);
                PaintSurface.Render (more.OpenDropDown!).Dispose ();
                Assert.Same (more.OpenDropDown!.FindWindow (), hosted.FindWindow ());

                hosted.RaiseMouseDown (Press (new Point (5, 5)));

                Assert.True (more.IsDropDownOpened);
                Assert.True (first.OpenDropDown!.FindWindow ()!.Visible);
            } finally {
                form.Close ();
            }
        }

        // The list is not a submenu: a press beside it closes it, and only it.
        [Fact]
        public void A_press_on_the_drop_down_closes_the_list_of_a_hosted_combo_box ()
        {
            var more = DropDown ("More");
            var combo = new ComboBox { Size = new Size (80, 24) };
            combo.Items.Add ("One");
            more.DropDownItems.Add (new ToolStripControlHost (combo));
            var ribbon = Build (out var form, more);

            try {
                ribbon.DriveClick (Centre (more.Bounds));
                PaintSurface.Render (more.OpenDropDown!).Dispose ();
                combo.DroppedDown = true;
                Assert.NotSame (more.OpenDropDown!.FindWindow (), Application.ActivePopupWindow);

                more.OpenDropDown!.RaiseMouseDown (Press (Centre (more.DropDownItems[0].Bounds)));

                Assert.False (combo.DroppedDown);
                Assert.True (more.IsDropDownOpened);
                Assert.Same (more.OpenDropDown!.FindWindow (), Application.ActivePopupWindow);
            } finally {
                form.Close ();
            }
        }

        // The press leaves the submenu open, and what the control opens takes over as the active popup: the
        // submenu was then left on screen with nothing to close it.
        [Theory]
        [InlineData (true)]
        [InlineData (false)]
        public void A_control_hosted_in_the_drop_down_closes_the_submenu_when_it_opens_its_own_popup (bool combo_box)
        {
            var more = DropDownWithSubmenu ();
            var combo = new ComboBox { Size = new Size (80, 24) };
            combo.Items.Add ("One");
            var picker = new DateTimePicker { Size = new Size (80, 24) };
            Control hosted = combo_box ? combo : picker;
            more.DropDownItems.Add (new ToolStripControlHost (hosted));
            var ribbon = Build (out var form, more);
            var elsewhere = new Panel { Top = 200, Width = 100, Height = 50 };
            form.Controls.Add (elsewhere);

            try {
                var first = OpenSubmenu (ribbon, more);
                PaintSurface.Render (more.OpenDropDown!).Dispose ();
                var drop_down = more.OpenDropDown!.FindWindow ()!;
                var submenu = first.OpenDropDown!.FindWindow ()!;

                hosted.RaiseMouseDown (Press (new Point (5, 5)));
                if (combo_box)
                    combo.DroppedDown = true;
                else
                    picker.DroppedDown = true;

                var opened = Application.ActivePopupWindow!;
                Assert.NotSame (drop_down, opened);
                Assert.NotSame (submenu, opened);
                Assert.True (opened.Visible);
                Assert.False (submenu.Visible);
                Assert.False (first.IsDropDownOpened);
                Assert.True (more.IsDropDownOpened);

                elsewhere.RaiseMouseDown (Press (new Point (10, 10)));

                Assert.All (new[] { drop_down, submenu, opened }, popup => Assert.False (popup.Visible));
                Assert.Null (Application.ActivePopupWindow);
            } finally {
                form.Close ();
            }
        }

        // An app rebuilding a menu from its DropDownClosed changes the items the submenu is being closed from.
        [Fact]
        public void A_submenu_closed_by_a_hosted_controls_popup_may_change_the_drop_down_it_was_in ()
        {
            var more = DropDownWithSubmenu ();
            var combo = new ComboBox { Size = new Size (80, 24) };
            combo.Items.Add ("One");
            more.DropDownItems.Add (new ToolStripControlHost (combo));
            var ribbon = Build (out var form, more);

            try {
                var first = OpenSubmenu (ribbon, more);
                PaintSurface.Render (more.OpenDropDown!).Dispose ();
                var submenu = first.OpenDropDown!.FindWindow ()!;
                var added = new ToolStripMenuItem ("Added");
                first.DropDownClosed += (sender, e) => more.DropDownItems.Add (added);

                combo.DroppedDown = true;

                Assert.Contains (added, more.DropDownItems.Cast<MenuItem> ());
                Assert.True (combo.DroppedDown);
                Assert.False (submenu.Visible);
            } finally {
                form.Close ();
            }
        }

        // A backend that takes a popup down itself raises its Deactivated before reporting the close.
        [Fact]
        public void A_popup_its_backend_is_taking_down_is_not_handed_the_active_popup ()
        {
            using var form = new Form { Width = 300, Height = 200 };
            form.Show ();
            var outer = new PopupWindow (form) { Size = new Size (50, 50) };
            var inner = new PopupWindow (outer) { Size = new Size (50, 50) };
            outer.Show (0, 0);
            inner.Show (10, 10);
            PopupWindow? active_after_inner_closed = inner;
            outer.Deactivated += (sender, e) => {
                inner.Close ();
                active_after_inner_closed = Application.ActivePopupWindow;
            };

            outer.BeginBackendClosing ();
            outer.DeactivateHidden ();
            outer.OnBackendClosed ();

            Assert.Null (active_after_inner_closed);
            Assert.Null (Application.ActivePopupWindow);
            Assert.False (outer.IsBackendClosing);
        }

        [Fact]
        public void A_popup_closed_with_the_one_opened_from_it_is_not_left_as_the_active_popup ()
        {
            using var form = new Form { Width = 300, Height = 200 };
            form.Show ();
            var outer = new PopupWindow (form) { Size = new Size (50, 50) };
            var middle = new PopupWindow (outer) { Size = new Size (50, 50) };
            var inner = new PopupWindow (middle) { Size = new Size (50, 50) };
            outer.Show (0, 0);
            middle.Show (10, 10);
            inner.Show (20, 20);

            middle.Close ();

            Assert.False (inner.Visible);
            Assert.Same (outer, Application.ActivePopupWindow);

            inner = new PopupWindow (outer) { Size = new Size (50, 50) };
            inner.Show (20, 20);
            outer.Close ();

            Assert.False (inner.Visible);
            Assert.Null (Application.ActivePopupWindow);
        }

        [Fact]
        public void Changing_tab_closes_an_open_drop_down ()
        {
            var more = DropDown ("More");
            var ribbon = Build (out var form, more);

            try {
                ribbon.DriveClick (Centre (more.Bounds));
                Assert.True (more.IsDropDownOpened);

                ribbon.SelectedTabPageIndex = 1;

                Assert.False (more.IsDropDownOpened);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void An_item_with_a_drop_down_shows_an_arrow ()
        {
            var more = DropDown ("More");
            var ribbon = Build (out var form, more);

            try {
                // The group, not the item: without its arrow the item is narrower, so the group's own
                // edge moves too.
                var group = ribbon.TabPages[0].Groups[0].Bounds;

                using var with_arrow = PaintSurface.Render (ribbon);
                more.ShowDropDownArrow = false;
                using var without = PaintSurface.Render (ribbon);

                var painted = Diff (with_arrow, without);

                Assert.True (group.Contains (painted), $"the arrow at {painted} is outside its group at {group}");
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void A_split_buttons_two_halves_do_different_things ()
        {
            var paste = new ToolStripSplitButton { Text = "Paste" };
            paste.DropDownItems.Add (new ToolStripMenuItem ("Paste special"));

            var ribbon = Build (out var form, paste);

            try {
                var button_clicks = 0;
                paste.ButtonClick += (_, _) => button_clicks++;

                // The top of a large item is its picture: the button half.
                ribbon.DriveClick (new Point (Centre (paste.Bounds).X, paste.Bounds.Top + 12));

                Assert.Equal (1, button_clicks);
                Assert.False (paste.IsDropDownOpened, "the button half must not open the drop-down");

                // The bottom is its label and arrow: the drop-down half.
                ribbon.DriveClick (new Point (Centre (paste.Bounds).X, paste.Bounds.Bottom - 6));

                Assert.Equal (1, button_clicks);
                Assert.True (paste.IsDropDownOpened, "the arrow half must open the drop-down");
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void An_items_ToolTipText_is_the_ribbons_tip_over_that_item ()
        {
            var bold = new ToolStripButton { Text = "Bold", ToolTipText = "Bold (Ctrl+B)" };
            var italic = new ToolStripButton { Text = "Italic" };
            var ribbon = Build (out var form, bold, italic);

            try {
                Assert.Equal ("Bold (Ctrl+B)", ribbon.GetToolTipText (Centre (bold.Bounds)));

                // An item whose label is already on screen has nothing more to say.
                Assert.Null (ribbon.GetToolTipText (Centre (italic.Bounds)));

                ribbon.ShowItemToolTips = false;

                Assert.Null (ribbon.GetToolTipText (Centre (bold.Bounds)));
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void DisplayStyle_decides_whether_the_image_and_the_text_are_drawn ()
        {
            var picture = new SKBitmap (32, 32);
            picture.Erase (SKColors.Red);

            var bold = new ToolStripButton { Text = "Bold" };
            bold.SetImageSK (Majorsilence.Forms.Drawing.Bitmap.Own (picture));

            var ribbon = Build (out var form, bold);

            try {
                Assert.True (CountRed (ribbon) > 0, "the fixture's image must be visible to begin with");

                bold.DisplayStyle = ToolStripItemDisplayStyle.Text;

                Assert.Equal (0, CountRed (ribbon));

                // And the other way: with the image only, hiding the text changes the frame.
                bold.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
                using var both = PaintSurface.Render (ribbon);
                bold.DisplayStyle = ToolStripItemDisplayStyle.Image;
                using var image_only = PaintSurface.Render (ribbon);

                Assert.True (CountRed (ribbon) > 0);
                Diff (both, image_only);
            } finally {
                form.Close ();
            }
        }

        private static int CountRed (Ribbon ribbon)
        {
            using var frame = PaintSurface.Render (ribbon);
            var count = 0;

            for (var y = 0; y < frame.Height; y++)
                for (var x = 0; x < frame.Width; x++) {
                    var p = frame.GetPixel (x, y);

                    if (p.Red > 200 && p.Green < 60 && p.Blue < 60)
                        count++;
                }

            return count;
        }

        // The changed region, converted back to LOGICAL units so it can be compared with item bounds.
        private static Rectangle Diff (SKBitmap before, SKBitmap after)
        {
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;

            for (var y = 0; y < after.Height; y++)
                for (var x = 0; x < after.Width; x++)
                    if (after.GetPixel (x, y) != before.GetPixel (x, y)) {
                        if (x < x0) x0 = x;
                        if (y < y0) y0 = y;
                        if (x > x1) x1 = x;
                        if (y > y1) y1 = y;
                    }

            Assert.True (x1 >= 0, "The two frames are identical, so there is nothing to measure.");

            // 600 logical units wide, whatever the gate's scale.
            var scale = after.Width / 600;

            return Rectangle.FromLTRB (x0 / scale, y0 / scale, (x1 + scale) / scale, (y1 + scale) / scale);
        }
    }
}
