using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // RibbonItemStack: rows of small items beside a group's large ones.
    [Collection ("Headless")]
    public sealed class RibbonItemStackTests : IDisposable
    {
        private readonly double original = Application.UiScale;

        public RibbonItemStackTests () => HeadlessRenderer.Use ();

        public void Dispose ()
        {
            Application.ClosePopups ();
            Application.UiScale = original;
        }

        private sealed class Fixture
        {
            internal required Ribbon Ribbon { get; init; }
            internal required Form Form { get; init; }
            internal required RibbonItemGroup Group { get; init; }
            internal required MenuItem Paste { get; init; }
            internal required RibbonItemStack Stack { get; init; }
            internal required ToolStripButton Cut { get; init; }
            internal required ToolStripButton Copy { get; init; }
            internal required ToolStripButton Bold { get; init; }
            internal required ToolStripButton Italic { get; init; }
        }

        // Paste (large) | Cut
        //               | Copy
        //               | Bold Italic
        private static Fixture Build (double scale = 1)
        {
            Application.UiScale = 1;

            using (var probe = new Form ())
                Application.UiScale = probe.DesktopScaling > 0 ? scale / probe.DesktopScaling : scale;

            var ribbon = new Ribbon { Width = 600, Height = 140 };
            var group = ribbon.TabPages.Add ("Home").Groups.Add ("Clipboard");

            var paste = group.Items.Add ("Paste");
            var stack = group.Items.Add (new RibbonItemStack ());
            var cut = new ToolStripButton { Text = "Cut" };
            var copy = new ToolStripButton { Text = "Copy to clipboard" };
            var bold = new ToolStripButton { Text = "Bold" };
            var italic = new ToolStripButton { Text = "Italic" };

            stack.AddRow (cut);
            stack.AddRow (copy);
            stack.AddRow (bold, italic);

            var form = new Form { Width = 700, Height = 300 };
            form.Controls.Add (ribbon);
            form.Show ();

            PaintSurface.Render (ribbon).Dispose ();

            return new Fixture {
                Ribbon = ribbon, Form = form, Group = group, Paste = paste, Stack = stack,
                Cut = cut, Copy = copy, Bold = bold, Italic = italic,
            };
        }

        private static Point Centre (Rectangle r) => new Point (r.Left + r.Width / 2, r.Top + r.Height / 2);

        [Fact]
        public void Rows_are_laid_out_one_under_another_beside_the_large_item ()
        {
            var f = Build ();

            try {
                // Beside Paste, not on top of it.
                Assert.True (f.Stack.Bounds.Left >= f.Paste.Bounds.Right);

                // One under another, none overlapping.
                Assert.True (f.Cut.Bounds.Height > 0);
                Assert.True (f.Copy.Bounds.Top >= f.Cut.Bounds.Bottom);
                Assert.True (f.Bold.Bounds.Top >= f.Copy.Bounds.Bottom);

                // Side by side within a row.
                Assert.Equal (f.Bold.Bounds.Top, f.Italic.Bounds.Top);
                Assert.True (f.Italic.Bounds.Left >= f.Bold.Bounds.Right);

                // All inside the stack, and the stack clear of the caption row.
                foreach (var item in new[] { f.Cut, f.Copy, f.Bold, f.Italic })
                    Assert.True (f.Stack.Bounds.Contains (item.Bounds), $"'{item.Text}' at {item.Bounds} is outside the stack at {f.Stack.Bounds}");

                Assert.True (f.Stack.Bounds.Bottom <= f.Group.CaptionBounds.Top);
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void A_stack_is_as_wide_as_its_widest_row ()
        {
            var f = Build ();

            try {
                Assert.Equal (f.Copy.Bounds.Width, f.Stack.Bounds.Width);
                Assert.True (f.Cut.Bounds.Width < f.Copy.Bounds.Width, "a short label must not be stretched to the stack's width");
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void A_small_item_is_shorter_than_a_large_one ()
        {
            var f = Build ();

            try {
                Assert.True (f.Cut.Bounds.Height <= RibbonItemStack.MaximumRowHeight);
                Assert.True (f.Paste.Bounds.Height > f.Cut.Bounds.Height * 2);
            } finally {
                f.Form.Close ();
            }
        }

        [Theory]
        [InlineData (1)]
        [InlineData (2)]
        public void A_click_reaches_the_small_item_under_it (int scale)
        {
            var f = Build (scale);

            try {
                var clicks = new System.Collections.Generic.List<string> ();

                foreach (var item in new MenuItem[] { f.Paste, f.Cut, f.Copy, f.Bold, f.Italic })
                    item.Click += (s, _) => clicks.Add (((MenuItem)s!).Text);

                f.Ribbon.DriveClick (Centre (f.Italic.Bounds));
                f.Ribbon.DriveClick (Centre (f.Cut.Bounds));
                f.Ribbon.DriveClick (Centre (f.Paste.Bounds));

                Assert.Equal (new[] { "Italic", "Cut", "Paste" }, clicks);
            } finally {
                f.Form.Close ();
            }
        }

        [Theory]
        [InlineData (1)]
        [InlineData (2)]
        public void A_small_items_painted_rectangle_is_its_logical_box_scaled (int scale)
        {
            var f = Build (scale);

            try {
                using var cold = PaintSurface.Render (f.Ribbon);
                f.Bold.Hovered = true;
                using var hot = PaintSurface.Render (f.Ribbon);
                f.Bold.Hovered = false;

                var painted = Diff (cold, hot);
                var logical = f.Bold.Bounds;

                Close (logical.Left * scale, painted.Left, "left");
                Close (logical.Top * scale, painted.Top, "top");
                Close (logical.Width * scale, painted.Width, "width");
                Close (logical.Height * scale, painted.Height, "height");
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void A_small_items_label_is_drawn_inside_it ()
        {
            var f = Build ();

            try {
                using var before = PaintSurface.Render (f.Ribbon);
                f.Cut.Text = "Cot";
                using var after = PaintSurface.Render (f.Ribbon);

                var painted = Diff (before, after);

                Assert.True (f.Cut.Bounds.Contains (painted), $"the label at {painted} is outside the item at {f.Cut.Bounds}");
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void A_hidden_small_item_gives_up_its_place ()
        {
            var f = Build ();

            try {
                var where_bold_was = f.Bold.Bounds;

                f.Bold.Visible = false;
                PaintSurface.Render (f.Ribbon).Dispose ();

                Assert.Equal (where_bold_was.Left, f.Italic.Bounds.Left);

                var clicked = 0;
                f.Bold.Click += (_, _) => clicked++;
                f.Ribbon.DriveClick (Centre (f.Italic.Bounds));

                Assert.Equal (0, clicked);
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void A_hidden_stack_hides_everything_in_it ()
        {
            var f = Build ();

            try {
                var cut_was = Centre (f.Cut.Bounds);
                var clicked = 0;
                f.Cut.Click += (_, _) => clicked++;

                f.Stack.Visible = false;
                PaintSurface.Render (f.Ribbon).Dispose ();

                f.Ribbon.DriveClick (cut_was);

                Assert.Equal (0, clicked);
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void A_small_drop_down_opens_under_its_own_item ()
        {
            var f = Build ();

            try {
                var more = new ToolStripDropDownButton { Text = "More" };
                more.DropDownItems.Add (new ToolStripMenuItem ("First"));
                f.Stack.Rows.First ().Items.Add (more);
                PaintSurface.Render (f.Ribbon).Dispose ();

                f.Ribbon.DriveClick (Centre (more.Bounds));

                Assert.True (more.IsDropDownOpened);
                Assert.Equal (f.Ribbon.PointToScreen (new Point (more.Bounds.Left + 1, more.Bounds.Bottom)), more.OpenDropDown!.LastShowLocation);
            } finally {
                f.Form.Close ();
            }
        }

        [Fact]
        public void A_small_split_button_opens_from_its_right_hand_end_only ()
        {
            var f = Build ();

            try {
                var paste = new ToolStripSplitButton { Text = "Paste special" };
                paste.DropDownItems.Add (new ToolStripMenuItem ("As text"));
                f.Stack.Rows.First ().Items.Add (paste);
                PaintSurface.Render (f.Ribbon).Dispose ();

                var button_clicks = 0;
                paste.ButtonClick += (_, _) => button_clicks++;

                f.Ribbon.DriveClick (new Point (paste.Bounds.Left + 6, Centre (paste.Bounds).Y));

                Assert.Equal (1, button_clicks);
                Assert.False (paste.IsDropDownOpened);

                f.Ribbon.DriveClick (new Point (paste.Bounds.Right - 4, Centre (paste.Bounds).Y));

                Assert.Equal (1, button_clicks);
                Assert.True (paste.IsDropDownOpened);
            } finally {
                f.Form.Close ();
            }
        }

        private static void Close (int expected, int actual, string what)
            => Assert.True (Math.Abs (expected - actual) <= 2,
                $"{what}: expected {expected} (logical box x scale), measured {actual}");

        // At scale 1 the result is in logical units too, which is what the label test compares against.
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

            return Rectangle.FromLTRB (x0, y0, x1 + 1, y1 + 1);
        }
    }
}
