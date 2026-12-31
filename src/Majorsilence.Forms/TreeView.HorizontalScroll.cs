using System.Drawing;
using Majorsilence.Forms.Renderers;

namespace Majorsilence.Forms
{
    // The horizontal scrollbar (#739). Upstream's tree is comctl32's, created without TVS_NOHSCROLL, so a node
    // wider than the tree -- its indent, button, check box and image plus its label -- gives the tree a
    // horizontal bar, and scrolling it slides every node left; TreeView.Scrollable = false adds TVS_NOSCROLL,
    // which takes both bars away (dotnet/winforms TreeView.CreateParams). Here the tree only ever had the
    // vertical bar, so a long node was cut off at the edge with no way to reach the rest of it.
    //
    // The offset is applied where the rows are laid out (LayoutItems), so every rectangle derived from a
    // node's DeviceBounds -- painting, the button, check box and label hit tests, the label editor,
    // GetNodeAt and NodeMouseHover, TreeNode.Bounds -- moves with it. Upstream's TreeNode.Bounds is
    // TVM_GETITEMRECT's rectangle, which is in client coordinates and so moves left as the tree scrolls too.
    public partial class TreeView
    {
        private readonly HorizontalScrollBar hscrollbar;

        // The horizontal scroll position in device pixels; the bar's value, clamped to the reachable range.
        private int h_offset;

        // Test seams: whether the bar is shown, and how far the tree is scrolled sideways (device pixels).
        internal bool HorizontalScrollBarVisible => hscrollbar.Visible;

        internal int HorizontalScrollOffset => h_offset;

        // Scrolls sideways as dragging the bar's thumb to that value would.
        internal void ScrollHorizontallyTo (int offset)
        {
            if (!hscrollbar.Visible)
                return;

            hscrollbar.Value = MathCompat.Clamp (offset, hscrollbar.Minimum, System.Math.Max (hscrollbar.Minimum, hscrollbar.EffectiveMaximum));
        }

        // Added after the vertical bar, as ListBox adds its pair, so the two dock the same way theirs do.
        private HorizontalScrollBar CreateHorizontalScrollBar ()
        {
            var bar = Controls.AddImplicitControl (new HorizontalScrollBar {
                Minimum = 0,
                Maximum = 0,
                SmallChange = 1,
                LargeChange = 1,
                Visible = false,
                Dock = DockStyle.Bottom
            });

            bar.ValueChanged += HorizontalScrollBar_ValueChanged;

            return bar;
        }

        private void HorizontalScrollBar_ValueChanged (object? sender, EventArgs e)
        {
            h_offset = System.Math.Max (0, hscrollbar.Value);
            CancelPendingLabelEdit ();
            Invalidate ();
        }

        // The height the horizontal bar takes off the bottom of the client area; 0 while it is hidden.
        internal int ScaledHorizontalScrollBarHeight => hscrollbar.Visible ? hscrollbar.ScaledHeight : 0;

        // Whether a device point (client-relative) lies on the horizontal bar.
        private bool IsUnderHorizontalScrollBar (Point device)
            => hscrollbar.Visible && device.Y >= DeviceClientRectangle.Bottom - hscrollbar.ScaledHeight;

        // Whether the rows need the vertical bar with `reserved` device pixels taken off the bottom for the
        // horizontal one. The rows are measured against the control's height, as they always have been here.
        private bool NeedsVerticalScrollBar (int childCount, int reserved)
            => Scrollable && Items.Count > 0 && ScaledItemHeight * childCount > ScaledHeight - reserved;

