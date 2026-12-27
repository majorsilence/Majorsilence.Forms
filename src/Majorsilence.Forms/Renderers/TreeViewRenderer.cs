using System.Drawing;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Represents a class that can render a TreeView.
    /// </summary>
    public class TreeViewRenderer : Renderer<TreeView>
    {
        /// <summary>
        /// Size of each indent level.
        /// </summary>
        protected const int INDENT_SIZE = 18;
        /// <summary>
        /// Size of item image.
        /// </summary>
        protected const int IMAGE_SIZE = 16;
        /// <summary>
        /// Size of dropdown glyph.
        /// </summary>
        protected const int GLYPH_SIZE = 10;

        /// <inheritdoc/>
        protected override void Render (TreeView control, PaintEventArgs e)
        {
            e.Render.Save ();
            e.Render.Clip (control.DeviceClientRectangle);

            // LayoutedItems is populated by TreeView.LayoutItems() before Render is called.
            // Using it avoids a second tree traversal on every paint.
            var visible_item_count = control.ScaledHeight / control.ScaledItemHeight;
            var items = control.LayoutedItems;

            // +1: with a sub-row touch-scroll offset, item[0] is partly above the top and one more
            // row than usual peeks in at the bottom. The Clip above trims both.
            for (var i = 0; i < items.Count && i <= visible_item_count + 1; i++)
                RenderItem (control, items[i], e);

            e.Render.Restore ();
        }

        /// <summary>
        /// Renders a TreeNode.
        /// </summary>
        protected virtual void RenderItem (TreeView control, TreeNode item, PaintEventArgs e)
        {
            // Before anything is read off the node, so a formatting hook can still change it. This
            // runs on every paint, unlike the owner-draw events below.
            control.RaiseNodeFormatting (item);

            // OwnerDrawAll hands over the whole node, background and focus cue included, so the
            // event has to come before anything is painted. OwnerDrawText keeps those and hands
            // over only the content -- hence the two checks rather than one.
            if (control.DrawMode == TreeViewDrawMode.OwnerDrawAll) {
                var all = new TreeViewDrawEventArgs (control, item, e);
                control.RaiseDrawNode (all);

                if (!all.DrawDefault)
                    return;
            }

            // HideSelection: a tree that has lost focus gives up its highlight. Read by nothing before,
            // so the band stayed whatever the focus was -- and unlike ListView, whose upstream default
            // is false, TreeView's upstream default is TRUE, so this is the shape most trees should
            // have had all along. The two siblings genuinely differ; matching them would be the bug.
            var is_selected = item == control.SelectedItem && (control.Focused || !control.HideSelection);

            // A ported app's disabled tree draws every node alike, as upstream's does: each label (or row, with
            // FullRowSelect) filled with the node's BackColor, else Control, behind its ForeColor, else GrayText,
            // and no selection. Here a disabled tree's labels were the face's colour, a node's ForeColor gave way
            // to the theme's disabled colour, and the selected node kept its highlight.
            var upstream_disabled = !control.Enabled && TreeView.UsesUpstreamLook && control.NodeLayout is null;

            if (upstream_disabled)
                is_selected = false;

            // A ported app (one that chose its font) highlights as upstream does: Highlight behind
            // HighlightText while the tree has the focus, Control behind ControlText while it does not, unless
            // the tree's style names its own selection colour.
            var upstream_selection = is_selected && ControlPaint.UsesUpstreamGlyphs
                && ((TreeView.TreeViewControlStyle) control.Style).SelectedItemBackgroundColor is null;

            // A node's own ForeColor/BackColor win over the theme; Color.Empty means "use the theme".
            // All three were stored and never read at paint, so bold "unread" and red "error" nodes
            // were silently ignored (LST-26).
            var foreground_color = upstream_disabled
                ? (item.ForeColor != System.Drawing.Color.Empty ? item.ForeColor : SystemColors.GrayText).ToPaintColor ()
                : !control.Enabled
                ? Theme.ForegroundDisabledColor
                : item.ForeColor != System.Drawing.Color.Empty ? item.ForeColor.ToPaintColor ()
                : upstream_selection ? (control.Focused ? SystemColors.HighlightText : SystemColors.ControlText).ToPaintColor ()
                : is_selected && TreeView.DefaultSelectionStyle.ForegroundPaintColor is { } selection_fg ? selection_fg
                : control.HotTracking && ReferenceEquals (control.HotNode, item) ? SystemColors.HotTrack.ToPaintColor () // W6
                : control.NodeLayout is { } own_layout ? own_layout.ForeColor
                // The tree's own ForeColor, ambient as WinForms resolves it. Reading the theme here left a tree
                // with a light ForeColor on a dark BackColor drawing dark labels on it.
                : control.GetEffectiveForegroundColor ();

            // A ported app's tree draws a node's own BackColor, its disabled fill and its highlight as upstream
            // does: behind the label only, or across the whole row with FullRowSelect -- which upstream ignores
            // while ShowLines is on. Here a node's BackColor filled the whole row whatever FullRowSelect said.
            var upstream_rows = TreeView.UsesUpstreamLook && control.NodeLayout is null;
            var full_row = control.FullRowSelect && !(upstream_rows && control.ShowLines);

            if (upstream_disabled) {
                var label = full_row ? item.DeviceBounds : GetTextBounds (control, item, e);
                e.Render.FillRectangle (label, (item.BackColor != System.Drawing.Color.Empty ? item.BackColor : SystemColors.Control).ToPaintColor ());
            } else if (item.BackColor != System.Drawing.Color.Empty && !is_selected)
                e.Render.FillRectangle (upstream_rows && !full_row ? GetTextBounds (control, item, e) : item.DeviceBounds, item.BackColor.ToPaintColor ());

            // FullRowSelect: the whole row, or just the label. It was read by nothing, so every tree
            // highlighted the full row -- which is what FullRowSelect = TRUE means, while the property
            // defaults to false. An explorer-style tree therefore looked like a list.
            var highlight = !is_selected ? Rectangle.Empty : full_row ? item.DeviceBounds : GetTextBounds (control, item, e);

            if (upstream_selection)
                e.Render.FillRectangle (highlight, (control.Focused ? SystemColors.Highlight : SystemColors.Control).ToPaintColor ());
            else if (is_selected) {
#if NETSTANDARD2_0
                // Style's static return type is the base ControlStyle here (no covariant returns on
                // netstandard2.0); the instance is a TreeViewControlStyle.
                e.Render.FillRectangle (highlight, ((TreeView.TreeViewControlStyle) control.Style).GetSelectedItemBackgroundColor ());
#else
                e.Render.FillRectangle (highlight, control.Style.GetSelectedItemBackgroundColor ());
#endif
            }

            if (is_selected && control.Focused && control.ShowFocusCues) {
                if (upstream_selection)
                    DrawUpstreamFocusRectangle (e, highlight, SystemColors.Highlight.ToPaintColor ());
                else
                    e.Render.DrawFocusRectangle (item.DeviceBounds, e.LogicalToDeviceUnits (1));
            }

            if (control.DrawMode == TreeViewDrawMode.OwnerDrawText) {
                var dea = new TreeViewDrawEventArgs (control, item, e);
                control.RaiseDrawNode (dea);

                if (!dea.DrawDefault)
                    return;
            }

            RenderLines (control, item, e);

            if (control.ShowDropdownGlyph == true && GetShouldDrawDropdownGlyph (control, item)) {
                var glyph_bounds = GetGlyphBounds (control, item);

                if (control.NodeLayout is { } layout) {
                    if (!glyph_bounds.IsEmpty)
                        layout.DrawButton (e, glyph_bounds, item.Expanded);
                } else if (!TreeView.UsesUpstreamLook)
                    ControlPaint.DrawArrowGlyph (e, glyph_bounds, foreground_color, item.Expanded ? ArrowDirection.Down : ArrowDirection.Right);
                else if (!glyph_bounds.IsEmpty)
                    DrawUpstreamButton (e, glyph_bounds, item.Expanded);
            }

            // The check box, when the tree shows them: nothing drew one, so a permissions tree with
            // CheckBoxes = true showed no boxes at all (LST-24). Same ControlPaint entry point as
            // CheckBox and CheckedListBox, so the three cannot drift apart.
            if (control.CheckBoxes) {
                // A state image replaces the glyph, as it does on ListView and as upstream draws it.
                // TreeView.StateImageList and TreeNode.StateImageIndex were both stored and read by
                // nothing, so a tree using state images showed ordinary check boxes instead.
                if (ListViewRenderer.StateImage (control.StateImageList, item.StateImageIndex) is { } state)
                    e.Render.DrawBitmap (state, control.CheckBounds (item), !control.Enabled);
                else
                    ControlPaint.DrawCheckBox (e, control.CheckBounds (item),
                        item.Indeterminate ? CheckState.Indeterminate : item.Checked ? CheckState.Checked : CheckState.Unchecked, !control.Enabled);
            }

            // The selected image marks the selected node whether or not its highlight shows, as upstream's
            // does: a tree that lost the focus with HideSelection set swapped its open folder for a closed one.
            if (control.ShowItemImages == true && ResolveImage (control, item, item == control.SelectedItem) is { } image) {
                if (control.NodeLayout is { } layout)
                    layout.DrawImage (e, item, image, !control.Enabled);
                else
                    e.Render.DrawBitmap (image, GetImageBounds (control, item, e), !control.Enabled);
            }

            if (string.IsNullOrWhiteSpace (item.Text))
                return;

            var text_bounds = GetTextBounds (control, item, e);

            if (control.NodeLayout is { } text_layout) {
                var (layout_font, layout_font_size) = TextFont (control, item);
                text_layout.DrawText (e, item, text_bounds, layout_font, layout_font_size, foreground_color);
                return;
            }

            // Upstream draws the text 2px into its label, and does not clip it to the label's width.
            if (TreeView.UsesUpstreamLook) {
                var inset = e.LogicalToDeviceUnits (2);
                text_bounds = new Rectangle (text_bounds.Left + inset, text_bounds.Top, System.Math.Max (0, item.DeviceBounds.Right - text_bounds.Left - inset), text_bounds.Height);
            }

            // The node's own font when it has one, else the control's -- NodeFont was stored and the
            // renderer always used the theme font (LST-26).
            var (font, font_size) = TextFont (control, item);

            e.Render.DrawText (item.Text.Trim (), font, font_size, text_bounds, foreground_color, ContentAlignment.MiddleLeft, maxLines: 1);
        }

        // The typeface and device pixel size a node's text is drawn in. The node's own font when it has
        // one, else the control's -- NodeFont was stored and the renderer always used the theme font (LST-26).
        internal static (RenderTypeface font, int size) TextFont (TreeView control, TreeNode item)
        {
            // A derived tree that lays its nodes out its own way may draw them in a font of its own.
            if (item.NodeFont is null && control.NodeLayout?.DefaultFont is { } layout_font)
                return (layout_font.GetTypeface (), control.LogicalToDeviceUnits ((int) System.Math.Round (layout_font.PixelSize)));

            var font = item.NodeFont is { } node_font ? node_font.GetTypeface () : control.GetEffectiveFont ();
            // The tree's own font size when one was chosen (see TreeView.TextFontSize); the theme's made a
            // 12pt tree's text smaller than WinForms'.
            var font_size = item.NodeFont is { } sized
                ? (int)System.Math.Round (sized.PixelSize)
                : control.LogicalToDeviceUnits (control.TextFontSize);

            return (font, font_size);
        }

        // Upstream's focus cue on the selected node, measured: a one-pixel border round the highlighted
        // label, a checkerboard of black and the inverse of the highlight (#FF8728 on #0078D7), black at
        // the top left.
        private static void DrawUpstreamFocusRectangle (PaintEventArgs e, Rectangle bounds, System.Drawing.Color background)
        {
            var dot = e.LogicalToDeviceUnits (1);
            var inverse = System.Drawing.Color.FromArgb ((byte) (255 - background.R), (byte) (255 - background.G), (byte) (255 - background.B));

            void Dot (int x, int y)
                => e.Render.FillRectangle (x, y, dot, dot, ((x - bounds.Left) / dot + (y - bounds.Top) / dot) % 2 == 0 ? System.Drawing.Color.FromArgb (0, 0, 0) : inverse);

            var right = bounds.Right - dot;
            var bottom = bounds.Bottom - dot;

            for (var x = bounds.Left; x < right; x += dot)
                Dot (x, bounds.Top);
            for (var y = bounds.Top; y < bottom; y += dot)
                Dot (right, y);
            for (var x = right; x > bounds.Left; x -= dot)
                Dot (x, bottom);
            for (var y = bottom; y > bounds.Top; y -= dot)
                Dot (bounds.Left, y);
        }

        /// <summary>
        /// The bitmap to draw for a node: its own <c>Image</c>, else the tree's
        /// <c>ImageList</c> entry named by the node's index or key.
        /// </summary>
        /// <remarks>
        /// The <c>ImageList</c> path is new in W5.9 (finding <c>LST-25</c>). Only <c>TreeNode.Image</c>
        /// was ever read, so every explorer-style tree built the WinForms way -- an <c>ImageList</c>
        /// plus per-node <c>ImageIndex</c> -- showed no icons at all, and the compatibility matrix
        /// claimed index-based images worked.
        /// </remarks>
        internal virtual Majorsilence.Forms.Drawing.Bitmap? ResolveImage (TreeView control, TreeNode item, bool isSelected)
        {
            if (item.ImageSK is { } own)
                return own;

            var images = control.ImageList?.Images;

            if (images is null || images.Count == 0)
                return null;

            // A selected node prefers its selected-image slot, falling back to the normal one, and each
            // falls back to the tree's own default -- the order upstream resolves in.
            // The remark above says each falls back to the tree's own default. That was true of the
            // INDEX chain below and had never been implemented for the key chain: TreeView.ImageKey and
            // TreeView.SelectedImageKey were stored and read by nothing, so a tree that named its
            // default icon by key instead of index showed no icon at all. The comment described the
            // behaviour; the code only had half of it.
            var key = isSelected && item.SelectedImageKey.HasValue () ? item.SelectedImageKey
                : item.ImageKey.HasValue () ? item.ImageKey
                : isSelected && control.SelectedImageKey.HasValue () ? control.SelectedImageKey
                : control.ImageKey.HasValue () ? control.ImageKey
                : null;

            if (key is not null)
                return images.GetBitmap (key);

            var index = isSelected && item.SelectedImageIndex >= 0 ? item.SelectedImageIndex
                : item.ImageIndex >= 0 ? item.ImageIndex
                : isSelected && control.SelectedImageIndex >= 0 ? control.SelectedImageIndex
                : control.ImageIndex;

            return index >= 0 && index < images.Count ? images.GetBitmap (index) : null;
        }

        /// <summary>
        /// Draws the lines joining a node to its parent and to its siblings.
        /// </summary>
        /// <remarks>
        /// <para><see cref="TreeView.ShowLines"/>, <see cref="TreeView.ShowRootLines"/> and
        /// <see cref="TreeView.LineColor"/> were all stored and read by nothing: no connector was drawn
        /// at any setting, so a hierarchy read as a flat indented list and the three properties were
        /// indistinguishable from each other (<c>LST-61</c>).</para>
        /// <para>Each node draws in its OWN gutter -- the vertical strip its glyph sits in -- plus a
        /// full-height run in every ANCESTOR gutter whose node still has a sibling below it. That is
        /// what makes a deep branch continuous down the left of its children instead of restarting at
        /// every row, and it is why this cannot be done from the node alone.</para>
        /// <para>Scope, stated rather than implied: <c>ShowRootLines = false</c> suppresses the lines at
        /// root level, but does NOT also hide the root glyphs or re-indent the children, which is what
        /// upstream additionally does. Those are layout changes; this is the paint half. The remainder
        /// is recorded in <c>LST-61</c> rather than half-built here.</para>
        /// </remarks>
        protected virtual void RenderLines (TreeView control, TreeNode item, PaintEventArgs e)
        {
            if (!control.ShowLines)
                return;

            if (control.NodeLayout is { } layout) {
                layout.DrawLines (e, item);
                return;
            }

            if (TreeView.UsesUpstreamLook) {
                RenderUpstreamLines (control, item, e);
                return;
            }

            var colour = control.LineColor != System.Drawing.Color.Empty
                ? control.LineColor.ToPaintColor ()
                : Theme.BorderMidColor;

            var thickness = System.Math.Max (1, (int) System.Math.Round (e.LogicalToDeviceUnits (1) * control.LineThickness));
            var step = control.LogicalToDeviceUnits (control.Indent > 0 ? control.Indent : INDENT_SIZE);
            var half_glyph = control.LogicalToDeviceUnits (GLYPH_SIZE) / 2;

            var top = item.DeviceBounds.Top;
            var bottom = item.DeviceBounds.Bottom;
            var middle = top + item.DeviceBounds.Height / 2;

            // The centre of the gutter a node at this depth sits in -- the same arithmetic
            // GetIndentStart uses, plus half a glyph, so the run passes through the glyph rather than
            // beside it whether or not one is drawn.
            int Centre (int level) => item.DeviceBounds.Left + level * step + 2 + half_glyph;

            var level = item.IndentLevel;

            if (level > 0 || control.ShowRootLines) {
                var x = Centre (level);

                // Upward: to whatever is above in this gutter. A first root node has nothing above it,
                // so it starts at its own centre; every other node continues a run already in progress.
                if (item.PrevNode is not null || item.ParentOrRoot is not null)
                    e.Render.DrawLine (x, top, x, middle, colour, thickness);

                // Downward: only when a sibling follows, or the run would hang past the last child.
                if (item.NextNode is not null)
                    e.Render.DrawLine (x, middle, x, bottom, colour, thickness);

                // The stub out to the node's glyph, stopping at the right edge of its own gutter. It
                // must NOT run on to the content: the check box starts exactly there, and a stub that
                // crossed it would put ink in an unchecked tree's check rectangle -- which is the only
                // evidence TreeViewBehaviourTests has that a box was drawn at all.
                e.Render.DrawLine (x, middle, x + half_glyph, middle, colour, thickness);
            }

            // Ancestor gutters: a full-height run wherever that ancestor has a sibling still to come,
            // which is the part a per-node view cannot see.
            for (var ancestor = item.ParentOrRoot; ancestor is not null; ancestor = ancestor.ParentOrRoot) {
                var ancestor_level = ancestor.IndentLevel;

                if (ancestor_level == 0 && !control.ShowRootLines)
                    continue;

                if (ancestor.NextNode is null)
                    continue;

                var x = Centre (ancestor_level);

                e.Render.DrawLine (x, top, x, bottom, colour, thickness);
            }
        }

        /// <summary>
        /// Gets the bounds of the dropdown glyph.
        /// </summary>
        public virtual Rectangle GetGlyphBounds (TreeView control, TreeNode item)
        {
            if (!control.ShowDropdownGlyph)
                return Rectangle.Empty;

            if (control.NodeLayout is { } layout)
                return layout.ButtonBounds (item);

            if (TreeView.UsesUpstreamLook)
                return control.UpstreamButtonBounds (item);

            var glyph_area = new Rectangle (GetIndentStart (control, item), item.DeviceBounds.Top, control.LogicalToDeviceUnits (GLYPH_SIZE), item.DeviceBounds.Height);
            var glyph_bounds = DrawingExtensions.CenterSquare (glyph_area, control.LogicalToDeviceUnits (GLYPH_SIZE));

            glyph_bounds.Width = control.LogicalToDeviceUnits (GLYPH_SIZE);

            return glyph_bounds;
        }

        /// <summary>
        /// Gets the bounds of the item image.
        /// </summary>
        protected virtual Rectangle GetImageBounds (TreeView control, TreeNode item, PaintEventArgs e)
            => ImageBoundsFor (control, item);

        internal Rectangle ImageBoundsFor (TreeView control, TreeNode item)
        {
            if (!control.ShowItemImages || ResolveImage (control, item, item == control.SelectedItem) is not { } image)
                return Rectangle.Empty;

            if (control.NodeLayout is { } layout)
                return layout.ImageBounds (item, image);

            if (TreeView.UsesUpstreamLook)
                return control.UpstreamImageBounds (item);

            var left_index = control.ShowDropdownGlyph ? GetGlyphBounds (control, item).Right : GetIndentStart (control, item);

            // The check box sits between the glyph and the image, so the image starts after it.
            left_index += control.ScaledCheckWidth;
            var image_area = new Rectangle (left_index, item.DeviceBounds.Top, item.DeviceBounds.Height, item.DeviceBounds.Height);

            return DrawingExtensions.CenterSquare (image_area, control.LogicalToDeviceUnits (IMAGE_SIZE));
        }

        /// <summary>
        /// Gets the bounds of the item text.
        /// </summary>
        protected virtual Rectangle GetTextBounds (TreeView control, TreeNode item, PaintEventArgs e)
            => TextBoundsFor (control, item);

        /// <summary>The node's text rectangle in device pixels, computed outside a paint pass -- for the
        /// label editor (W6 mechanisms). The same arithmetic <see cref="GetTextBounds"/> uses.</summary>
        internal Rectangle TextBoundsFor (TreeView control, TreeNode item)
        {
            if (control.NodeLayout is { } layout)
                return layout.LabelBounds (item, control.ShowItemImages ? ResolveImage (control, item, item == control.SelectedItem) : null);

            // Upstream's label: after the image column whether or not this node has an image, and 4px
            // wider than its text.
            if (TreeView.UsesUpstreamLook) {
                var label_left = control.ShowItemImages ? control.UpstreamLabelLeft (item) : control.UpstreamImageLeft (item);
                var (font, font_size) = TextFont (control, item);
                var text_width = string.IsNullOrWhiteSpace (item.Text) ? 0
                    : (int) System.Math.Ceiling (TextMeasurer.MeasureText (item.Text.Trim (), font, font_size).Width);

                return new Rectangle (label_left, item.DeviceBounds.Top, text_width + control.LogicalToDeviceUnits (4), item.DeviceBounds.Height);
            }

            var show_glyph = control.ShowDropdownGlyph;
            var show_image = control.ShowItemImages;

            if (!show_glyph && !show_image)
                return new Rectangle (GetIndentStart (control, item), item.DeviceBounds.Top, item.DeviceBounds.Width - GetIndentStart (control, item), item.DeviceBounds.Height);

            // One of these will be valid because we handled the other case above
            var padding = control.LogicalToDeviceUnits (6);
            var has_image = show_image && ResolveImage (control, item, item == control.SelectedItem) is not null;
            var used_bounds = has_image ? ImageBoundsFor (control, item) : GetGlyphBounds (control, item);
            var left = System.Math.Max (used_bounds.Right, has_image ? used_bounds.Right : used_bounds.Right + control.ScaledCheckWidth);

            return new Rectangle (left + padding, item.DeviceBounds.Top, item.DeviceBounds.Right - left - padding, item.DeviceBounds.Height);
        }

        /// <summary>
        /// Gets the left start of the item bounds, accounting for indent level.
        /// </summary>
        /// <remarks>Uses the control's <see cref="TreeView.Indent"/>, which was stored and never read
        /// -- so a wider indent for a deep hierarchy did nothing (<c>LST-26</c>). The constant remains
        /// the fallback for a control whose Indent has been zeroed.</remarks>
        protected virtual int GetIndentStart (TreeView control, TreeNode item)
            => control.NodeLayout is { } layout ? layout.ContentLeft (item)
             : TreeView.UsesUpstreamLook ? control.UpstreamContentLeft (item)
             : item.DeviceBounds.Left + item.IndentLevel * control.LogicalToDeviceUnits (control.Indent > 0 ? control.Indent : INDENT_SIZE) + 2;

        /// <summary>
        /// Gets if the item should draw a dropdown glyph.
        /// </summary>
        protected virtual bool GetShouldDrawDropdownGlyph (TreeView control, TreeNode item) => control.ShowDropdownGlyph && (item.HasChildren || (control.VirtualMode && item.items == null));

        // Upstream's lines are GrayText under the Windows 11 theme.
        private static readonly System.Drawing.Color UpstreamLineColor = System.Drawing.Color.FromArgb (0x6D, 0x6D, 0x6D);

        // The themed button, measured: a 9px box with #BABBBC corners and #919191 edges, filled with a
        // grey that darkens downwards (in different steps for the open and the closed glyph), a 5px #4B63A7
        // minus, and for a plus a 5px #294272 upright through its centre.
        private static readonly System.Drawing.Color ButtonCorner = System.Drawing.Color.FromArgb (0xBA, 0xBB, 0xBC);
        private static readonly System.Drawing.Color ButtonEdge = System.Drawing.Color.FromArgb (0x91, 0x91, 0x91);
        private static readonly System.Drawing.Color ButtonMinus = System.Drawing.Color.FromArgb (0x4B, 0x63, 0xA7);
        private static readonly System.Drawing.Color ButtonUpright = System.Drawing.Color.FromArgb (0x29, 0x42, 0x72);
        private static readonly uint[] OpenButtonFill = { 0xFAFBFB, 0xFAFBFB, 0xFAFBFB, 0xEDEDEC, 0xEDEDEC, 0xE3E3E3, 0xE3E3E3 };
        private static readonly uint[] ClosedButtonFill = { 0xFCFCFC, 0xFCFCFC, 0xFAFBFB, 0xFAFBFB, 0xEDEDEC, 0xE3E3E3, 0xE3E3E3 };

        private static void DrawUpstreamButton (PaintEventArgs e, Rectangle bounds, bool expanded)
        {
            // One logical pixel of the 9px glyph.
            var unit = System.Math.Max (1, bounds.Width / 9);

            void Cell (int column, int row, int columns, int rows, System.Drawing.Color colour)
                => e.Render.FillRectangle (bounds.Left + column * unit, bounds.Top + row * unit, columns * unit, rows * unit, colour);

            var fill = expanded ? OpenButtonFill : ClosedButtonFill;

            for (var row = 0; row < 7; row++)
                Cell (1, row + 1, 7, 1, System.Drawing.Color.FromArgb (unchecked ((int) (0xFF000000 | fill[row]))));

            Cell (1, 0, 7, 1, ButtonEdge);
            Cell (1, 8, 7, 1, ButtonEdge);
            Cell (0, 1, 1, 7, ButtonEdge);
            Cell (8, 1, 1, 7, ButtonEdge);
            Cell (0, 0, 1, 1, ButtonCorner);
            Cell (8, 0, 1, 1, ButtonCorner);
            Cell (0, 8, 1, 1, ButtonCorner);
            Cell (8, 8, 1, 1, ButtonCorner);

            if (!expanded) {
                Cell (4, 2, 1, 2, ButtonUpright);
                Cell (4, 5, 1, 2, ButtonUpright);
            }

            Cell (2, 4, 5, 1, ButtonMinus);
        }

        // Upstream's dotted lines: every other pixel, down the middle of each column and out along the
        // centre of the row to the node's content. A node draws its own column -- from the row's top unless
        // it is the first root, to its centre, on to the bottom when a sibling follows -- and the column of
        // every ancestor that has a sibling still to come. The button, drawn after, covers them.
        private static void RenderUpstreamLines (TreeView control, TreeNode item, PaintEventArgs e)
        {
            var colour = control.LineColor != System.Drawing.Color.Empty ? control.LineColor.ToPaintColor () : UpstreamLineColor;
            var dot = e.LogicalToDeviceUnits (1);
            var step = 2 * dot;
            var top = item.DeviceBounds.Top;
            var bottom = item.DeviceBounds.Bottom;
            var middle = control.UpstreamCentreY (item);

            // Dots on every other row, counted from the row's top, in [from, to).
            void Down (int x, int from, int to)
            {
                for (var y = top + (from - top + step - 1) / step * step; y < to; y += step)
                    e.Render.FillRectangle (x, y, dot, dot, colour);
            }

            var columns = control.UpstreamColumns (item);

            if (columns >= 1) {
                var x = control.UpstreamColumnCentre (item, columns);
                // A root's Parent is the tree's hidden root node, at level -1.
                var first_root = item.PrevNode is null && item.IndentLevel == 0;

                Down (x, first_root ? middle : top, item.NextNode is not null ? bottom : middle + 1);

                for (var stub = x; stub < control.UpstreamContentLeft (item); stub += step)
                    e.Render.FillRectangle (stub, middle, dot, dot, colour);
            }

            for (var ancestor = item.ParentOrRoot; ancestor is not null; ancestor = ancestor.ParentOrRoot) {
                var ancestor_columns = control.UpstreamColumns (ancestor);

                if (ancestor_columns >= 1 && ancestor.NextNode is not null)
                    Down (control.UpstreamColumnCentre (item, ancestor_columns), top, bottom);
            }
        }

        // TreeView.HitTest classifies a point by the same regions the paint pass draws (LAY-39); these
        // expose the protected hooks to it without widening the renderer's public surface.
        internal bool ShowsGlyphFor (TreeView control, TreeNode item) => GetShouldDrawDropdownGlyph (control, item);

        internal int IndentStartFor (TreeView control, TreeNode item) => GetIndentStart (control, item);
    }
}
