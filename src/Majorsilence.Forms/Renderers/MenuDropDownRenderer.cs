using System.Drawing;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Represents a class that can render a MenuDropDown.
    /// </summary>
    public class MenuDropDownRenderer : Renderer<MenuDropDown>
    {
        // A ported WinForms app (one that chose its font) gets upstream's drop-down metrics, as its menu bar
        // gets upstream's (see MenuUpstreamMetricsTests), in logical pixels (ToolStripDropDownMenu.ScaleConstants):
        // the image margin (24 plus its border pixel), the text's padding either side, the submenu arrow and the
        // space after it, the smallest item (a 16px check in its 2px padding), and a drop-down item's own
        // padding (ToolStripMenuItem's s_defaultDropDownPadding). Its items were sized from their bar padding
        // (14, 3) and a fixed 70px allowance, so each drop-down was taller and wider than upstream's and its text
        // further in. Apps that have not chosen a font keep the theme's metrics.
        // The caption is laid out 25px in but drawn from 24 (the margin without its border pixel), GDI's padding
        // further on.
        private const int UpstreamImageMarginWidth = 25;
        private const int UpstreamCaptionMarginWidth = 24;
        private const int ThemeImageMarginWidth = 28;
        private const int TextPaddingLeft = 8;
        private const int TextPaddingRight = 9;
        private const int ArrowWidth = 10;
        private const int ArrowPaddingRight = 8;
        private const int MinimumItemHeight = 20;
        private static readonly Padding DropDownItemPadding = new Padding (0, 1, 0, 1);

        private static bool UpstreamMetrics => ControlPaint.UsesUpstreamGlyphs;

        // Upstream's selected drop-down item fill under Windows 11 (ProfessionalColorTable.MenuItemSelected), as measured.
        internal static System.Drawing.Color UpstreamSelectionFill => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0xB3, 0xD7, 0xF3), UpstreamPalette.Role.Selection);

        private static int ImageMarginWidth => UpstreamMetrics ? UpstreamImageMarginWidth : ThemeImageMarginWidth;

        // An item's padding on a drop-down: upstream's drop-down default unless the application assigned one.
        private static Padding ItemPadding (MenuItem item)
            => UpstreamMetrics ? item.AssignedPadding ?? DropDownItemPadding : item.Padding;

        // Where an item's caption starts, from the item's left edge, in logical pixels. Upstream draws it with
        // TextRenderer, which insets it by GDI's padding as well.
        private static int TextInset (MenuDropDown control, MenuItem item)
            => UpstreamMetrics
                ? (ShowsImageMargin (control) ? UpstreamCaptionMarginWidth : 0) + TextPaddingLeft + ItemPadding (item).Left
                    + GdiPadding (UpstreamFont (control, item)) / 2
                : ShowsImageMargin (control) ? ThemeImageMarginWidth : 6;

        // The font upstream measures an item with: its own, else its drop-down's chain's, else the strip default,
        // SystemFonts.MenuFont -- a ToolStripDropDown does not take the application's default font, so a context menu in
        // an app that chose Microsoft Sans Serif 12pt is still Segoe UI 9pt. It fell back to the drop-down's Font, the
        // app's 12pt font, and a context menu of three "FileN" items was 112 x 76 where upstream's is 99 x 70.
        private static Majorsilence.Forms.Drawing.Font UpstreamFont (MenuDropDown control, MenuItem item)
            => StripItemFont.ResolveFont (item, control) ?? SystemFonts.MenuFont;

        // The typeface and size an item is measured and drawn in: under upstream's metrics, the font above; otherwise
        // the item's own, its chain's, or the theme's. Drawn in the theme's font while measured in another, a context
        // menu's captions did not fill the width they were given.
        private static (RenderTypeface Typeface, int Size) ItemFont (MenuDropDown control, MenuItem item)
            => UpstreamMetrics ? StripItemFont.Of (UpstreamFont (control, item)) : StripItemFont.Resolve (item, control);

        // The padding TextRenderer measures a string with, in logical pixels, as the menu bar measures its items.
        private static int GdiPadding (Majorsilence.Forms.Drawing.Font font)
            => TextRenderer.HorizontalPadding (font);

        /// <inheritdoc/>
        protected override void Render (MenuDropDown control, PaintEventArgs e)
        {
            // TSM-48: the drop-down's parts go through its ToolStripRenderer too. Only a
            // ToolStripSeparator can be offered to DrawSeparator -- its args require that type, and a
            // MenuSeparatorItem is not one.
            StripRendererBridge.Background (control, e);

            var full = new Rectangle (0, 0, control.ScaledWidth, control.ScaledHeight);

            // Under the upstream look, the professional renderer's near-white drop-down.
            if (MenuUpstreamLook.Applies)
                e.Render.FillRectangle (full, MenuUpstreamLook.DropDownBackground);

            // The icon gutter, offered once for the whole drop-down as upstream does.
            if (ShowsImageMargin (control)) {
                var margin = new Rectangle (0, 0, e.LogicalToDeviceUnits (ImageMarginWidth), control.DeviceClientRectangle.Height);
                StripRendererBridge.ImageMargin (control, margin, e);

                // Upstream's margin is shaded left to right, from near-white to Control.
                if (MenuUpstreamLook.Applies)
                    MenuUpstreamLook.FillGradient (e, new Rectangle (0, 0, margin.Width, full.Height), horizontal: true,
                        MenuUpstreamLook.MarginBegin, MenuUpstreamLook.MarginMiddle, MenuUpstreamLook.MarginEnd);
            }

            foreach (var item in control.Items) {
                if (!item.Visible)
                    continue;

                if (item is MenuSeparatorItem msi)
                    RenderMenuSeparatorItem (control, msi, e);
                else if (item is ToolStripSeparator tss) {
                    StripRendererBridge.Separator (control, tss, vertical: false, e);
                    RenderMenuSeparatorItem (control, tss, e);
                } else
                    RenderItem (control, item, e);
            }

            // BarBreak bars between the columns (W6 mechanisms).
            foreach (var bar in control.ColumnBars) {
                var x = e.LogicalToDeviceUnits (bar);
                e.Render.DrawLine (x, e.LogicalToDeviceUnits (2), x, control.DeviceClientRectangle.Height - e.LogicalToDeviceUnits (2), Theme.BorderMidColor);
            }

            StripRendererBridge.Border (control, e);

            if (MenuUpstreamLook.Applies)
                DrawUpstreamBorder (control, full, e);
        }

        // Upstream's grey line round the drop-down, left open along the top under a menu bar item it hangs from, so the
        // item and its drop-down read as one box.
        private static void DrawUpstreamBorder (MenuDropDown control, Rectangle full, PaintEventArgs e)
        {
            MenuUpstreamLook.Frame (e, full, MenuUpstreamLook.Border);

            if (control.DropDownOwnerItem is { OwnerControl: Menu } opener) {
                var px = e.LogicalToDeviceUnits (1);
                var gap = Math.Min (opener.DeviceBounds.Width, full.Width) - 2 * px;
                e.Render.FillRectangle (new Rectangle (px, 0, gap, px), MenuUpstreamLook.DropDownBackground);
            }
        }

        /// <summary>
        /// Renders a MenuItem.
        /// </summary>
        protected virtual void RenderItem (MenuDropDown control, MenuItem item, PaintEventArgs e)
        {
            // Owner draw (W6 mechanisms): the application paints the whole item, background included.
            if (item.RaiseDrawItem (item.DeviceBounds, e))
                return;

            // Background
            // An item selected from the keyboard is highlighted as a hovered one is, as upstream's: Right into a
            // submenu selects its first item, and that selection was drawn as nothing at all.
            var highlighted = item.Hovered || item.Selected || item.IsDropDownOpened;
            var item_style = highlighted ? MenuDropDown.DefaultItemHoverStyle : MenuDropDown.DefaultItemStyle;
            var background_color = item_style.GetBackgroundColor ();

            if (!StripRendererBridge.ItemBackground (control, item, e) && MenuUpstreamLook.Applies) {
                // Upstream's selected item: the selection blue inside the accent, 2px in from the left and 3px from the
                // right (ToolStripProfessionalRenderer.OnRenderMenuItemBackground); the drop-down shows through the rest.
                if (highlighted && item.Enabled) {
                    var cell = item.DeviceBounds;
                    var left = e.LogicalToDeviceUnits (2);
                    MenuUpstreamLook.Selection (e, new Rectangle (cell.Left + left, cell.Top, cell.Width - e.LogicalToDeviceUnits (3), cell.Height));
                }
            } else if (!StripRendererBridge.ItemBackground (control, item, e)) {
                e.Render.FillRectangle (item.DeviceBounds, background_color.ToPaintColor ());

                // Under the upstream look, upstream's professional renderer's selection: Highlight at about a third
                // over the menu's white, inside a Highlight line, where the theme's grey stood.
                if (highlighted && UpstreamMetrics && item.Enabled) {
                    var cell = item.DeviceBounds;
                    e.Render.FillRectangle (cell, UpstreamSelectionFill);
                    e.Render.DrawRectangle (Rectangle.FromLTRB (cell.Left, cell.Top, cell.Right - 1, cell.Bottom - 1), SystemColors.Highlight.ToPaintColor ());
                }
            }

            // A check mark goes in the image gutter, which is the 28px inset the text starts after.
            // Nothing drew one before, so a checked menu item was indistinguishable from an unchecked
            // one -- the user could not see the mode they were in (TSM-06). An item with both a check
            // and an image gets the check: that is the state, where the image is decoration.
            if (item.Checked) {
                var glyph = e.LogicalToDeviceUnits (12);
                var centred = DrawingExtensions.CenterSquare (item.DeviceBounds, glyph);
                var glyph_rect = new Rectangle (item.DeviceBounds.Left + e.LogicalToDeviceUnits (8), centred.Top, glyph, glyph);

                // ControlPaint.DrawMenuGlyph is one of the Graphics-based WinForms-compat stubs and
                // paints nothing; the check box and radio painters are the real ones this framework
                // draws every other check with. Upstream's menu tick has no box around it, which is a
                // cosmetic difference from what a Win32 menu draws and the same glyph the rest of this
                // toolkit uses for the same meaning.
                // An indeterminate ToolStripMenuItem draws as one (TSM-24). RadioCheck is MenuItem's, so
                // the legacy MenuItem gets its bullet too; this tested for ToolStripMenuItem, which
                // inherits the property and is not the type that declares it (TSM-32).
                var state = item is ToolStripMenuItem tri ? tri.CheckState : CheckState.Checked;

                if (StripRendererBridge.Check (control, item, glyph_rect, e)) {
                    // the renderer drew the check itself
                } else if (item.RadioCheck)
                    ControlPaint.DrawRadioButton (e, glyph_rect.Location, state, !item.Enabled);
                else
                    ControlPaint.DrawCheckBox (e, glyph_rect, state, !item.Enabled);
            } else if (item.ImageSK != null) {
                var image_size = e.LogicalToDeviceUnits (16);
                var image_bounds = DrawingExtensions.CenterSquare (item.DeviceBounds, image_size);
                var image_rect = new Rectangle (item.DeviceBounds.Left + e.LogicalToDeviceUnits (6), image_bounds.Top, image_size, image_size);

                if (!StripRendererBridge.Image (control, item, image_rect, e))
                    e.Render.DrawBitmap (item.ImageSK, image_rect, !item.Enabled);
            }

            // Text
            var font_color = item.Enabled ? item_style.GetForegroundColor ()
                : MenuUpstreamLook.Applies ? MenuUpstreamLook.DisabledText : Theme.ForegroundDisabledColor;
            var (item_typeface, item_font_size) = ItemFont (control, item);
            var font_size = e.LogicalToDeviceUnits (item_font_size);
            var bounds = item.DeviceBounds;

            // ShowImageMargin collapses the gutter the icons sit in, which is what a text-only context
            // menu asks for. Both declarations of it -- ContextMenuStrip's and
            // ToolStripDropDownMenu's -- were stored and read by nothing, so every drop-down carried
            // 28 units of empty space (TSM-45). This was wired once before and reverted: the indent is
            // device and the box it was measured against was logical, so at scaling 2 the caption
            // landed past the item's right edge whatever the property said. TSM-41 is what made it
            // expressible.
            bounds.X += e.LogicalToDeviceUnits (TextInset (control, item));
            if (StripRendererBridge.Text (control, item, item.Text, bounds, font_color, e) is { } tp) {
                bounds = tp.rect;
                font_color = tp.colour;
                e.Render.DrawMnemonicText (tp.text, item_typeface, font_size, bounds, font_color, ContentAlignment.MiddleLeft, maxLines: null, ellipsis: false, underline: control.ShowKeyboardCues);
            }

            // Shortcut text, right-aligned in the gutter the submenu arrow also uses. Drawn only when
            // the item has no submenu, as upstream does -- an item cannot both open a menu and carry
            // an accelerator, and drawing both would overlap them.
            if (item is ToolStripMenuItem menu_item && !item.HasItems) {
                var shortcut = menu_item.ShortcutDisplayText;

                if (!string.IsNullOrEmpty (shortcut)) {
                    var shortcut_bounds = item.DeviceBounds;
                    shortcut_bounds.Width -= e.LogicalToDeviceUnits (12);

                    // Same colour as the caption, so a disabled item's shortcut greys out with it.
                    e.Render.DrawText (shortcut, item_typeface, font_size, shortcut_bounds, font_color,
                        ContentAlignment.MiddleRight, maxLines: 1);
                }
            }

            // Dropdown Arrow
            if (item.HasItems) {
                var arrow_bounds = DrawingExtensions.CenterSquare (item.DeviceBounds, 16);
                var arrow_area = new Rectangle (item.DeviceBounds.Right - e.LogicalToDeviceUnits (16) - 4, arrow_bounds.Top, 16, 16);

                if (StripRendererBridge.Arrow (control, item, arrow_area, font_color, ArrowDirection.Right, e) is { } ap)
                    ControlPaint.DrawArrowGlyph (e, ap.rect, ap.colour, ap.direction);
            }
        }

        /// <summary>
        /// Renders a ToolStripSeparator as a visual divider.
        /// </summary>
        protected virtual void RenderMenuSeparatorItem (MenuDropDown control, ToolStripSeparator item, PaintEventArgs e)
        {
            if (MenuUpstreamLook.Applies) {
                DrawUpstreamSeparator (control, item, e);
                return;
            }

            e.Render.FillRectangle (item.DeviceBounds, Theme.ControlLowColor);

            var center = item.DeviceBounds.GetCenter ();
            var thickness = e.LogicalToDeviceUnits (1);
            var padding = e.LogicalToDeviceUnits (item.Padding);

            e.Render.DrawLine (item.DeviceBounds.X + padding.Top, center.Y, item.DeviceBounds.Right - padding.Right, center.Y, Theme.ControlHighlightLowColor, thickness);
        }

        /// <summary>
        /// Renders a MenuSeparatorItem.
        /// </summary>
        protected virtual void RenderMenuSeparatorItem (MenuDropDown control, MenuSeparatorItem item, PaintEventArgs e)
        {
            if (MenuUpstreamLook.Applies) {
                DrawUpstreamSeparator (control, item, e);
                return;
            }

            // Background
            e.Render.FillRectangle (item.DeviceBounds, Theme.ControlLowColor);

            var center = item.DeviceBounds.GetCenter ();
            var thickness = e.LogicalToDeviceUnits (1);
            var padding = e.LogicalToDeviceUnits (item.Padding);

            e.Render.DrawLine (item.DeviceBounds.X + padding.Top, center.Y, item.DeviceBounds.Right - padding.Right, center.Y, item.Enabled ? Theme.ControlHighlightLowColor : Theme.ForegroundDisabledColor, thickness);
        }

        private const int UpstreamSeparatorHeight = 6;

        // Upstream's separator: one grey line across its middle, from where the captions start to 3px short of the
        // drop-down's right edge, over the drop-down (the image margin shows through to its left).
        private static void DrawUpstreamSeparator (MenuDropDown control, MenuItem item, PaintEventArgs e)
        {
            var bounds = item.DeviceBounds;
            var start = ShowsImageMargin (control) ? e.LogicalToDeviceUnits (ImageMarginWidth + TextPaddingLeft) : e.LogicalToDeviceUnits (TextPaddingLeft);
            var end = control.ScaledWidth - e.LogicalToDeviceUnits (2);
            var y = bounds.Top + bounds.Height / 2;

            e.Render.FillRectangle (new Rectangle (start, y, end - start, e.LogicalToDeviceUnits (1)), MenuUpstreamLook.Separator);
        }

        /// <summary>
        /// Gets the preferred size of a MenuItem.
        /// </summary>
        public virtual Size GetPreferredItemSize (MenuDropDown control, MenuItem item, Size proposedSize)
        {
            if (item is MenuSeparatorItem msi)
                return GetPreferredSeparatorItemSize (control, msi, proposedSize);

            if (item is ToolStripSeparator tss)
                return GetPreferredSeparatorItemSize (control, tss, proposedSize);

            var padding = control.LogicalToDeviceUnits (ItemPadding (item));
            var (item_typeface, item_font_size) = ItemFont (control, item);
            var font_size = control.LogicalToDeviceUnits (item_font_size);
            var text_size = TextMeasurer.MeasureText (Mnemonics.Strip (item.Text), item_typeface, font_size);
            var text_width = (int)Math.Round (text_size.Width, 0, MidpointRounding.AwayFromZero);
            var text_height = (int)Math.Round (text_size.Height, 0, MidpointRounding.AwayFromZero);

            if (!UpstreamMetrics) {
                // The fixed 70 covers the image gutter and a short shortcut. A long one needs its own room, or it
                // is drawn over the caption: where the caption starts, the caption, a gap, the shortcut, and the
                // margin it is right-aligned inside.
                var width = text_width + control.LogicalToDeviceUnits (70);

                if (item is ToolStripMenuItem { ShowShortcutKeys: true, HasItems: false } entry && entry.ShortcutDisplayText is { Length: > 0 } keys) {
                    var keys_width = (int)Math.Ceiling (TextMeasurer.MeasureText (keys, item_typeface, font_size).Width);
                    width = Math.Max (width, control.LogicalToDeviceUnits (TextInset (control, item) + 16 + 12) + text_width + keys_width);
                }

                return new Size (width + padding.Horizontal, text_height + control.LogicalToDeviceUnits (8));
            }

            // Upstream measures with TextRenderer: GDI's line height, which is not the outline's (Microsoft Sans
            // Serif 12pt is 20px where Skia's is 18), and GDI's padding either side of the text.
            var font = UpstreamFont (control, item);
            var gdi_padding = control.LogicalToDeviceUnits (GdiPadding (font));
            text_width += gdi_padding;
            text_height = control.LogicalToDeviceUnits (TextLineHeight.Of (font));

            // While ShowShortcutKeys is on, as it is by default, upstream adds a tab and the shortcut after the
            // caption -- the tab whether or not the item has a shortcut, each measured with its own padding. TextRenderer
            // measures a tab as no width at all, in every font (measured: "	" is GDI's padding wide, 7px in Segoe UI 9pt,
            // 9 in Microsoft Sans Serif 12pt); GDI's own extent for it, 8px for Segoe UI here, made every context menu
            // that much wider than upstream's.
            if (item is ToolStripMenuItem { ShowShortcutKeys: true } menu_item) {
                text_width += gdi_padding;

                if (menu_item.ShortcutDisplayText is { Length: > 0 } shortcut)
                    text_width += (int)Math.Round (TextMeasurer.MeasureText (shortcut, item_typeface, font_size).Width, 0, MidpointRounding.AwayFromZero) + gdi_padding;
            }

            // Upstream: the image margin, the text in its padding, then room for the submenu arrow -- kept on
            // every item, so the column lines up whether or not an item has a submenu.
            var margin = ShowsImageMargin (control) ? ImageMarginWidth : 0;
            var chrome = control.LogicalToDeviceUnits (margin + TextPaddingLeft + TextPaddingRight + ArrowWidth + ArrowPaddingRight);
            var height = Math.Max (text_height + control.LogicalToDeviceUnits (2), control.LogicalToDeviceUnits (MinimumItemHeight));

            return new Size (text_width + chrome + padding.Horizontal, height + padding.Vertical);
        }

        /// <summary>
        /// Gets the preferred size of a ToolStripSeparator.
        /// </summary>
        protected virtual Size GetPreferredSeparatorItemSize (MenuDropDown control, ToolStripSeparator item, Size proposedSize)
        {
            // Upstream's separator on a drop-down is 6px tall (ToolStripSeparator's DefaultSize), its line across the middle.
            if (UpstreamMetrics)
                return new Size (item.DeviceBounds.Width, control.LogicalToDeviceUnits (UpstreamSeparatorHeight));

            var padding = control.LogicalToDeviceUnits (item.Padding.Vertical);
            var thickness = control.LogicalToDeviceUnits (1);

            return new Size (item.DeviceBounds.Width, thickness + padding);
        }

        /// <summary>
        /// Gets the preferred size of a MenuSeparatorItem.
        /// </summary>
        protected virtual Size GetPreferredSeparatorItemSize (MenuDropDown control, MenuSeparatorItem item, Size proposedSize)
        {
            if (UpstreamMetrics)
                return new Size (item.DeviceBounds.Width, control.LogicalToDeviceUnits (UpstreamSeparatorHeight));

            var padding = control.LogicalToDeviceUnits (item.Padding.Vertical);
            var thickness = control.LogicalToDeviceUnits (1);

            return new Size (item.DeviceBounds.Width, thickness + padding);
        }

        /// <summary>
        /// Whether this drop-down reserves the image gutter.
        /// </summary>
        /// <remarks>
        /// Declared separately on <see cref="ContextMenuStrip"/> and
        /// <see cref="ToolStripDropDownMenu"/> -- two properties for one piece of state, so both are
        /// read here and either one turning it off collapses the gutter. Anything else (a plain
        /// <see cref="MenuDropDown"/>, a submenu) keeps it, as it always has.
        /// </remarks>
        // Either margin keeps the gutter: with the image margin off and the check margin on, upstream
        // still reserves the column for check marks (W6.2 sweep).
        internal static bool ShowsImageMargin (MenuDropDown control)
            => control switch {
                ContextMenuStrip menu => menu.ShowImageMargin || menu.ShowCheckMargin,
                ToolStripDropDownMenu drop => drop.ShowImageMargin || drop.ShowCheckMargin,
                _ => true
            };
    }
}
