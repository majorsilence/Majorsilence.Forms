using System.Drawing;
using SkiaSharp;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Represents a class that can render a DataGridView.
    /// </summary>
    public class DataGridViewRenderer : Renderer<DataGridView>
    {
        // Stands in for a trailing space so the layout counts it (see RenderCell).
        private const char NoBreakSpace = '\u00A0';

        /// <inheritdoc/>
        protected override void Render (DataGridView control, PaintEventArgs e)
        {
            var content = control.GetContentArea ();

            e.Canvas.Save ();
            e.Canvas.Clip (content);

            // Draw column headers (a grid that is still empty, with no columns or rows, shows only its background)
            if (control.ColumnHeadersVisible && (control.Columns.Count > 0 || control.Rows.Count > 0))
                RenderColumnHeaders (control, e, content);

            // Draw rows
            RenderRows (control, e, content);

            // Right of the last column is the grid's background too, beside the header band and every row,
            // as upstream paints it. Right-pinned columns run to the edge, so they leave no such band. A grid
            // with no BackgroundColor (RadGridView: Telerik's grid is blank there, header band and selected
            // row stopping at the last column) shows its own background, as it does below the last row.
            if (control.Columns.Count > 0 && control.RightPinnedColumnsWidth == 0) {
                var columns_right = content.Left + (control.RowHeadersVisible ? control.ScaledRowHeadersWidth : 0)
                    + control.TotalColumnsWidth - control.HorizontalScrollOffset;
                var band = control.BackgroundColor.IsEmpty ? control.ThemePalette?.Background ?? control.GetEffectiveBackgroundColor () : ToSK (control.BackgroundColor);

                if (columns_right < content.Right)
                    e.Canvas.FillRectangle (new Rectangle (columns_right, content.Top, content.Right - columns_right, content.Height), band);
            }

            e.Canvas.Restore ();
        }

        /// <summary>
        /// Renders the column headers.
        /// </summary>
        protected virtual void RenderColumnHeaders (DataGridView control, PaintEventArgs e, Rectangle contentArea)
        {
            var header_height = control.ScaledHeaderHeight;
            var row_header_offset = control.RowHeadersVisible ? control.ScaledRowHeadersWidth : 0;
            var y = contentArea.Top;
            var left0 = contentArea.Left + row_header_offset;
            var left_width = control.FrozenColumnsWidth;
            var right_width = control.RightPinnedColumnsWidth;
            var left_end = left0 + left_width;
            var right_start = contentArea.Right - right_width;

            // Draw header background
            var header_rect = new Rectangle (contentArea.Left, y, contentArea.Width, header_height);
            var palette = control.ThemePalette;
            var header_bg = ThemedHeaders (control) ? Color.FromArgb (255, 255, 255)
                : control.ColumnHeadersDefaultCellStyle.BackgroundPaintColor ?? palette?.HeaderBackground ?? DataGridView.DefaultColumnHeaderStyle.GetBackgroundColor ();
            e.Canvas.FillRectangle (header_rect, header_bg);

            // Draw row header corner cell
            if (control.RowHeadersVisible) {
                var corner_rect = new Rectangle (contentArea.Left, y, row_header_offset, header_height);
                e.Canvas.FillRectangle (corner_rect, header_bg);
                e.Canvas.DrawLine (corner_rect.Right - 1, corner_rect.Top, corner_rect.Right - 1, corner_rect.Bottom, HeaderLineColor (control, palette?.GridLine ?? DataGridView.DefaultColumnHeaderStyle.Border.Right.GetColor ()));
            }

            // Scrollable headers (clipped to the middle band), then pinned headers (left + right) on top.
            e.Canvas.Save ();
            e.Canvas.Clip (new Rectangle (left_end, y, Math.Max (0, right_start - left_end), header_height));
            for (var i = 0; i < control.Columns.Count; i++)
                if (control.Columns[i].Visible && !control.Columns[i].Frozen && !control.Columns[i].PinnedRight)
                    RenderColumnHeaderAt (control, i, y, header_height, e);
            e.Canvas.Restore ();

            if (left_width > 0) {
                e.Canvas.Save ();
                e.Canvas.Clip (new Rectangle (left0, y, left_width, header_height));
                for (var i = 0; i < control.Columns.Count; i++)
                    if (control.Columns[i].Visible && control.Columns[i].Frozen)
                        RenderColumnHeaderAt (control, i, y, header_height, e);
                e.Canvas.Restore ();
            }

            if (right_width > 0) {
                e.Canvas.Save ();
                e.Canvas.Clip (new Rectangle (right_start, y, right_width, header_height));
                for (var i = 0; i < control.Columns.Count; i++)
                    if (control.Columns[i].Visible && control.Columns[i].PinnedRight)
                        RenderColumnHeaderAt (control, i, y, header_height, e);
                e.Canvas.Restore ();
            }

            // Draw header bottom border
            e.Canvas.DrawLine (contentArea.Left, y + header_height - 1, contentArea.Right, y + header_height - 1, HeaderLineColor (control, palette?.GridLine ?? DataGridView.DefaultColumnHeaderStyle.Border.Bottom.GetColor ()));

            RenderColumnRelocationFeedback (control, e);
        }

        /// <summary>
        /// Renders the feedback of a column header being dragged to a new position: a shadow of the
        /// header under the pointer and the insertion bar where it would land (DGV-23).
        /// </summary>
        /// <remarks>Upstream draws the same two shapes (DataGridView.Methods.cs, DrawColHeaderShadow), the
        /// bar in <see cref="SystemColors.HotTrack"/>.</remarks>
        protected virtual void RenderColumnRelocationFeedback (DataGridView control, PaintEventArgs e)
        {
            if (!control.GetColumnRelocationFeedback (out var shadow, out var insertion_bar))
                return;

            e.Canvas.FillRectangle (shadow, SystemColors.ControlDark.ToSKColor ().WithAlpha (0x80).ToDrawingColor ());

            if (!insertion_bar.IsEmpty)
                e.Canvas.FillRectangle (insertion_bar, SystemColors.HotTrack.ToPaintColor ());
        }

        // Renders a single column header at its frozen-aware device position.
        private void RenderColumnHeaderAt (DataGridView control, int columnIndex, int y, int header_height, PaintEventArgs e)
        {
            var column = control.Columns[columnIndex];
            var col_width = control.LogicalToDeviceUnits (column.Width);
            var cell_rect = new Rectangle (control.GetColumnDeviceLeft (columnIndex), y, col_width, header_height);
            column.HeaderBounds = cell_rect;
            RenderColumnHeader (control, column, columnIndex, cell_rect, e);
        }

        /// <summary>
        /// Renders a single column header.
        /// </summary>
        protected virtual void RenderColumnHeader (DataGridView control, DataGridViewColumn column, int columnIndex, Rectangle bounds, PaintEventArgs e)
        {
            // Draw right border (a theme palette without vertical lines leaves the headers undivided)
            var palette = control.ThemePalette;
            if (palette is null || palette.VerticalGridLines)
                e.Canvas.DrawLine (bounds.Right - 1, bounds.Top, bounds.Right - 1, bounds.Bottom, HeaderLineColor (control, palette?.GridLine ?? Theme.BorderLowColor));

            // Draw text, reserving room on the right for any glyphs (sort/filter funnel) a subclass draws.
            // The 6px padding scales, as the glyph room does: unscaled, a caption at 200% ran 2px into the
            // filter button a subclass keeps 26 (scaled) of its 30 for.
            var text_bounds = bounds;
            text_bounds.Inflate (-control.LogicalToDeviceUnits (6), 0);
            var right_inset = HeaderRightInset (control, column);
            if (right_inset > 0)
                text_bounds.Width = Math.Max (0, text_bounds.Width - right_inset);

            var fg = ThemedHeaders (control) ? SystemColors.ControlText.ToPaintColor ()
                : control.ColumnHeadersDefaultCellStyle.ForegroundPaintColor ?? palette?.HeaderForeground ?? DataGridView.DefaultColumnHeaderStyle.GetForegroundColor ();
            var fallback = control.HeaderFallbackFont ();
            var font = control.ColumnHeadersDefaultCellStyle.Font ?? fallback.Typeface;
            var font_size = control.ColumnHeadersDefaultCellStyle.FontSize ?? fallback.Size;

            // The header CELL's value, which HeaderText is a view of (DGV-24) -- in any type, as upstream paints it.
            // Wrapped onto further lines when headers wrap (upstream's default), unless this renderer ends a
            // caption that does not fit with an ellipsis instead.
            // A header that does not wrap ends a caption too long for it with an ellipsis, as upstream's
            // single-line header (TextFormatFlags.EndEllipsis) does; it used to be cut off mid-letter.
            var scaled_size = control.LogicalToDeviceUnits (font_size);
            var wraps = control.HeaderWraps && !HeaderTextEllipsis;
            var caption = column.HeaderDisplayText;

            // Wrapped between words only, as upstream's header text: a word too wide keeps a line to itself.
            int? max_lines = 1;

            if (control.UsesUpstreamHeaders) {
                DrawUpstreamCaption (control, column, bounds, caption, font, scaled_size, fg, e);
            } else if (wraps) {
                caption = DataGridView.BreakBetweenWords (caption, font, scaled_size, text_bounds.Width, out var layout_width, breakAll: true);
                text_bounds.Width = layout_width;

                // Only the lines the band holds whole, aligned as the caption asks: upstream draws a wrapped caption
                // taller than its header as just its first line(s), level with the other captions. All of it, the
                // first line rode up out of line and a sliver of the next showed beneath.
                var line = (int) TextMeasurer.MeasureText ("X", font, scaled_size).Height;
                max_lines = line > 0 ? Math.Max (1, text_bounds.Height / line) : null;
                caption = FirstLines (caption, max_lines);
            }

            if (!control.UsesUpstreamHeaders)
                e.Canvas.DrawText (caption, font, scaled_size, text_bounds, fg, column.HeaderAlignment, maxLines: max_lines, ellipsis: HeaderTextEllipsis || !control.HeaderWraps);

            // Draw sort indicator
            if (column.SortOrder != SortOrder.None)
                RenderSortGlyph (e, bounds, column.SortOrder, fg);

            // Hand the header cell its turn. WinForms grids put custom header rendering in
            // DataGridViewCell.Paint, and a subclass overriding it is otherwise never reached -- this
            // library's own extension point is the renderer, which ported code does not know about.
            // The default drawing above has already happened, so an override overlays it.
            column.HeaderCell?.Paint (
                e.Graphics,
                e.ClipRectangle,
                bounds,
                -1,                                   // -1 is WinForms' row index for a column header
                DataGridViewElementStates.Visible,
                column.HeaderCell.Value,
                column.HeaderDisplayText,
                errorText: null,
                column.HeaderCell.InheritedStyle,
                new DataGridViewAdvancedBorderStyle (),
                DataGridViewPaintParts.All);
        }

        // The lines of a broken caption the header holds. Dropped before drawing rather than left to maxLines: a one-line
        // layout does not wrap, and draws the line break it is given as a glyph ("REMAIN»Q").
        private static string FirstLines (string caption, int? count)
        {
            if (count is not { } n)
                return caption;

            var lines = caption.Split ('\n');
            return lines.Length <= n ? caption : string.Join ("\n", lines, 0, n);
        }

        // Upstream's header caption (DataGridViewColumnHeaderCell): inside the 1px border and 2px margins, inset by GDI's
        // padding, and on a sortable column 19px short of the right for the sort glyph when the caption still fits in what
        // is left; clipped to the cell, so a word too wide for its header is cut ("Approv") rather than running into the
        // next one.
        private void DrawUpstreamCaption (DataGridView control, DataGridViewColumn column, Rectangle bounds, string caption,
            SKTypeface font, int scaledSize, Color colour, PaintEventArgs e)
        {
            var gdi = DataGridView.GdiTextPadding (control.HeaderMeasureFont ());
            var inset = control.LogicalToDeviceUnits (DataGridView.UpstreamHeaderTextMargin + gdi / 2);
            var text_bounds = new Rectangle (bounds.Left + inset, bounds.Top, Math.Max (0, bounds.Width - control.LogicalToDeviceUnits (DataGridView.UpstreamHeaderBorder) - 2 * inset), bounds.Height);

            if (column.SortMode != DataGridViewColumnSortMode.NotSortable) {
                var narrower = text_bounds.Width - control.LogicalToDeviceUnits (DataGridView.UpstreamSortGlyphRoom);
                var fits = narrower > 0 && TextFits (caption, font, scaledSize, narrower, text_bounds.Height, control.HeaderWraps);

                if (fits)
                    text_bounds.Width = narrower;
            }

            var max_lines = (int?) 1;

            if (control.HeaderWraps) {
                caption = DataGridView.BreakBetweenWords (caption, font, scaledSize, text_bounds.Width, out _, breakAll: true);
                var line = (int) TextMeasurer.MeasureText ("X", font, scaledSize).Height;
                max_lines = line > 0 ? Math.Max (1, text_bounds.Height / line) : null;
                caption = FirstLines (caption, max_lines);
            }

            e.Canvas.Save ();
            e.Canvas.ClipRect (new SKRect (bounds.Left, bounds.Top, bounds.Right - control.LogicalToDeviceUnits (DataGridView.UpstreamHeaderBorder), bounds.Bottom));
            e.Canvas.DrawText (caption, font, scaledSize, text_bounds, colour, column.HeaderAlignment, maxLines: max_lines, ellipsis: !control.HeaderWraps);
            e.Canvas.Restore ();
        }

        // Whether a caption fits a width: on one line, or wrapped between words within the height, no word wider than it.
        private static bool TextFits (string caption, SKTypeface font, int size, int width, int height, bool wraps)
        {
            if (!wraps)
                return TextMeasurer.MeasureText (caption, font, size).Width <= width;

            var broken = DataGridView.BreakBetweenWords (caption, font, size, width, out var layout_width);
            if (layout_width > width)
                return false;

            return TextMeasurer.MeasureText (broken, font, size, new Size (width, int.MaxValue)).Height <= height;
        }

        /// <summary>
        /// Renders the sort direction glyph.
        /// </summary>
        internal virtual void RenderSortGlyph (PaintEventArgs e, Rectangle bounds, SortOrder sortOrder, Color color)
        {
            var glyph_size = 6;
            var glyph_x = bounds.Right - glyph_size - 8;
            var glyph_y = bounds.Top + (bounds.Height - glyph_size) / 2;

            using var path = new SKPath ();

            if (sortOrder == SortOrder.Ascending) {
                path.MoveTo (glyph_x, glyph_y + glyph_size);
                path.LineTo (glyph_x + glyph_size / 2, glyph_y);
                path.LineTo (glyph_x + glyph_size, glyph_y + glyph_size);
                path.Close ();
            } else {
                path.MoveTo (glyph_x, glyph_y);
                path.LineTo (glyph_x + glyph_size / 2, glyph_y + glyph_size);
                path.LineTo (glyph_x + glyph_size, glyph_y);
                path.Close ();
            }

            using var paint = new SKPaint { Color = color.ToSKColor (), IsAntialias = true };
            e.Canvas.DrawPath (path, paint);
        }

        /// <summary>
        /// Renders the data rows.
        /// </summary>
        protected virtual void RenderRows (DataGridView control, PaintEventArgs e, Rectangle contentArea)
        {
            var header_offset = control.RowsTopOffset;
            var y = contentArea.Top + header_offset;

            // RowCountWithNewRow: the uncommitted new row is laid out and painted after the last row
            // while AllowUserToAddRows shows one (W6 mechanisms).
            for (var i = control.FirstDisplayedScrollingRowIndex; i < control.RowCountWithNewRow; i++) {
                if (y >= contentArea.Bottom)
                    break;

                var row = control.Rows[i];
                var row_height = control.RowDeviceHeight (i);

                // A hidden row paints nothing and takes no space (DGV-20). Its Bounds are cleared so a
                // stale rectangle from when it was visible cannot be hit-tested or drawn into.
                if (row_height == 0) {
                    row.Bounds = Rectangle.Empty;
                    continue;
                }

                var row_rect = new Rectangle (contentArea.Left, y, contentArea.Width, Math.Min (row_height, contentArea.Bottom - y));

                row.Bounds = row_rect;

                RenderRow (control, row, i, row_rect, e);

                y += row_height;
            }

            // Below the last row is the grid's BACKGROUND, not more grid: ControlDark by default, as
            // upstream (DGV-22). An empty BackgroundColor leaves the theme's colour there. A grid with
            // nothing in it draws no header band either (see Render), so all of it is background.
            if (control.Columns.Count == 0 && control.Rows.Count == 0)
                y = contentArea.Top;

            if (!control.BackgroundColor.IsEmpty && y < contentArea.Bottom)
                e.Canvas.FillRectangle (new Rectangle (contentArea.Left, y, contentArea.Width, contentArea.Bottom - y), ToSK (control.BackgroundColor));
            else if (control.ThemePalette is { } palette && y < contentArea.Bottom)
                e.Canvas.FillRectangle (new Rectangle (contentArea.Left, y, contentArea.Width, contentArea.Bottom - y), palette.Background);
        }

        /// <summary>
        /// Renders a single row.
        /// </summary>
        protected virtual void RenderRow (DataGridView control, DataGridViewRow row, int rowIndex, Rectangle bounds, PaintEventArgs e)
        {
            var paint_parts = DataGridViewPaintParts.All;

            // RowPrePaint (WinForms): raised before anything of the row is drawn. A handler can draw the
            // row itself -- optionally composing with the grid's own painting through e.PaintCells /
            // e.PaintHeader -- and set Handled to suppress the default rendering below.
            if (control.HasRowPrePaintHandlers) {
                var pre = new DataGridViewRowPrePaintEventArgs (rowIndex) {
                    Graphics = new Majorsilence.Forms.Drawing.Graphics (e.Render),
                    ClipBounds = e.ClipRectangle,
                    RowBounds = bounds,
                    State = row.State,
                    ErrorText = row.ErrorText,
                    InheritedRowStyle = row.InheritedStyle,
                    IsFirstDisplayedRow = rowIndex == control.FirstDisplayedScrollingRowIndex,
                    IsLastVisibleRow = rowIndex == control.Rows.Count - 1
                };

                pre.PaintCellsCallback = (clip, parts) => RenderRowCells (control, row, rowIndex, bounds, e, parts);
                pre.PaintHeaderCallback = _ => RenderRowHeaderBand (control, row, rowIndex, bounds, e);

                if (control.RaiseRowPrePaint (pre))
                    return;

                paint_parts = pre.PaintParts;
            }

            // Determine background color from cell styles
            Color? bg = null;
            var palette = control.ThemePalette;

            // row.Selected, not SelectedRowIndex: the index is the CURRENT cell, and painting from it
            // is what made Row.Selected and MultiSelect invisible (DGV-14). The colour comes from the
            // themable selection style, so a CSS theme still drives it.
            if (control.IsRowPaintedSelected (rowIndex))
                bg = palette?.SelectionBackground ?? control.SelectionBackgroundFallback;
            else if (control.HoveredRowIndex == rowIndex)
                bg = palette?.HoverRow ?? Theme.ControlMidColor;
            else if (!row.DefaultCellStyle.BackColor.IsEmpty)
                // A row-level DefaultCellStyle back color outranks the alternating-row stripe (WinForms
                // style precedence), so per-row highlighting set on the row itself actually shows.
                bg = ToSK (row.DefaultCellStyle.BackColor);
            else if (rowIndex % 2 == 1 && control.AlternatingRowColorsEnabled && control.AlternatingRowsDefaultCellStyle.BackgroundColor.HasValue)
                bg = control.AlternatingRowsDefaultCellStyle.BackgroundColor.Value.ToPaintColor ();
            else if (rowIndex % 2 == 1 && control.AlternatingRowColorsEnabled)
                bg = palette?.AlternatingRow ?? DataGridView.DefaultAlternatingRowStyle.BackgroundPaintColor ?? AlternatingRowColor ();
            else if (control.DefaultCellStyle.BackgroundPaintColor.HasValue)
                bg = control.DefaultCellStyle.BackgroundPaintColor.Value;
            else if (palette is not null)
                bg = palette.Background;

            if (bg.HasValue && paint_parts.HasFlag (DataGridViewPaintParts.Background))
                e.Canvas.FillRectangle (bounds, bg.Value);

            // Let subclasses apply row-level formatting (clears + sets per-cell styles for this frame).
            control.RaiseRowFormatting (row, rowIndex);

            // Draw row header
            RenderRowHeaderBand (control, row, rowIndex, bounds, e);

            RenderRowCells (control, row, rowIndex, bounds, e, paint_parts);

            // Draw row bottom border -- the horizontal grid line. Suppressed when the grid's advanced
            // border style says the cells have no bottom edge (CellBorderStyle.None / *Vertical).
            if (paint_parts.HasFlag (DataGridViewPaintParts.Border)
                && control.AdvancedCellBorderStyle.Bottom != DataGridViewAdvancedCellBorderStyle.None)
                e.Canvas.DrawLine (bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1, BorderColor (control, control.AdvancedCellBorderStyle.Bottom));

            // Post-paint hook (WinForms RowPostPaint), after the row's cells and border are drawn.
            if (control.HasRowPostPaintHandlers) {
                var post = new DataGridViewRowPostPaintEventArgs (rowIndex) {
                    Graphics = new Majorsilence.Forms.Drawing.Graphics (e.Render),
                    ClipBounds = e.ClipRectangle,
                    RowBounds = bounds,
                    State = row.State,
                    ErrorText = row.ErrorText,
                    InheritedRowStyle = row.InheritedStyle,
                    IsFirstDisplayedRow = rowIndex == control.FirstDisplayedScrollingRowIndex,
                    IsLastVisibleRow = rowIndex == control.Rows.Count - 1
                };

                post.PaintCellsCallback = (clip, parts) => RenderRowCells (control, row, rowIndex, bounds, e, parts);
                post.PaintHeaderCallback = _ => RenderRowHeaderBand (control, row, rowIndex, bounds, e);

                control.RaiseRowPostPaint (post);
            }
        }

        // Draws the row's header cell band, when row headers are visible.
        private void RenderRowHeaderBand (DataGridView control, DataGridViewRow row, int rowIndex, Rectangle bounds, PaintEventArgs e)
        {
            if (!control.RowHeadersVisible)
                return;

            var rh_rect = new Rectangle (bounds.Left, bounds.Top, control.ScaledRowHeadersWidth, bounds.Height);
            RenderRowHeader (control, row, rowIndex, rh_rect, e);
        }

        /// <summary>
        /// Draws the row's data cells. Scrollable columns are clipped to the middle band; pinned columns
        /// (left + right) are drawn last (on top) so they stay put and never reveal scrolled content.
        /// </summary>
        private void RenderRowCells (DataGridView control, DataGridViewRow row, int rowIndex, Rectangle bounds, PaintEventArgs e, DataGridViewPaintParts paintParts)
        {
            var left0 = bounds.Left + (control.RowHeadersVisible ? control.ScaledRowHeadersWidth : 0);
            var left_width = control.FrozenColumnsWidth;
            var right_width = control.RightPinnedColumnsWidth;
            var left_end = left0 + left_width;
            var right_start = bounds.Right - right_width;

            e.Canvas.Save ();
            e.Canvas.Clip (new Rectangle (left_end, bounds.Top, Math.Max (0, right_start - left_end), bounds.Height));
            for (var i = 0; i < control.Columns.Count; i++)
                if (control.Columns[i].Visible && !control.Columns[i].Frozen && !control.Columns[i].PinnedRight)
                    RenderRowCell (control, row, rowIndex, i, bounds, e, paintParts);
            e.Canvas.Restore ();

            if (left_width > 0) {
                e.Canvas.Save ();
                e.Canvas.Clip (new Rectangle (left0, bounds.Top, left_width, bounds.Height));
                for (var i = 0; i < control.Columns.Count; i++)
                    if (control.Columns[i].Visible && control.Columns[i].Frozen)
                        RenderRowCell (control, row, rowIndex, i, bounds, e, paintParts);
                e.Canvas.Restore ();
            }

            if (right_width > 0) {
                e.Canvas.Save ();
                e.Canvas.Clip (new Rectangle (right_start, bounds.Top, right_width, bounds.Height));
                for (var i = 0; i < control.Columns.Count; i++)
                    if (control.Columns[i].Visible && control.Columns[i].PinnedRight)
                        RenderRowCell (control, row, rowIndex, i, bounds, e, paintParts);
                e.Canvas.Restore ();
            }
        }

        // Draws a single data cell at its frozen-aware device position.
        private void RenderRowCell (DataGridView control, DataGridViewRow row, int rowIndex, int columnIndex, Rectangle bounds, PaintEventArgs e, DataGridViewPaintParts paintParts)
        {
            var column = control.Columns[columnIndex];
            var col_width = control.LogicalToDeviceUnits (column.Width);
            var cell_rect = new Rectangle (control.GetColumnDeviceLeft (columnIndex), bounds.Top, col_width, bounds.Height);

            if (columnIndex < row.Cells.Count)
                row.Cells[columnIndex].Bounds = cell_rect;

            // Formatting pass: the subclass hook plus the WinForms CellFormatting event, resolving the
            // display text and any style the handler applied for this frame only.
            var formatted = control.ApplyCellFormatting (row, rowIndex, columnIndex, out var handler_style);

            var the_cell = columnIndex < row.Cells.Count ? row.Cells[columnIndex] : null;
            var cell_value = formatted ?? the_cell?.FormattedTextOverride ?? the_cell?.Value?.ToString () ?? string.Empty;

            // The CASCADED style -- grid, column, rows, alternating rows, row, cell -- not the cell's own.
            // InheritedStyle was computed correctly and handed to handlers, but painting read cell.Style,
            // so column.DefaultCellStyle.Alignment/BackColor and the selection colours did nothing
            // (DGV-21). The handler's style still lays over it, for this frame only.
            var cell_style = MergeFormattingStyle (WithInherited (the_cell), handler_style);

            // CellPainting (WinForms): a handler can draw the cell itself, call back into the grid's
            // default painting for the parts it does not draw, and set Handled to suppress the rest.
            if (control.HasCellPaintingHandlers) {
                var args = new DataGridViewCellPaintingEventArgs (columnIndex, rowIndex) {
                    Graphics = new Majorsilence.Forms.Drawing.Graphics (e.Render),
                    ClipBounds = e.ClipRectangle,
                    CellBounds = cell_rect,
                    Value = the_cell?.Value,
                    FormattedValue = cell_value,
                    ErrorText = the_cell?.ErrorText ?? string.Empty,
                    // The cell's state flags, which a handler reads to paint selection or read-only
                    // differently (W6.2 sweep).
                    State = DataGridViewElementStates.Visible | DataGridViewElementStates.Displayed
                        | (the_cell?.Selected == true ? DataGridViewElementStates.Selected : DataGridViewElementStates.None)
                        | (the_cell?.ReadOnly == true ? DataGridViewElementStates.ReadOnly : DataGridViewElementStates.None),
                    CellStyle = the_cell?.InheritedStyle,
                    PaintParts = paintParts
                };

                args.PaintCallback = (rect, parts) => RenderCell (control, column, cell_value, rowIndex, columnIndex, rect, cell_style, e, parts);

                if (control.RaiseCellPainting (args))
                    return;

                paintParts = args.PaintParts;
                cell_value = args.FormattedValue?.ToString () ?? cell_value;
            }

            // Route through the 8-argument overload for the everyday all-parts case so existing renderer
            // subclasses that override it keep being called.
            if (paintParts == DataGridViewPaintParts.All)
                RenderCell (control, column, cell_value, rowIndex, columnIndex, cell_rect, cell_style, e);
            else
                RenderCell (control, column, cell_value, rowIndex, columnIndex, cell_rect, cell_style, e, paintParts);
        }

        // The cell's own ControlStyle with its InheritedStyle's set values laid over it: colours, font,
        // alignment, wrap mode, padding and the selection colours. A new object each paint, so nothing
        // on the cell is mutated.
        // Internal so the grid's content-bounds geometry measures with the font and alignment painting uses.
        internal static ControlStyle? WithInherited (DataGridViewCell? cell)
        {
            if (cell is null)
                return null;

            var inherited = cell.InheritedStyle;
            var merged = new ControlStyle (cell.Style) {
                BackgroundColor = cell.Style.BackgroundColor,
                ForegroundColor = cell.Style.ForegroundColor,
                Font = cell.Style.Font,
                FontSize = cell.Style.FontSize,
                Alignment = cell.Style.Alignment,
                WrapMode = cell.Style.WrapMode,
                Padding = cell.Style.Padding,
                SelectionBackColor = cell.Style.SelectionBackColor,
                SelectionForeColor = cell.Style.SelectionForeColor,
            };

            if (!inherited.BackColor.IsEmpty)
                merged.BackColor = inherited.BackColor;

            if (!inherited.ForeColor.IsEmpty)
                merged.ForeColor = inherited.ForeColor;

            if (inherited.Font is { } font) {
                merged.Font = font.GetSKTypeface ();
                merged.FontSize = (int)System.Math.Round (font.PixelSize);
            }

            if (inherited.Alignment != DataGridViewContentAlignment.NotSet)
                merged.Alignment = inherited.Alignment;

            if (inherited.WrapMode != DataGridViewTriState.NotSet)
                merged.WrapMode = inherited.WrapMode;

            if (inherited.Padding != Padding.Empty)
                merged.Padding = inherited.Padding;

            if (!inherited.SelectionBackColor.IsEmpty)
                merged.SelectionBackColor = inherited.SelectionBackColor;

            if (!inherited.SelectionForeColor.IsEmpty)
                merged.SelectionForeColor = inherited.SelectionForeColor;

            // A link cell paints its text in its link colour. LinkColor, VisitedLinkColor and
            // LinkVisited were stored and read by nothing, so a DataGridViewLinkCell was drawn exactly
            // like a text cell -- the whole visible difference between the two types was missing.
            //
            // Applied LAST so an explicit cell or inherited ForeColor still wins: an application that
            // has coloured a particular cell means it, and upstream's link colours are a default for
            // the type rather than an override of the style.
            if (cell is DataGridViewLinkCell link && cell.Style.ForegroundColor is null && inherited.ForeColor.IsEmpty) {
                // ActiveLinkColor wins while the cell is held down -- the pressed state outranks
                // visited, because it describes what is happening now rather than what happened
                // before. It was stored and read by nothing (DGV-43).
                var colour = link.DataGridView?.IsPressedCell (link.RowIndex, link.ColumnIndex) == true ? link.ActiveLinkColor
                    : link.LinkVisited ? link.VisitedLinkColor
                    : link.LinkColor;

                if (!colour.IsEmpty)
                    merged.ForeColor = colour;
            }

            return merged;
        }

        // Overlays the colors/font a CellFormatting handler set (System.Drawing-typed) onto the cell's own
        // style, for this paint only -- the cell object itself is never mutated.
        private static ControlStyle? MergeFormattingStyle (ControlStyle? cellStyle, DataGridViewCellStyle? handlerStyle)
        {
            if (handlerStyle is null
                || (handlerStyle.BackColor.IsEmpty && handlerStyle.ForeColor.IsEmpty && handlerStyle.Font is null))
                return cellStyle;

            var merged = new ControlStyle (cellStyle!) {
                BackgroundColor = cellStyle?.BackgroundColor,
                ForegroundColor = cellStyle?.ForegroundColor,
                Font = cellStyle?.Font,
                FontSize = cellStyle?.FontSize,
                Alignment = cellStyle?.Alignment ?? DataGridViewContentAlignment.NotSet,
                WrapMode = cellStyle?.WrapMode ?? DataGridViewTriState.NotSet,
                Padding = cellStyle?.Padding ?? Padding.Empty,
                SelectionBackColor = cellStyle?.SelectionBackColor ?? System.Drawing.Color.Empty,
                SelectionForeColor = cellStyle?.SelectionForeColor ?? System.Drawing.Color.Empty,
            };

            if (!handlerStyle.BackColor.IsEmpty)
                merged.BackColor = handlerStyle.BackColor;

            if (!handlerStyle.ForeColor.IsEmpty)
                merged.ForeColor = handlerStyle.ForeColor;

            if (handlerStyle.Font is { } font) {
                merged.Font = font.GetSKTypeface ();
                // Pixels, not points -- see the note on Control.Font's setter.
                merged.FontSize = (int)System.Math.Round (font.PixelSize);
            }

            return merged;
        }

        // Logical width of the strip a row header keeps for its glyph when it also shows text: upstream's
        // icon plus a margin either side (DataGridViewRowHeaderCell: ICON_WIDTH 12, ICON_MARGINWIDTH 3).
        private const int RowHeaderGlyphStripWidth = 18;

        /// <summary>
        /// Renders a row header cell.
        /// </summary>
        protected virtual void RenderRowHeader (DataGridView control, DataGridViewRow row, int rowIndex, Rectangle bounds, PaintEventArgs e)
        {
            // A theme palette's row header cell has no fill of its own: the row's shows through it.
            var palette = control.ThemePalette;
            if (control.RowHeadersDefaultCellStyle.BackgroundColor is { } own_bg)
                e.Canvas.FillRectangle (bounds, own_bg.ToPaintColor ());
            else if (palette is null)
                e.Canvas.FillRectangle (bounds, DataGridView.DefaultRowHeaderStyle.GetBackgroundColor ());

            // Draw right border
            e.Canvas.DrawLine (bounds.Right - 1, bounds.Top, bounds.Right - 1, bounds.Bottom, palette?.GridLine ?? DataGridView.DefaultRowHeaderStyle.Border.Right.GetColor ());

            // The header cell's value -- the row-number idiom, row.HeaderCell.Value = (i + 1).ToString ().
            // Never painted before (DGV-24). Upstream puts the row's glyph in a strip at the left and the
            // text after it (DataGridViewRowHeaderCell.PaintPrivate), so with text present the glyphs
            // below move into that strip; without text they stay centred as they always were.
            var header_text = row.HeaderCell.Value?.ToString ();
            var has_text = !string.IsNullOrEmpty (header_text);
            var glyph_strip = has_text
                ? new Rectangle (bounds.Left, bounds.Top, Math.Min (bounds.Width, e.LogicalToDeviceUnits (RowHeaderGlyphStripWidth)), bounds.Height)
                : bounds;

            if (has_text) {
                var text_bounds = Rectangle.FromLTRB (glyph_strip.Right, bounds.Top, Math.Max (glyph_strip.Right, bounds.Right - e.LogicalToDeviceUnits (2)), bounds.Bottom);
                var fg = control.RowHeadersDefaultCellStyle.ForegroundPaintColor ?? DataGridView.DefaultRowHeaderStyle.GetForegroundColor ();
                var (ambient_font, ambient_size) = control.CellFallbackFont ();
                var font = control.RowHeadersDefaultCellStyle.Font ?? control.DefaultCellStyle.Font ?? ambient_font;
                var font_size = control.RowHeadersDefaultCellStyle.FontSize ?? control.DefaultCellStyle.FontSize ?? ambient_size;

                e.Canvas.DrawText (header_text!, font, control.LogicalToDeviceUnits (font_size), text_bounds, fg, ContentAlignment.MiddleLeft, maxLines: 1);
            }

            // ShowEditingIcon (W6 mechanisms): the row being edited carries the pencil upstream draws
            // in place of the current-row arrow.
            if (control.ShowEditingIcon && control.IsCurrentCellInEditMode && control.CurrentCellAddress.Y == rowIndex) {
                RenderEditingPencil (glyph_strip, e);
            }
            // Draw selection indicator triangle for the selected row
            else if (control.SelectedRowIndex == rowIndex) {
                var tri_size = 6;
                var tri_x = glyph_strip.Left + (glyph_strip.Width - tri_size) / 2;
                var tri_y = bounds.Top + (bounds.Height - tri_size) / 2;

                using var path = new SKPath ();
                path.MoveTo (tri_x, tri_y);
                path.LineTo (tri_x + tri_size, tri_y + tri_size / 2);
                path.LineTo (tri_x, tri_y + tri_size);
                path.Close ();

                using var paint = new SKPaint { Color = DataGridView.DefaultRowHeaderStyle.GetForegroundColor ().ToSKColor (), IsAntialias = true };
                e.Canvas.DrawPath (path, paint);
            }

            // The row's error glyph, in the header, when the grid shows row errors (W6 mechanisms).
            if (control.ShowRowErrors && !string.IsNullOrEmpty (control.ResolveRowErrorText (row, rowIndex)))
                RenderErrorGlyph (e, bounds);

            // The new row's header carries the asterisk upstream draws there (W6 mechanisms).
            if (row.IsNewRow)
                e.Canvas.DrawText ("*", bounds, control, ContentAlignment.MiddleCenter, maxLines: 1);
        }

        /// <summary>The box the editing pencil is drawn in, centred in a row header.</summary>
        internal static Rectangle EditingPencilBox (Rectangle headerBounds, int size)
            => new Rectangle (headerBounds.Left + (headerBounds.Width - size) / 2, headerBounds.Top + (headerBounds.Height - size) / 2, size, size);

        // A diagonal stroke from the box's bottom-left to its top-right, a short base for the nib and
        // a square tip at the top-right corner (the pixel the tests read).
        private static void RenderEditingPencil (Rectangle bounds, PaintEventArgs e)
        {
            var box = EditingPencilBox (bounds, e.LogicalToDeviceUnits (8));
            var unit = Math.Max (1, e.LogicalToDeviceUnits (1));

            using var paint = new SKPaint { Color = DataGridView.DefaultRowHeaderStyle.GetForegroundColor ().ToSKColor (), IsAntialias = false, StrokeWidth = unit, Style = SKPaintStyle.Stroke };
            e.Canvas.DrawLine (box.Left, box.Bottom - 1, box.Right - 1, box.Top, paint);
            e.Canvas.DrawLine (box.Left, box.Bottom - 1, box.Left + box.Width / 3, box.Bottom - 1, paint);

            using var tip = new SKPaint { Color = paint.Color, IsAntialias = false, Style = SKPaintStyle.Fill };
            e.Canvas.DrawRect (new SKRect (box.Right - unit, box.Top, box.Right, box.Top + unit), tip);
        }

        /// <summary>
        /// Renders a single cell.
        /// </summary>
        protected virtual void RenderCell (DataGridView control, DataGridViewColumn column, string value, int rowIndex, int columnIndex, Rectangle bounds, ControlStyle? cellStyle, PaintEventArgs e)
            => RenderCell (control, column, value, rowIndex, columnIndex, bounds, cellStyle, e, DataGridViewPaintParts.All);

        /// <summary>
        /// Renders the requested parts of a single cell. Called with less than
        /// <see cref="DataGridViewPaintParts.All"/> when a <see cref="DataGridView.CellPainting"/> or
        /// <see cref="DataGridView.RowPrePaint"/> handler asked the grid to draw only some parts.
        /// </summary>
        protected virtual void RenderCell (DataGridView control, DataGridViewColumn column, string value, int rowIndex, int columnIndex, Rectangle bounds, ControlStyle? cellStyle, PaintEventArgs e, DataGridViewPaintParts paintParts)
        {
            // Draw per-cell background if set
            var cell_bg = cellStyle?.BackgroundColor;

            if (cell_bg.HasValue && paintParts.HasFlag (DataGridViewPaintParts.Background)
                && !control.IsRowPaintedSelected (rowIndex) && control.HoveredRowIndex != rowIndex)
                e.Canvas.FillRectangle (bounds, cell_bg.Value.ToPaintColor ());

            // Draw the cell's borders as described by the grid's advanced (per-edge) border style.
            if (paintParts.HasFlag (DataGridViewPaintParts.Border))
                RenderCellBorders (control, control.AdvancedCellBorderStyle, bounds, e);

            // Draw cell selection for the cell and column modes: every selected cell is filled with the
            // selection colour, as a selected row is and as upstream fills them. It used to be outlined
            // only, which left the current cell of a grid in the default RowHeaderSelect looking
            // unselected. A cell style's own SelectionBackColor is painted over this further down.
            if (paintParts.HasFlag (DataGridViewPaintParts.SelectionBackground)
                && control.IsCellPaintedSelected (rowIndex, columnIndex))
                e.Canvas.FillRectangle (bounds, control.ThemePalette?.SelectionBackground ?? control.SelectionBackgroundFallback);

            if (!paintParts.HasFlag (DataGridViewPaintParts.ContentForeground)
                && !paintParts.HasFlag (DataGridViewPaintParts.ContentBackground))
                return;

            var text_bounds = bounds;
            text_bounds.Inflate (-4, 0);
            // Reserve room on the left for any glyph a subclass draws (e.g. a master-detail expander).
            var left_inset = CellLeftInset (control, column);
            if (left_inset > 0) {
                text_bounds.X += left_inset;
                text_bounds.Width = Math.Max (0, text_bounds.Width - left_inset);
            }

            // Padding insets the text, as upstream's cellStyle.Padding does (DGV-21).
            if (cellStyle is { } padded && padded.Padding != Padding.Empty) {
                text_bounds.X += padded.Padding.Left;
                text_bounds.Y += padded.Padding.Top;
                text_bounds.Width = Math.Max (0, text_bounds.Width - padded.Padding.Horizontal);
                text_bounds.Height = Math.Max (0, text_bounds.Height - padded.Padding.Vertical);
            }

            // Selected means SELECTED (W5.2b's predicates), not "is the current cell". The style
            // cascade's SelectionBackColor/SelectionForeColor win when set; a
            // `DataGridView::selection { color }` theme rule is the fallback; without either the cell
            // keeps its own colour on the highlight, as before.
            var in_selection = control.IsRowPaintedSelected (rowIndex) || control.IsCellPaintedSelected (rowIndex, columnIndex);

            if (in_selection && paintParts.HasFlag (DataGridViewPaintParts.SelectionBackground)
                && cellStyle is { } sel && !sel.SelectionBackColor.IsEmpty)
                e.Canvas.FillRectangle (bounds, ToSK (sel.SelectionBackColor));

            // A link keeps its link colour on the highlight, as upstream's link cell paints it.
            var is_link = rowIndex >= 0 && rowIndex < control.Rows.Count && columnIndex >= 0
                && columnIndex < control.Rows[rowIndex].Cells.Count && control.Rows[rowIndex].Cells[columnIndex] is DataGridViewLinkCell;

            var fg = in_selection && cellStyle is { } sel_fg_style && !sel_fg_style.SelectionForeColor.IsEmpty
                ? ToSK (sel_fg_style.SelectionForeColor)
                : in_selection && !is_link && (control.ThemePalette?.SelectionForeground ?? control.SelectionForegroundFallback) is { } selection_fg
                    ? selection_fg
                    : cellStyle?.ForegroundPaintColor ?? control.DefaultCellStyle.ForegroundPaintColor ?? control.ThemePalette?.Foreground ?? control.GetEffectiveForegroundColor ();
            var (ambient_font, ambient_size) = control.CellFallbackFont ();
            var font = cellStyle?.Font ?? control.DefaultCellStyle.Font ?? ambient_font;
            var font_size = cellStyle?.FontSize ?? control.DefaultCellStyle.FontSize ?? ambient_size;
            var scaled_font = control.LogicalToDeviceUnits (font_size);

            if (column is DataGridViewImageColumn image_col) {
                RenderImageCell (control, image_col, rowIndex, columnIndex, bounds, e);
            } else if (column.DisplaysAsImage) {
                // An image column that is not a DataGridViewImageColumn -- a Telerik-compat one has to
                // derive from GridViewDataColumn instead, to belong to RadGridView's Columns collection.
                RenderImageCellCore (control, column.ColumnImage, rowIndex, columnIndex, bounds, e);
            } else if (column is DataGridViewCheckBoxColumn || column.DisplaysAsCheckBox) {
                // The CELL's value through the column's TrueValue, not the formatted string: a "Y"/"N"
                // flag column never rendered checked, because the test was for "True"/"1" (DGV-25).
                var check_cell = rowIndex >= 0 && rowIndex < control.Rows.Count && columnIndex < control.Rows[rowIndex].Cells.Count
                    ? control.Rows[rowIndex].Cells[columnIndex]
                    : null;

                var cell_value = check_cell is not null ? check_cell.Value : value;

                RenderCheckBoxCell (e, bounds, DataGridView.CheckStateOf (column, cell_value, check_cell),
                    CellIsFlat (control, rowIndex, columnIndex));
            } else if (column is DataGridViewButtonColumn btn_col) {
                // The column's Text (not its header) when the column or the cell asks for it (W6).
                var btn_cell = CellAt (control, rowIndex, columnIndex) as DataGridViewButtonCell;
                var btn_text = btn_col.UseColumnTextForButtonValue || btn_cell is { UseColumnTextForButtonValue: true } ? btn_col.Text : value;
                RenderButtonCell (e, text_bounds, btn_text, font, scaled_font, fg, CellIsFlat (control, rowIndex, columnIndex));
            } else if (column.ButtonCaptionFor (value) is { } caption) {
                RenderButtonCell (e, text_bounds, caption, font, scaled_font, fg, CellIsFlat (control, rowIndex, columnIndex));
            } else if (column is DataGridViewComboBoxColumn combo_col
                && FieldUpstreamLook.Applies && !CellIsFlat (control, rowIndex, columnIndex) && ShowsComboButton (control, combo_col, rowIndex, columnIndex)) {
                RenderUpstreamComboBoxCell (e, bounds, value, font, scaled_font, fg);
            } else if (column is DataGridViewComboBoxColumn) {
                RenderComboBoxCell (e, text_bounds, value, font, scaled_font, fg, CellIsFlat (control, rowIndex, columnIndex),
                    showButton: ShowsComboButton (control, (DataGridViewComboBoxColumn)column, rowIndex, columnIndex));
            } else {
                // Alignment and wrapping from the cascade. The two alignment enums share their values, so
                // the cast is exact; WrapMode == True lifts the single-line cap.
                var alignment = cellStyle is { } aligned && aligned.Alignment != DataGridViewContentAlignment.NotSet
                    ? (ContentAlignment)(int)aligned.Alignment
                    : column.DefaultCellStyleAlignment;
                var max_lines = cellStyle is { WrapMode: DataGridViewTriState.True } ? null : CellTextMaxLines (column);

                // A link column's Text stands in for every link cell's value when asked (W6 mechanisms).
                if (column is DataGridViewLinkColumn link_col
                    && (link_col.UseColumnTextForLinkValue || CellAt (control, rowIndex, columnIndex) is DataGridViewLinkCell { UseColumnTextForLinkValue: true }))
                    value = link_col.Text;

                // A single-line cell ends what does not fit with an ellipsis, as upstream's text box cell
                // does (EndEllipsis whenever it is not wrapping); clipping mid-letter hid that it was cut.
                // Trailing spaces count towards the width, as GDI's do: a value padded to its column's width (a
                // fixed-length CHAR column) runs past the cell and ends in an ellipsis upstream. The layout here
                // let trailing spaces hang past the edge, so the padded value fitted and showed none.
                if (max_lines == 1 && value is { Length: > 0 } && char.IsWhiteSpace (value[^1])) {
                    var trimmed = value.TrimEnd ();
                    value = trimmed + new string (NoBreakSpace, value.Length - trimmed.Length);
                }

                e.Canvas.DrawText (value, font, scaled_font, text_bounds, fg, alignment, maxLines: max_lines, ellipsis: max_lines == 1);

                // A link cell is underlined as well as coloured. LinkBehavior was stored on both the
                // cell and the column and read by neither, so every link cell drew without one
                // whatever either said (DGV-43). Hover is not tracked per cell here, so HoverUnderline
                // resolves to "not underlined" -- stated in the finding rather than faked.
                if (LinkCellUnderlines (control, column, rowIndex, columnIndex)) {
                    var measured = TextMeasurer.MeasureText (value, font, scaled_font);
                    var text_size = new Size ((int) Math.Ceiling (measured.Width), (int) Math.Ceiling (measured.Height));
                    var run = Renderers.LinkRendering.UnderlineRun (text_bounds, text_size, alignment);
                    var thickness = Math.Max (1, control.LogicalToDeviceUnits (1));

                    e.Canvas.DrawLine (run.X, Math.Min (text_bounds.Bottom, run.Y) - thickness,
                        run.X + run.Width, Math.Min (text_bounds.Bottom, run.Y) - thickness, fg, thickness);
                }
            }

            // The error glyph: a red disc with a bar, at the cell's right edge, when the cell has error
            // text and the grid shows cell errors (W6 mechanisms). Painted last so it sits over content.
            if (control.ShowCellErrors && paintParts.HasFlag (DataGridViewPaintParts.ErrorIcon)) {
                var cell = rowIndex >= 0 && rowIndex < control.Rows.Count && columnIndex < control.Rows[rowIndex].Cells.Count ? control.Rows[rowIndex].Cells[columnIndex] : null;
                var error = control.ResolveCellErrorText (cell, rowIndex, columnIndex);

                if (!string.IsNullOrEmpty (error))
                    RenderErrorGlyph (e, bounds);
            }
        }

        private static DataGridViewCell? CellAt (DataGridView control, int rowIndex, int columnIndex)
            => rowIndex >= 0 && rowIndex < control.RowCountWithNewRow && columnIndex >= 0 && columnIndex < control.Rows[rowIndex].Cells.Count
                ? control.Rows[rowIndex].Cells[columnIndex]
                : null;

        internal static void RenderErrorGlyph (PaintEventArgs e, Rectangle bounds)
        {
            var size = Math.Min (e.LogicalToDeviceUnits (12), Math.Max (4, bounds.Height - 4));
            var x = bounds.Right - size - e.LogicalToDeviceUnits (3);
            var y = bounds.Top + (bounds.Height - size) / 2;
            var radius = size / 2;

            e.Canvas.FillCircle (x + radius, y + radius, radius, ErrorGlyphColor);

            var bar_width = Math.Max (1, size / 6);
            e.Canvas.FillRectangle (new Rectangle (x + radius - bar_width / 2, y + size / 4, bar_width, size / 3), Color.FromArgb (255, 255, 255));
            e.Canvas.FillRectangle (new Rectangle (x + radius - bar_width / 2, y + size - size / 4 - bar_width, bar_width, bar_width), Color.FromArgb (255, 255, 255));
        }

        internal static readonly Color ErrorGlyphColor = Color.FromArgb (0xE0, 0x1B, 0x24);

        // The CELL's LinkBehavior wins; SystemDefault on the cell falls through to the COLUMN's, which
        // is what lets a column set the behaviour once for every link in it. Both were unread.
        private static bool LinkCellUnderlines (DataGridView control, DataGridViewColumn column, int rowIndex, int columnIndex)
        {
            if (rowIndex < 0 || rowIndex >= control.Rows.Count || columnIndex >= control.Rows[rowIndex].Cells.Count)
                return false;

            if (control.Rows[rowIndex].Cells[columnIndex] is not DataGridViewLinkCell link)
                return false;

            var behavior = link.LinkBehavior != LinkBehavior.SystemDefault ? link.LinkBehavior
                : column is DataGridViewLinkColumn link_column ? link_column.LinkBehavior
                : LinkBehavior.SystemDefault;

            return Renderers.LinkRendering.ShouldUnderline (behavior, hovered: false);
        }

        /// <summary>
        /// Draws a cell's edges from a <see cref="DataGridViewAdvancedBorderStyle"/>. The right and bottom
        /// edges are the grid lines and are drawn unless their edge is
        /// <see cref="DataGridViewAdvancedCellBorderStyle.None"/> (the bottom edge is drawn once per row,
        /// by <see cref="RenderRow"/>); the left and top edges are only drawn when explicitly set, so a
        /// default grid does not double up lines between neighbouring cells.
        /// </summary>
        protected virtual void RenderCellBorders (DataGridView control, DataGridViewAdvancedBorderStyle borderStyle, Rectangle bounds, PaintEventArgs e)
        {
            Guard.ThrowIfNull (control);
            Guard.ThrowIfNull (borderStyle);

            if (borderStyle.Right != DataGridViewAdvancedCellBorderStyle.None)
                e.Canvas.DrawLine (bounds.Right - 1, bounds.Top, bounds.Right - 1, bounds.Bottom, BorderColor (control, borderStyle.Right));

            if (borderStyle.Left is not DataGridViewAdvancedCellBorderStyle.None and not DataGridViewAdvancedCellBorderStyle.NotSet)
                e.Canvas.DrawLine (bounds.Left, bounds.Top, bounds.Left, bounds.Bottom, BorderColor (control, borderStyle.Left));

            if (borderStyle.Top is not DataGridViewAdvancedCellBorderStyle.None and not DataGridViewAdvancedCellBorderStyle.NotSet)
                e.Canvas.DrawLine (bounds.Left, bounds.Top, bounds.Right, bounds.Top, BorderColor (control, borderStyle.Top));
        }

        // Upstream's EnableHeadersVisualStyles (ApplyVisualStylesToHeaderCells): the headers are the theme's header items,
        // white under Windows 11 with the theme's text colour, whatever the header style says, and edged in the grid's
        // lines. It was stored and ignored, so a ported app's headers kept the toolkit theme's grey. Under the upstream
        // look only (an app that chose its font); an app turning it off gets its header style, as upstream.
        private static bool ThemedHeaders (DataGridView control)
            => control.EnableHeadersVisualStyles && control.UsesUpstreamHeaders;

        private static Color HeaderLineColor (DataGridView control, Color theme)
            => ThemedHeaders (control) && !control.GridColor.IsEmpty ? control.GridColor.ToPaintColor () : theme;

        // System.Drawing color (the DataGridViewCellStyle surface) to the Skia color the canvas wants.
        private static Color ToSK (System.Drawing.Color color) => color.ToPaintColor ();

        // Colour for an edge style: sunken/raised edges read darker/lighter than a plain single line. A
        // plain line is the grid line, and takes GridColor when the app set one -- it was stored,
        // raised and never read, so every themed grid drew theme-coloured lines (DGV-22).
        private static Color BorderColor (DataGridView control, DataGridViewAdvancedCellBorderStyle style) => style switch {
            DataGridViewAdvancedCellBorderStyle.Inset or DataGridViewAdvancedCellBorderStyle.InsetDouble => Theme.BorderMidColor,
            DataGridViewAdvancedCellBorderStyle.Outset or DataGridViewAdvancedCellBorderStyle.OutsetDouble
                or DataGridViewAdvancedCellBorderStyle.OutsetPartial => Theme.BorderHighColor,
            _ => control.GridColor.IsEmpty ? control.ThemePalette?.GridLine ?? Theme.BorderLowColor : ToSK (control.GridColor)
        };

        /// <summary>
        /// The maximum number of text lines a cell renders. Default 1 (single line). Subclasses override
        /// to allow wrapping (e.g. the Telerik-compat renderer returns null — unlimited — for a column
        /// whose <c>WrapText</c> is set, so tall rows show multi-line content).
        /// </summary>
        protected virtual int? CellTextMaxLines (DataGridViewColumn column) => 1;

        /// <summary>Device-pixel left inset applied to a cell's text, leaving room for a glyph a subclass draws at the cell's left (e.g. a master-detail expander). Default 0.</summary>
        protected virtual int CellLeftInset (DataGridView control, DataGridViewColumn column) => 0;

        /// <summary>Whether a column header's text that does not fit ends in an ellipsis rather than being clipped. Default false.</summary>
        protected virtual bool HeaderTextEllipsis => false;

        /// <summary>Device-pixel right inset applied to a header's text, leaving room for glyphs a subclass draws at the header's right (sort/filter). Default 0.</summary>
        protected virtual int HeaderRightInset (DataGridView control, DataGridViewColumn column) => 0;

        /// <summary>
        /// Draws the cell's image, scaled to fit inside the cell and centred, preserving aspect ratio.
        /// </summary>
        /// <remarks>
        /// Reads the raw cell value rather than the formatted string the other branches use -- an image
        /// has no useful text form, which is exactly why a bound image column used to render as its type
        /// name. Falls back to the column's own Image so a column with a fixed icon still draws.
        /// </remarks>
        protected virtual void RenderImageCell (DataGridView control, DataGridViewImageColumn column,
            int rowIndex, int columnIndex, Rectangle bounds, PaintEventArgs e)
        {
            Guard.ThrowIfNull (column);

            RenderImageCellCore (control, column.Image, rowIndex, columnIndex, bounds, e);
        }

        /// <summary>
        /// Draws an image cell given the column's fallback image, without requiring a concrete
        /// <see cref="DataGridViewImageColumn"/> -- so a column that reports
        /// <c>DisplaysAsImage</c> from another branch of the hierarchy renders identically.
        /// </summary>
        protected virtual void RenderImageCellCore (DataGridView control, Majorsilence.Forms.Drawing.Image? columnImage,
            int rowIndex, int columnIndex, Rectangle bounds, PaintEventArgs e)
        {
            Guard.ThrowIfNull (control);
            Guard.ThrowIfNull (e);

            object? raw = null;

            if (rowIndex >= 0 && rowIndex < control.Rows.Count) {
                var cells = control.Rows[rowIndex].Cells;
                if (columnIndex >= 0 && columnIndex < cells.Count)
                    raw = cells[columnIndex].Value;
            }

            // Icons (W6 mechanisms): a cell or column that says its values are icons takes an Icon value,
            // and an image column's Icon is the fallback for one, as its Image is for images.
            var cell = CellAt (control, rowIndex, columnIndex) as DataGridViewImageCell;
            var column = columnIndex >= 0 && columnIndex < control.Columns.Count ? control.Columns[columnIndex] as DataGridViewImageColumn : null;
            var icons = cell is { ValueIsIcon: true } || column is { ValuesAreIcons: true };

            var bitmap = raw switch {
                Majorsilence.Forms.Drawing.Image image => image.GetSKBitmap (),
                Majorsilence.Forms.Drawing.Icon icon => icon.GetSKBitmap (),
                _ => null,
            };

            if (bitmap is null)
                bitmap = icons && column?.Icon is { } column_icon ? column_icon.GetSKBitmap () : columnImage?.GetSKBitmap ();

            if (bitmap is null || bitmap.Width <= 0 || bitmap.Height <= 0)
                return;

            var box = bounds;
            box.Inflate (-2, -2);

            if (box.Width <= 0 || box.Height <= 0)
                return;

            // ImageLayout (W6 mechanisms): the cell's, else the column's. Normal scales down to fit but
            // never up -- a 24px icon in a tall row should stay 24px rather than being blown up and
            // blurred; Zoom scales either way keeping the aspect; Stretch fills the cell.
            var layout = cell?.ImageLayout ?? column?.ImageLayout ?? DataGridViewImageCellLayout.Normal;

            if (layout == DataGridViewImageCellLayout.NotSet)
                layout = DataGridViewImageCellLayout.Normal;

            Rectangle target;

            if (layout == DataGridViewImageCellLayout.Stretch)
                target = box;
            else {
                var fit = Math.Min ((double)box.Width / bitmap.Width, (double)box.Height / bitmap.Height);

                // "Never up" is never past the image's own size, which is in logical units: the cell is in device
                // pixels, so on a Retina display a 24px icon may draw 48 device pixels, not 24 (#735).
                var scale = layout == DataGridViewImageCellLayout.Zoom ? fit : Math.Min (e.Scaling, fit);
                var w = (int)Math.Round (bitmap.Width * scale);
                var h = (int)Math.Round (bitmap.Height * scale);

                target = new Rectangle (box.Left + ((box.Width - w) / 2), box.Top + ((box.Height - h) / 2), w, h);
            }

            e.Canvas.DrawBitmap (bitmap, target, disabled: !control.Enabled);
        }

        private static void RenderCheckBoxCell (PaintEventArgs e, Rectangle bounds, CheckState state, bool flat = false)
        {
            // Under the upstream look a cell shows the check box glyph a CheckBox does, as upstream's cell
            // draws the system check box.
            if (!flat && ControlPaint.UsesUpstreamGlyphs) {
                var glyph = e.LogicalToDeviceUnits (13);
                ControlPaint.DrawCheckBox (e, new Rectangle (bounds.Left + (bounds.Width - glyph) / 2, bounds.Top + (bounds.Height - glyph) / 2, glyph, glyph), state);
                return;
            }

            var size = Math.Min (bounds.Width, bounds.Height) - 6;
            var cx = bounds.Left + (bounds.Width - size) / 2;
            var cy = bounds.Top + (bounds.Height - size) / 2;
            var box = new Rectangle (cx, cy, size, size);

            // Flat: no box outline. The tick still draws, so a checked flat cell is still readable --
            // suppressing both would make the cell say nothing at all. The box keeps its own face on a
            // selected row, as upstream's check box does; the tick was lost on the highlight without it.
            if (!flat) {
                e.Canvas.FillRectangle (box, Theme.ControlLowColor);
                e.Canvas.DrawRectangle (box, Theme.BorderLowColor);
            }

            if (state == CheckState.Checked) {
                var inset = box;
                inset.Inflate (-3, -3);
                e.Canvas.FillRectangle (inset, Theme.AccentColor);
            } else if (state == CheckState.Indeterminate) {
                // The third glyph (W6 mechanisms): a filled square in the border tone, smaller than the
                // tick, so a three-state cell reads as "neither" rather than as unchecked.
                var inset = box;
                inset.Inflate (-Math.Max (3, size / 3), -Math.Max (3, size / 3));
                e.Canvas.FillRectangle (inset, Theme.BorderMidColor);
            }
        }

        private static void RenderButtonCell (PaintEventArgs e, Rectangle bounds, string text, SKTypeface font, int fontSize, Color fg, bool flat = false)
        {
            if (!flat)
                e.Canvas.DrawRectangle (bounds, Theme.BorderLowColor);

            e.Canvas.DrawText (text, font, fontSize, bounds, fg, ContentAlignment.MiddleCenter, maxLines: 1);
        }

        /// <summary>
        /// Whether a cell's <c>FlatStyle</c> means "draw no chrome".
        /// </summary>
        /// <remarks>
        /// <para>The five <c>FlatStyle</c> members of the button, check-box and combo-box cell types
        /// were stored and read by nothing, so every one of those cells drew its 3D frame whatever the
        /// property said (<c>DGV-44</c>).</para>
        /// <para><c>Popup</c> is flat here. Upstream raises a Popup frame while the pointer is over the
        /// control, and this grid tracks no hovered CELL -- the same limit
        /// <see cref="LinkBehavior.HoverUnderline"/> runs into on a link cell. Stated rather than
        /// approximated with something that is not hover.</para>
        /// </remarks>
        private static bool IsFlatCell (FlatStyle style)
            => style is FlatStyle.Flat or FlatStyle.Popup;

        // The CELL's value, which is where upstream keeps it -- a column's setter pushes into its
        // cells rather than being consulted at paint.
        private static bool CellIsFlat (DataGridView control, int rowIndex, int columnIndex)
        {
            if (rowIndex < 0 || rowIndex >= control.Rows.Count || columnIndex < 0 || columnIndex >= control.Rows[rowIndex].Cells.Count)
                return false;

            return control.Rows[rowIndex].Cells[columnIndex] switch {
                DataGridViewButtonCell button => IsFlatCell (button.FlatStyle),
                DataGridViewCheckBoxCell check => IsFlatCell (check.FlatStyle),
                DataGridViewComboBoxCell combo => IsFlatCell (combo.FlatStyle),
                _ => false
            };
        }

        // DisplayStyle.Nothing hides the drop-down button; DisplayStyleForCurrentCellOnly keeps it for
        // the current cell alone (W6.2 sweep).
        private static bool ShowsComboButton (DataGridView control, DataGridViewComboBoxColumn column, int rowIndex, int columnIndex)
        {
            // The cell's own settings win over the column's, as they do everywhere else in this grid
            // (W6 mechanisms); the cell's DisplayStyleForCurrentCellOnly was stored and read nowhere.
            var cell = CellAt (control, rowIndex, columnIndex) as DataGridViewComboBoxCell;

            if (column.DisplayStyle == DataGridViewComboBoxDisplayStyle.Nothing)
                return false;

            var current_only = cell?.DisplayStyleForCurrentCellOnly ?? column.DisplayStyleForCurrentCellOnly;

            return !current_only
                || (control.CurrentCell is { } current && current.RowIndex == rowIndex && current.ColumnIndex == columnIndex);
        }

        // Upstream's themed combo box cell (DataGridViewComboBoxCell with visual styles), measured on WinForms: the drop-down
        // list's field inside the cell's grid lines -- #FDFDFD in a #D2D2D2 frame with a #BCBCBC bottom -- a #D2D2D2 separator
        // 17px from the field's right, the drop-down list's chevron 13px from it, and the text 4px in, ending in an ellipsis
        // before the separator. It drew the text, a rule and a "▾" glyph, and cut the text mid-letter.
        private static void RenderUpstreamComboBoxCell (PaintEventArgs e, Rectangle cell, string value, SKTypeface font, int fontSize, Color fg)
        {
            // Inside the grid lines, which are one device pixel at every scale: the row's bottom line and the cell's
            // right one (RenderRow, RenderCellBorders).
            var px = (int) Math.Max (1, Math.Round (e.Scaling));
            var field = new Rectangle (cell.Left, cell.Top, Math.Max (0, cell.Width - 1), Math.Max (0, cell.Height - 1));

            using var paint = new SKPaint { Color = FieldUpstreamLook.ComboListFace.ToSKColor () };
            e.Canvas.DrawRect (SKRect.Create (field.Left, field.Top, field.Width, field.Height), paint);

            paint.Color = FieldUpstreamLook.ComboListOutline.ToSKColor ();
            e.Canvas.DrawRect (SKRect.Create (field.Left, field.Top, field.Width, px), paint);
            e.Canvas.DrawRect (SKRect.Create (field.Left, field.Top, px, field.Height), paint);
            e.Canvas.DrawRect (SKRect.Create (field.Right - px, field.Top, px, field.Height), paint);

            var separator = field.Right - 17 * px;
            e.Canvas.DrawRect (SKRect.Create (separator, field.Top + px, px, Math.Max (0, field.Height - 2 * px)), paint);

            paint.Color = FieldUpstreamLook.ComboListBottom.ToSKColor ();
            e.Canvas.DrawRect (SKRect.Create (field.Left, field.Bottom - px, field.Width, px), paint);

            var left = field.Right - 13 * px;
            var top = field.Top + (field.Height - 4 * px + 1) / 2;
            paint.Color = FieldUpstreamLook.ComboCellChevron.ToSKColor ();

            for (var step = 0; step < 4; step++) {
                e.Canvas.DrawRect (SKRect.Create (left + step * px, top + step * px, px, px), paint);
                e.Canvas.DrawRect (SKRect.Create (left + (7 - step) * px, top + step * px, px, px), paint);
            }

            var text = new Rectangle (field.Left + 4 * px, field.Top, Math.Max (0, separator - 2 * px - field.Left - 4 * px), field.Height);
            e.Canvas.DrawText (value, font, fontSize, text, fg, ContentAlignment.MiddleLeft, maxLines: 1, ellipsis: true);
        }

        private static void RenderComboBoxCell (PaintEventArgs e, Rectangle bounds, string value, SKTypeface font, int fontSize, Color fg, bool flat = false, bool showButton = true)
        {
            if (!showButton) {
                e.Canvas.DrawText (value, font, fontSize, bounds, fg, ContentAlignment.MiddleLeft, maxLines: 1);
                return;
            }

            var arrow_size = 10;
            var text_rect = new Rectangle (bounds.Left, bounds.Top, bounds.Width - arrow_size - 4, bounds.Height);
            e.Canvas.DrawText (value, font, fontSize, text_rect, fg, ContentAlignment.MiddleLeft, maxLines: 1);

            // Draw dropdown arrow
            var ax = bounds.Right - arrow_size;
            var ay = bounds.Top + (bounds.Height - arrow_size) / 2;
            // Flat: no separator rule before the arrow. The arrow itself stays -- it is what marks the
            // cell as a drop-down at all.
            if (!flat)
                e.Canvas.DrawLine (bounds.Right - arrow_size - 2, bounds.Top, bounds.Right - arrow_size - 2, bounds.Bottom, Theme.BorderLowColor);

            e.Canvas.DrawText ("▾", font, fontSize, new Rectangle (ax - 2, ay - 2, arrow_size + 4, arrow_size + 4), fg, ContentAlignment.MiddleCenter);
        }

        /// <summary>
        /// Gets the alternating row background color.
        /// </summary>
        private static Color AlternatingRowColor ()
        {
            // Slightly different from the default background
            var bg = Theme.ControlLowColor;
            return Color.FromArgb (bg.A, (byte)Math.Max (0, bg.R - 5), (byte)Math.Max (0, bg.G - 5), (byte)Math.Max (0, bg.B - 5));
        }
    }
}