        // Decides both bars. Each narrows the room the other measures against: the vertical bar takes the
        // horizontal's width, and the horizontal bar takes the rows' height, so a tree just short enough for
        // its rows can need the vertical bar only once the horizontal one is showing.
        private void UpdateScrollBars (int childCount, int extent)
        {
            var client = DeviceClientRectangle;
            var needs_vertical = NeedsVerticalScrollBar (childCount, 0);
            var width = client.Width - (needs_vertical ? vscrollbar.ScaledWidth : 0);
            var needs_horizontal = Scrollable && Items.Count > 0 && width > 0 && extent > width;

            if (needs_horizontal && !needs_vertical && NeedsVerticalScrollBar (childCount, hscrollbar.ScaledHeight))
                width = client.Width - vscrollbar.ScaledWidth;

            UpdateHorizontalScrollBar (needs_horizontal, extent, width);
            UpdateVerticalScrollBar (childCount);
        }

        private void UpdateHorizontalScrollBar (bool show, int extent, int width)
        {
            if (!show) {
                hscrollbar.Visible = false;
                h_offset = 0;

                if (hscrollbar.Value != 0)
                    hscrollbar.Value = 0;

                return;
            }

            // Same shape as ListBox's HorizontalScrollbar: the range is the extent in device pixels and a page
            // is the width the rows show, so EffectiveMaximum is the last offset that still fills the width.
            hscrollbar.Maximum = extent - 1;
            hscrollbar.LargeChange = width;
            hscrollbar.SmallChange = LogicalToDeviceUnits (8);
            hscrollbar.Visible = true;

            // A collapse or a resize can leave the old offset past the new end.
            var reachable = MathCompat.Clamp (hscrollbar.Value, 0, System.Math.Max (0, extent - width));

            if (hscrollbar.Value != reachable)
                hscrollbar.Value = reachable;

            h_offset = reachable;
        }

        // Slides the rows' layout rectangle left by the scroll position and widens it to the widest node, so a
        // row still runs from the client's left edge to its right whatever the offset, and the label of the
        // widest node fits its row (the themed look's label runs to the row's end, and its text is drawn
        // within it). Also takes the bar's height off the bottom.
        private void ApplyHorizontalScroll (ref Rectangle rows, int extent)
        {
            if (!hscrollbar.Visible)
                return;

            rows.Height -= hscrollbar.ScaledHeight;
            rows.X -= h_offset;
            rows.Width = System.Math.Max (rows.Width, extent);
        }

        // The widest visible node's right edge, measured from the left of its row, in device pixels.
        private int ScaledContentExtent ()
        {
            var measure = ContentExtentMeasure ();
            var extent = 0;

            foreach (var node in GetVisibleItems ())
                extent = System.Math.Max (extent, measure (node));

            return extent;
        }

        // How far a node reaches from the left of its row: its indent, button, check box and image, then its
        // label. Every one of those is placed from the row's DeviceBounds, which a node not laid out since it
        // came into view does not have yet, so each is measured against a row at the origin and the node's
        // own bounds are put back.
        private System.Func<TreeNode, int> ContentExtentMeasure ()
        {
            if (!Scrollable || RenderManager.GetRenderer<TreeViewRenderer> () is not { } renderer)
                return _ => 0;

            var row_height = ScaledItemHeight;
            // Upstream's label is already measured: its text plus 4px (see TreeViewRenderer.TextBoundsFor).
            var measured_label = UsesUpstreamLook && NodeLayout is null;
            var padding = LogicalToDeviceUnits (4);
            // One line however long: MeasureText's default box wraps at 1000 device pixels.
            var unbounded = new Size (100_000, 100_000);

            return node => {
                var saved = node.DeviceBounds;

                try {
                    node.SetBounds (0, 0, 0, row_height);

                    var label = renderer.TextBoundsFor (this, node);

                    if (measured_label)
                        return label.Right;

                    if (string.IsNullOrWhiteSpace (node.Text))
                        return label.Left;

                    var (font, font_size) = TreeViewRenderer.TextFont (this, node);
                    var text_width = (int) System.Math.Ceiling (TextMeasurer.MeasureText (node.Text.Trim (), font, font_size, unbounded).Width);

                    return label.Left + text_width + padding;
                } finally {
                    node.SetBounds (saved.X, saved.Y, saved.Width, saved.Height);
                }
            };
        }
    }
}
