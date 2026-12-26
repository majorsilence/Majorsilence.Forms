using System.Drawing;
using Majorsilence.Forms.Layout;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Represents a class that can render a ToolBar.
    /// </summary>
    public class ToolBarRenderer : Renderer<ToolBar>
    {
        /// <inheritdoc/>
        protected override void Render (ToolBar control, PaintEventArgs e)
        {
            // TSM-48: every part goes through the strip's ToolStripRenderer first. See
            // StripRendererBridge for the contract.
            StripRendererBridge.Background (control, e);

            // The legacy bar's Divider: a rule along the top edge (W6 mechanisms).
            if (control.LegacyChrome && control.Divider) {
                var client = control.DeviceClientRectangle;
                e.Render.DrawLine (client.Left, client.Top, client.Right, client.Top, Theme.BorderLowColor, Math.Max (1, e.LogicalToDeviceUnits (1)));
            }

            RenderGrip (control, e);

            foreach (var item in control.Items) {
                // See ToolBar.LayoutItems: a hidden item has no box, so painting it drew it at
                // whatever bounds it last had (TSM-04).
                if (!item.Visible)
                    continue;

                if (item is MenuSeparatorItem msi)
                    RenderMenuSeparatorItem (control, msi, e);
                else if (item is ToolStripSeparator tss) {
                    // A ToolStripSeparator went through RenderItem as a blank 6px button: no line,
                    // and it lit up under the pointer (TSM-23). Offered to the strip's renderer as the
                    // drop-down renderer already does, then drawn as the bar's vertical rule.
                    StripRendererBridge.Separator (control, tss, vertical: true, e);
                    RenderMenuSeparatorItem (control, tss, e);
                } else
                    RenderItem (control, item, e);
            }

            StripRendererBridge.Border (control, e);
        }

        /// <summary>
        /// Renders the strip's drag grip into the band <see cref="ToolBar.GripBandWidth"/> reserved.
        /// </summary>
        /// <remarks>
        /// Drawn as the dotted vertical rule a toolbar grip conventionally is. The band's width comes
        /// from the control, not from a constant here, so the space layout kept free and the space
        /// painted are the same number (TSM-43).
        /// </remarks>
        protected virtual void RenderGrip (ToolBar control, PaintEventArgs e)
        {
            var band = control.GripBandWidth;

            if (band <= 0)
                return;

            // A vertical ToolStrip's grip runs along the top rather than down the left (W6 mechanisms).
            if (control is ToolStrip { Orientation: Orientation.Vertical } vertical_strip) {
                var top_bounds = control.GripBandBounds;
                var margin_v = vertical_strip.GripMargin;

                StripRendererBridge.Grip (control, control.LogicalToDeviceUnits (new Rectangle (top_bounds.Left, top_bounds.Top, top_bounds.Width, band)), e);

                var y_dot = e.LogicalToDeviceUnits (top_bounds.Top + margin_v.Top + ToolBar.GripRuleWidth / 2);
                var left = e.LogicalToDeviceUnits (top_bounds.Left + margin_v.Left + 2);
                var right = e.LogicalToDeviceUnits (top_bounds.Right - margin_v.Right - 2);
                var step_h = Math.Max (2, e.LogicalToDeviceUnits (3));
                var dot_h = Math.Max (1, e.LogicalToDeviceUnits (1));

                for (var x_dot = left; x_dot < right; x_dot += step_h)
                    e.Render.FillRectangle (new Rectangle (x_dot, y_dot, dot_h, dot_h), Theme.BorderMidColor);

                return;
            }

            StripRendererBridge.Grip (control, control.LogicalToDeviceUnits (new Rectangle (control.GripBandBounds.Left, control.GripBandBounds.Top, band, control.GripBandBounds.Height)), e);

            // Under the upstream look, the professional renderer's grip: a column of white 2x2 squares each overlaid a pixel up
            // and left by a ControlText one. The theme's dotted rule stood in for it.
            if (control is ToolStrip { IsUpstreamPlainStrip: true } upstream_strip) {
                ToolStripUpstreamLook.Grip (e.Render, upstream_strip, upstream_strip.LogicalToDeviceUnits (upstream_strip.GripRectangle));
                return;
            }

            // DEVICE throughout, like the rest of this canvas. GripBandBounds is logical because
            // LayoutItems measures against it, so it is converted here -- the one place that needs the
            // other space. (This block was written in logical units when TSM-41 was believed to say
            // the canvas was logical; it agreed with the items only because they were wrong the same
            // way.)
            var margin = control is ToolStrip strip ? strip.GripMargin : new Padding (2);
            var bounds = control.GripBandBounds;
            var x = e.LogicalToDeviceUnits (bounds.Left + margin.Left + ToolBar.GripRuleWidth / 2);
            var top = e.LogicalToDeviceUnits (bounds.Top + margin.Top + 2);
            var bottom = e.LogicalToDeviceUnits (bounds.Bottom - margin.Bottom - 2);
            var step = Math.Max (2, e.LogicalToDeviceUnits (3));
            var dot = Math.Max (1, e.LogicalToDeviceUnits (1));

            for (var y = top; y < bottom; y += step)
                e.Render.FillRectangle (new Rectangle (x, y, dot, dot), Theme.BorderMidColor);
        }

        /// <summary>
        /// Renders a MenuItem.
        /// </summary>
        protected virtual void RenderItem (ToolBar control, MenuItem item, PaintEventArgs e)
        {
            // An item hosting a real control draws nothing of its own: the control is a child of the strip
            // and paints itself over this rectangle. Painting the item's own background and text as well
            // shows through any hosted control with a transparent background.
            if (item is ToolStripControlHost)
                return;

            // Background. A checked ToolStripButton draws with the pressed background, which is the
            // only way the user can see which mode a toggle button is in (TSM-06); hover still wins so
            // the item reacts under the pointer.
            var item_style = item.Hovered || item.IsDropDownOpened || item.Checked ? ToolBar.DefaultItemHoverStyle : ToolBar.DefaultItemStyle;
            var background_color = item_style.TryGetBackgroundColor () ?? control.GetEffectiveBackgroundColor ();

            // A partially pushed legacy button (PartialPush: an indeterminate toggle) shows a lighter
            // pressed state than a pushed one (W6 mechanisms).
            var legacy = control.ButtonFor (item);

            if (legacy is { PartialPush: true } && !item.Checked && !item.Hovered)
                background_color = Theme.ControlMidColor;
            // Under the upstream look an idle item on a plain strip has no background of its own, as upstream's professional
            // renderer leaves it: the strip's shading shows through. A flat fill hid the toolbar's gradient behind every button.
            var shows_strip = control is ToolStrip { IsUpstreamPlainStrip: true } && !item.Hovered && !item.IsDropDownOpened && !item.Checked
                && legacy is not { PartialPush: true } && item is not ToolStripItem { BackColor.IsEmpty: false };

            // The renderer sees the item first; Handled means it painted the background itself.
            if (!StripRendererBridge.ItemBackground (control, item, e) && !shows_strip)
                e.Render.FillRectangle (item.DeviceBounds, background_color);

            // ToolBarAppearance.Normal: each button carries a raised 3D border; Flat carries none.
            if (legacy is not null && control.LegacyChrome && control.Appearance == ToolBarAppearance.Normal)
                RenderRaisedBorder (item.DeviceBounds, e, sunken: item.Checked || legacy.PartialPush);

            // A ToolStripLabel with IsLink draws as a hyperlink: the link colours and the underline
            // were all stored and read by nothing, so `new ToolStripLabel { IsLink = true }` was
            // indistinguishable from a plain caption (TSM-42). Disabled still wins -- a link you
            // cannot click should not be advertising itself.
            var link = item.Enabled ? item as ToolStripLabel : null;
            var is_link = link is { IsLink: true };

            // An explicit ForeColor -- the item's own, else the strip's -- wins over the built-in item
            // style. Both were stored and documented as read by the strip renderers, but nothing read
            // them unless a ToolStripRenderer was installed, so a strip themed dark (BackColor dark,
            // ForeColor light) drew its item text in the default near-black on the dark background.
            var explicit_color = item is ToolStripItem { ForeColor.IsEmpty: false } colored ? colored.ForeColor.ToPaintColor ()
                : control.Style.ForegroundPaintColor;
            var font_color = !item.Enabled ? Theme.ForegroundDisabledColor
                : is_link ? LinkColour (link!)
                : explicit_color ?? item_style.GetForegroundColor ();
            var (item_typeface, item_font_size) = ItemFont (control, item);
            var font_size = e.LogicalToDeviceUnits (item_font_size);

            // ToolStripItem carries the image/text placement knobs; a plain MenuItem keeps the
            // historical image-left/text-right arrangement.
            var strip_item = item as ToolStripItem;
            var relation = strip_item?.TextImageRelation ?? TextImageRelation.ImageBeforeText;
            var text_align = strip_item?.TextAlign ?? ContentAlignment.MiddleLeft;

            // A WinForms toolbar item is measured to its content plus its Padding (see
            // ToolStripItem.DefaultPadding), so it has to be painted inside that same padding: the
            // fixed 8px inset of a native toolbar item would leave a 24px icon button 8px for its icon.
            var compat = strip_item is { IsOnPlainToolStrip: true };
            var pad_left = e.LogicalToDeviceUnits (compat ? item.Padding.Left : 8);
            var pad_right = e.LogicalToDeviceUnits (compat ? item.Padding.Right : 8);

            // Content box: inside the horizontal padding, less the dropdown arrow's gutter so text
            // never runs underneath the glyph.
            var arrow_gutter = item.HasItems && ShowsDropDownArrow (item) ? DropDownArrowGutter (e.LogicalToDeviceUnits (16)) : 0;
            var content = new Rectangle (
                item.DeviceBounds.Left + pad_left,
                item.DeviceBounds.Top,
                Math.Max (0, item.DeviceBounds.Width - pad_left - pad_right - arrow_gutter),
                item.DeviceBounds.Height);

            // DisplayStyle (TSM-07): the designer writes Image on nearly every icon button while its
            // Text keeps the caption, so drawing both tripled the width of a migrated toolbar.
            var image = strip_item is { DisplaysImage: false } ? null : item.ImageSK;
            var text = strip_item is { DisplaysText: false } ? string.Empty : item.Text;
            var image_size = Size.Empty;

            // ImageTransparentColor (W6 mechanisms): the keyed colour is drawn transparent.
            if (image != null && strip_item is { ImageTransparentColor: { IsEmpty: false } key })
                image = ColorKeyedBitmaps.Apply (image, key.ToPaintColor ());

            var image_align = strip_item?.ImageAlign ?? ContentAlignment.MiddleCenter;

            if (image != null) {
                // ImageScaling.None means "draw it at its own size" -- the whole point of assigning a
                // large glyph to a large button. Anything else gets the standard strip icon box.
                // ToolStrip.ImageScalingSize is the box a scaled item image is drawn in. It was
                // stored and read by nothing, so every icon was drawn at a hard-coded 20 and a strip
                // that asked for 24px or 32px icons got 20px ones (TSM-44). Upstream's default is
                // 16x16, which is what the property already declares.
                var box = (control as ToolStrip)?.ImageScalingSize ?? new Size (20, 20);

                image_size = strip_item?.ImageScaling == ToolStripItemImageScaling.None
                    ? e.LogicalToDeviceUnits (new Size (image.Width, image.Height))
                    : new Size (e.LogicalToDeviceUnits (box.Width), e.LogicalToDeviceUnits (box.Height));

                // Never overflow the content box, however big the source bitmap is.
                image_size.Width = Math.Min (image_size.Width, content.Width);
                image_size.Height = Math.Min (image_size.Height, content.Height);
            }

            var text_size = Size.Empty;

            // TextDirection (W6 mechanisms): vertical text occupies its measured height across and its
            // width down, and is drawn rotated below.
            var direction = control is ToolStrip directed ? directed.TextDirectionFor (item) : ToolStripTextDirection.Horizontal;
            var vertical_text = direction is ToolStripTextDirection.Vertical90 or ToolStripTextDirection.Vertical270;

            if (!string.IsNullOrEmpty (text)) {
                var measured = TextMeasurer.MeasureText (text, item_typeface, font_size);
                text_size = vertical_text
                    ? new Size ((int) Math.Ceiling (measured.Height), (int) Math.Ceiling (measured.Width))
                    : new Size ((int) Math.Ceiling (measured.Width), (int) Math.Ceiling (measured.Height));
            }

            var image_rect = Rectangle.Empty;
            var text_rect = content;
            var gap = image_size.IsEmpty || text_size.IsEmpty ? 0 : e.LogicalToDeviceUnits (4);

            switch (relation) {
                case TextImageRelation.ImageAboveText or TextImageRelation.TextAboveImage when strip_item is not null && legacy is null && !image_size.IsEmpty && !text_size.IsEmpty: {
                    // Upstream lays a strip item's stacked image and text out as a button's
                    // (ButtonBaseAdapter.LayoutOptions.LayoutTextAndImage) in the item less its 2px
                    // border: the two halves are split and stretched to the field's edges, each is
                    // aligned in its own half, and then the text is pulled up against the image.
                    // Centring the pair as one put a 24px icon over a 12pt caption 6px lower in an
                    // 80px button, and the caption below the 62px a toolbar showed of it.
                    var border = 2;
                    var field = new Rectangle (content.Left, item.DeviceBounds.Top + border,
                        content.Width, Math.Max (0, item.DeviceBounds.Height - 2 * border));
                    var (image_bounds, text_bounds) = StackedLayout (field, image_size, text_size,
                        TextImageLayoutEngine.RtlTranslate (control, image_align),
                        TextImageLayoutEngine.RtlTranslate (control, text_align), relation);

                    image_rect = image_bounds;
                    text_rect = new Rectangle (content.Left, text_bounds.Top, content.Width, text_bounds.Height);
                    break;
                }

                case TextImageRelation.ImageAboveText:
                case TextImageRelation.TextAboveImage: {
                    // Stack them and centre the pair vertically; each half centres horizontally.
                    var stack = image_size.Height + gap + text_size.Height;
                    var top = content.Top + Math.Max (0, (content.Height - stack) / 2);
                    var image_top = relation == TextImageRelation.ImageAboveText ? top : top + text_size.Height + gap;
                    var text_top = relation == TextImageRelation.ImageAboveText ? top + image_size.Height + gap : top;

                    if (!image_size.IsEmpty)
                        image_rect = new Rectangle (
                            content.Left + Math.Max (0, (content.Width - image_size.Width) / 2),
                            image_top, image_size.Width, image_size.Height);

                    text_rect = new Rectangle (content.Left, text_top, content.Width, Math.Max (0, text_size.Height));
                    break;
                }

                case TextImageRelation.TextBeforeImage: {
                    if (!image_size.IsEmpty)
                        image_rect = new Rectangle (
                            content.Right - image_size.Width,
                            AlignedTop (content, image_size.Height, image_align),
                            image_size.Width, image_size.Height);

                    text_rect = new Rectangle (content.Left, content.Top,
                        Math.Max (0, content.Width - image_size.Width - gap), content.Height);
                    break;
                }

                case TextImageRelation.Overlay: {
                    // ImageAlign places the image on both axes here (W6 mechanisms).
                    if (!image_size.IsEmpty)
                        image_rect = new Rectangle (
                            AlignedLeft (content, image_size.Width, image_align),
                            AlignedTop (content, image_size.Height, image_align),
                            image_size.Width, image_size.Height);
                    break;
                }

                default: {
                    // ImageBeforeText: image against the leading edge, text to its right.
                    if (!image_size.IsEmpty)
                        image_rect = new Rectangle (
                            content.Left,
                            AlignedTop (content, image_size.Height, image_align),
                            image_size.Width, image_size.Height);

                    // A compat item's width holds exactly its text, so the native lead-in would clip it.
                    var offset = image_size.IsEmpty ? (compat ? 0 : e.LogicalToDeviceUnits (4)) : image_size.Width + gap;
                    text_rect = new Rectangle (content.Left + offset, content.Top,
                        Math.Max (0, content.Width - offset), content.Height);
                    break;
                }
            }

            if (image is not null && !image_rect.IsEmpty && !StripRendererBridge.Image (control, item, image_rect, e)) {
                // RightToLeftAutoMirrorImage (W6 mechanisms): flipped about the image's own centre.
                var mirror = strip_item is { RightToLeftAutoMirrorImage: true } && control.RightToLeft == RightToLeft.Yes;

                if (mirror) {
                    e.Render.Save ();
                    e.Render.Scale (-1, 1, image_rect.Left + image_rect.Width / 2f, 0);
                }

                e.Render.DrawBitmap (image, image_rect, !item.Enabled);

                if (mirror)
                    e.Render.Restore ();
            }

            // The renderer may recolour, move or take over the text. Null back means it took over.
            var text_parts = string.IsNullOrEmpty (text) ? null
                : StripRendererBridge.TextDirected (control, item, text, text_rect, font_color, direction, e);

            if (text_parts is { } tp) {
                text_rect = tp.rect;
                font_color = tp.colour;

                if (tp.direction is ToolStripTextDirection.Vertical90 or ToolStripTextDirection.Vertical270) {
                    // Rotated about the text box's centre: 90 reads top to bottom, 270 bottom to top.
                    var centre_x = text_rect.Left + text_rect.Width / 2f;
                    var centre_y = text_rect.Top + text_rect.Height / 2f;
                    var rotated = new Rectangle (-text_rect.Height / 2, -text_rect.Width / 2, text_rect.Height, text_rect.Width);

                    e.Render.Save ();
                    e.Render.Translate (centre_x, centre_y);
                    e.Render.RotateDegrees (tp.direction == ToolStripTextDirection.Vertical90 ? 90 : 270);
                    e.Render.DrawText (tp.text, item_typeface, font_size, rotated, font_color, ContentAlignment.MiddleCenter);
                    e.Render.Restore ();
                } else
                    e.Render.DrawText (tp.text, item_typeface, font_size, text_rect, font_color, text_align);

                // Drawn as a line under the text rather than as a font style, matching
                // LinkLabelRenderer -- the two link surfaces should not underline differently.
                if (is_link && LinkRendering.ShouldUnderline (link!.LinkBehavior, item.Hovered) && !text_size.IsEmpty) {
                    var run = LinkRendering.UnderlineRun (text_rect, text_size, text_align);
                    var thickness = Math.Max (1, e.LogicalToDeviceUnits (1));
                    var y = Math.Min (text_rect.Bottom, run.Y) - thickness;

                    e.Render.DrawLine (run.X, y, run.X + run.Width, y, font_color, thickness);
                }
            }

            // Dropdown Arrow. ToolStripDropDownButton.ShowDropDownArrow turns it off -- a toolbar
            // button that opens a menu but is drawn as a plain button, which is how icon-only
            // "more actions" buttons are usually styled. It was stored and read by nothing, so the
            // arrow was drawn whenever the item had a submenu whatever the property said.
            // A legacy DropDownButton draws its arrow when the bar's DropDownArrows says so (W6).
            var legacy_arrow = legacy is { Style: ToolBarButtonStyle.DropDownButton } && control.DropDownArrows;

            if ((item.HasItems && ShowsDropDownArrow (item)) || legacy_arrow) {
                var arrow_bounds = DrawingExtensions.CenterSquare (item.DeviceBounds, 16);
                var arrow_area = new Rectangle (item.DeviceBounds.Right - e.LogicalToDeviceUnits (16) - 4, arrow_bounds.Top, 16, 16);

                if (StripRendererBridge.Arrow (control, item, arrow_area, font_color, ArrowDirection.Down, e) is { } ap)
                    ControlPaint.DrawArrowGlyph (e, ap.rect, ap.colour, ap.direction);
            }
        }

        // Upstream's LayoutTextAndImage for a vertical TextImageRelation, with its ToolStripItem
        // options: no inset, no margin between the halves.
        internal static (Rectangle image, Rectangle text) StackedLayout (Rectangle field, Size image_size, Size text_size,
            ContentAlignment image_align, ContentAlignment text_align, TextImageRelation relation)
        {
            text_size = new Size (Math.Min (text_size.Width, field.Width),
                Math.Min (text_size.Height, Math.Max (0, field.Height - image_size.Height)));

            var max_combined = field;
            var combined_size = LayoutUtils.AddAlignedRegion (text_size, image_size, relation);
            max_combined.Size = LayoutUtils.UnionSizes (max_combined.Size, combined_size);
            var combined = LayoutUtils.Align (combined_size, max_combined, ContentAlignment.MiddleCenter);

            var image_edge = (TextImageLayoutEngine.ImageAlignToRelation (image_align) & relation) != 0;
            var text_edge = (TextImageLayoutEngine.TextAlignToRelation (text_align) & relation) != 0;
            Rectangle image_bounds, text_bounds;

            if (image_edge) {
                LayoutUtils.SplitRegion (max_combined, image_size, (AnchorStyles) relation, 0, out image_bounds, out text_bounds);
            } else if (text_edge) {
                LayoutUtils.SplitRegion (max_combined, text_size, (AnchorStyles) LayoutUtils.GetOppositeTextImageRelation (relation), 0, out text_bounds, out image_bounds);
            } else {
                LayoutUtils.SplitRegion (combined, image_size, (AnchorStyles) relation, 0, out image_bounds, out text_bounds);
                LayoutUtils.ExpandRegionsToFillBounds (max_combined, (AnchorStyles) relation, ref image_bounds, ref text_bounds);
            }

            image_bounds = LayoutUtils.Align (image_size, image_bounds, image_align);
            text_bounds = LayoutUtils.Align (text_size, text_bounds, text_align);

            // The text keeps within the field across; under an image it sits right against it.
            var text_right = Math.Min (text_bounds.Right, field.Right);
            text_bounds.X = Math.Max (Math.Min (text_bounds.X, field.X + (field.Width - text_bounds.Width) / 2), field.X);
            text_bounds.Width = text_right - text_bounds.X;

            if (relation == TextImageRelation.ImageAboveText) {
                image_bounds.Height = Math.Max (0, Math.Min (field.Height - text_bounds.Height, image_bounds.Height));
                text_bounds.Y = image_bounds.Y + image_bounds.Height;
            }

            return (image_bounds, Rectangle.Intersect (text_bounds, field));
        }

        /// <summary>The width a drop-down item reserves at its right for the arrow: the glyph plus a gap.</summary>
        internal static int DropDownArrowGutter (int scaledArrow) => scaledArrow + 4;

        // The 3D edge of a ToolBarAppearance.Normal button: light top-left and dark bottom-right when
        // raised, the reverse when pushed.
        private static void RenderRaisedBorder (Rectangle bounds, PaintEventArgs e, bool sunken)
        {
            var top_left = sunken ? Theme.BorderMidColor : Theme.ControlHighColor;
            var bottom_right = sunken ? Theme.ControlHighColor : Theme.BorderMidColor;

            e.Render.DrawLine (bounds.Left, bounds.Top, bounds.Right - 1, bounds.Top, top_left);
            e.Render.DrawLine (bounds.Left, bounds.Top, bounds.Left, bounds.Bottom - 1, top_left);
            e.Render.DrawLine (bounds.Left, bounds.Bottom - 1, bounds.Right - 1, bounds.Bottom - 1, bottom_right);
            e.Render.DrawLine (bounds.Right - 1, bounds.Top, bounds.Right - 1, bounds.Bottom - 1, bottom_right);
        }

        // The colour a link draws in: ActiveLinkColor while the button is held on it (the strip tracks
        // the pressed item as of W6 mechanisms; TSM-42 recorded why it could not before), else the
        // visited or the plain colour.
        private static System.Drawing.Color LinkColour (ToolStripLabel link)
            => (link.Pressed ? link.ActiveLinkColor : link.LinkVisited ? link.VisitedLinkColor : link.LinkColor).ToPaintColor ();

        // The image's top/left within the content box for an ImageAlign; the middle when it has no room.
        private static int AlignedTop (Rectangle content, int height, ContentAlignment align)
        {
            var slack = Math.Max (0, content.Height - height);

            return align switch {
                ContentAlignment.TopLeft or ContentAlignment.TopCenter or ContentAlignment.TopRight => content.Top,
                ContentAlignment.BottomLeft or ContentAlignment.BottomCenter or ContentAlignment.BottomRight => content.Top + slack,
                _ => content.Top + slack / 2,
            };
        }

        private static int AlignedLeft (Rectangle content, int width, ContentAlignment align)
        {
            var slack = Math.Max (0, content.Width - width);

            return align switch {
                ContentAlignment.TopLeft or ContentAlignment.MiddleLeft or ContentAlignment.BottomLeft => content.Left,
                ContentAlignment.TopRight or ContentAlignment.MiddleRight or ContentAlignment.BottomRight => content.Left + slack,
                _ => content.Left + slack / 2,
            };
        }

        // Only ToolStripDropDownButton carries the flag; every other item type draws its arrow
        // whenever it has a submenu, which is what upstream does too.
        private static bool ShowsDropDownArrow (MenuItem item)
            => item is not ToolStripDropDownButton button || button.ShowDropDownArrow;

        /// <summary>
        /// Renders a MenuSeparatorItem.
        /// </summary>
        protected virtual void RenderMenuSeparatorItem (ToolBar control, MenuSeparatorItem item, PaintEventArgs e)
            => DrawSeparatorRule (control, item, e);

        /// <summary>
        /// Renders a ToolStripSeparator as the same vertical rule a MenuSeparatorItem draws.
        /// </summary>
        protected virtual void RenderMenuSeparatorItem (ToolBar control, ToolStripSeparator item, PaintEventArgs e)
            => DrawSeparatorRule (control, item, e);

        private static void DrawSeparatorRule (ToolBar control, MenuItem item, PaintEventArgs e)
        {
            // Background
            e.Render.FillRectangle (item.DeviceBounds, control.GetEffectiveBackgroundColor ());

            var center = item.DeviceBounds.GetCenter ();
            var thickness = e.LogicalToDeviceUnits (1);
            var padding = e.LogicalToDeviceUnits (item.Padding);

            e.Render.DrawLine (center.X, item.DeviceBounds.Top + padding.Top + thickness, center.X, item.DeviceBounds.Bottom - padding.Bottom - thickness, item.Enabled ? Theme.ControlHighlightLowColor : Theme.ForegroundDisabledColor, thickness);
        }

        // The font an item on a ported app's plain ToolStrip is measured and drawn in: its own or its strip's, else upstream's
        // ToolStrip default, SystemFonts.MenuFont (a ToolStrip does not take the app's font). Null for any other item, which
        // keeps StripItemFont's resolution and the theme's font. Measured with a WinForms probe (Microsoft Sans Serif 12pt as
        // the app font): "Button0" is 53px wide, Segoe UI 9pt's 42 with GDI's 7 of padding and the 2px border either side.
        // MF measured and drew it in the theme's 14px font, without GDI's padding, and it came out 54.
        internal static Majorsilence.Forms.Drawing.Font? UpstreamPlainItemFont (ToolBar control, MenuItem item)
            => ControlPaint.UsesUpstreamGlyphs && item is ToolStripItem { IsOnPlainToolStrip: true }
                ? StripItemFont.ResolveFont (item, control) ?? SystemFonts.MenuFont
                : null;

        private static (RenderTypeface Typeface, int Size) ItemFont (ToolBar control, MenuItem item)
            => UpstreamPlainItemFont (control, item) is { } font
                ? (TypefaceCache.Resolve (font), (int) Math.Round (font.PixelSize))
                : StripItemFont.Resolve (item, control);

        /// <summary>
        /// Gets the preferred size of a MenuItem.
        /// </summary>
        public virtual Size GetPreferredItemSize (ToolBar control, MenuItem item, Size proposedSize)
        {
            if (item is MenuSeparatorItem msi)
                return GetPreferredSeparatorItemSize (control, msi, proposedSize);

            if (item is ToolStripSeparator tss)
                return GetPreferredSeparatorItemSize (control, tss, proposedSize);

            // The overflow button is a fixed chevron box (W6 mechanisms).
            if (item is ToolStripOverflowButton)
                return new Size (control.LogicalToDeviceUnits (16), Math.Max (control.LogicalToDeviceUnits (16), item.DeviceBounds.Height));

            var strip_item = item as ToolStripItem;

            // Measured exactly as RenderItem draws: only the halves DisplayStyle shows (TSM-07).
            var upstream_font = UpstreamPlainItemFont (control, item);
            var (item_typeface, item_font_size) = ItemFont (control, item);
            var font_size = control.LogicalToDeviceUnits (item_font_size);
            var text = strip_item is { DisplaysText: false } ? string.Empty : item.Text;
            var measured = TextMeasurer.MeasureText (text, item_typeface, font_size);
            // A compat item has no slack in its padding, so it rounds up as RenderItem does: rounding
            // down left the text a pixel short of its own width, and it was clipped.
            var text_width = strip_item is { IsOnPlainToolStrip: true }
                ? (int) Math.Ceiling (measured.Width)
                : (int) Math.Round (measured.Width);

            // Under the upstream look, as TextRenderer measures it: on GDI's grid, in logical pixels, with GDI's padding
            // either side of the text, so the item is the same logical width at any scale.
            if (upstream_font is not null && !string.IsNullOrEmpty (text))
                text_width = control.LogicalToDeviceUnits (TextRenderer.MeasureText (text, upstream_font).Width);
            var text_height = (int) Math.Ceiling (measured.Height);

            // Vertical text swaps the two (TextDirection, W6 mechanisms).
            if (control is ToolStrip directed && directed.TextDirectionFor (item) is ToolStripTextDirection.Vertical90 or ToolStripTextDirection.Vertical270)
                (text_width, text_height) = (text_height, text_width);

            var image_size = Size.Empty;

            if (item.ImageSK is not null && strip_item is not { DisplaysImage: false }) {
                // Match RenderItem exactly: an unscaled image occupies its natural size, and a scaled
                // one the strip's ImageScalingSize. This read a hard-coded 20 while RenderItem was
                // changed to honour the property (TSM-44), so measure and paint disagreed about how
                // much room an icon needs -- a 32px strip measured items as though its icons were 20.
                var box = (control as ToolStrip)?.ImageScalingSize ?? new Size (20, 20);

                image_size = strip_item?.ImageScaling == ToolStripItemImageScaling.None
                    ? control.LogicalToDeviceUnits (new Size (item.ImageSK.Width, item.ImageSK.Height))
                    : new Size (control.LogicalToDeviceUnits (box.Width), control.LogicalToDeviceUnits (box.Height));
            }

            var stacked = strip_item?.TextImageRelation is TextImageRelation.ImageAboveText
                                                         or TextImageRelation.TextAboveImage;

            var width = control.LogicalToDeviceUnits (item.Padding.Horizontal);
            int height;

            if (stacked) {
                // Side by side in neither axis: as wide as the wider half, as tall as both plus a gap.
                width += Math.Max (text_width, image_size.Width);
                height = image_size.Height + text_height
                       + (image_size.IsEmpty || text_height == 0 ? 0 : control.LogicalToDeviceUnits (4));
            } else {
                width += text_width + image_size.Width;
                height = Math.Max (image_size.Height, text_height);

                // RenderItem puts a gap between the two. A native item's padding absorbs it; a compat
                // item's (2px) cannot, so it is measured -- except under the upstream look, where the text's
                // GDI padding is the gap, as upstream's: "Btn1" beside a 16px image is 51px wide, not 55.
                if (strip_item is { IsOnPlainToolStrip: true } && upstream_font is null && !image_size.IsEmpty && text_width > 0)
                    width += control.LogicalToDeviceUnits (4);
            }

            // The same gutter RenderItem takes out of the content box for the arrow. This added 14 while
            // RenderItem took 20, so the text of every drop-down button was given 6px less than it was
            // measured at and wrapped onto a second line ("Sort: Recent" drew as "Sort:" over "Recent").
            if (item.HasItems && ShowsDropDownArrow (item))
                width += DropDownArrowGutter (control.LogicalToDeviceUnits (16));

            // Height was previously the item's current box, which made a strip's preferred height
            // depend on whatever it had already been given rather than on its content. That box is still a
            // floor, except on a ported app's strip, which sizes itself from its items as upstream's AutoSize
            // strip does: there the floor kept a strip that had once been taller from ever shrinking back.
            var content_height = height + control.LogicalToDeviceUnits (item.Padding.Vertical);
            var size = new Size (width, control is ToolStrip { SizesAsUpstreamStrip: true }
                ? content_height
                : Math.Max (content_height, item.DeviceBounds.Height));

            // Upstream's ToolStripButton is never narrower than its StandardButtonWidth, 23px: an image-only button is 23 wide.
            if (upstream_font is not null && item is ToolStripButton)
                size.Width = Math.Max (size.Width, control.LogicalToDeviceUnits (23));

            // A legacy button is never smaller than the bar's ButtonSize, and reserves its arrow gutter (W6).
            if (control.ButtonFor (item) is { } legacy) {
                var minimum = control.LogicalToDeviceUnits (control.ButtonSize);
                var arrow = legacy.Style == ToolBarButtonStyle.DropDownButton && control.DropDownArrows ? control.LogicalToDeviceUnits (16) : 0;

                size = new Size (Math.Max (size.Width + arrow, minimum.Width), Math.Max (size.Height, minimum.Height));
            }

            return size;
        }

        /// <summary>
        /// Gets the preferred size of a MenuSeparatorItem.
        /// </summary>
        protected virtual Size GetPreferredSeparatorItemSize (ToolBar control, MenuSeparatorItem item, Size proposedSize)
            => SeparatorSize (control, item);

        /// <summary>
        /// Gets the preferred size of a ToolStripSeparator: the rule plus its padding, as a MenuSeparatorItem.
        /// </summary>
        protected virtual Size GetPreferredSeparatorItemSize (ToolBar control, ToolStripSeparator item, Size proposedSize)
            => SeparatorSize (control, item);

        private static Size SeparatorSize (ToolBar control, MenuItem item)
        {
            // Upstream's separator on a horizontal ToolStrip is 6px wide (ToolStripSeparator's DefaultSize).
            if (control is ToolStrip { IsUpstreamPlainStrip: true, Orientation: Orientation.Horizontal } && item is ToolStripSeparator)
                return new Size (control.LogicalToDeviceUnits (6), item.DeviceBounds.Height);

            var padding = control.LogicalToDeviceUnits (item.Padding.Horizontal);
            var thickness = control.LogicalToDeviceUnits (1);

            return new Size (thickness + padding, item.DeviceBounds.Height);
        }
    }
}
