using System.Drawing;
using Majorsilence.Forms.Renderers;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a RibbonItemGroup used in a RibbonTabPage control.
    /// </summary>
    public class RibbonItemGroup : ILayoutable
    {
        /// <summary>
        /// Initializes a new instance of the RibbonItemGroup class.
        /// </summary>
        internal RibbonItemGroup (RibbonTabPage owner)
        {
            Items = new MenuItemCollection (new MenuRootItem (owner.Owner));
            Owner = owner;
        }

        /// <summary>
        /// Initializes a new instance of the RibbonItemGroup class with the specified text.
        /// </summary>
        internal RibbonItemGroup (string text, RibbonTabPage owner) : this (owner)
        {
            Text = text;
        }

        // This is the bounds for the item group, in LOGICAL units like the items inside it.
        internal Rectangle Bounds { get; private set; }

        // The height of the caption row under the items, in logical units.
        internal const int CaptionHeight = 16;

        // Where the caption is drawn, in logical units: a row along the bottom of the group, or empty
        // when no group on the page has a caption.
        internal Rectangle CaptionBounds
            => Owner.HasGroupCaptions
                ? new Rectangle (Bounds.Left, Bounds.Bottom - Padding.Bottom - CaptionHeight, Bounds.Width, CaptionHeight)
                : Rectangle.Empty;

        // The group's box in DEVICE pixels -- the space the renderer paints in.
        internal Rectangle DeviceBounds => Owner.Owner.LogicalToDeviceUnits (Bounds);

        // The caption's box in DEVICE pixels.
        internal Rectangle DeviceCaptionBounds => Owner.Owner.LogicalToDeviceUnits (CaptionBounds);

        /// <summary>
        /// Returns a preferred size the group would like to be.
        /// </summary>
        public Size GetPreferredSize (Size proposedSize)
        {
            var width = Padding.Horizontal;

            foreach (var item in Items)
                if (item.Visible)
                    width += item.GetPreferredSize (Size.Empty).Width;

            // Never narrower than its own caption, or the caption is clipped by the next group.
            var ribbon = Owner.Owner;

            if (!string.IsNullOrWhiteSpace (Text) && RenderManager.GetRenderer<Renderer> (ribbon) is RibbonRenderer renderer)
                width = Math.Max (width, ribbon.DeviceToLogicalUnitsCovering (renderer.GetPreferredGroupCaptionSize (ribbon, this)).Width + Padding.Horizontal);

            return new Size (width, 0);
        }

        // Every item in the group that can be pointed at: its own (large) items, and the small items
        // inside its stacks. Hidden items, rows and stacks are left out; the stacks and rows
        // themselves are containers, not commands, and are never returned.
        internal IEnumerable<MenuItem> LeafItems => IsOverflowed ? [] : VisibleLeafItems;

        // True when the group did not fit in the ribbon's width at the last layout. It is then not
        // laid out, painted or hit-tested; its commands are offered from the overflow menu.
        internal bool IsOverflowed { get; set; }

        // LeafItems, whether or not the group itself fits on the ribbon.
        internal IEnumerable<MenuItem> VisibleLeafItems {
            get {
                foreach (var item in Items) {
                    if (!item.Visible)
                        continue;

                    if (item is not RibbonItemStack stack) {
                        yield return item;
                        continue;
                    }

                    foreach (var row in stack.VisibleRows)
                        foreach (var small in row.VisibleItems)
                            yield return small;
                }
            }
        }

        // Every item in the group whether or not it is showing: its own items, and the items of every
        // row of every stack.
        internal IEnumerable<MenuItem> AllItems {
            get {
                foreach (var item in Items) {
                    if (item is not RibbonItemStack stack) {
                        yield return item;
                        continue;
                    }

                    foreach (var row in stack.Rows)
                        foreach (var small in row.Items)
                            yield return small;
                }
            }
        }

        /// <summary>
        /// Gets the collection of ribbon items contained by this group.
        /// </summary>
        /// <remarks>Each is drawn large -- a picture with its label underneath -- except a
        /// <see cref="RibbonItemStack"/>, which holds rows of small items.</remarks>
        public MenuItemCollection Items { get; }

        /// <summary>
        /// Gets the amount of spacing to leave between instances of this group.
        /// </summary>
        public Padding Margin => Padding.Empty;

        // The RibbonTabPage that contains this group.
        internal RibbonTabPage Owner { get; set; }

        // The space available for items, taking Padding into account.
        private Rectangle PaddedBounds {
            get {
                var x = Bounds.Left + Padding.Left;
                var y = Bounds.Top + Padding.Top;
                var w = Bounds.Width - Padding.Horizontal;
                var h = Bounds.Height - Padding.Vertical - (Owner.HasGroupCaptions ? CaptionHeight : 0);
                return new Rectangle (x, y, w, Math.Max (h, 0));
            }
        }

        // The amount of padding to leave between the group's bounds and the contained items' bounds.
        private static Padding Padding => new Padding (3, 3, 4, 3);

        /// <summary>
        /// Sets the bounding box of the tab page. This is internal API and should not be called.
        /// </summary>
        public void SetBounds (int x, int y, int width, int height, BoundsSpecified specified = BoundsSpecified.All)
        {
            Bounds = new Rectangle (x, y, width, height);

            // Lay out RibbonItems. A hidden item is left out, so the items after it close the gap.
            StackLayoutEngine.HorizontalExpand.Layout (PaddedBounds, Items.Where (item => item.Visible).Cast<ILayoutable> ());
        }

        private string text = string.Empty;

        /// <summary>
        /// Get or sets the text of this RibbonItemGroup, shown as a caption under its items.
        /// </summary>
        public string Text {
            get => text;
            set {
                value ??= string.Empty;

                if (text == value)
                    return;

                text = value;
                Owner.Owner.Invalidate ();
            }
        }
    }
}
