using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // #739: a tree narrower than its widest visible node showed no horizontal scroll bar, so the rest of the node
    // could not be reached. Upstream's comctl32 tree (no TVS_NOHSCROLL) shows one and slides every node left as it
    // scrolls; Scrollable = false (TVS_NOSCROLL) takes it away with the vertical one. Node rectangles, the button
    // and the hit tests all move with the scroll, as TVM_GETITEMRECT/TVM_HITTEST work in client coordinates.
    [Collection ("Headless")]
    public class TreeViewHorizontalScrollTests
    {
        private const string Long = "A node whose caption is far wider than the tree it sits in";

        private sealed class ClickableTree : TreeView
        {
            internal void ClickAt (Point logical)
                => OnMouseClick (new MouseEventArgs (MouseButtons.Left, 1, logical.X, logical.Y, 0));
        }

        private static (Form form, T tree) Build<T> (int width, int height = 200) where T : TreeView, new ()
        {
            HeadlessRenderer.Use ();

            var form = new Form { Width = width + 100, Height = height + 100 };
            var tree = new T { Width = width, Height = height, ItemHeight = 22, BorderStyle = BorderStyle.None };
            form.Controls.Add (tree);

            return (form, tree);
        }

        private static void Paint (TreeView tree) => PaintSurface.Render (tree).Dispose ();

        // Root > "Parent ..." (collapsed, one child), indented far enough that a small scroll leaves its button on
        // screen. Returns the long, collapsible node.
        private static TreeNode Nested (TreeView tree)
        {
            tree.Indent = 40;
            var root = tree.Nodes.Add ("Root");
            var parent = root.Nodes.Add ("Parent " + Long);
            parent.Nodes.Add ("Child");
            root.Expand ();

            return parent;
        }

        [Fact]
        public void A_node_wider_than_the_tree_gives_it_a_horizontal_scroll_bar ()
        {
            var (form, tree) = Build<TreeView> (width: 120);
            using (form) {
                tree.Nodes.Add ("Short");
                tree.Nodes.Add (Long);
                Paint (tree);

                Assert.True (tree.HorizontalScrollBarVisible);
                // Two rows in a 200px tree: only the horizontal bar is needed.
                Assert.False (tree.VerticalScrollBarVisible);
            }
        }

        [Fact]
        public void A_tree_wider_than_its_nodes_has_no_horizontal_scroll_bar ()
        {
            // GUARD: the bar is for a tree that needs it, not every tree.
            var (form, tree) = Build<TreeView> (width: 1200);
            using (form) {
                tree.Nodes.Add ("Short");
                tree.Nodes.Add (Long);
                Paint (tree);

                Assert.False (tree.HorizontalScrollBarVisible);
                Assert.Equal (0, tree.HorizontalScrollOffset);
            }
        }

        [Fact]
        public void Scrollable_false_takes_the_horizontal_bar_away_too ()
        {
            var (form, tree) = Build<TreeView> (width: 120);
            using (form) {
                tree.Nodes.Add (Long);
                Paint (tree);
                Assert.True (tree.HorizontalScrollBarVisible, "premise: the long node needs a bar");

                tree.ScrollHorizontallyTo (30);
                tree.Scrollable = false;
                Paint (tree);

                Assert.False (tree.HorizontalScrollBarVisible);
                Assert.Equal (0, tree.HorizontalScrollOffset);
                Assert.Equal (0, tree.Nodes[0].DeviceBounds.Left);
            }
        }

        [Fact]
        public void Only_nodes_on_the_expanded_path_count_toward_the_width ()
        {
            var (form, tree) = Build<TreeView> (width: 160);
            using (form) {
                var root = tree.Nodes.Add ("Root");
                root.Nodes.Add (Long);
                Paint (tree);

                Assert.False (tree.HorizontalScrollBarVisible);

                root.Expand ();
                Paint (tree);

                Assert.True (tree.HorizontalScrollBarVisible);

                // Collapsing it again takes the bar, and the scroll, away.
                tree.ScrollHorizontallyTo (40);
                root.Collapse ();
                Paint (tree);

                Assert.False (tree.HorizontalScrollBarVisible);
                Assert.Equal (0, tree.HorizontalScrollOffset);
            }
        }

        [Fact]
        public void Scrolling_sideways_moves_every_node_left_by_the_offset ()
        {
            var (form, tree) = Build<TreeView> (width: 120);
            using (form) {
                tree.Nodes.Add ("Short");
                tree.Nodes.Add (Long);
                Paint (tree);

                var before = tree.Nodes[0].DeviceBounds;
                var offset = tree.LogicalToDeviceUnits (30);

                tree.ScrollHorizontallyTo (offset);
                Paint (tree);

                Assert.Equal (offset, tree.HorizontalScrollOffset);
                Assert.Equal (before.Left - offset, tree.Nodes[0].DeviceBounds.Left);
                Assert.Equal (before.Left - offset, tree.Nodes[1].DeviceBounds.Left);
                // The public, logical Bounds move with them.
                Assert.Equal (tree.DeviceToLogicalUnits (before.Left - offset), tree.Nodes[1].Bounds.Left);
                // The row still covers the whole visible width, so a click anywhere across it finds the node.
                Assert.True (tree.Nodes[1].DeviceBounds.Right >= tree.DeviceClientRectangle.Right);
            }
        }

        [Fact]
        public void The_scroll_stops_where_the_widest_node_ends ()
        {
            var (form, tree) = Build<TreeView> (width: 120);
            using (form) {
                tree.Nodes.Add (Long);
                Paint (tree);

                tree.ScrollHorizontallyTo (int.MaxValue);
                Paint (tree);

                var offset = tree.HorizontalScrollOffset;
                Assert.True (offset > 0);

                // Not past the end: scrolling one pixel less would still leave the end of the label off screen,
                // and the label's text ends inside the visible width.
                var font = Renderers.TreeViewRenderer.TextFont (tree, tree.Nodes[0]);
                var label = Renderers.RenderManager.GetRenderer<Renderers.TreeViewRenderer> ()!.TextBoundsFor (tree, tree.Nodes[0]);
                var text_right = label.Left + (int) System.Math.Ceiling (TextMeasurer.MeasureText (Long, font.font, font.size, new Size (100_000, 100_000)).Width);

                Assert.True (text_right <= tree.DeviceClientRectangle.Width, $"text ends at {text_right}, past the visible {tree.DeviceClientRectangle.Width}");
                Assert.True (text_right > tree.DeviceClientRectangle.Width - tree.LogicalToDeviceUnits (20), $"scrolled too far: text ends at {text_right}");
            }
        }

        [Fact]
        public void The_nodes_are_painted_where_the_scroll_puts_them ()
        {
            var (form, tree) = Build<TreeView> (width: 160);
            using (form) {
                tree.ShowLines = false;
                var parent = Nested (tree);
                Paint (tree);

                var row = parent.DeviceBounds;
                int before;
                using (var bitmap = PaintSurface.Render (tree))
                    before = LeftmostInk (bitmap, row);

                var offset = tree.LogicalToDeviceUnits (20);
                tree.ScrollHorizontallyTo (offset);

                int after;
                using (var bitmap = PaintSurface.Render (tree))
                    after = LeftmostInk (bitmap, row);

                Assert.True (before > offset, $"premise: the row's first ink ({before}) stays on screen after the scroll");
                Assert.Equal (before - offset, after);
            }
        }

        [Fact]
        public void A_click_on_a_scrolled_nodes_button_expands_it ()
        {
            var (form, tree) = Build<ClickableTree> (width: 160);
            using (form) {
                var parent = Nested (tree);
                Paint (tree);

                var renderer = Renderers.RenderManager.GetRenderer<Renderers.TreeViewRenderer> ()!;
                var unscrolled = renderer.GetGlyphBounds (tree, parent);
                var offset = tree.LogicalToDeviceUnits (30);

                tree.ScrollHorizontallyTo (offset);
                Paint (tree);

                var glyph = renderer.GetGlyphBounds (tree, parent);
                Assert.Equal (unscrolled.Left - offset, glyph.Left);

                var centre = new Point (tree.DeviceToLogicalUnits (glyph.Left + glyph.Width / 2), tree.DeviceToLogicalUnits (glyph.Top + glyph.Height / 2));
                Assert.Equal (TreeViewHitTestLocations.PlusMinus, tree.HitTest (centre).Location);

                tree.ClickAt (centre);

                Assert.True (parent.IsExpanded);
            }
        }

        [Fact]
        public void The_horizontal_bar_can_bring_on_the_vertical_one ()
        {
            // Five 22px rows fill a 110px tree exactly; the horizontal bar takes some of that height, so
            // the rows no longer fit and the vertical bar is needed as well.
            var (form, tree) = Build<TreeView> (width: 120, height: 110);
            using (form) {
                for (var i = 0; i < 4; i++)
                    tree.Nodes.Add ($"Node {i}");
                tree.Nodes.Add (Long);
                Paint (tree);

                Assert.True (tree.HorizontalScrollBarVisible);
                Assert.True (tree.VerticalScrollBarVisible);
                Assert.Equal ((tree.DeviceClientRectangle.Height - tree.ScaledHorizontalScrollBarHeight) / tree.ScaledItemHeight, tree.VisibleCount);
            }
        }

        [Fact]
        public void A_point_on_the_horizontal_bar_names_no_node ()
        {
            var (form, tree) = Build<TreeView> (width: 120, height: 100);
            using (form) {
                for (var i = 0; i < 4; i++)
                    tree.Nodes.Add ($"Node {i}");
                tree.Nodes.Add (Long);
                Paint (tree);

                Assert.True (tree.HorizontalScrollBarVisible, "premise");

                var client = tree.DeviceClientRectangle;
                var on_bar = new Point (tree.DeviceToLogicalUnits (client.Left + 10), tree.DeviceToLogicalUnits (client.Bottom - 2));

                Assert.Null (tree.GetNodeAt (on_bar));
            }
        }

        // The first column, from the left, with a pixel unlike the background in the row's band. The background is
        // read from the right end of the short top row.
        private static int LeftmostInk (SKBitmap bitmap, Rectangle row)
        {
            var background = bitmap.GetPixel (bitmap.Width - 1, 2);

            for (var x = 0; x < bitmap.Width; x++)
                for (var y = System.Math.Max (0, row.Top); y < System.Math.Min (bitmap.Height, row.Bottom); y++)
                    if (bitmap.GetPixel (x, y) != background)
                        return x;

            return -1;
        }
    }
}
