using System.Drawing;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Represents a class that can render a Ribbon.
    /// </summary>
    public class RibbonRenderer : Renderer<Ribbon>
    {
        /// <summary>
        /// Size of a ribbon item image.
        /// </summary>
        protected const int IMAGE_SIZE = 32;
        /// <summary>
        /// Minimum size of a ribbon item.
        /// </summary>
        protected const int MINIMUM_ITEM_SIZE = 40;

        /// <inheritdoc/>
        protected override void Render (Ribbon control, PaintEventArgs e)
        {
            var selected_tab = control.SelectedTabPage;

            if (selected_tab != null)
                RenderTabPage (control, selected_tab, e);

            if (control.ShowsApplicationButton)
                RenderApplicationButton (control, control.ApplicationButton, e);

            // The item the keyboard is on, while the ribbon has the focus.
            if (control.Selected && control.ShowFocusCues && control.FocusedItem is { } focused)
                e.Render.DrawFocusRectangle (Rectangle.Inflate (focused.DeviceBounds, -e.LogicalToDeviceUnits (1), -e.LogicalToDeviceUnits (1)), e.LogicalToDeviceUnits (1));
        }

        /// <summary>
        /// Renders the application button: an accent-coloured button at the left-hand end of the tab row.
        /// </summary>
        protected virtual void RenderApplicationButton (Ribbon control, ToolStripDropDownButton button, PaintEventArgs e)
        {
            var bounds = button.DeviceBounds;

            if (bounds.Width <= 0 || bounds.Height <= 0)
                return;

            var button_style = button.Selected || button.Hovered ? Ribbon.DefaultApplicationButtonHoverStyle : Ribbon.DefaultApplicationButtonStyle;

            e.Render.FillRectangle (bounds, button.Enabled ? button_style.TryGetBackgroundColor () ?? Theme.AccentColor : Theme.ControlHighlightMidColor);

            if (string.IsNullOrWhiteSpace (button.Text))
                return;

            e.Render.Save ();
            e.Render.Clip (bounds);
            e.Render.DrawText (button.Text, Theme.UIFont, e.LogicalToDeviceUnits (Theme.ItemFontSize), bounds,
                button.Enabled ? button_style.GetForegroundColor () : Theme.ForegroundDisabledColor, ContentAlignment.MiddleCenter);
            e.Render.Restore ();
        }

        /// <summary>
        /// Gets the size the application button needs, in device pixels.
        /// </summary>
        public virtual Size GetPreferredApplicationButtonSize (Ribbon control)
        {
            var font_size = control.LogicalToDeviceUnits (Theme.ItemFontSize);
            var text_size = TextMeasurer.MeasureText (control.ApplicationButton.Text ?? string.Empty, Theme.UIFont, font_size);

            // 14 either side of the label, and never a sliver for a short one.
            return new Size (
                Math.Max ((int)Math.Ceiling (text_size.Width) + control.LogicalToDeviceUnits (28), control.LogicalToDeviceUnits (48)),
                (int)Math.Ceiling (text_size.Height));
        }

        /// <summary>
        /// Renders a RibbonTabPage.
        /// </summary>
        protected virtual void RenderTabPage (Ribbon control, RibbonTabPage tabPage, PaintEventArgs e)
        {
            LayoutTabPage (tabPage);

            // The page, its groups and their items are all laid out in logical units; everything
            // painted here goes through a device-converted box.
            e.Render.FillRectangle (control.LogicalToDeviceUnits (tabPage.Bounds), control.GetEffectiveBackgroundColor ());

            foreach (var group in tabPage.Groups)
                if (!group.IsOverflowed)
                    RenderItemGroup (control, tabPage, group, e);

            if (control.ShowsOverflowButton)
                RenderOverflowButton (control, control.OverflowButton, e);
        }

        /// <summary>
        /// Renders the overflow button: the arrow at the right-hand end of a page whose groups do not
        /// all fit, which opens a menu of the commands that were left out.
        /// </summary>
        protected virtual void RenderOverflowButton (Ribbon control, ToolStripDropDownButton button, PaintEventArgs e)
        {
            var bounds = button.DeviceBounds;

            if (bounds.Width <= 0 || bounds.Height <= 0)
                return;

            var button_style = button.Selected ? Ribbon.DefaultCheckedItemStyle
                : button.Hovered ? Ribbon.DefaultItemHoverStyle
                : Ribbon.DefaultItemStyle;

            e.Render.FillRectangle (bounds, button_style.TryGetBackgroundColor () ?? control.GetEffectiveBackgroundColor ());
            e.Render.DrawLine (bounds.Left, bounds.Top + e.LogicalToDeviceUnits (4), bounds.Left, bounds.Bottom - e.LogicalToDeviceUnits (4), Theme.BorderLowColor);

            ControlPaint.DrawArrowGlyph (e, bounds, button_style.GetForegroundColor (), ArrowDirection.Down);
        }

        /// <summary>
        /// Renders a RibbonItemGroup.
        /// </summary>
        protected virtual void RenderItemGroup (Ribbon control, RibbonTabPage tabPage, RibbonItemGroup group, PaintEventArgs e)
        {
            // Draw each ribbon item
            foreach (var item in group.Items) {
                if (!item.Visible)
                    continue;

                // A hosted control paints itself; there is nothing of the item's own to draw.
                if (item is ToolStripControlHost)
                    continue;

                if (item is MenuSeparatorItem msi)
                    RenderMenuSeparatorItem (control, tabPage, group, msi, e);
                else if (item is RibbonItemStack stack)
                    RenderItemStack (control, tabPage, group, stack, e);
                else
                    RenderItem (control, tabPage, group, item, e);
            }

            RenderGroupCaption (control, tabPage, group, e);

            // Right border (group separator)
            var divider = Ribbon.DefaultGroupStyle.Border.Right;
            var thickness = e.LogicalToDeviceUnits (divider.GetWidth ());

            if (thickness > 0) {
                var bounds = group.DeviceBounds;
                var inset = e.LogicalToDeviceUnits (4);

                e.Render.FillRectangle (new Rectangle (bounds.Right - thickness, bounds.Top + inset, thickness, Math.Max (bounds.Height - inset * 2, 0)), divider.GetColor ());
            }
        }

        /// <summary>
        /// Renders a RibbonItemGroup's caption: its <see cref="RibbonItemGroup.Text"/>, centred in a row
        /// under the group's items.
        /// </summary>
        protected virtual void RenderGroupCaption (Ribbon control, RibbonTabPage tabPage, RibbonItemGroup group, PaintEventArgs e)
        {
            if (string.IsNullOrWhiteSpace (group.Text))
                return;

            var bounds = group.DeviceCaptionBounds;

            if (bounds.Width <= 0 || bounds.Height <= 0)
                return;

            e.Render.Save ();
            e.Render.Clip (bounds);
            e.Render.DrawText (group.Text, Theme.UIFont, e.LogicalToDeviceUnits (Theme.ItemFontSize), bounds, GetGroupCaptionColor (control), ContentAlignment.MiddleCenter);
            e.Render.Restore ();
        }

        /// <summary>
        /// Gets the color a group caption is drawn in: the text color, toned down towards the
        /// background so the caption reads as a label and not as another command.
        /// </summary>
        protected virtual Color GetGroupCaptionColor (Ribbon control)
        {
            // A `Ribbon::group { color }` rule says exactly what it wants.
            if (Ribbon.DefaultGroupStyle.TryGetForegroundColor () is { } themed)
                return themed;

            var fore = Theme.ForegroundColor;
            var back = control.GetEffectiveBackgroundColor ();

            // 70% text, 30% background.
            return Color.FromArgb (
                255,
                (fore.R * 7 + back.R * 3) / 10,
                (fore.G * 7 + back.G * 3) / 10,
                (fore.B * 7 + back.B * 3) / 10);
        }

        /// <summary>
        /// Gets the size a RibbonItemGroup's caption needs, in device pixels.
        /// </summary>
        public virtual Size GetPreferredGroupCaptionSize (Ribbon control, RibbonItemGroup group)
        {
            if (string.IsNullOrWhiteSpace (group.Text))
                return Size.Empty;

            var font_size = control.LogicalToDeviceUnits (Theme.ItemFontSize);
            var text_size = TextMeasurer.MeasureText (group.Text, Theme.UIFont, font_size);

            return new Size ((int)Math.Ceiling (text_size.Width) + control.LogicalToDeviceUnits (6), (int)Math.Ceiling (text_size.Height));
        }

        /// <summary>
        /// Fills an item's box for the state it is in and returns the part style that state uses, for
        /// its text colour: <c>Ribbon::checked</c> for a checked item and one whose drop-down is open,
        /// <c>Ribbon::item:hover</c> under the pointer, otherwise <c>Ribbon::item</c>.
        /// </summary>
        /// <remarks>Open and checked share a style; only a checked item also gets its outline, so a
        /// latched button can be told from one whose menu happens to be showing.</remarks>
        protected virtual ControlStyle RenderItemBackground (Ribbon control, MenuItem item, PaintEventArgs e)
        {
            var bounds = item.DeviceBounds;
            var item_style = item.Selected || item.Checked ? Ribbon.DefaultCheckedItemStyle
                : item.Hovered && item.Enabled ? Ribbon.DefaultItemHoverStyle
                : Ribbon.DefaultItemStyle;

            e.Render.FillRectangle (bounds, item_style.TryGetBackgroundColor () ?? control.GetEffectiveBackgroundColor ());

            if (item.Checked) {
                var outline = e.LogicalToDeviceUnits (item_style.Border.GetWidth ());

                if (outline > 0)
                    e.Render.DrawRectangle (bounds, item.Enabled ? item_style.Border.GetColor () : Theme.BorderLowColor, outline);
            }

            return item_style;
        }

        /// <summary>
        /// Size of a small ribbon item's image, in logical units.
        /// </summary>
        protected const int SMALL_IMAGE_SIZE = 16;

        /// <summary>
        /// Space at each end of a small ribbon item, and between its image and its label, in logical units.
        /// </summary>
        protected const int SMALL_ITEM_PADDING = 4;

        /// <summary>
        /// Renders a RibbonItemStack: each of its rows of small items.
        /// </summary>
        protected virtual void RenderItemStack (Ribbon control, RibbonTabPage tabPage, RibbonItemGroup group, RibbonItemStack stack, PaintEventArgs e)
        {
            foreach (var row in stack.VisibleRows)
                foreach (var item in row.VisibleItems) {
                    // A hosted control paints itself; there is nothing of the item's own to draw.
                    if (item is ToolStripControlHost)
                        continue;

                    if (item is MenuSeparatorItem msi)
                        RenderMenuSeparatorItem (control, tabPage, group, msi, e);
                    else
                        RenderSmallItem (control, tabPage, group, item, e);
                }
        }

        /// <summary>
        /// Renders a small item -- one in a row of a <see cref="RibbonItemStack"/>: a 16 pixel image
        /// with the label beside it.
        /// </summary>
        protected virtual void RenderSmallItem (Ribbon control, RibbonTabPage tabPage, RibbonItemGroup group, MenuItem item, PaintEventArgs e)
        {
            var canvas = e.Render;
            var bounds = item.DeviceBounds;
            var padding = e.LogicalToDeviceUnits (SMALL_ITEM_PADDING);

            var item_style = RenderItemBackground (control, item, e);

            var font_color = item.Enabled ? item_style.GetForegroundColor () : Theme.ForegroundDisabledColor;
            var shows_arrow = Ribbon.ShowsDropDownArrow (item);
            var arrow_area_width = shows_arrow ? e.LogicalToDeviceUnits (Ribbon.SmallArrowAreaWidth) : 0;
            var left = bounds.Left + padding;

            // The label's box runs on over the padding after it, up to the arrow area or the item's
            // end: GetPreferredSmallItemSize measured it with that padding as room to spare. A box
            // exactly as wide as the measured text wrapped its last word, or clipped its last pixel,
            // whenever the laid-out line came out a fraction wider than the measurement was rounded
            // to -- as it does on the whole-pixel grid of an app with a default font.
            var right = bounds.Right - (shows_arrow ? arrow_area_width : 0);

            if (item.ImageSK != null && Ribbon.ShowsImage (item)) {
                var image_size = e.LogicalToDeviceUnits (SMALL_IMAGE_SIZE);
                var image_bounds = new Rectangle (left, bounds.Top + (bounds.Height - image_size) / 2, image_size, image_size);

                canvas.DrawBitmap (item.ImageSK, image_bounds, !item.Enabled);
                left += image_size + padding;
            }

            if (Ribbon.ShowsText (item) && !string.IsNullOrWhiteSpace (item.Text) && right > left) {
                canvas.Save ();
                canvas.Clip (bounds);
                // One line, as it was measured.
                canvas.DrawText (item.Text, Theme.UIFont, e.LogicalToDeviceUnits (Theme.ItemFontSize), Rectangle.FromLTRB (left, bounds.Top, right, bounds.Bottom), font_color, ContentAlignment.MiddleLeft, maxLines: 1);
                canvas.Restore ();
            }

            if (shows_arrow) {
                var arrow_area = new Rectangle (bounds.Right - arrow_area_width, bounds.Top, arrow_area_width, bounds.Height);

                // The two halves of a split button, marked off while the pointer is on it or it is open.
                if (item is ToolStripSplitButton && (item.Hovered || item.Selected))
                    canvas.DrawLine (arrow_area.Left, bounds.Top, arrow_area.Left, bounds.Bottom - 1, Theme.BorderLowColor);

                ControlPaint.DrawArrowGlyph (e, arrow_area, font_color, ArrowDirection.Down);
            }
        }

        /// <summary>
        /// Gets the preferred size of a small item -- one in a row of a <see cref="RibbonItemStack"/> --
        /// in device pixels.
        /// </summary>
        protected virtual Size GetPreferredSmallItemSize (Ribbon control, MenuItem item, Size proposedSize)
        {
            var padding = control.LogicalToDeviceUnits (SMALL_ITEM_PADDING);
            var has_image = item.ImageSK != null && Ribbon.ShowsImage (item);
            var text = Ribbon.ShowsText (item) ? item.Text ?? string.Empty : string.Empty;
            var has_text = !string.IsNullOrWhiteSpace (text);
            var width = padding;

            if (has_image)
                width += control.LogicalToDeviceUnits (SMALL_IMAGE_SIZE) + padding;

            // On one line, as RenderSmallItem draws it; the padding after it is the room the drawn
            // line may need beyond the measurement, so it is kept even when the arrow area follows.
            if (has_text)
                width += MeasureTextWidth (text, control.LogicalToDeviceUnits (Theme.ItemFontSize)) + padding;

            // The arrow area carries its own room at the right-hand end.
            if (Ribbon.ShowsDropDownArrow (item))
                width += control.LogicalToDeviceUnits (Ribbon.SmallArrowAreaWidth) - (has_text ? 0 : padding);

            // Never narrower than it is tall-ish, so an item with neither image nor label can still be hit.
            return new Size (Math.Max (width, control.LogicalToDeviceUnits (SMALL_IMAGE_SIZE) + padding * 2), 0);
        }

        /// <summary>
        /// Width of the drop-down arrow beside an item's label, in logical units.
        /// </summary>
        protected const int ARROW_SIZE = 10;

        /// <summary>
        /// Renders a MenuItem.
        /// </summary>
        protected virtual void RenderItem (Ribbon control, RibbonTabPage tabPage, RibbonItemGroup group, MenuItem item, PaintEventArgs e)
        {
            var canvas = e.Render;
            var bounds = item.DeviceBounds;
            var padding = e.LogicalToDeviceUnits (item.Padding);

            var item_style = RenderItemBackground (control, item, e);

            var image_area_bounds = new Rectangle (bounds.Left + padding.Left, bounds.Top + padding.Top, bounds.Width - padding.Horizontal, e.LogicalToDeviceUnits (MINIMUM_ITEM_SIZE));
            var final_image_bounds = DrawingExtensions.CenterSquare (image_area_bounds, e.LogicalToDeviceUnits (IMAGE_SIZE));

            if (item.ImageSK != null && Ribbon.ShowsImage (item))
                canvas.DrawBitmap (item.ImageSK, final_image_bounds, !item.Enabled);

            var font_color = item.Enabled ? item_style.GetForegroundColor () : Theme.ForegroundDisabledColor;
            var label_bounds = new Rectangle (bounds.Left, image_area_bounds.Bottom, bounds.Width, bounds.Bottom - image_area_bounds.Bottom);
            var shows_arrow = Ribbon.ShowsDropDownArrow (item);
            var arrow_width = shows_arrow ? e.LogicalToDeviceUnits (ARROW_SIZE) : 0;
            var shows_text = Ribbon.ShowsText (item) && !string.IsNullOrWhiteSpace (item.Text);

            // The two halves of a split button, marked off while the pointer is on it or it is open.
            if (item is ToolStripSplitButton && (item.Hovered || item.Selected))
                canvas.DrawLine (bounds.Left, label_bounds.Top, bounds.Right - 1, label_bounds.Top, Theme.BorderLowColor);

            if (shows_text) {
                var font_size = e.LogicalToDeviceUnits (Theme.ItemFontSize);

                canvas.Save ();
                canvas.Clip (bounds);

                // The arrow follows the label, so the label is centred in what is left beside it.
                // Broken between words into at most two lines, as GetPreferredItemSize measured it.
                var text_bounds = new Rectangle (label_bounds.Left, label_bounds.Top, label_bounds.Width - arrow_width, label_bounds.Height);
                canvas.DrawText (item.Text, Theme.UIFont, font_size, text_bounds, font_color, ContentAlignment.MiddleCenter, maxLines: LARGE_LABEL_MAX_LINES);

                canvas.Restore ();
            }

            if (shows_arrow) {
                // Beside the label, or centred under the picture when there is no label.
                var arrow_area = shows_text
                    ? new Rectangle (label_bounds.Right - arrow_width - e.LogicalToDeviceUnits (2), label_bounds.Top, arrow_width, label_bounds.Height)
                    : label_bounds;

                ControlPaint.DrawArrowGlyph (e, arrow_area, font_color, ArrowDirection.Down);
            }
        }

        /// <summary>
        /// Renders a MenuSeparatorItem.
        /// </summary>
        protected virtual void RenderMenuSeparatorItem (Ribbon control, RibbonTabPage tabPage, RibbonItemGroup group, MenuSeparatorItem item, PaintEventArgs e)
        {
            // Background
            e.Render.FillRectangle (item.DeviceBounds, control.GetEffectiveBackgroundColor ());

            var center = item.DeviceBounds.GetCenter ();
            var thickness = e.LogicalToDeviceUnits (1);
            var padding = e.LogicalToDeviceUnits (item.Padding);

            e.Render.DrawLine (center.X, item.DeviceBounds.Y + padding.Top, center.X, item.DeviceBounds.Bottom - padding.Bottom, item.Enabled ? Theme.ControlHighlightLowColor : Theme.ForegroundDisabledColor, thickness);
        }

        /// <summary>
        /// Gets the preferred size of a MenuItem.
        /// </summary>
        public virtual Size GetPreferredItemSize (Ribbon control, MenuItem item, Size proposedSize)
        {
            if (item is MenuSeparatorItem msi)
                return GetPreferredSeparatorItemSize (control, msi, proposedSize);

            if (Ribbon.IsSmallItem (item))
                return GetPreferredSmallItemSize (control, item, proposedSize);

            var padding = control.LogicalToDeviceUnits (6);
            var text = Ribbon.ShowsText (item) ? item.Text ?? string.Empty : string.Empty;
            var text_size = 0;

            if (!string.IsNullOrWhiteSpace (text)) {
                text_size = MeasureLargeLabelWidth (text, control.LogicalToDeviceUnits (Theme.ItemFontSize));

                // Room for the arrow beside the label of an item that opens a drop-down.
                if (Ribbon.ShowsDropDownArrow (item))
                    text_size += control.LogicalToDeviceUnits (ARROW_SIZE);
            }

            // Never narrower than the picture's column.
            return new Size (Math.Max (text_size + padding, control.LogicalToDeviceUnits (MINIMUM_ITEM_SIZE)), 0);
        }

        // The most lines a large item's label is broken into.
        private const int LARGE_LABEL_MAX_LINES = 2;

        // Where a large item's label may be broken.
        private static readonly char[] word_separators = [' '];

        // The width, in device pixels, a large item's label needs at the given font size: the narrowest
        // that holds it in at most LARGE_LABEL_MAX_LINES lines broken only between words. A single word
        // is never broken, so one wider than the picture widens the item. The label used to be measured
        // against a fixed 40 pixel column, which the text engine filled by breaking any longer word part
        // way through, and the item was then only as wide as that column.
        private static int MeasureLargeLabelWidth (string text, int fontSize)
        {
            var words = text.Split (word_separators, StringSplitOptions.RemoveEmptyEntries);
            var one_line = MeasureTextWidth (text, fontSize);
            var width = one_line;

            // Each place the label could break between two words gives two lines; the narrowest pair
            // decides. Every word sits whole on one of the lines, so no word is wider than the result.
            for (var i = 1; i < words.Length; i++)
                width = Math.Min (width, Math.Max (
                    MeasureTextWidth (string.Join (" ", words, 0, i), fontSize),
                    MeasureTextWidth (string.Join (" ", words, i, words.Length - i), fontSize)));

            // The text engine breaks greedily at the width it is given, and the lines measured on their
            // own can round differently from the same lines laid out together, so make sure it really
            // fits in two lines at this width -- giving way a pixel at a time up to the one-line width.
            var line_height = TextMeasurer.MeasureText ("X", Theme.UIFont, fontSize).Height;

            while (width < one_line && TextMeasurer.MeasureText (text, Theme.UIFont, fontSize, new Size (width, int.MaxValue)).Height > line_height * (LARGE_LABEL_MAX_LINES + 0.5f))
                width++;

            return width;
        }

        // The width of text laid out on a single line, rounded up to whole device pixels.
        private static int MeasureTextWidth (string text, int fontSize)
            => (int)Math.Ceiling (TextMeasurer.MeasureText (text, Theme.UIFont, fontSize, TextMeasurer.MaxSize).Width);

        /// <summary>
        /// Gets the preferred size of a MenuSeparatorItem.
        /// </summary>
        protected virtual Size GetPreferredSeparatorItemSize (Ribbon control, MenuSeparatorItem item, Size proposedSize)
        {
            var padding = control.LogicalToDeviceUnits (6);
            var thickness = control.LogicalToDeviceUnits (1);

            return new Size (thickness + padding, proposedSize.Height);
        }

        /// <summary>
        /// Performs a layout of the tab page's items.
        /// </summary>
        // TODO: This should not be done during the paint process
        protected void LayoutTabPage (RibbonTabPage tabPage) => tabPage.LayoutItems ();
    }
}
