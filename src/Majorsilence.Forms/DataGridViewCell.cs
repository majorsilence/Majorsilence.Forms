using System.Collections.Generic;
﻿using System.Drawing;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a cell in a DataGridView control.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers (System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public partial class DataGridViewCell
    {
        /// <summary>
        /// Draws this cell. The grid calls it after painting the cell's default appearance, so an
        /// override adds to what is already there.
        /// </summary>
        /// <remarks>
        /// This is where WinForms puts custom cell rendering, and ported code overrides it -- a
        /// filterable grid draws its funnel glyph here, for instance. The semantics differ from
        /// WinForms in one way worth knowing: there, the cell paints everything and skipping
        /// <c>base.Paint</c> suppresses the default. Here the renderer has already drawn the default
        /// by the time this runs, so an override overlays rather than replaces. Replacing wholesale
        /// is still done by subclassing the renderer (see DataGridViewRenderer.RenderColumnHeader),
        /// which is this library's own extension point.
        ///
        /// protected internal so the grid and renderer can invoke it; an override in another assembly
        /// is declared simply `protected`, as C# requires.
        /// </remarks>
        protected internal virtual void Paint (
            Majorsilence.Forms.Drawing.Graphics graphics,
            Rectangle clipBounds,
            Rectangle cellBounds,
            int rowIndex,
            DataGridViewElementStates cellState,
            object? value,
            object? formattedValue,
            string? errorText,
            DataGridViewCellStyle cellStyle,
            DataGridViewAdvancedBorderStyle advancedBorderStyle,
            DataGridViewPaintParts paintParts)
        {
        }

        /// <summary>Called when the pointer goes down over this cell.</summary>
        /// <remarks>
        /// The grid routes pointer input to the cell under the pointer, so an override sees presses on
        /// its own area only. Coordinates on the event are relative to the cell, matching WinForms.
        /// </remarks>
        protected internal virtual void OnMouseDown (DataGridViewCellMouseEventArgs e) { }

        /// <summary>Called when the pointer moves over this cell.</summary>
        /// <inheritdoc cref="OnMouseDown"/>
        protected internal virtual void OnMouseMove (DataGridViewCellMouseEventArgs e) { }

        /// <summary>Called when the pointer is released over this cell.</summary>
        /// <inheritdoc cref="OnMouseDown"/>
        protected internal virtual void OnMouseUp (DataGridViewCellMouseEventArgs e) { }

        /// <summary>Called when the pointer leaves this cell.</summary>
        /// <param name="rowIndex">The cell's row, or -1 for a column header.</param>
        protected internal virtual void OnMouseLeave (int rowIndex) { }

        /// <summary>The owning column (Telerik GridViewCellInfo.ColumnInfo naming).</summary>
        public DataGridViewColumn? ColumnInfo { get; internal set; }

        /// <summary>The editing-control type for this cell. Mirrors WinForms DataGridViewCell.EditType.</summary>
        public virtual Type? EditType => null;

        /// <summary>The value type of the cell. Mirrors WinForms DataGridViewCell.ValueType.</summary>
        public virtual Type? ValueType {
            get => value_type;
            set => value_type = value;
        }

        private Type? value_type;

        /// <summary>The default value for a new row's cell. Mirrors WinForms.</summary>
        public virtual object? DefaultNewRowValue => null;

        /// <summary>Seeds the grid's editing control with this cell's value and style.</summary>
        /// <remarks>
        /// Real as of W6 mechanisms: the grid calls it once the editor is its
        /// <see cref="DataGridView.EditingControl"/>, and this is the override point a custom cell
        /// type uses to seed an editor of its own. The base tells the editor which grid and row it
        /// edits, hands it the initial value, marks it unchanged and applies the cell's style. A combo
        /// editor keeps the selection the column already made from the cell's VALUE, which is more
        /// precise than the display text this receives.
        /// </remarks>
        public virtual void InitializeEditingControl (int rowIndex, object? initialFormattedValue, DataGridViewCellStyle dataGridViewCellStyle)
        {
            var grid = DataGridView;

            switch (grid?.EditingControl) {
            case DataGridViewTextBoxEditingControl text:
                text.EditingControlDataGridView = grid;
                text.EditingControlRowIndex = rowIndex;
                text.EditingControlFormattedValue = initialFormattedValue;
                text.EditingControlValueChanged = false;

                // As upstream's DataGridViewTextBoxCell.InitializeEditingControl: the cell draws the only frame.
                text.BorderStyle = BorderStyle.None;

                if (dataGridViewCellStyle is not null)
                    text.ApplyCellStyleToEditingControl (dataGridViewCellStyle);

                break;

            case DataGridViewComboBoxEditingControl combo:
                combo.EditingControlDataGridView = grid;
                combo.EditingControlRowIndex = rowIndex;
                combo.EditingControlValueChanged = false;

                if (dataGridViewCellStyle is not null)
                    combo.ApplyCellStyleToEditingControl (dataGridViewCellStyle);

                break;

            case IDataGridViewEditingControl custom:
                custom.EditingControlDataGridView = grid;
                custom.EditingControlRowIndex = rowIndex;

                if (initialFormattedValue is not null)
                    custom.EditingControlFormattedValue = initialFormattedValue;

                custom.EditingControlValueChanged = false;

                if (dataGridViewCellStyle is not null)
                    custom.ApplyCellStyleToEditingControl (dataGridViewCellStyle);

                break;
            }
        }

        private object? value;
        private DataGridViewRow? owner;

        // Default style used as the base parent for all cell Style instances.
        internal static readonly ControlStyle DefaultCellStyleInternal = new ControlStyle (null,
            (style) => {
                style.BackgroundColor = Theme.ControlLowColor;
                style.ForegroundColor = Theme.ForegroundColor;
            });

        /// <summary>
        /// Initializes a new instance of the DataGridViewCell class.
        /// </summary>
        public DataGridViewCell ()
        {
        }

        /// <summary>
        /// Initializes a new instance of the DataGridViewCell class with the specified value.
        /// </summary>
        public DataGridViewCell (object? value)
        {
            this.value = value;
        }

        /// <summary>
        /// Gets the bounding rectangle of the cell.
        /// </summary>
        internal Rectangle Bounds { get; set; }

        /// <summary>
        /// Gets the column index of this cell.
        /// </summary>
        /// <remarks>
        /// A header cell has no row, so it has no position in one. It still has a column index -- its
        /// column's -- and code that paints or hit-tests a header asks the cell for it.
        /// </remarks>
        public int ColumnIndex => owner?.Cells.IndexOf (this) ?? owning_column?.Index ?? -1;

        /// <summary>
        /// Gets the DataGridView that contains this cell.
        /// </summary>
        /// <remarks>Resolved through the owning column for header cells, which belong to no row.</remarks>
        public DataGridView? DataGridView => owner?.DataGridView ?? owning_column?.DataGridView;

        /// <summary>
        /// Gets the row that contains this cell.
        /// </summary>
        public DataGridViewRow? OwningRow => owner;

        /// <summary>
        /// Gets the row index of this cell.
        /// </summary>
        public int RowIndex => owner?.Index ?? -1;

        /// <summary>
        /// Gets or sets whether this cell is selected. Setting it selects or deselects the cell in the
        /// owning grid, which repaints and raises <see cref="DataGridView.SelectionChanged"/>; with
        /// <see cref="DataGridView.MultiSelect"/> off, selecting this cell deselects everything else.
        /// A cell that belongs to no grid simply stores the value.
        /// </summary>
        public bool Selected {
            get => selected;
            set {
                if (DataGridView is { } grid)
                    grid.SetCellSelected (this, value);
                else
                    SetSelectedCore (value, 0);
            }
        }

        private bool selected;

        // See DataGridViewRow.SetSelectedCore: the flag and its recency stamp move together.
        internal void SetSelectedCore (bool value, long order)
        {
            selected = value;
            selection_order = order;
        }

        // When this cell was most recently selected. See DataGridViewRow.SelectionOrder.
        internal long SelectionOrder => selection_order;

        private long selection_order;

        /// <summary>Gets whether this cell is currently being edited. Mirrors WinForms DataGridViewCell.IsInEditMode.</summary>
        public bool IsInEditMode => DataGridView?.IsCellInEditMode (RowIndex, ColumnIndex) ?? false;

        /// <summary>
        /// Gets the current value of the cell including any uncommitted edit. Mirrors WinForms
        /// DataGridViewCell.EditedFormattedValue; falls back to <see cref="Value"/> when the cell
        /// is not being edited.
        /// </summary>
        public object? EditedFormattedValue => IsInEditMode ? DataGridView?.CurrentEditValue ?? Value : Value;

        /// <summary>
        /// Gets or sets the style for this cell.
        /// </summary>
        public ControlStyle Style {
            get => cell_style;
            set {
                cell_style = value;
                // Records that a style was set on this cell rather than inherited, which is what
                // HasStyle reports; the initial value is not an assignment.
                has_explicit_style = true;
                DataGridView?.NotifyCellStyleChanged (this);
            }
        }

        private ControlStyle cell_style = new ControlStyle (DefaultCellStyleInternal);
        private bool has_explicit_style;

        /// <summary>
        /// Gets or sets an object that contains data to associate with the cell.
        /// </summary>
        public object? Tag { get; set; }

        /// <summary>
        /// Gets or sets the value of this cell.
        /// </summary>
        /// <remarks>
        /// Setting this is a real edit, not a store: it writes through to the bound object and raises
        /// <see cref="DataGridView.CellValueChanged"/>. It used to store and repaint only, so
        /// <c>grid.Rows[i].Cells["Qty"].Value = 5</c> never ran the "recalculate the total in
        /// CellValueChanged" handler that is the whole reason to hook that event -- and on a bound grid
        /// the new value was shown but never written to the item, so the next <c>ListChanged</c> rebind
        /// silently reverted it (finding <c>DGV-02</c>, P0).
        /// </remarks>
        public object? Value {
            get {
                // An unbound virtual-mode grid keeps no values: the application answers every read
                // (W6 mechanisms). The stored value is offered as the default so a handler that does
                // not know the cell can leave it alone.
                if (owner is { IsNewRow: false } && owner.DataGridView is { IsVirtualUnbound: true } virtual_grid && RowIndex >= 0 && ColumnIndex >= 0)
                    return virtual_grid.RaiseCellValueNeeded (ColumnIndex, RowIndex, value);

                return value;
            }
            set {
                // ...and every write is pushed to it rather than stored. The grid's own notification
                // still runs so CellValueChanged follows the push, as it does upstream.
                if (owner is { IsNewRow: false } && owner.DataGridView is { IsVirtualUnbound: true } virtual_grid && RowIndex >= 0 && ColumnIndex >= 0) {
                    var pushed_old = Value;

                    virtual_grid.RaiseCellValuePushed (ColumnIndex, RowIndex, value);
                    virtual_grid.NotifyCellValueSet (this, pushed_old);
                    return;
                }

                if (Equals (this.value, value))
                    return;

                var old_value = this.value;

                this.value = value;

                // The grid owns the consequences: pushing to the bound item can fail and has to revert
                // this assignment, and only the grid can raise its own event. A detached cell (one not
                // yet added to a row, as a designer or a test builds) just stores.
                owner?.DataGridView?.NotifyCellValueSet (this, old_value);

                // A header cell belongs to no row, so nothing above reaches the grid -- and what it
                // holds is the caption the grid paints (DGV-24).
                if (owner is null)
                    (owning_column?.DataGridView ?? header_row?.DataGridView)?.Invalidate ();
            }
        }

        /// <summary>Gets the formatted (display) value of this cell.</summary>
        /// <remarks>
        /// Through the same formatting pass the painter uses -- <see cref="DataGridView.CellFormatting"/>,
        /// the style's <c>Format</c> and <c>NullValue</c>, the combo-box lookup -- as upstream's
        /// <c>FormattedValue</c> goes through <c>GetFormattedValue</c>, the one path paint, the clipboard and
        /// this property share. It skipped all of that, so a <c>"C2"</c> column copied raw decimals and a
        /// handler reading <c>FormattedValue</c> saw something other than what was drawn (DGV-36).
        /// </remarks>
        public object? FormattedValue {
            get {
                // Guarded because a CellFormatting handler that reads this cell's FormattedValue would
                // otherwise recurse for ever (upstream has that trap; there is no reason to keep it).
                if (!formatting && owner is { } row && row.DataGridView is { } grid && RowIndex >= 0 && ColumnIndex >= 0) {
                    formatting = true;

                    try {
                        if (grid.ApplyCellFormatting (row, RowIndex, ColumnIndex, out _) is { } formatted)
                            return formatted;
                    } finally {
                        formatting = false;
                    }
                }

                // The lookup first: a combo-box cell's formatted value is the DISPLAY member of the item
                // its value matches, which is what CellPainting handlers and PreferredSize read (DGV-26).
                return FormattedTextOverride
                       ?? DataGridView.LookUpDisplayText (OwningColumn, Value)
                       ?? Value?.ToString ();
            }
        }

        private bool formatting;

        /// <summary>
        /// An optional display-text override set by a formatting pass (e.g. RadGridView's CellFormatting
        /// or a column FormatString). When set, the renderer draws this instead of the raw value. Reset
        /// each paint by the formatting hook so it never goes stale.
        /// </summary>
        internal string? FormattedTextOverride { get; set; }

        /// <summary>Gets or sets whether this cell is read-only.</summary>
        public bool ReadOnly { get; set; }

        private string tool_tip_text = string.Empty;

        /// <summary>Gets or sets the tooltip text for this cell.</summary>
        /// <remarks>Notifies the owning grid on change, as upstream's setter does (W6.1, DGV-45).</remarks>
        public string ToolTipText {
            get => tool_tip_text;
            set {
                if (EqualityComparer<string>.Default.Equals (tool_tip_text, value))
                    return;

                tool_tip_text = value;
                DataGridView?.NotifyCellToolTipTextChanged (this);
            }
        }

        private string error_text = string.Empty;

        /// <summary>Gets or sets the error message text for this cell.</summary>
        /// <remarks>Notifies the owning grid on change, as upstream's setter does (W6.1, DGV-45).</remarks>
        public string ErrorText {
            get => error_text;
            set {
                if (EqualityComparer<string>.Default.Equals (error_text, value))
                    return;

                error_text = value;
                DataGridView?.NotifyCellErrorTextChanged (this);
            }
        }

        /// <summary>Gets or sets whether this cell is visible. Stub in Majorsilence.Forms.</summary>
        public bool Visible { get; set; } = true;

        // Set for cells that belong to a column directly rather than through a row -- i.e. header cells,
        // which have no ColumnIndex to look themselves up by.
        internal DataGridViewColumn? owning_column;

        // Set for a row's header cell, which is in no row's Cells either. Only used to repaint: the
        // row-number idiom assigns row.HeaderCell.Value and expects to see it (DGV-24).
        internal DataGridViewRow? header_row;

        /// <summary>Gets the column that contains this cell.</summary>
        public DataGridViewColumn? OwningColumn {
            get {
                if (owning_column is not null)
                    return owning_column;

                var colIndex = ColumnIndex;
                var dgv = DataGridView;
                if (dgv is null || colIndex < 0 || colIndex >= dgv.Columns.Count) return null;
                return dgv.Columns[colIndex];
            }
        }

        /// <summary>
        /// Gets the style actually used to display this cell -- the WinForms style cascade, applied from
        /// lowest to highest precedence: the grid's <see cref="DataGridView.DefaultCellStyle"/>, the
        /// owning column's <see cref="DataGridViewColumn.DefaultCellStyle"/>, the grid's
        /// <see cref="DataGridView.RowsDefaultCellStyle"/>, its
        /// <see cref="DataGridView.AlternatingRowsDefaultCellStyle"/> (odd rows only), the owning row's
        /// <see cref="DataGridViewRow.DefaultCellStyle"/> and finally this cell's own
        /// <see cref="Style"/>. Computed fresh on each call.
        /// </summary>
        public DataGridViewCellStyle InheritedStyle {
            get {
                var grid = DataGridView;
                var result = new DataGridViewCellStyle ();

                if (grid is not null)
                    result.ApplyStyle (grid.DefaultCellStyle.ToDataGridViewCellStyle ());

                if (OwningColumn is { } column)
                    result.ApplyStyle (column.DefaultCellStyle);

                if (grid is not null) {
                    result.ApplyStyle (grid.RowsDefaultCellStyle.ToDataGridViewCellStyle ());

                    // Alternating-row default style only participates on odd rows, as in WinForms.
                    if (RowIndex % 2 == 1)
                        result.ApplyStyle (grid.AlternatingRowsDefaultCellStyle.ToDataGridViewCellStyle ());
                }

                if (owner is not null)
                    result.ApplyStyle (owner.DefaultCellStyle);

                result.ApplyStyle (Style.ToDataGridViewCellStyle ());
                return result;
            }
        }

        /// <summary>
        /// Gets the state of this cell, combining its own state with the state inherited from its row
        /// and column (WinForms DataGridViewCell.InheritedState).
        /// </summary>
        public DataGridViewElementStates InheritedState {
            get {
                var state = DataGridViewElementStates.None;
                var row = owner;
                var column = OwningColumn;

                if (Visible && (row?.Visible ?? true) && (column?.Visible ?? true))
                    state |= DataGridViewElementStates.Visible;

                if (ReadOnly || (row?.ReadOnly ?? false) || (column?.ReadOnly ?? false) || (DataGridView?.ReadOnly ?? false))
                    state |= DataGridViewElementStates.ReadOnly;

                if (Selected || (row?.Selected ?? false))
                    state |= DataGridViewElementStates.Selected;

                if (row?.Frozen ?? false)
                    state |= DataGridViewElementStates.Frozen;

                if (column?.Frozen ?? false)
                    state |= DataGridViewElementStates.Frozen;

                if (!Bounds.IsEmpty)
                    state |= DataGridViewElementStates.Displayed;

                if ((row?.Resizable ?? DataGridViewTriState.NotSet) != DataGridViewTriState.False
                    && (DataGridView?.AllowUserToResizeRows ?? true))
                    state |= DataGridViewElementStates.Resizable;

                return state;
            }
        }

        /// <summary>
        /// Creates an exact copy of this cell (WinForms DataGridViewCell.Clone). The clone is of the same
        /// runtime type and is unowned -- add it to a row's cell collection to attach it.
        /// </summary>
        public virtual object Clone ()
        {
            var clone = (DataGridViewCell)Activator.CreateInstance (GetType ())!;
            CopyStateTo (clone);
            return clone;
        }

        /// <summary>
        /// Copies this cell's own (non-ownership) state onto <paramref name="target"/>. Derived cell types
        /// override to carry their extra members across a <see cref="Clone"/>.
        /// </summary>
        protected virtual void CopyStateTo (DataGridViewCell target)
        {
            Guard.ThrowIfNull (target);

            target.value = value;
            target.Tag = Tag;
            target.ReadOnly = ReadOnly;
            target.SetSelectedCore (Selected, SelectionOrder);   // not the setter: a clone must not notify a grid
            target.ToolTipText = ToolTipText;
            target.ErrorText = ErrorText;
            target.Visible = Visible;
            target.Style.BackgroundColor = Style.BackgroundColor;
            target.Style.ForegroundColor = Style.ForegroundColor;
            target.Style.Font = Style.Font;
            target.Style.FontSize = Style.FontSize;
            target.Style.Alignment = Style.Alignment;
        }

        /// <summary>
        /// Sets the owning row.
        /// </summary>
        internal void SetOwner (DataGridViewRow? row) => owner = row;
    }
}
