using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // The Ribbon's item basics: which item a click reaches, what a disabled or hidden item does, where
    // an item is painted, and the group caption.
    //
    // Every test pins the EFFECTIVE scale itself (see RibbonHitTestTests for why assigning
    // Application.UiScale alone is not enough), so each one asserts the same thing in every gate
    // configuration instead of only under MF_HEADLESS_SCALE=2.
    [Collection ("Headless")]
    public sealed class RibbonItemTests : IDisposable
    {
        private readonly double original = Application.UiScale;

        public RibbonItemTests () => HeadlessRenderer.Use ();

        public void Dispose () => Application.UiScale = original;

        private static Ribbon Populated (double scale, out Form form, bool paint = true)
        {
            Application.UiScale = 1;

            using (var probe = new Form ())
                Application.UiScale = probe.DesktopScaling > 0 ? scale / probe.DesktopScaling : scale;

            var ribbon = new Ribbon { Width = 600, Height = 140 };
            var tab = ribbon.TabPages.Add ("Home");
            var group = tab.Groups.Add ("Actions");

            group.Items.Add ("New");
            group.Items.Add ("Open");
            group.Items.Add ("Save");
            group.Items.Add ("Print");

            form = new Form { Width = 700, Height = 300 };
            form.Controls.Add (ribbon);
            form.Show ();

            if (paint)
                PaintSurface.Render (ribbon).Dispose ();

            return ribbon;
        }

        private static MenuItemCollection Items (Ribbon ribbon) => ribbon.TabPages[0].Groups[0].Items;

        private static Point Centre (Rectangle r) => new Point (r.Left + r.Width / 2, r.Top + r.Height / 2);

        [Fact]
        public void A_disabled_item_does_not_raise_Click ()
        {
            var ribbon = Populated (1, out var form);

            try {
                var item = Items (ribbon)[1];
                var clicked = 0;
                item.Click += (_, _) => clicked++;
                item.Enabled = false;

                ribbon.DriveClick (Centre (item.Bounds));

                Assert.Equal (0, clicked);

                // And the control case, so a fixture that never reaches the item cannot pass this.
                item.Enabled = true;
                ribbon.DriveClick (Centre (item.Bounds));

                Assert.Equal (1, clicked);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void A_hidden_item_takes_no_room_and_cannot_be_clicked ()
        {
            var ribbon = Populated (1, out var form);

            try {
                var items = Items (ribbon);
                var first = items[0];
                var second = items[1];
                var firstClicks = 0;
                var secondClicks = 0;
                first.Click += (_, _) => firstClicks++;
                second.Click += (_, _) => secondClicks++;

                var where_first_was = first.Bounds;

                first.Visible = false;
                PaintSurface.Render (ribbon).Dispose ();

                // The next item moves up into the space the hidden one held...
                Assert.Equal (where_first_was.Left, second.Bounds.Left);

                // ...and a click there reaches it, not the hidden item.
                ribbon.DriveClick (Centre (second.Bounds));

                Assert.Equal (0, firstClicks);
                Assert.Equal (1, secondClicks);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void A_click_reaches_its_item_before_the_ribbon_has_painted ()
        {
            // Layout used to happen only inside OnPaint, so until the first paint every item sat at
            // an empty rectangle and nothing could be hit.
            var ribbon = Populated (1, out var form, paint: false);

            try {
                var clicked = 0;
                Items (ribbon)[0].Click += (_, _) => clicked++;

                // Inside the first item wherever a sane layout puts it: just under the tab strip, a
                // little in from the left edge.
                ribbon.DriveClick (new Point (20, 60));

                Assert.Equal (1, clicked);
            } finally {
                form.Close ();
            }
        }

        [Theory]
        [InlineData (1)]
        [InlineData (2)]
        public void Item_bounds_are_logical_and_stay_inside_the_ribbon (int scale)
        {
            var ribbon = Populated (scale, out var form);

            try {
                // Bounds is the hit-test space, so it has to be the ribbon's own (logical) space
                // whatever the display scale. Laid out against the device size, the items of a 140
                // tall ribbon reached down to 280 at scale 2.
                foreach (var item in Items (ribbon)) {
                    Assert.True (item.Bounds.Height > 0, "the item was never laid out");
                    Assert.True (item.Bounds.Top >= 0 && item.Bounds.Bottom <= ribbon.Height,
                        $"item '{item.Text}' at {item.Bounds} is outside a ribbon {ribbon.Height} tall (scale {scale})");
                    Assert.True (item.Bounds.Left >= 0 && item.Bounds.Right <= ribbon.Width,
                        $"item '{item.Text}' at {item.Bounds} is outside a ribbon {ribbon.Width} wide (scale {scale})");
                }
            } finally {
                form.Close ();
            }
        }

        [Theory]
        [InlineData (1)]
        [InlineData (2)]
        public void An_items_painted_rectangle_is_its_logical_box_scaled (int scale)
        {
            var ribbon = Populated (scale, out var form);

            try {
                var item = Items (ribbon)[1];

                using var cold = PaintSurface.Render (ribbon);
                item.Hovered = true;
                using var hot = PaintSurface.Render (ribbon);
                item.Hovered = false;

                var painted = Diff (cold, hot);
                var logical = item.Bounds;

                Close (logical.Left * scale, painted.Left, "left");
                Close (logical.Top * scale, painted.Top, "top");
                Close (logical.Width * scale, painted.Width, "width");
                Close (logical.Height * scale, painted.Height, "height");
            } finally {
                form.Close ();
            }
        }

        [Theory]
        [InlineData (1)]
        [InlineData (2)]
        public void A_group_caption_is_painted_under_its_items (int scale)
        {
            var ribbon = Populated (scale, out var form);

            try {
                var group = ribbon.TabPages[0].Groups[0];

                using var before = PaintSurface.Render (ribbon);
                group.Text = "Clipboard";
                using var after = PaintSurface.Render (ribbon);

                // Two captions rather than caption against none, so the only thing that differs
                // between the frames is the caption's own text.
                var painted = Diff (before, after);

                var items_bottom = 0;
                var items_right = 0;

                foreach (var item in group.Items) {
                    items_bottom = Math.Max (items_bottom, item.Bounds.Bottom);
                    items_right = Math.Max (items_right, item.Bounds.Right);
                }

                Assert.True (painted.Top >= items_bottom * scale,
                    $"the caption (from y={painted.Top}) overlaps the items, which end at y={items_bottom * scale}");
                Assert.True (painted.Bottom <= ribbon.Height * scale, "the caption runs off the bottom of the ribbon");
                Assert.True (painted.Right <= (items_right + 8) * scale,
                    $"the caption (to x={painted.Right}) is not under its own group, which ends near x={items_right * scale}");
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void A_group_is_at_least_as_wide_as_its_caption ()
        {
            var ribbon = Populated (1, out var form);

            try {
                var group = ribbon.TabPages[0].Groups[0];
                var narrow = group.Bounds.Width;

                group.Text = "A caption that is much wider than four small items put together";
                PaintSurface.Render (ribbon).Dispose ();

                Assert.True (group.Bounds.Width > narrow,
                    $"the group stayed {group.Bounds.Width} wide, so its caption is clipped");
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void Hiding_the_tabs_gives_back_the_same_height_at_every_scale ()
        {
            // Height is logical. The tab strip's DEVICE height was being taken off it, so at scale 2
            // hiding the tabs shrank the ribbon by twice the strip.
            Assert.Equal (TabHeightReturned (1), TabHeightReturned (2));
        }

        private static int TabHeightReturned (double scale)
        {
            var ribbon = Populated (scale, out var form);

            try {
                var before = ribbon.Height;
                ribbon.ShowTabs = false;

                return before - ribbon.Height;
            } finally {
                form.Close ();
            }
        }

        private static void Close (int expected, int actual, string what)
            => Assert.True (Math.Abs (expected - actual) <= 2,
                $"{what}: expected {expected} (logical box x scale), measured {actual}");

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
