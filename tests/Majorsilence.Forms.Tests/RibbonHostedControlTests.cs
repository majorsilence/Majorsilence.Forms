using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // A real control -- a font combo box, a size box -- hosted in a Ribbon through a
    // ToolStripControlHost, the way a ToolStrip hosts one.
    [Collection ("Headless")]
    public sealed class RibbonHostedControlTests : IDisposable
    {
        public RibbonHostedControlTests () => HeadlessRenderer.Use ();

        public void Dispose () => Application.ClosePopups ();

        private static Ribbon Build (out Form form, out ToolStripComboBox font, out RibbonItemStack stack)
        {
            var ribbon = new Ribbon { Width = 600, Height = 140 };
            var group = ribbon.TabPages.Add ("Home").Groups.Add ("Font");
            ribbon.TabPages.Add ("Insert").Groups.Add ("Shapes").Items.Add ("Line");

            font = new ToolStripComboBox { Size = new Size (120, 22) };
            font.Items.Add ("Arial");
            font.Items.Add ("Verdana");

            stack = group.Items.Add (new RibbonItemStack ());
            stack.AddRow (font);
            stack.AddRow (new ToolStripButton { Text = "Bold" }, new ToolStripButton { Text = "Italic" });

            form = new Form { Width = 700, Height = 300 };
            form.Controls.Add (ribbon);
            form.Show ();

            PaintSurface.Render (ribbon).Dispose ();

            return ribbon;
        }

        [Fact]
        public void A_hosted_control_sits_in_the_ribbon_where_its_item_was_laid_out ()
        {
            var ribbon = Build (out var form, out var font, out var stack);

            try {
                Assert.Same (ribbon, font.Control.Parent);
                Assert.True (font.Control.Visible);
                Assert.True (font.Bounds.Contains (font.Control.Bounds), $"the control at {font.Control.Bounds} is outside its item at {font.Bounds}");
                Assert.Equal (120, font.Control.Width);
                Assert.True (stack.Bounds.Width >= 120, "the stack must make room for the control");
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void The_ribbon_paints_nothing_of_its_own_for_a_hosted_control ()
        {
            var ribbon = Build (out var form, out var font, out _);

            try {
                // The control paints itself. An item drawn underneath it -- a hover fill, the item's
                // Text -- shows around the control's edges.
                using var cold = PaintSurface.Render (ribbon);
                font.Hovered = true;
                using var hot = PaintSurface.Render (ribbon);

                Assert.True (Same (cold, hot), "hovering a hosted control's item changed what the ribbon paints");
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void A_hosted_controls_item_is_not_a_click_target ()
        {
            var ribbon = Build (out var form, out var font, out _);

            try {
                var clicked = 0;
                font.Click += (_, _) => clicked++;

                // A press in the item's box that the control itself did not take (its margin).
                ribbon.DriveClick (new Point (font.Bounds.Left, font.Bounds.Top));

                Assert.Equal (0, clicked);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void A_hosted_control_is_shown_only_while_its_tab_is_selected ()
        {
            var ribbon = Build (out var form, out var font, out _);

            try {
                ribbon.SelectedTabPageIndex = 1;

                Assert.False (font.Control.Visible, "the Home tab's combo box is still showing on the Insert tab");

                ribbon.SelectedTabPageIndex = 0;

                Assert.True (font.Control.Visible, "the combo box did not come back with its tab");
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void Hiding_the_stack_hides_the_control_hosted_in_it ()
        {
            var ribbon = Build (out var form, out var font, out var stack);

            try {
                stack.Visible = false;
                PaintSurface.Render (ribbon).Dispose ();

                Assert.False (font.Control.Visible);

                stack.Visible = true;
                PaintSurface.Render (ribbon).Dispose ();

                Assert.True (font.Control.Visible);
            } finally {
                form.Close ();
            }
        }

        [Fact]
        public void Disabling_the_item_disables_the_hosted_control ()
        {
            var ribbon = Build (out var form, out var font, out _);

            try {
                font.Enabled = false;

                Assert.False (font.Control.Enabled);
            } finally {
                form.Close ();
            }
        }

        private static bool Same (SKBitmap a, SKBitmap b)
        {
            for (var y = 0; y < a.Height; y++)
                for (var x = 0; x < a.Width; x++)
                    if (a.GetPixel (x, y) != b.GetPixel (x, y))
                        return false;

            return true;
        }
    }
}
