using System.Drawing;

namespace Majorsilence.Forms
{
    /// <summary>
    /// A block of small items in a <see cref="RibbonItemGroup"/>, arranged in rows one under another.
    /// </summary>
    /// <remarks>
    /// <para>A group's own items are large: a 32 pixel picture with the label under it, as tall as
    /// the group. A stack sits among them and holds up to three rows of small items instead -- a 16
    /// pixel picture with the label beside it -- which is how a ribbon fits Cut, Copy and Format
    /// Painter beside one large Paste.</para>
    /// <para>Add a stack to <see cref="RibbonItemGroup.Items"/> and fill it with
    /// <see cref="AddRow"/>:</para>
    /// <code>
    /// var stack = group.Items.Add (new RibbonItemStack ());
    /// stack.AddRow (cut);
    /// stack.AddRow (copy);
    /// stack.AddRow (bold, italic, underline);
    /// </code>
    /// <para>The stack itself is not a command: it cannot be clicked, hovered or checked. Hiding it
    /// (<see cref="MenuItem.Visible"/>) hides everything in it.</para>
    /// </remarks>
    public class RibbonItemStack : MenuItem
    {
        // The tallest a row gets, in logical units. Rows share the group's height equally below that.
        internal const int MaximumRowHeight = 24;

        /// <summary>
        /// Initializes a new instance of the RibbonItemStack class.
        /// </summary>
        public RibbonItemStack ()
        {
        }

        /// <summary>
        /// Adds a row holding the given items, under the rows already in the stack.
        /// </summary>
        /// <param name="items">The row's items, left to right. More can be added to the returned row's
        /// <see cref="MenuItem.Items"/> afterwards.</param>
        /// <returns>The new row.</returns>
        public RibbonItemRow AddRow (params MenuItem[] items)
        {
            var row = new RibbonItemRow ();

            Items.Add (row);

            if (items is not null)
                foreach (var item in items)
                    row.Items.Add (item);

            return row;
        }

        /// <summary>
        /// Gets the rows of this stack, top to bottom.
        /// </summary>
        public IEnumerable<RibbonItemRow> Rows => Items.OfType<RibbonItemRow> ();

        // The rows that take part in layout, painting and hit-testing.
        internal IEnumerable<RibbonItemRow> VisibleRows => Rows.Where (row => row.Visible);

        /// <inheritdoc/>
        /// <remarks>As wide as its widest row; its height is whatever the group gives it.</remarks>
        public override Size GetPreferredSize (Size proposedSize)
        {
            var width = 0;

            foreach (var row in VisibleRows)
                width = Math.Max (width, row.GetPreferredSize (Size.Empty).Width);

            return new Size (width, 0);
        }

        /// <inheritdoc/>
        public override void SetBounds (int x, int y, int width, int height, BoundsSpecified specified = BoundsSpecified.All)
        {
            base.SetBounds (x, y, width, height, specified);

            var rows = VisibleRows.ToList ();

            if (rows.Count == 0)
                return;

            // Equal rows, no taller than a small item needs, centred as a block in the height given.
            var row_height = Math.Max (Math.Min (MaximumRowHeight, height / rows.Count), 0);
            var top = y + Math.Max ((height - row_height * rows.Count) / 2, 0);

            foreach (var row in rows) {
                row.SetBounds (x, top, width, row_height);
                top += row_height;
            }
        }
    }

    /// <summary>
    /// One row of small items in a <see cref="RibbonItemStack"/>. Its <see cref="MenuItem.Items"/> are
    /// the items of the row, left to right.
    /// </summary>
    /// <remarks>Created with <see cref="RibbonItemStack.AddRow"/>. Like the stack, a row is not a
    /// command.</remarks>
    public class RibbonItemRow : MenuItem
    {
        /// <summary>
        /// Initializes a new instance of the RibbonItemRow class.
        /// </summary>
        public RibbonItemRow ()
        {
        }

        // The items that take part in layout, painting and hit-testing.
        internal IEnumerable<MenuItem> VisibleItems => Items.Where (item => item.Visible);

        /// <inheritdoc/>
        /// <remarks>The sum of its items' widths; its height is whatever the stack gives it.</remarks>
        public override Size GetPreferredSize (Size proposedSize)
        {
            var width = 0;

            foreach (var item in VisibleItems)
                width += item.GetPreferredSize (Size.Empty).Width;

            return new Size (width, 0);
        }

        /// <inheritdoc/>
        public override void SetBounds (int x, int y, int width, int height, BoundsSpecified specified = BoundsSpecified.All)
        {
            base.SetBounds (x, y, width, height, specified);

            StackLayoutEngine.HorizontalExpand.Layout (new Rectangle (x, y, width, height), VisibleItems.Cast<ILayoutable> ());
        }
    }
}
