using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // Ribbon.ApplicationButton: the "File" button at the left-hand end of the tab row.
    [Collection ("Headless")]
    public sealed class RibbonApplicationButtonTests : IDisposable
    {
        public RibbonApplicationButtonTests () => HeadlessRenderer.Use ();

        public void Dispose () => Application.ClosePopups ();

        private static Ribbon Build (out Form form, bool show)
        {
            var ribbon = new Ribbon { Width = 600, Height = 140 };
            ribbon.TabPages.Add ("Home").Groups.Add ("Actions").Items.Add ("New");
            ribbon.TabPages.Add ("Insert");
            ribbon.ApplicationButton.Visible = show;

            form = new Form { Width = 700, Height = 300 };
            form.Controls.Add (ribbon);
            form.Show ();

            PaintSurface.Render (ribbon).Dispose ();

            return ribbon;
        }

        private static Point Centre (Rectangle r) => new Point (r.Left + r.Width / 2, r.Top + r.Height / 2);

        [Fact]
        public void It_is_hidden_until_asked_for_and_the_tabs_start_at_the_edge ()
        {
            var ribbon = Build (out var form, show: false);

            try {
                Assert.False (ribbon.ApplicationButton.Visible);
                Assert.Equal (0, ribbon.TabStrip.Left);
                Assert.Equal (ribbon.Width, ribbon.TabStrip.Width);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void When_shown_it_takes_the_left_end_of_the_tab_row_and_the_tabs_follow_it ()
        {
            var ribbon = Build (out var form, show: true);

            try {
                var button = ribbon.ApplicationButton.Bounds;

                Assert.Equal (new Point (0, 0), button.Location);
                Assert.True (button.Width > 0);
                Assert.Equal (ribbon.TabStrip.Height, button.Height);

                Assert.Equal (button.Right, ribbon.TabStrip.Left);
                Assert.Equal (ribbon.Width, ribbon.TabStrip.Right);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void It_is_painted_in_its_own_box ()
        {
            var ribbon = Build (out var form, show: true);

            try {
                using var before = PaintSurface.Render (ribbon);
                ribbon.ApplicationButton.Hovered = true;
                using var after = PaintSurface.Render (ribbon);

                var painted = Diff (before, after);

                Assert.True (ribbon.ApplicationButton.Bounds.Contains (painted),
                    $"the hover at {painted} is outside the button at {ribbon.ApplicationButton.Bounds}");
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void Clicking_it_opens_its_menu_under_it ()
        {
            var ribbon = Build (out var form, show: true);

            try {
                var button = ribbon.ApplicationButton;
                button.DropDownItems.Add (new ToolStripMenuItem ("Open..."));
                button.DropDownItems.Add (new ToolStripMenuItem ("Save"));

                ribbon.DriveClick (Centre (button.Bounds));

                Assert.True (button.IsDropDownOpened);
                Assert.Equal (ribbon.PointToScreen (new Point (button.Bounds.Left + 1, button.Bounds.Bottom)), button.OpenDropDown!.LastShowLocation);

                ribbon.DriveClick (Centre (button.Bounds));

                Assert.False (button.IsDropDownOpened);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void With_no_menu_a_click_just_raises_Click ()
        {
            var ribbon = Build (out var form, show: true);

            try {
                var clicked = 0;
                ribbon.ApplicationButton.Click += (_, _) => clicked++;

                ribbon.DriveClick (Centre (ribbon.ApplicationButton.Bounds));

                Assert.Equal (1, clicked);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void While_hidden_it_cannot_be_clicked ()
        {
            var ribbon = Build (out var form, show: false);

            try {
                var clicked = 0;
                ribbon.ApplicationButton.Click += (_, _) => clicked++;

                ribbon.DriveClick (new Point (10, 10));

                Assert.Equal (0, clicked);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void A_longer_label_makes_a_wider_button ()
        {
            var ribbon = Build (out var form, show: true);

            try {
                var narrow = ribbon.ApplicationButton.Bounds.Width;

                ribbon.ApplicationButton.Text = "Application menu";
                PaintSurface.Render (ribbon).Dispose ();

                Assert.True (ribbon.ApplicationButton.Bounds.Width > narrow);
                Assert.Equal (ribbon.ApplicationButton.Bounds.Right, ribbon.TabStrip.Left);
            } finally {
                form.Close ();
            }
        }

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

            var scale = after.Width / 600;

            return Rectangle.FromLTRB (x0 / scale, y0 / scale, (x1 + scale) / scale, (y1 + scale) / scale);
        }
    }
}
