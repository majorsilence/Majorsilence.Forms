// The renderer paints in DEVICE pixels, so every rectangle here is DeviceBounds rather than the
// public logical Bounds (LAY-38). The two differ only when the display scale is not 1, which is
// exactly when getting it wrong is invisible in a default test run.
using System.Drawing;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Represents a class that can render a ListView.
    /// </summary>
    /// <remarks>
    /// View-aware as of W5.6 (finding LST-01, P0). This used to paint every item as a 70px large-icon
    /// tile with its text centred underneath, whatever <see cref="ListView.View"/> said -- so
    /// <c>View.Details</c>, the overwhelmingly common shape in a LOB app, rendered as a grid of tiles
    /// showing column 0 only: no header, and every subitem invisible. Nothing in here read
    /// <c>Columns</c>, <c>GridLines</c>, <c>FullRowSelect</c> or <c>CheckBoxes</c> at all.
    /// </remarks>
    public class ListViewRenderer : Renderer<ListView>
    {
        /// <inheritdoc/>
        protected override void Render (ListView control, PaintEventArgs e)
        {
            var area = control.ItemArea;

            // Rows are clipped to the item area so a partially-scrolled row is cut off at the edge
            // rather than painted over the header or outside the control.
            e.Render.Save ();
            e.Render.Clip (area);

            foreach (var item in control.Items) {
                // Items scrolled out of sight are laid out but not drawn. A collapsed group's items
                // are laid out nowhere, so the empty rectangle fails this test and they are skipped
                // by the same line rather than by a second rule.
                if (item.DeviceBounds.Bottom < area.Top || item.DeviceBounds.Top > area.Bottom)
                    continue;

                // Owner draw (W6 mechanisms): the application paints the item unless its handler asks
                // for the default; in Details view a declined item is then offered cell by cell.
                if (control.OwnerDraw && !control.RaiseDrawItem (item, e)) {
                    if (control.View == View.Details)
                        RenderOwnerDrawnCells (control, item, e);

                    continue;
                }

                RenderItem (control, item, e);
            }

            foreach (var band in control.GroupBands) {
                if (band.DeviceBounds.Bottom < area.Top || band.DeviceBounds.Top > area.Bottom)
                    continue;

                if (band.IsFooter)
                    RenderGroupFooter (control, band.Group, band.DeviceBounds, e);
                else
                    RenderGroupHeader (control, band.Group, band.DeviceBounds, e);
            }

            // The insertion mark, over the rows it sits between (W6 mechanisms).
            if (control.InsertionMark.DeviceBounds is { IsEmpty: false } mark)
                e.Render.FillRectangle (mark, control.InsertionMark.Color.ToPaintColor ());

            e.Render.Restore ();

            // After the rows, so a row scrolled up under the header cannot overdraw it.
            if (control.ScaledHeaderHeight > 0)
                RenderHeader (control, e);
        }

        // HotTracking: the item under the pointer takes the hot-track colour, as upstream's does (W6).
        internal static System.Drawing.Color ItemForeColour (ListView control, ListViewItem item, System.Drawing.Color fallback)
            => control.HotTracking && ReferenceEquals (control.HotItem, item) ? SystemColors.HotTrack.ToPaintColor () : fallback;

        /// <summary>Renders the Details header band from <see cref="ListView.Columns"/>.</summary>
        protected virtual void RenderHeader (ListView control, PaintEventArgs e)
        {
            var height = control.ScaledHeaderHeight;
            var area = control.ItemArea;
            var band = new Rectangle (area.Left, area.Top - height, area.Width, height);
            var font_size = e.LogicalToDeviceUnits (control.ItemFontSize);

            e.Render.FillRectangle (band, Theme.ControlMidColor);
            e.Render.DrawLine (band.Left, band.Bottom - 1, band.Right, band.Bottom - 1, Theme.BorderMidColor);

            e.Render.Save ();
            e.Render.Clip (band);

            // Display order, so a reordered column's header sits over its cells; mirrored under
            // RightToLeftLayout (W6 mechanisms).
            foreach (var (column, left, width) in control.ColumnCells (band.Left + control.ScaledCheckWidth, band.Right)) {
                var cell = new Rectangle (left, band.Top, width, height);

                // Owner draw: the header cell is the application's unless it asks for the default.
                if (control.OwnerDraw && !control.RaiseDrawColumnHeader (column, cell, e))
                    continue;

                e.Render.DrawText (column.Text ?? string.Empty, control.ItemTypeface, font_size,
                    Padded (cell, e), Theme.ForegroundColor, Align (column.TextAlign), maxLines: 1);

                var divider = control.MirrorsColumns ? cell.Left : cell.Right - 1;
                e.Render.DrawLine (divider, cell.Top + e.LogicalToDeviceUnits (2),
                    divider, cell.Bottom - e.LogicalToDeviceUnits (2), Theme.BorderLowColor);
            }

            e.Render.Restore ();
        }

        /// <summary>Renders one group header band: its rule, its header text, and its subtitle.</summary>
        /// <remarks>
        /// <see cref="ListViewGroup.HeaderAlignment"/> and <see cref="ListViewGroup.Subtitle"/> are read
        /// here; both were stored and consumed by nothing, along with the rest of the group family
        /// (<c>LST-46</c>). The band is one row tall, which is what lets the scrolling arithmetic treat
        /// it as an ordinary line.
        /// </remarks>
        protected virtual void RenderGroupHeader (ListView control, ListViewGroup group, Rectangle bounds, PaintEventArgs e)
        {
            var font_size = e.LogicalToDeviceUnits (control.ItemFontSize);
            var inset = e.LogicalToDeviceUnits (4);
            var text = new Rectangle (bounds.Left + inset, bounds.Top, Math.Max (0, bounds.Width - inset * 2), bounds.Height);

            e.Render.Save ();
            e.Render.Clip (bounds);

            // The header's own image, from the list's GroupImageList. TitleImageIndex and
            // TitleImageKey were both stored and read by nothing, so a group that named an icon showed
            // none -- and the key was the more likely of the two to be used, since that is what the
            // designer writes.
            if (TitleImage (control, group) is { } title_image) {
                var side = Math.Min (title_image.Height, bounds.Height - inset);
                var image_bounds = new Rectangle (text.Left, bounds.Top + (bounds.Height - side) / 2, side, side);

                e.Render.DrawBitmap (title_image, image_bounds);

                // The caption starts after the image rather than under it.
                text = new Rectangle (image_bounds.Right + inset, text.Top,
                    Math.Max (0, text.Right - image_bounds.Right - inset), text.Height);
            }

            // The task link is drawn right-aligned and takes its space out of the caption's, so a long
            // header cannot run underneath it. ListView.GroupTaskLinkBounds keeps the same rectangle
            // for the click that raises GroupTaskLinkClick -- one arithmetic, two readers.
            if (!string.IsNullOrEmpty (group.TaskLink)) {
                var link = control.GroupTaskLinkBounds (group, bounds);

                e.Render.DrawText (group.TaskLink, control.ItemTypeface, font_size, link,
                    Theme.AccentColor, ContentAlignment.MiddleRight, maxLines: 1);

                text = new Rectangle (text.Left, text.Top, Math.Max (0, link.Left - text.Left - inset), text.Height);
            }

            var caption = string.IsNullOrEmpty (group.Subtitle)
                ? group.Header
                : $"{group.Header}  {group.Subtitle}";

            e.Render.DrawText (caption, control.GroupHeaderTypeface, font_size, text,
                control.GetEffectiveForegroundColor (), HeaderAlign (group.HeaderAlignment), maxLines: 1);

            // The rule under the caption is what separates a band from a row at a glance; without it a
            // header reads as just another item in bold.
            e.Render.DrawLine (bounds.Left + inset, bounds.Bottom - 1, bounds.Right - inset, bounds.Bottom - 1,
                Theme.BorderLowColor);

            e.Render.Restore ();
        }

        /// <summary>Renders one group footer band: the group's <see cref="ListViewGroup.Footer"/>.</summary>
        /// <remarks>
        /// Placed after the group's items rather than under its header, which is where upstream puts it
        /// and the only placement that makes <see cref="ListViewGroup.FooterAlignment"/> mean anything
        /// separate from <see cref="ListViewGroup.HeaderAlignment"/>. Like the header it is exactly one
        /// row tall, so the scroll arithmetic still sees uniform lines -- see <c>ListView.Groups.cs</c>.
        /// </remarks>
        protected virtual void RenderGroupFooter (ListView control, ListViewGroup group, Rectangle bounds, PaintEventArgs e)
        {
            var font_size = e.LogicalToDeviceUnits (control.ItemFontSize);
            var inset = e.LogicalToDeviceUnits (4);
            var text = new Rectangle (bounds.Left + inset, bounds.Top, Math.Max (0, bounds.Width - inset * 2), bounds.Height);

            e.Render.Save ();
            e.Render.Clip (bounds);

            e.Render.DrawText (group.Footer, control.ItemTypeface, font_size, text,
                control.GetEffectiveForegroundColor (), HeaderAlign (group.FooterAlignment), maxLines: 1);

            e.Render.Restore ();
        }

        /// <summary>The drawn width of a group's task-link text, in device pixels.</summary>
        /// <remarks>Lives here rather than on the control because the font and size are the renderer's
        /// to choose; <see cref="ListView.GroupTaskLinkBounds"/> is the only caller.</remarks>
        internal static float MeasureLinkWidth (ListView control, string text)
            => TextMeasurer.MeasureText (text, control.ItemTypeface, control.LogicalToDeviceUnits (control.ItemFontSize)).Width;

        // The group header's image: by key first, then by index, which is the order every other image
        // pair in this renderer resolves in.
        private static Majorsilence.Forms.Drawing.Bitmap? TitleImage (ListView control, ListViewGroup group)
        {
            if (control.GroupImageList is not { } images)
                return null;

            if (!string.IsNullOrEmpty (group.TitleImageKey)) {
                var index = images.Images.IndexOfKey (group.TitleImageKey);

                if (index >= 0)
                    return StateImage (images, index);
            }

            return StateImage (images, group.TitleImageIndex);
        }

        private static ContentAlignment HeaderAlign (HorizontalAlignment alignment)
            => alignment switch {
                HorizontalAlignment.Center => ContentAlignment.MiddleCenter,
                HorizontalAlignment.Right => ContentAlignment.MiddleRight,
                _ => ContentAlignment.MiddleLeft
            };

        /// <summary>
        /// Renders a ListViewItem in whichever shape the current view calls for.
        /// </summary>
        protected virtual void RenderItem (ListView control, ListViewItem item, PaintEventArgs e)
        {
            if (control.View == View.Details)
                RenderDetailsRow (control, item, e);
            else if (control.IsRowView)
                RenderTextRow (control, item, e);
            else
                RenderTile (control, item, e);
        }

        /// <summary>Renders one Details row: the selection band, the check box, then a cell per column.</summary>
        protected virtual void RenderDetailsRow (ListView control, ListViewItem item, PaintEventArgs e)
        {
            var display = control.DisplayColumns;

            // FullRowSelect highlights the whole row; without it, only the first displayed column, as upstream.
            if (ShowsSelection (control, item)) {
                var highlight = control.FullRowSelect || display.Count == 0
                    ? item.DeviceBounds
                    : control.MirrorsColumns
                        ? new Rectangle (item.DeviceBounds.Right - control.ScaledColumnWidth (display[0]), item.DeviceBounds.Top,
                            control.ScaledColumnWidth (display[0]), item.DeviceBounds.Height)
                        : new Rectangle (item.DeviceBounds.Left, item.DeviceBounds.Top,
                            control.ScaledCheckWidth + control.ScaledColumnWidth (display[0]), item.DeviceBounds.Height);

                e.Render.FillRectangle (highlight, ListView.DefaultSelectionStyle.GetBackgroundColor ());
            }

            RenderCheckBox (control, item, e);

            // Display order (W6 mechanisms): the cell for column.Index is drawn where its header is.
            foreach (var (column, left, width) in control.ColumnCells (item.DeviceBounds.Left + control.ScaledCheckWidth, item.DeviceBounds.Right)) {
                var cell = new Rectangle (left, item.DeviceBounds.Top, width, item.DeviceBounds.Height);

                RenderDetailsCell (control, item, column, cell, e);
            }

            if (control.GridLines)
                e.Render.DrawLine (item.DeviceBounds.Left, item.DeviceBounds.Bottom - 1,
                    item.DeviceBounds.Right, item.DeviceBounds.Bottom - 1, Theme.BorderLowColor);
        }

        /// <summary>Renders one Details cell: the column's text for the item, and its grid line.</summary>
        protected virtual void RenderDetailsCell (ListView control, ListViewItem item, ColumnHeader column, Rectangle cell, PaintEventArgs e)
        {
            var font_size = e.LogicalToDeviceUnits (control.ItemFontSize);
            var i = column.Index;

            // Column 0 is the item's own Text; the rest are its subitems -- which is why every
            // subitem was invisible while this drew item.Text only.
            var text = i == 0
                ? item.Text
                : i < item.SubItems.Count ? item.SubItems[i].Text : string.Empty;

            if (!string.IsNullOrEmpty (text)) {
                var text_cell = Padded (cell, e);

                // IndentCount (W6 mechanisms): the first cell's content starts that many small-image
                // widths in from the column's leading edge.
                if (i == 0 && item.IndentCount > 0) {
                    var indent = Math.Min (text_cell.Width, item.IndentCount * control.ScaledIndentUnit);
                    text_cell = control.MirrorsColumns
                        ? new Rectangle (text_cell.Left, text_cell.Top, text_cell.Width - indent, text_cell.Height)
                        : new Rectangle (text_cell.Left + indent, text_cell.Top, text_cell.Width - indent, text_cell.Height);
                }

                e.Render.Save ();
                e.Render.Clip (cell);
                e.Render.DrawText (text, control.ItemTypeface, font_size, text_cell,
                    ItemForeColour (control, item, Foreground (control, item, i, ShowsSelection (control, item))), Align (column.TextAlign), maxLines: 1);
                e.Render.Restore ();
            }

            if (control.GridLines) {
                var divider = control.MirrorsColumns ? cell.Left : cell.Right - 1;
                e.Render.DrawLine (divider, cell.Top, divider, cell.Bottom, Theme.BorderLowColor);
            }
        }

        // An owner-drawn item whose handler declined the default: each cell is offered to DrawSubItem,
        // and painted by the default path only when that handler asks for it.
        private void RenderOwnerDrawnCells (ListView control, ListViewItem item, PaintEventArgs e)
        {
            foreach (var (column, left, width) in control.ColumnCells (item.DeviceBounds.Left + control.ScaledCheckWidth, item.DeviceBounds.Right)) {
                var cell = new Rectangle (left, item.DeviceBounds.Top, width, item.DeviceBounds.Height);

                if (control.RaiseDrawSubItem (item, column, cell, e))
                    RenderDetailsCell (control, item, column, cell, e);
            }
        }

        /// <summary>Renders a single-line row for the List and SmallIcon views.</summary>
        protected virtual void RenderTextRow (ListView control, ListViewItem item, PaintEventArgs e)
        {
            var font_size = e.LogicalToDeviceUnits (control.ItemFontSize);

            if (item.Selected)
                e.Render.FillRectangle (item.DeviceBounds, ListView.DefaultSelectionStyle.GetBackgroundColor ());

            RenderCheckBox (control, item, e);

            var x = item.DeviceBounds.Left + control.ScaledCheckWidth;

            // SmallIcon shows the icon beside the text; List is text only.
            if (control.View == View.SmallIcon && item.ImageSK is not null) {
                var size = Math.Min (item.DeviceBounds.Height - e.LogicalToDeviceUnits (2), e.LogicalToDeviceUnits (16));
                var image = new Rectangle (x + e.LogicalToDeviceUnits (1),
                    item.DeviceBounds.Top + (item.DeviceBounds.Height - size) / 2, size, size);

                e.Render.DrawBitmap (item.ImageSK, image);
                x = image.Right + e.LogicalToDeviceUnits (3);
            }

            var text_bounds = new Rectangle (x, item.DeviceBounds.Top, item.DeviceBounds.Right - x, item.DeviceBounds.Height);

            e.Render.Save ();
            e.Render.Clip (item.DeviceBounds);
            e.Render.DrawText (item.Text, control.ItemTypeface, font_size, Padded (text_bounds, e),
                Foreground (control, item, 0, ShowsSelection (control, item)), ContentAlignment.MiddleLeft, maxLines: 1);
            e.Render.Restore ();
        }

        /// <summary>Renders a large-icon or tile item: the icon above centred text.</summary>
        protected virtual void RenderTile (ListView control, ListViewItem item, PaintEventArgs e)
        {
            if (ShowsSelection (control, item))
                e.Render.FillRectangle (item.DeviceBounds, ListView.DefaultSelectionStyle.GetBackgroundColor ());

            RenderCheckBox (control, item, e);

            var image_size = e.LogicalToDeviceUnits (32);
            var image_area = new Rectangle (item.DeviceBounds.Left, item.DeviceBounds.Top, item.DeviceBounds.Width, item.DeviceBounds.Width);
            var image_bounds = DrawingExtensions.CenterSquare (image_area, image_size);
            image_bounds.Y = item.DeviceBounds.Top + e.LogicalToDeviceUnits (3);

            if (item.ImageSK != null)
                e.Render.DrawBitmap (item.ImageSK, image_bounds);

            if (!string.IsNullOrWhiteSpace (item.Text)) {
                var font_size = e.LogicalToDeviceUnits (control.ItemFontSize);

                e.Render.Save ();
                e.Render.Clip (item.DeviceBounds);

                var text_bounds = new Rectangle (item.DeviceBounds.Left, image_bounds.Bottom + e.LogicalToDeviceUnits (3), item.DeviceBounds.Width, item.DeviceBounds.Bottom - image_bounds.Bottom - e.LogicalToDeviceUnits (3));

                // LabelWrap was stored and read by nothing, so a tile caption always wrapped -- the
                // property's whole purpose is to stop it, and a list of long file names looked the
                // same either way (LST-64). Null means "as many lines as fit", which is what wrapping
                // is here; 1 caps it.
                e.Render.DrawText (item.Text, control.ItemTypeface, font_size, text_bounds,
                    Foreground (control, item, 0, ShowsSelection (control, item)), ContentAlignment.MiddleCenter,
                    maxLines: control.LabelWrap ? null : 1);

                e.Render.Restore ();
            }
        }

        /// <summary>Draws the item's check box when <see cref="ListView.CheckBoxes"/> is set.</summary>
        protected virtual void RenderCheckBox (ListView control, ListViewItem item, PaintEventArgs e)
        {
            if (!control.CheckBoxes)
                return;

            var size = e.LogicalToDeviceUnits (13);
            var box = new Rectangle (item.DeviceBounds.Left + e.LogicalToDeviceUnits (2),
                item.DeviceBounds.Top + (item.DeviceBounds.Height - size) / 2, size, size);

            // A state image replaces the glyph when the list has a StateImageList and the item names an
            // image in it -- which is what that pair is for, and what upstream draws in this slot.
            // Both were stored and read by nothing, so a list using state images showed ordinary check
            // boxes instead.
            if (StateImage (control.StateImageList, item.StateImageIndex) is { } state) {
                e.Render.DrawBitmap (state, box, !control.Enabled);
                return;
            }

            // The same glyph CheckBox draws, so the two cannot drift apart.
            ControlPaint.DrawCheckBox (e, box,
                item.Checked ? CheckState.Checked : CheckState.Unchecked, !control.Enabled);
        }

        /// <summary>The image a state-image index names, or null when there is none to draw.</summary>
        /// <remarks>
        /// Shared by this renderer and <c>TreeViewRenderer</c> so the two cannot answer differently.
        /// An index outside the list is treated as "no state image" rather than throwing: an index and
        /// a list that disagree is an application mistake, and a painting path is the worst place to
        /// surface it.
        /// </remarks>
        internal static Majorsilence.Forms.Drawing.Bitmap? StateImage (ImageList? images, int index)
            => images is { } list && index >= 0 && index < list.Images.Count ? list.Images.GetBitmap (index) : null;

        // A per-item or per-subitem ForeColor overrides the theme; Color.Empty means "use the theme".
        private static System.Drawing.Color Foreground (ListView control, ListViewItem item, int column, bool selected)
        {
            // UseItemStyleForSubItems (the WinForms default, true) means the sub-items take the item's
            // appearance and their own is ignored; false lets each sub-item colour itself. It was read
            // by nothing, so a sub-item's colour always won -- which is the FALSE behaviour, applied to
            // every list whether it asked for it or not.
            var color = item.UseItemStyleForSubItems
                ? item.ForeColor
                : column > 0 && column < item.SubItems.Count && item.SubItems[column].ForeColor != Color.Empty
                    ? item.SubItems[column].ForeColor
                    : item.ForeColor;

            if (color != Color.Empty)
                return color.ToPaintColor ();

            // A `ListView::selection { color }` rule recolours selected items' text.
            return selected && ListView.DefaultSelectionStyle.ForegroundPaintColor is { } selection_fg ? selection_fg : control.GetEffectiveForegroundColor ();
        }

        /// <summary>Whether <paramref name="item"/> should be drawn as selected right now.</summary>
        /// <remarks>
        /// <see cref="ListView.HideSelection"/> was stored and read by nothing, so a list that had lost
        /// focus went on showing its highlight and the property could not do the one thing it is for.
        /// Upstream defaults it to <c>false</c> -- keep the highlight -- which is why this reads as a
        /// double negative: the highlight disappears only when the application asked for that AND the
        /// control does not have focus.
        /// </remarks>
        protected static bool ShowsSelection (ListView control, ListViewItem item)
            => item.Selected && (control.Focused || !control.HideSelection);

        private static Rectangle Padded (Rectangle cell, PaintEventArgs e)
        {
            var inset = e.LogicalToDeviceUnits (4);

            return new Rectangle (cell.Left + inset, cell.Top, Math.Max (0, cell.Width - inset * 2), cell.Height);
        }

        private static ContentAlignment Align (HorizontalAlignment alignment) => alignment switch {
            HorizontalAlignment.Center => ContentAlignment.MiddleCenter,
            HorizontalAlignment.Right => ContentAlignment.MiddleRight,
            _ => ContentAlignment.MiddleLeft,
        };
    }
}
