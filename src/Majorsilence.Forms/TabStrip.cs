using System.Drawing;
using Majorsilence.Forms.Renderers;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a TabStrip control.
    /// </summary>
    public class TabStrip : Control
    {
        /// <summary>
        /// Initializes a new instance of the TabStrip class.
        /// </summary>
        public TabStrip ()
        {
            Tabs = new TabStripItemCollection (this);
        }

        /// <inheritdoc/>
        protected override Size DefaultSize => new Size (600, 31);

        // The TabControl (or Ribbon) this strip is the header of, when it has one. The strip is an
        // implicit child of its owner, so the owner's Alignment/ItemSize/SizeMode/Padding are read
        // from here rather than mirrored into a second set of fields.
        internal TabControl? OwnerTabControl => Parent as TabControl;

        // Where a tab's caption sits inside the tab. WinForms centres it; a compat layer for a toolkit
        // that leads with it (Telerik's page view) sets MiddleLeft, and the caption is then inset by
        // the tab's own leading padding.
        internal ContentAlignment ItemTextAlign { get; set; } = ContentAlignment.MiddleCenter;

        // Vetoable notification handed to the owner BEFORE a selection change is committed. The owner
        // raises TabControl.Deselecting/Deselected from it, which is the only point at which
        // TabControl.SelectedTab still reports the OUTGOING page -- a handler saving the page it is
        // leaving used to be shown the page it was arriving at (LAY-13). Returning false vetoes the
        // change, so a cancelled Deselecting never moves the strip at all.
        internal Func<int, bool>? SelectionChanging;

        /// <inheritdoc/>
        /// <remarks>No background of its own: behind and beside the tabs is whatever the tab control stands
        /// on, as upstream's tab control shows its parent there. A <c>TabStrip</c> CSS rule can still set one.</remarks>
        public new static ControlStyle DefaultStyle = new ControlStyle (Control.DefaultStyle);

        // Part styles for the tabs themselves (CSS `TabStrip::item`, `::item:hover`, `::selected`).
        // Hover and selected layer on the item style, so a colour set on `::item` carries into both.

        /// <summary>The default style of a tab: its face and the caption colour (unset = the strip's ambient text colour).</summary>
        /// <remarks>Each tab has a face of its own, as upstream's do, now that the strip around the tabs shows
        /// what the tab control stands on.</remarks>
        public static readonly ControlStyle DefaultItemStyle = new ControlStyle (null,
            (style) => style.BackgroundColor = Theme.BackgroundColor);

        /// <summary>
        /// The default style of a hovered tab. CSS: <c>TabStrip::item:hover</c>. A tab inside a
        /// <see cref="TabControl"/> uses it only while <see cref="TabControl.HotTrack"/> is set.
        /// </summary>
        // The item-hover token Menu, MenuDropDown and ToolBar items already use. ControlLowColor (the
        // previous default) equals BackgroundColor in the Dark and PointOfSale themes, so a hovered tab
        // there painted exactly like the strip behind it (LST-61).
        public static readonly ControlStyle DefaultItemHoverStyle = new ControlStyle (DefaultItemStyle,
            (style) => style.BackgroundColor = Theme.ControlHighlightLowColor);

        /// <summary>
        /// The default style of the selected tab; <c>Border.Bottom</c> is the accent underline (colour and
        /// thickness). CSS: <c>TabStrip::selected</c>.
        /// </summary>
        public static readonly ControlStyle DefaultSelectedItemStyle = new ControlStyle (DefaultItemStyle,
            (style) => {
                style.Border.Bottom.Color = Theme.AccentColor2;
                style.Border.Bottom.Width = 3;
            });

        private int FindNextTab (int startIndex, bool forward, bool wrap)
        {
            if (forward) {
                for (var i = startIndex + 1; i < Tabs.Count; i++)
                    if (Tabs[i].Enabled)
                        return i;
                if (wrap) {
                    for (var i = 0; i < startIndex; i++)
                        if (Tabs[i].Enabled)
                            return i;
                }
            } else {
                for (var i = startIndex - 1; i >= 0; i--)
                    if (Tabs[i].Enabled)
                        return i;
                if (wrap) {
                    for (var i = Tabs.Count - 1; i > startIndex; i--)
                        if (Tabs[i].Enabled)
                            return i;
                }
            }

            return -1;
        }

        // Returns the tab at the specified location.
        private TabStripItem? GetTabAtLocation (Point location)
            => ScrollArrowBand.Contains (location) ? null : Tabs.FirstOrDefault (tp => tp.Bounds.Contains (location));

        // Single-row scrolling (TabControl.Multiline = false, W6 mechanisms). The tabs are laid out in
        // one row shifted left by scroll_offset (logical); when they overflow the strip an arrow band
        // at the trailing edge scrolls them a tab at a time, and selecting a tab scrolls it into view.
        private int scroll_offset;

        /// <summary>The logical width the arrow band takes when the tabs overflow a single-row strip.</summary>
        internal const int ScrollArrowBandWidth = 34;

        /// <summary>Whether the single-row layout has more tabs than fit, so the arrows are showing.</summary>
        internal bool TabsOverflow { get; private set; }

        /// <summary>The logical band the scroll arrows occupy; empty when nothing overflows.</summary>
        internal Rectangle ScrollArrowBand
            => !TabsOverflow ? Rectangle.Empty
             : Look is { } look ? look.ScrollButtons
             : TabsOverflow
                ? new Rectangle (DeviceToLogicalUnits (DeviceClientRectangle.Width) - ScrollArrowBandWidth, 0, ScrollArrowBandWidth, DeviceToLogicalUnits (DeviceClientRectangle.Height))
                : Rectangle.Empty;

        /// <summary>How far the single row is scrolled, in logical pixels.</summary>
        internal int ScrollOffset => scroll_offset;

        /// <summary>Scrolls the single row so the tab at <paramref name="index"/> is wholly visible.</summary>
        internal void EnsureTabVisible (int index)
        {
            if (index < 0 || index >= Tabs.Count || OwnerTabControl is not { Multiline: false })
                return;

            var bounds = Tabs[index].Bounds;
            var visible_right = DeviceToLogicalUnits (DeviceClientRectangle.Width) - (Look is { } look ? look.TrailingWidth : TabsOverflow ? ScrollArrowBandWidth : 0);

            if (bounds.Left < 0)
                scroll_offset = Math.Max (0, scroll_offset + bounds.Left);
            else if (bounds.Right > visible_right)
                scroll_offset += bounds.Right - visible_right;
            else
                return;

            LayoutTabs ();
            Invalidate ();
        }

        // A click in the arrow band scrolls one tab in that direction: the leading half backwards,
        // the trailing half forwards.
        private void ScrollByArrow (Point location)
        {
            var band = ScrollArrowBand;
            var forward = location.X >= band.Left + band.Width / 2;
            var first_hidden = -1;

            if (forward) {
                for (var i = 0; i < Tabs.Count; i++)
                    if (Tabs[i].Bounds.Right > band.Left) { first_hidden = i; break; }
            } else {
                for (var i = Tabs.Count - 1; i >= 0; i--)
                    if (Tabs[i].Bounds.Left < 0) { first_hidden = i; break; }
            }

            if (first_hidden < 0)
                return;

            if (forward)
                scroll_offset += Tabs[first_hidden].Bounds.Right - band.Left;
            else
                scroll_offset = Math.Max (0, scroll_offset + Tabs[first_hidden].Bounds.Left);

            LayoutTabs ();
            Invalidate ();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// <see cref="TabControl.ShowToolTips"/> and <see cref="TabPage.ToolTipText"/>, both stored and
        /// read by nothing before (<c>LST-59</c>). The override lives here rather than on
        /// <c>TabControl</c> because the strip is the control the pointer is actually over -- the tabs
        /// are its children, not the tab control's.
        /// </remarks>
        internal override string? GetToolTipText (Point location)
        {
            if (OwnerTabControl is not { ShowToolTips: true } owner)
                return null;

            return owner.PageFor (GetTabAtLocation (location))?.ToolTipText;
        }

        // The shortest row a TabControl's own height can shrink the tabs to (see LayoutTabs).
        private const int MinimumRowHeight = 16;

        /// <summary>Gets the number of tab rows currently displayed (tabs wrap when they overflow).</summary>
        public int RowCount { get; private set; } = 1;

        // Lays the tabs out left-to-right at their preferred widths, WRAPPING to a new row when a
        // tab would cross the strip's right edge (multiline tab behavior) so every tab stays
        // visible and clickable. The strip grows to hold all rows; since it docks at the top of
        // its TabControl, the pages automatically move below the whole band.
        //
        // TabControl.Alignment = Left/Right instead stacks the tabs in a single column and the strip
        // sizes its own width; ItemSize/SizeMode/Padding adjust the extents (LAY-15).
        private void LayoutTabs ()
        {
            var owner = OwnerTabControl;

            // ItemSize.Height replaces the row height outright; ItemSize.Width only applies under
            // SizeMode.Fixed, which is how upstream's TCS_FIXEDWIDTH reads the same two values.
            var item_size = owner?.ItemSize ?? Size.Empty;
            var size_mode = owner?.SizeMode ?? TabSizeMode.Normal;
            var extra_height = 2 * (owner?.EffectiveTabPadding.Y ?? 0);
            var natural_height = DefaultSize.Height;

            // A TabControl laid out for WinForms' tab height (~21px for Segoe UI 9pt) and used for its
            // headers alone -- ReportDesigner's open-document strip -- is shorter than this row, which
            // then hung below the control and was clipped, taking the selected tab's underline with it.
            // The row fits such a control instead; MinimumRowHeight keeps the caption readable.
            if (owner is { Height: > 0 } && owner.Height < natural_height)
                natural_height = Math.Max (owner.Height, MinimumRowHeight);

            var row_height = (item_size.Height > 0 ? item_size.Height : natural_height) + extra_height;

            // Upstream's themed tabs (TabControl.UsesUpstreamTabs) are as tall as their font plus the
            // vertical tab padding: 20px for Segoe UI 9pt, measured from WinForms.
            if (owner is { UsesUpstreamTabs: true } && item_size.Height <= 0)
                row_height = owner.Font.Height + extra_height - 2;

            if (owner is { Alignment: TabAlignment.Left or TabAlignment.Right }) {
                // ItemSize turns with the tabs, as upstream: Width runs down the edge, Height stands out from it.
                var length = size_mode == TabSizeMode.Fixed && item_size.Width > 0 ? item_size.Width : natural_height + extra_height;
                LayoutTabsVertically (length, item_size.Height, exact: owner.IsOwnerDrawn || owner.PaintsOwnTabs);
                return;
            }

            // All logical. Tab Bounds are logical and are hit-tested against logical MouseEventArgs
            // coordinates, but ClientRectangle is device-scaled and rowHeight was being scaled up too --
            // so on a 2x display tabs got device-sized rows and a logical width, and a click aimed at one
            // tab landed on another. Identity at scaling 1.
            var avail = Math.Max (60, DeviceToLogicalUnits (DeviceClientRectangle.Width) - 2 * TabOrigin);

            // A tab control that lays its strip out its own way (Telerik's): one row of its height, from its origin,
            // short of its buttons.
            if (Look is { } look) {
                avail = Math.Max (1, DeviceToLogicalUnits (DeviceClientRectangle.Width) - look.TabOrigin.X - look.TrailingWidth);
                LayoutTabsInOneRow (look.RowHeight, Size.Empty, TabSizeMode.Normal, avail);
                return;
            }

            // A single row (Multiline = false, upstream's default) never wraps: the overflow scrolls
            // behind the arrow band instead (W6 mechanisms). An owner-less strip keeps wrapping.
            if (owner is { Multiline: false }) {
                LayoutTabsInOneRow (row_height, item_size, size_mode, avail);
                return;
            }

            TabsOverflow = false;
            scroll_offset = 0;

            // Widths first, then rows, because SizeMode.FillToRight has to know how many tabs share a
            // row before it can hand out the slack.
            var widths = new int[Tabs.Count];
            var rows = new int[Tabs.Count];
            var x = 0;
            var row = 0;

            // Upstream's right-justified tabs (FillToRight under its look) wrap a pixel early: a row takes a tab
            // only while it ends short of the strip's edge, so three 54px tabs no longer share a 162px row.
            var upstream_fill = size_mode == TabSizeMode.FillToRight && owner is { UsesUpstreamTabs: true };
            var limit = upstream_fill ? avail - 1 : avail;

            for (var i = 0; i < Tabs.Count; i++) {
                var width = Math.Min (Math.Max (1, MeasureTab (Tabs[i], item_size, size_mode)), avail);

                if (x > 0 && x + width > limit) {
                    x = 0;
                    row++;
                }

                widths[i] = width;
                rows[i] = row;
                x += width;
            }

            RowCount = row + 1;

            // Only once the tabs wrap: upstream's TCS_RIGHTJUSTIFY leaves a single row at its tabs' own widths.
            if (size_mode == TabSizeMode.FillToRight && RowCount > 1) {
                if (upstream_fill) {
                    BalanceRowsAsUpstream (widths, rows, RowCount, avail, avail + 2 * TabOrigin);
                    JustifyRowsAsUpstream (widths, rows, avail);
                } else {
                    FillRowsToRight (widths, rows, avail);
                }
            }

            // The row holding the selected tab sits next to the page, the others rotating in order, as
            // upstream's multi-row tab control places them: below the rest with the tabs on top, above
            // them with the tabs below. The selected tab's row used to stay where it filled, so a selected
            // first tab sat in the top row, away from its page.
            var selected_row = Tabs.SelectedIndex >= 0 && Tabs.SelectedIndex < Tabs.Count ? rows[Tabs.SelectedIndex] : -1;
            var below = owner is { Alignment: TabAlignment.Bottom };

            int DisplayRow (int r)
                => selected_row < 0 || RowCount < 2 ? r
                    : below ? (r - selected_row + RowCount) % RowCount
                    : (r - selected_row - 1 + 2 * RowCount) % RowCount;

            var offset = 0;
            for (var i = 0; i < Tabs.Count; i++) {
                if (i > 0 && rows[i] != rows[i - 1])
                    offset = 0;

                Tabs[i].SetBounds (TabOrigin + offset, TabOrigin + DisplayRow (rows[i]) * row_height, widths[i], row_height);
                offset += widths[i];
            }

            // Grow (or shrink) the strip to fit every row; no-op while the row count is stable.
            var desired = RowCount * row_height + 2 * TabOrigin;
            if (Height != desired)
                ResizeKeepingDockedEdge (Width, desired);
        }

        // The strip measures its own wrapped size here, from inside OnLayout -- which the parent runs
        // as part of ITS layout pass, after the dock pass has already positioned the strip from the
        // size it had on entry. That entry size is routinely stale: the first passes run before the
        // TabControl is sized, so the tabs wrap against a zero width and the strip comes out of them
        // several rows tall. A bottom-docked element is placed at (container.Bottom - Height), so
        // shrinking the height afterwards moves the strip's bottom edge off the container's and leaves
        // the header floating above it -- 62px up, for a 93px three-row measurement settling back to
        // one 31px row. Nothing corrects it: the resize asks the parent to lay out again, but the
        // parent is mid-pass, so PerformLayout only records LayoutDeferred and then clears that very
        // flag when the pass it is nested in unwinds. The first thing to trigger a fresh top-level
        // layout -- clicking a tab, a resize -- snapped the strip into place, which made this look like
        // a selection bug.
        //
        // The dock pass anchors the edge it docks to (Bottom pins Bottom, Right pins Right), so
        // holding that edge across the resize puts the strip exactly where the pass intended and the
        // discarded re-layout stops mattering. Top/Left dock to the origin, which a resize cannot
        // move, so they keep the plain assignment.
        private void ResizeKeepingDockedEdge (int width, int height)
        {
            var x = Dock == DockStyle.Right ? Right - width : Left;
            var y = Dock == DockStyle.Bottom ? Bottom - height : Top;

            SetBounds (x, y, width, height);
        }

        // Multiline = false: every tab at its measured width in one row, shifted by the scroll offset.
        private void LayoutTabsInOneRow (int rowHeight, Size itemSize, TabSizeMode sizeMode, int available)
        {
            RowCount = 1;

            var widths = new int[Tabs.Count];
            var total = 0;

            for (var i = 0; i < Tabs.Count; i++) {
                widths[i] = Math.Max (1, MeasureTab (Tabs[i], itemSize, sizeMode));
                total += widths[i];
            }

            TabsOverflow = total > available;

            // One row is never stretched under FillToRight, as upstream's: it justifies wrapped rows only.
            if (!TabsOverflow) {
                scroll_offset = 0;
            } else {
                // Never scroll past the point where the last tab sits against the arrow band (or, with a look of
                // its own, the end of the room it gives the tabs).
                scroll_offset = Math.Max (0, Math.Min (scroll_offset, total - (available - (Look is null ? ScrollArrowBandWidth : 0))));
            }

            var origin = Look?.TabOrigin ?? new Point (TabOrigin, TabOrigin);
            var offset = origin.X - scroll_offset;

            for (var i = 0; i < Tabs.Count; i++) {
                Tabs[i].SetBounds (offset, origin.Y, widths[i], rowHeight);
                offset += widths[i];
            }

            var height = Look?.StripHeight ?? rowHeight + 2 * TabOrigin;

            if (Height != height)
                ResizeKeepingDockedEdge (Width, height);
        }

        // How the owning tab control lays its strip out and paints it, when it does so its own way.
        internal TabStripLook? Look => OwnerTabControl?.StripLook;

        // Upstream's themed tabs start 2px in from the strip's corner, and the strip is 2px taller
        // below them, where the page frame's top edge runs (TabControl.UsesUpstreamTabs).
        private int TabOrigin => OwnerTabControl is { UsesUpstreamTabs: true } ? TabControl.UpstreamTabOrigin : 0;

        // Alignment = Left/Right: one column of full-width tabs, and the strip takes the width of the
        // widest of them (docked to a side, the layout engine keeps whatever width the strip asks for).
        // `thickness` is ItemSize.Height, 0 for none. Upstream's captions are turned to run along it; ours are not, so
        // it only narrows the column to less than a caption (exact) when the application draws the tabs.
        private void LayoutTabsVertically (int rowHeight, int thickness, bool exact)
        {
            RowCount = 1;

            var width = Math.Max (1, thickness);
            if (thickness <= 0 || !exact)
                for (var i = 0; i < Tabs.Count; i++)
                    width = Math.Max (width, MeasureTab (Tabs[i], Size.Empty, TabSizeMode.Normal));

            for (var i = 0; i < Tabs.Count; i++)
                Tabs[i].SetBounds (0, i * rowHeight, width, rowHeight);

            if (Tabs.Count > 0 && Width != width)
                ResizeKeepingDockedEdge (width, Height);
        }

        // A tab's laid-out width: its measured preferred width, or the fixed one when the owner asked
        // for SizeMode.Fixed with a real ItemSize.Width.
        // Layout is logical (avail, row_height and the tabs' Bounds, which the renderer scales up), but
        // GetPreferredSize measures at the device font size with device padding, so at scale 2 every
        // tab was laid out -- and hit-tested, and reported by GetTabRect -- twice as wide. A Fixed
        // ItemSize is already logical.
        private int MeasureTab (TabStripItem tab, Size itemSize, TabSizeMode sizeMode)
            => Look is { } look ? look.TabWidth (tab)
             : sizeMode == TabSizeMode.Fixed && itemSize.Width > 0
                ? itemSize.Width
                : DeviceToLogicalUnits (tab.GetPreferredSize (Size.Empty).Width);

        // Upstream's TCS_RIGHTJUSTIFY evens out the wrapped rows before it stretches them, moving tabs down so the
        // last row is not left short. Measured on WinForms over some 24,000 layouts (counts, widths and control
        // widths): it makes up to one pass per row. Each pass looks at the last two rows and stops unless the
        // second-last row has a tab to spare, its last tab would fit on the last row with 2px to spare, and the
        // second-last row is wider than the last by more than an eighth of the control. A pass then moves one
        // tab down across the last boundary, the next pass across the last two, and so on up the rows, so eleven
        // 54px tabs in rows of five, five and one end up as three, four and four. Rows keep their tab order.
        private static void BalanceRowsAsUpstream (int[] widths, int[] rows, int rowCount, int available, int controlWidth)
        {
            var counts = new int[rowCount];
            foreach (var r in rows)
                counts[r]++;

            int RowWidth (int r)
            {
                var start = 0;
                for (var i = 0; i < r; i++)
                    start += counts[i];

                var sum = 0;
                for (var i = start; i < start + counts[r]; i++)
                    sum += widths[i];

                return sum;
            }

            var last = rowCount - 1;

            for (var pass = 1; pass <= rowCount; pass++) {
                if (counts[last - 1] < 2)
                    break;

                var last_width = RowWidth (last);
                var previous_width = RowWidth (last - 1);
                var moving = widths[widths.Length - counts[last] - 1];

                if (last_width + moving > available - 2 || 8 * (previous_width - last_width) <= controlWidth)
                    break;

                for (var boundary = last - 1; boundary >= Math.Max (0, last - pass); boundary--) {
                    if (counts[boundary] > 1) {
                        counts[boundary]--;
                        counts[boundary + 1]++;
                    }
                }
            }

            var index = 0;
            for (var r = 0; r < rowCount; r++)
                for (var i = 0; i < counts[r]; i++)
                    rows[index++] = r;
        }

        // Upstream's TCS_RIGHTJUSTIFY stretches every wrapped row to the strip's width, the slack split evenly and the
        // remainder handed out a pixel at a time from the row's first tab (measured on WinForms: 54px and 61px tabs in a
        // 246px row are 120 and 126 wide).
        private static void JustifyRowsAsUpstream (int[] widths, int[] rows, int available)
        {
            var start = 0;

            while (start < widths.Length) {
                var end = start;
                var used = 0;

                while (end < widths.Length && rows[end] == rows[start]) {
                    used += widths[end];
                    end++;
                }

                var count = end - start;
                var slack = available - used;

                if (slack > 0) {
                    var share = slack / count;
                    var remainder = slack - (share * count);

                    for (var i = start; i < end; i++)
                        widths[i] += share + (i - start < remainder ? 1 : 0);
                }

                start = end;
            }
        }

        // SizeMode.FillToRight (upstream's TCS_RIGHTJUSTIFY): once the tabs wrap, every row is stretched to
        // the strip's width, the slack split evenly and the rounding remainder given to the last tab in the row so
        // the row ends exactly on the edge.
        private static void FillRowsToRight (int[] widths, int[] rows, int available)
        {
            var start = 0;

            while (start < widths.Length) {
                var end = start;
                var used = 0;

                while (end < widths.Length && rows[end] == rows[start]) {
                    used += widths[end];
                    end++;
                }

                var count = end - start;
                var slack = available - used;

                if (slack > 0) {
                    var share = slack / count;

                    for (var i = start; i < end; i++)
                        widths[i] += share;

                    widths[end - 1] += slack - (share * count);
                }

                start = end;
            }
        }

        /// <inheritdoc/>
        protected override void OnMouseDown (MouseEventArgs e)
        {
            base.OnMouseDown (e);

            // WinForms commits the tab change on mouse DOWN, so by the time Click and MouseClick are
            // raised the new tab is already current. Selecting in OnMouseClick instead meant every
            // Click handler observed the tab the user had just left -- and migrated code reads
            // SelectedTab inside Click to decide which tab's data to load.
            if (e.Button == MouseButtons.Left) {
                if (Look?.OnStripPress (e.Location) == true)
                    return;

                if (ScrollArrowBand.Contains (e.Location)) {
                    ScrollByArrow (e.Location);
                    return;
                }

                SelectTabAt (e.Location);
            }
        }

        /// <inheritdoc/>
        protected override void OnMouseClick (MouseEventArgs e)
        {
            base.OnMouseClick (e);

            // Kept for input paths that deliver a click without a preceding mouse-down. The setter
            // ignores a selection that has not changed, so this is a no-op after OnMouseDown.
            SelectTabAt (e.Location);
        }

        private void SelectTabAt (System.Drawing.Point location)
        {
            var clicked_tab = GetTabAtLocation (location);

            // This does a null check
            if (clicked_tab?.Enabled == true)
                SelectedTab = clicked_tab;
        }

        /// <inheritdoc/>
        protected override void OnKeyDown (KeyEventArgs e)
        {
            // Left and right select the next tab, no wrapping
            // Ctrl-Tab and Ctrl-Shift-Tab select the next tab, with wrapping
            // Ctrl-PageUp and Ctrl-PageDown select the next tab, with wrapping
            if (e.KeyCode == Keys.Right || (e.KeyCode == Keys.Tab && e.Control && !e.Shift) || (e.KeyCode == Keys.PageDown && e.Control)) {
                SelectNextTab (true, false, (e.KeyCode == Keys.Tab && e.Control && !e.Shift) || (e.KeyCode == Keys.PageDown && e.Control));
                e.Handled = true;
                return;
            }

            if (e.KeyCode == Keys.Left || (e.KeyCode == Keys.Tab && e.Control && e.Shift) || (e.KeyCode == Keys.PageUp && e.Control)) {
                SelectNextTab (false, false, (e.KeyCode == Keys.Tab && e.Control && e.Shift) || (e.KeyCode == Keys.PageUp && e.Control));
                e.Handled = true;
                return;
            }

            // End selects the last tab
            if (e.KeyCode == Keys.End) {
                SelectNextTab (true, true, false);
                e.Handled = true;
                return;
            }

            // Home selects the first tab
            if (e.KeyCode == Keys.Home) {
                SelectNextTab (false, true, false);
                e.Handled = true;
                return;
            }

            base.OnKeyDown (e);
        }

        /// <inheritdoc/>
        protected override void OnMouseLeave (EventArgs e)
        {
            base.OnMouseLeave (e);

            Tabs.HoveredIndex = -1;
        }

        /// <inheritdoc/>
        protected override void OnMouseMove (MouseEventArgs e)
        {
            base.OnMouseMove (e);

            var hover_tab = GetTabAtLocation (e.Location);
            Tabs.HoveredIndex = hover_tab is null ? -1 : Tabs.IndexOf (hover_tab);
        }

        /// <inheritdoc/>
        protected override void OnLayout (LayoutEventArgs e)
        {
            base.OnLayout (e);

            // Settle the wrap (including the strip's own height) during the LAYOUT phase so the
            // first painted frame is already correct; growing the strip mid-paint leaves wrapped
            // rows clipped outside the current back buffer until the next frame.
            LayoutTabs ();
        }

        /// <inheritdoc/>
        protected override void OnPaintBackground (PaintEventArgs e)
        {
            // See-through over a tab control that draws its own tabs (TabControl.PaintsOwnTabs).
            if (OwnerTabControl is { PaintsOwnTabs: true }) {
                e.Render.Clear ();
                return;
            }

            base.OnPaintBackground (e);
        }

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            base.OnPaint (e);

            // Kept for paths that paint without a preceding layout pass (cheap and idempotent).
            LayoutTabs ();

            RenderManager.Render (this, e);
        }

        /// <summary>
        /// Raises the SelectedTabChanged event.
        /// </summary>
        protected virtual void OnSelectedTabChanged (EventArgs e) => SelectedTabChanged?.Invoke (this, e);

        /// <summary>
        /// Raised when the selected tab changes.
        /// </summary>
        public event EventHandler? SelectedTabChanged;

        private void SelectNextTab (bool forward, bool end, bool wrap)
        {
            if (!end) {
                var index = FindNextTab (SelectedIndex, forward, wrap);

                if (index != -1)
                    SelectedIndex = index;

                return;
            }

            if (forward) {
                var index = FindNextTab (Tabs.Count, false, false);

                if (index != -1)
                    SelectedIndex = index;

                return;
            }

            if (!forward) {
                var index = FindNextTab (-1, true, false);

                if (index != -1)
                    SelectedIndex = index;

                return;
            }
        }

        /// <inheritdoc/>
        public override ControlStyle Style { get; } = new ControlStyle (DefaultStyle);

        /// <summary>
        /// Gets or sets the index of the currently selected tab.
        /// </summary>
        public int SelectedIndex {
            get => Tabs.SelectedIndex;
            set {
                if (Tabs.SelectedIndex == value)
                    return;

                // Validate up front. The owner's veto below raises its cancelable Deselecting, and
                // throwing after that would leave handlers having seen a change that never happened.
                Tabs.ValidateIndex (value);

                // The owner gets its veto -- and with it the chance to raise Deselecting/Deselected
                // while this strip is still on the outgoing tab -- before anything moves. An empty
                // collection has no outgoing tab (designer code emits SelectedIndex = 0 before the
                // tabs exist), so there is nothing to announce and nothing to cancel.
                if (Tabs.Count > 0 && SelectionChanging?.Invoke (value) == false)
                    return;

                Tabs.SelectedIndex = value;
                OnSelectedTabChanged (EventArgs.Empty);

                // Over several rows, the selected tab's row moves next to the page.
                if (RowCount > 1)
                    PerformLayout ();

                EnsureTabVisible (value);
                Invalidate ();
            }
        }

        /// <summary>
        /// Gets or sets the currently selected tab.
        /// </summary>
        public TabStripItem? SelectedTab {
            get => SelectedIndex >= 0 ? Tabs[SelectedIndex] : null;
            set {
                if (value is null) {
                    SelectedIndex = -1;
                    return;
                }

                var index = Tabs.IndexOf (value);

                if (index == -1)
                    throw new ArgumentException ("Item is not part of this list");

                SelectedIndex = index;
            }
        }

        /// <summary>
        /// Gets the collection of tabs contained by this TabStrip.
        /// </summary>
        public TabStripItemCollection Tabs { get; }
    }
}
