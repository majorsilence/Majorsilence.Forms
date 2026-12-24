using System.Collections;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using Majorsilence.Forms.Renderers;
using Majorsilence.Forms.Drawing.Rendering;

namespace Majorsilence.Forms.Telerik
{
    /// <summary>
    /// Telerik-compat data grid. Backed by <see cref="Majorsilence.Forms.DataGridView"/>. Provides the most
    /// common RadGridView surface: <see cref="MasterTemplate"/>/<see cref="TableViewDefinition"/>
    /// boilerplate, the GridView* column types, and Telerik-style row/cell access via
    /// <see cref="GridViewRowInfo"/>/<see cref="GridViewCellInfo"/> wrappers over the underlying rows.
    ///
    /// In addition to the data surface, the control implements the interactive end-user features of
    /// RadGridView: in-grid column <b>filtering</b> (funnel popup with a distinct-value checklist and a
    /// condition), header-click <b>sorting</b>, <b>grouping</b> (right-click "Group by", drag a header
    /// into the group panel, expand/collapse groups), <b>drag-to-reorder</b> columns, and
    /// <see cref="SaveLayout(string)"/>/<see cref="LoadLayout(string)"/> persistence to Telerik-shaped XML.
    /// </summary>
    public partial class RadGridView : DataGridView, IGridGroupOwner
    {
        /// <summary>Gets the rows on display: the current page's, filtered and sorted, as Telerik's ChildRows are.</summary>
        /// <remarks>Grouped, these are the data rows on display, where Telerik's are its group rows.</remarks>
        public GridViewRowInfoCollection ChildRows => new GridViewRowInfoCollection (this, displayed: true);

        /// <summary>The current view object (stub: the grid itself).</summary>
        public object CurrentView => this;

        /// <summary>The element tree root (stub).</summary>
        public RadElement ElementTree { get; } = new RadElement ();

        /// <summary>Whether a cell editor is active. Mirrors Telerik.</summary>
        public bool IsInEditMode => base.CurrentCell is not null && IsCurrentCellInEditMode;

        /// <summary>Defers view refreshes (stub scope; refresh happens on dispose).</summary>
        public IDisposable DeferRefresh () => new DeferScope (this);

        private sealed class DeferScope : IDisposable
        {
            private readonly RadGridView owner;
            /// <summary>Creates the scope.</summary>
            public DeferScope (RadGridView owner) { this.owner = owner; }
            /// <summary>Refreshes on dispose.</summary>
            public void Dispose () => owner.Invalidate ();
        }

        /// <summary>Gets or sets split-mode row synchronization. Stored for Telerik compat.</summary>
        public bool SynchronizeCurrentRowInSplitMode { get; set; }

        private bool _autoSizeRows;
        /// <summary>Gets or sets whether rows are sized to their content rather than <see cref="GridTableElement.RowHeight"/>.</summary>
        /// <remarks>
        /// As Telerik's, measured: a row is a line of the cell font plus 5 (27px in Segoe UI 12pt, 21 in 9pt, 24 in Microsoft
        /// Sans Serif 12pt), and the header row a line of the header font plus 3 (25, 19, 22), whatever RowHeight and
        /// TableHeaderHeight say. A line is the font's Height, so wrapped text still takes one.
        /// </remarks>
        public bool AutoSizeRows {
            get => _autoSizeRows;
            set {
                if (_autoSizeRows == value)
                    return;
                _autoSizeRows = value;
                ApplyRowSizing ();
            }
        }

        // The rows and the header row as TableElement or AutoSizeRows sizes them.
        internal void ApplyRowSizing ()
        {
            if (TableElement is null)
                return;

            if (AutoSizeRows) {
                ApplyRowHeight (FontHeight (CellFallbackFont ()) + 5);
                base.ColumnHeadersHeight = Pitch (FontHeight ((ColumnHeadersDefaultCellStyle.Font ?? HeaderFallbackFont ().Typeface, ColumnHeadersDefaultCellStyle.FontSize ?? HeaderFallbackFont ().Size)) + 3);
                return;
            }

            if (TableElement.RowHeight > 0)
                ApplyRowHeight (TableElement.RowHeight);

            base.ColumnHeadersHeight = Pitch (TableElement.TableHeaderHeight);
        }

        // How far apart Telerik puts rows that it calls <paramref name="declared"/> tall.
        //
        // A Telerik row's bottom border IS the next row's top border, so a grid of rows it reports as 24
        // tall advances 23 a row. Measured on UI for WinForms 2026.2.520 (probes/wfrowheight), rows at
        // y29/52/75/98 for a declared 24, y45/84/123 for 40, y38/70/102 for 33, and the rows start at
        // TableHeaderHeight - 1, not at TableHeaderHeight. The rows container comes to n * (declared - 1) + 1,
        // the + 1 being the last row's own bottom border: 185 for 8 rows of 24, 313 of 40, 257 of 33.
        //
        // DataGridView advances by exactly the row's height, which is right for upstream and is left alone;
        // the subtraction belongs here, where a Telerik height is turned into a laid-out one. Without it a
        // grid gained a pixel a row, so a tall grid showed fewer rows than Telerik's in the same space --
        // finding 9 of the TCA/Budgeting/Work Order comparison, "the rows are also taller on MF".
        internal static int Pitch (int declared) => Math.Max (1, declared - 1);

        // A font's Height (its line spacing, rounded up), from the typeface and pixel size the grid draws with.
        private static int FontHeight ((RenderTypeface Typeface, int Size) font)
        {
            var style = (font.Typeface.IsBold ? Majorsilence.Forms.Drawing.FontStyle.Bold : Majorsilence.Forms.Drawing.FontStyle.Regular)
                      | (font.Typeface.IsItalic ? Majorsilence.Forms.Drawing.FontStyle.Italic : Majorsilence.Forms.Drawing.FontStyle.Regular);
            using var measured = new Majorsilence.Forms.Drawing.Font (font.Typeface.FamilyName, font.Size * 72f / 96f, style);
            return measured.Height;
        }

        /// <inheritdoc/>
        protected override void OnFontChanged (EventArgs e)
        {
            base.OnFontChanged (e);

            // Sized to the font, a row follows it (a zoom slider setting the grid's Font, say).
            if (AutoSizeRows)
                ApplyRowSizing ();
        }

        /// <summary>Mirrors Telerik's RadControl.ThemeEffectiveType so derived grids can override it.</summary>
        protected virtual Type ThemeEffectiveType => GetType ();

        // The full, untransformed set of data rows. base.Rows holds the *display* projection
        // (filtered + sorted + grouped, with injected group-header rows); _master is the source of truth.
        private readonly List<DataGridViewRow> _master = new ();
        // Guards re-entrancy: true while we (not the user) are rewriting base.Rows.
        private bool _applyingView;
        private bool _suspendRebuild;
        // Guards re-entrancy while ApplyAutoSizeColumns rewrites column widths.
        private bool _applyingAutoSize;
        // Group path keys (see BuildGroupKey) that the user has collapsed.
        private readonly HashSet<string> _collapsed = new (StringComparer.Ordinal);
        // Group keys already encountered (so that, when AutoExpandGroups is off, only *new* groups default collapsed).
        private readonly HashSet<string> _seenGroupKeys = new (StringComparer.Ordinal);
        // Master rows (by reference) whose child/detail view is currently expanded.
        private readonly HashSet<DataGridViewRow> _expandedMasters = new (
#if NETSTANDARD2_0
            Majorsilence.Forms.ReferenceEqualityComparer<DataGridViewRow>.Instance);
#else
            ReferenceEqualityComparer.Instance);
#endif

        // ── Interaction state (read by RadGridViewRenderer) ──
        private int _headerDragColumn = -1;
        private Point _dragStart;
        internal bool DragActive { get; private set; }
        internal int DragColumn => _headerDragColumn;

        internal override bool IsDraggingHeader => base.IsDraggingHeader || _headerDragColumn >= 0 || _rowDragging;
        internal Point DragLocation { get; private set; }
        internal int DragTargetColumn { get; private set; } = -1;
        internal bool DragOverGroupPanel { get; private set; }

        // Inline filter-row editor (one active at a time, hosted over the focused filter cell).
        private TextBox? _filterEditBox;
        private int _filterEditColumn = -1;

        // Layout rectangles published by the renderer for hit-testing.
        internal readonly List<GroupPillLayout> GroupPillLayouts = new ();
        internal readonly Dictionary<int, Rectangle> FilterGlyphRects = new ();

        /// <summary>Logical height of the group panel band shown above the column headers.</summary>
        internal const int GroupPanelLogicalHeight = 34;

        static RadGridView ()
        {
            // RadGridView gets its own renderer (group panel, filter glyphs, group-header rows). The
            // renderer derives from DataGridViewRenderer but re-declares its Type as RadGridView.
            RenderManager.SetRenderer<RadGridView> (new RadGridViewRenderer ());
        }

        /// <summary>Initializes a new instance of the RadGridView class.</summary>
        public RadGridView ()
        {
            MasterTemplate = new MasterGridViewTemplate (this);
            TableElement = new GridTableElement { ViewElement = RootElement, Grid = this };

            // Telerik's rows are 24px and its header row 30, whatever the font, not the WinForms grid's sized to the font.
            ApplyRowSizing ();

            // And its row header column is 20px wide (the current-row arrow's strip), not the WinForms grid's 41.
            base.RowHeadersWidth = GridTableElement.DefaultRowHeaderColumnWidth;

            // Telerik's grid selects whole rows by default (GridViewSelectionMode.FullRowSelect), which is also
            // what the Telerik-typed SelectionMode reports; the WinForms default underneath selects cells.
            base.SelectionMode = DataGridViewSelectionMode.FullRowSelect;

            // Telerik's grid adds rows only through its own "Click here to add a new row" row (AllowAddNewRow, see
            // ShowNewRow). The WinForms grid's new row underneath showed as well, a blank "*" row after the data, even
            // with AllowAddNewRow off or the grid read-only.
            AllowUserToAddRows = false;

            // Telerik's grid is white below its last row, not the WinForms grid's ControlDark.
            BackgroundColor = System.Drawing.Color.Empty;

            // And its grid lines and frame are its theme's pale ones, not the WinForms grid's WindowFrame lines in a
            // black FixedSingle frame.
            GridColor = System.Drawing.Color.Empty;
            BorderStyle = BorderStyle.Fixed3D;

            // Descriptor changes (add/remove/clear) rebuild the displayed view.
            SortDescriptors.Changed = () => { SyncSortGlyphs (); RebuildView (); };
            SortDescriptors.Changing = (action, descriptor) => _sortChangingRaised || RaiseSortChanging (action, descriptor, null);
            GroupDescriptors.Changed = () => { _seenGroupKeys.Clear (); RefreshLayout (); RebuildView (); };
            FilterDescriptors.Changed = RebuildView;
            SummaryRowsTop.Changed = RebuildView;
            SummaryRowsBottom.Changed = RebuildView;
            GroupSummaryItems.Changed = RebuildView;

            // Forward the real (raised) base events to their Telerik-shaped equivalents so migrated
            // grid handlers actually run. CellClick also drives CommandCellClick (Telerik's button-
            // column command pattern dispatches by ColumnInfo.Name), and selection changes drive both
            // SelectionChanged and CurrentRowChanged.
            base.CellClick += (_, e) => {
                var args = BuildCellArgs (e.ColumnIndex, e.RowIndex);
                _cellClick?.Invoke (this, args);

                // Telerik raises CommandCellClick for a command column's button only, with the cell's
                // GridCommandCellElement as the sender -- handlers DirectCast it to read ColumnInfo and
                // RowInfo. This raised it for every cell, with the grid as the sender.
                if (_commandCellClick is not null && args.Row is { } row && args.Column is GridViewCommandColumn or DataGridViewButtonColumn) {
                    var element = new GridCommandCellElement {
                        Value = args.Value,
                        RowIndex = e.RowIndex,
                        ColumnIndex = e.ColumnIndex,
                        ColumnInfo = args.Column as GridViewDataColumn,
                        RowInfo = row
                    };

                    args.CellElement = element;
                    _commandCellClick.Invoke (element, args);
                }
            };
            base.CellValueChanged += (_, e) => {
                // ValueChanging first (Telerik's pre-validation hook): a handler may reject the new
                // value outright, same revert-to-old-value behavior as a CellValidating cancel.
                if (RaiseValueChanging (e.ColumnIndex, e.RowIndex))
                    return;

                // Validation next: a handler may reject the new value (revert to the captured old value).
                if (RaiseCellValidating (e.ColumnIndex, e.RowIndex))
                    return;

                // Enforce GridViewDecimalColumn constraints (min/max/decimal places) on the new value.
                NormalizeDecimalCell (e.ColumnIndex, e.RowIndex);
                NormalizeTextCell (e.ColumnIndex, e.RowIndex);

                var args = BuildCellArgs (e.ColumnIndex, e.RowIndex);
                _cellValueChanged?.Invoke (this, args);
                _valueChanged?.Invoke (this, args);

                // A value change in a grouped/filtered/sorted column must re-flow the view.
                if (HasViewTransform)
                    RebuildView ();
            };
            base.CellEndEdit += (_, e) => _cellEndEdit?.Invoke (this, BuildCellArgs (e.ColumnIndex, e.RowIndex));
            base.CellEndEdit += (_, e) => {
                var v = BuildCellArgs (e.ColumnIndex, e.RowIndex);
                CellValidated?.Invoke (this, new CellValidatedEventArgs {
                    RowIndex = e.RowIndex, ColumnIndex = e.ColumnIndex,
                    Column = e.ColumnIndex >= 0 && e.ColumnIndex < base.Columns.Count ? base.Columns[e.ColumnIndex] : null,
                    Row = v.Row, Value = v.Value
                });
            };
            base.CellBeginEdit += (_, e) => {
                _editOldValue = CellValueAt (e.RowIndex, e.ColumnIndex);

                if (_cellBeginEdit is not null) {
                    var args = new GridViewCellCancelEventArgs { RowIndex = e.RowIndex, ColumnIndex = e.ColumnIndex, Row = RowAt (e.RowIndex) };
                    _cellBeginEdit.Invoke (this, args);

                    // Telerik's CellBeginEdit is cancellable. This built the args, raised them and
                    // dropped the answer, so a handler refusing an edit -- a read-only cell decided at
                    // runtime, a row the user may not touch -- was ignored and the editor opened
                    // anyway. The base event honours its own Cancel (DataGridView.cs:148), so
                    // forwarding it is all that was missing.
                    if (args.Cancel) {
                        e.Cancel = true;
                        return;
                    }
                }

                // EditorRequired follows, as Telerik orders them: the edit is going ahead and an editor
                // is about to open (W6 mechanisms, #176). These args carry no editor type, so what a
                // handler can say is no -- Cancel keeps the cell out of edit mode.
                if (EditorRequired is not null) {
                    var required = new GridViewCellCancelEventArgs { RowIndex = e.RowIndex, ColumnIndex = e.ColumnIndex, Row = RowAt (e.RowIndex) };
                    EditorRequired.Invoke (this, required);

                    if (required.Cancel)
                        e.Cancel = true;
                }
            };
            base.SelectionChanged += (_, e) => {
                _selectionChanged?.Invoke (this, e);
                RaiseCurrentRowOrColumnChanged ();
            };
            // Base CellDoubleClick is not raised; derive it from the control's double-click + current cell.
            DoubleClick += (_, _) => {
                var cell = base.CurrentCell;
                if (cell is not null)
                    _cellDoubleClick?.Invoke (this, BuildCellArgs (cell.ColumnIndex, cell.RowIndex));
            };
            base.CurrentCellChanged += (_, _) => CurrentCellChanged?.Invoke (this, new CurrentCellChangedEventArgs ());
        }

        /// <summary>Occurs when the current cell changes. Telerik-typed replacement of the base event.</summary>
        public new event EventHandler<CurrentCellChangedEventArgs>? CurrentCellChanged;

        /// <summary>
        /// Occurs as each group summary value is evaluated, before it is formatted into the summary
        /// row. A handler may replace <see cref="GroupSummaryEvaluationEventArgs.Value"/> or
        /// <see cref="GroupSummaryEvaluationEventArgs.FormatString"/>.
        /// </summary>
        /// <remarks>
        /// <see cref="GroupSummaryEvaluationEventArgs.Group"/> is the group being summarised, or null
        /// for a grand total from <see cref="SummaryRowsTop"/>/<see cref="SummaryRowsBottom"/> -- which
        /// is what the property's own documentation says it means.
        /// </remarks>
        public event EventHandler<GroupSummaryEvaluationEventArgs>? GroupSummaryEvaluate;

        /// <summary>
        /// Occurs before a group expands or collapses. Setting
        /// <see cref="GroupExpandingEventArgs.Cancel"/> leaves the group as it was.
        /// </summary>
        /// <remarks>
        /// Raised for both routes into the same state: clicking a group header row, and
        /// <see cref="DataGroup.Expand"/>/<see cref="DataGroup.Collapse"/> through the object model.
        /// Not raised by <see cref="ExpandAllGroups"/>/<see cref="CollapseAllGroups"/>: those are bulk
        /// operations, and a per-group veto part-way through one would leave the grid in a state the
        /// caller did not ask for and cannot see.
        /// </remarks>
        public event EventHandler<GroupExpandingEventArgs>? GroupExpanding;

#pragma warning disable CS0067 // Grouping-internals events: declared for source compat; the compat grid does not raise them.
        /// <summary>Occurs when a cell visual element is created. Never raised by the compat grid (it has no element tree).</summary>
        /// <remarks>
        /// Telerik raises this so an application can substitute the element type used for a cell. This
        /// grid renders cells directly rather than building a tree of visual elements, so there is no
        /// creation to announce and nothing a handler could return that anything would read. Kept as a
        /// real event -- a handler is retained and can be removed -- but it cannot be raised without an
        /// element tree to raise it about.
        /// </remarks>
        public event EventHandler<GridViewCreateCellEventArgs>? CreateCell;

#pragma warning restore CS0067

        /// <summary>Occurs when a row is added through the "add new row" row, so a handler can fill in its default values.</summary>
        /// <remarks>Raised as of W6 mechanisms (#176) by <see cref="AddNewRow"/> -- the action behind a
        /// click on the placeholder -- once the row is in the grid: <c>e.Row</c> is the new row, and
        /// what a handler writes into its cells is what the row shows.</remarks>
        public new event EventHandler<GridViewRowEventArgs>? DefaultValuesNeeded;
        // Sorted is inherited from the base DataGridView (WinForms parity; plain DataGridView-typed
        // designer fields like RadGridViewAmounts also need it).

        /// <summary>
        /// Occurs when a row is validating before commit (Telerik-typed replacement of the base
        /// DataGridView.RowValidating). Raised by the base grid's row-commit cycle -- setting
        /// <c>Cancel</c> keeps the row current, exactly as in Telerik.
        /// </summary>
        public new event EventHandler<RowValidatingEventArgs>? RowValidating;

        /// <summary>
        /// Auto-generate Telerik-shaped columns, so every member of <see cref="Columns"/> really is a
        /// <see cref="GridViewDataColumn"/>.
        /// </summary>
        /// <remarks>
        /// The base grid generates plain WinForms columns, which is right for a DataGridView and wrong
        /// here: GridViewColumnCollection is typed as GridViewDataColumn, so a bound RadGridView threw
        /// InvalidCastException from its indexer and its enumerator the first time app code touched
        /// Columns -- which is what every "format the columns after binding" helper does. Real Telerik
        /// owns column creation the same way and never puts a foreign column type in this collection.
        ///
        /// Image-typed members included: they generate a GridViewImageColumn, which renders through the
        /// column-level DisplaysAsImage hook rather than by being a concrete DataGridViewImageColumn --
        /// a type it cannot also derive from and still belong to this collection.
        /// </remarks>
        protected override DataGridViewColumn CreateBoundColumn (string member, Type? memberType)
        {
            var type = memberType is null ? null : Nullable.GetUnderlyingType (memberType) ?? memberType;

            var generated = base.CreateBoundColumn (member, memberType);

            var isImage = type is not null
                && (typeof (Majorsilence.Forms.Drawing.Image).IsAssignableFrom (type) || type == typeof (byte[]));

            GridViewDataColumn column = isImage ? new GridViewImageColumn ()
                : type == typeof (bool) ? new GridViewCheckBoxColumn ()
                : type == typeof (decimal) ? new GridViewDecimalColumn ()
                : type == typeof (DateTime) ? new GridViewDateTimeColumn ()
                : new GridViewTextBoxColumn ();

            // Same identity the base assigned: Name and DataPropertyName both carry the member name so
            // Columns[name] still matches after app code reassigns HeaderText.
            column.HeaderText = generated.HeaderText;
            column.Name = generated.Name;
            column.DataPropertyName = generated.DataPropertyName;
            column.Width = generated.Width;
            column.IsAutoGenerated = true;
            // The member's type, as the base gave its own column: a column's NullValue is read as one of them.
            column.ValueType = generated.ValueType;
            return column;
        }

        // Keeps the columns when DataSource is set to null, as this grid always has: the WinForms rule (the
        // bound columns are taken out) has not been measured on Telerik, whose column rules differ.
        internal override void RemoveBoundColumnsOnUnbind ()
        {
        }

        // Upstream does not rebuild the columns a grid already has when it is bound. Measured on Telerik
        // (UI for WinForms 2026.2.520): a grid holding columns -- added by code or by LoadLayout --
        // keeps them across the bind, in their order, filled from the fields they name; a generated
        // column whose field the source lacks is removed, and one the app added stays, empty. Columns
        // for the source's other fields are generated, at the end, only when the schema differs from
        // the one bound before: binding a grid that was unbound, or that is rebound to the same schema,
        // generates none. A grid with no columns generates them all, in the source's order.
        internal override void RegenerateBoundColumns (IReadOnlyList<KeyValuePair<string, Type?>> members, IReadOnlyList<string>? previousMembers)
        {
            if (base.Columns.Count == 0) {
                base.RegenerateBoundColumns (members, previousMembers);
                return;
            }

            var fields = new HashSet<string> (members.Select (m => m.Key), StringComparer.OrdinalIgnoreCase);

            for (var i = base.Columns.Count - 1; i >= 0; i--)
                if (base.Columns[i] is GridViewColumn { IsAutoGenerated: true } generated && !fields.Contains (generated.DataPropertyName))
                    base.Columns.RemoveAt (i);

            if (previousMembers is null || previousMembers.SequenceEqual (members.Select (m => m.Key), StringComparer.Ordinal))
                return;

            var present = new HashSet<string> (base.Columns.Cast<DataGridViewColumn> ().Select (c => c.DataPropertyName), StringComparer.OrdinalIgnoreCase);

            foreach (var member in members)
                if (!present.Contains (member.Key))
                    base.Columns.Add (GenerateBoundColumn (member.Key, member.Value));
        }

        /// <inheritdoc/>
        protected override void OnRowValidating (DataGridViewCellCancelEventArgs e)
        {
            Guard.ThrowIfNull (e);

            // WinForms-typed subscribers first (they may cancel), then the Telerik-typed event.
            base.OnRowValidating (e);

            if (e.Cancel || RowValidating is null)
                return;

            var row = e.RowIndex >= 0 && e.RowIndex < base.Rows.Count ? base.Rows[e.RowIndex] : null;

            if (row is null || IsStructuralRow (row))
                return;

            var args = new RowValidatingEventArgs { Row = new GridViewDataRowInfo (row) };
            RowValidating (this, args);
            e.Cancel = args.Cancel;
        }

        /// <summary>Gets the master template (Telerik configuration façade over this grid).</summary>
        public MasterGridViewTemplate MasterTemplate { get; }

        private string theme_name = string.Empty;

        /// <summary>
        /// Gets or sets the Telerik theme the grid paints with while <see cref="ThemeResolutionService.ApplicationThemeName"/>
        /// is empty (which, when set, wins, as in Telerik). "Fluent" and "FluentDark" are painted; any other name leaves the
        /// grid in this library's theme colours.
        /// </summary>
        public string ThemeName {
            get => theme_name;
            set {
                value ??= string.Empty;
                if (value == theme_name)
                    return;

                theme_name = value;
                Invalidate ();
            }
        }

        // The Telerik theme's colours the grid paints with (ThemeResolutionService decides the theme), or null.
        internal RadGridThemePalette? TelerikTheme
            => RadGridThemePalette.For (ThemeResolutionService.ResolveThemeName (theme_name), ThemeResolutionService.ApplicationAccentColor);

        internal override DataGridViewThemePalette? ThemePalette => TelerikTheme?.Grid;

        // Telerik's grid marks a selected row in its default theme's pale amber and leaves the text black,
        // where the WinForms grid underneath uses SystemColors.Highlight with HighlightText -- blue with
        // white text, which is what every grid in a migrated application showed. Measured on UI for WinForms
        // 2026.2.520 under the default theme (probes/wfgridsel): a row selected but not current fills a flat
        // #FFE7AE right across its width and keeps #000000 text.
        //
        // Only the fallback, so a named theme still wins: Fluent paints its selection in the accent colour,
        // and ThemePalette is consulted before either of these. A selection colour the application set on
        // DefaultCellStyle wins over both, which is why these defer to it rather than being set there -- the
        // constructor setting it outright made the grid ignore the Fluent palette.
        //
        // Not matched: Telerik fills the CURRENT row with a vertical gradient around #FFE3A2, a shade darker
        // than the selection. There is no current-row style in the model underneath and no per-row gradient,
        // so a current row takes this same flat fill.
        internal override System.Drawing.Color SelectionBackgroundFallback
            => DefaultCellStyle.OwnSelectionBackColor.IsEmpty
                ? System.Drawing.Color.FromArgb (0xFF, 0xE7, 0xAE)
                : base.SelectionBackgroundFallback;

        internal override System.Drawing.Color? SelectionForegroundFallback
            => DefaultCellStyle.OwnSelectionForeColor.IsEmpty
                ? System.Drawing.Color.FromArgb (0, 0, 0)
                : base.SelectionForegroundFallback;

        /// <summary>Gets the root element of the grid (stub).</summary>
        public RadElement GridViewElement { get; } = new RadElement ();

        /// <summary>Gets the root element of the grid (stub).</summary>
        public RadElement RootElement { get; } = new RadElement ();

        /// <summary>Gets the table (view) element shared by every row of this grid. Passed to <see cref="RowFormatting"/> handlers as <c>e.RowElement.TableElement</c>.</summary>
        public GridTableElement TableElement { get; }

        /// <summary>Gets or sets how the grid is split into panes. No-op stub; setting it invalidates the grid.</summary>
        public RadGridViewSplitMode SplitMode {
            get => _splitMode;
            set { _splitMode = value; Invalidate (); }
        }
        private RadGridViewSplitMode _splitMode = RadGridViewSplitMode.None;

        /// <summary>
        /// Gets or sets the current row as a Telerik <see cref="GridViewRowInfo"/>, or null
        /// (group-header rows return null; assigning null clears the selection).
        /// </summary>
        public new GridViewRowInfo? CurrentRow {
            get {
                var row = base.CurrentRow;

                if (row?.Tag is GridSummaryRow)
                    return new GridViewSummaryRowInfo (row);

                return row is null || IsStructuralRow (row) ? null : new GridViewDataRowInfo (row);
            }
            set {
                if (value is null) {
                    ClearSelection ();
                    return;
                }

                if (value.DataRow.Cells.Count > 0)
                    base.CurrentCell = value.DataRow.Cells[0];
            }
        }

        /// <summary>Gets the data rows, accessible Telerik-style (indexer/enumeration yield <see cref="GridViewRowInfo"/>). Injected group-header rows are not included.</summary>
        public new GridViewRowInfoCollection Rows => new GridViewRowInfoCollection (this, displayed: false);

        /// <summary>
        /// Gets the columns, accessible Telerik-style (indexer/enumeration yield
        /// <see cref="GridViewDataColumn"/>). Every column this grid creates is a
        /// GridViewDataColumn (see <see cref="CreateColumnInstance"/>), so the casts hold.
        /// </summary>
        public new GridViewColumnCollection Columns => new GridViewColumnCollection (base.Columns);

        /// <summary>
        /// Creates <see cref="GridViewDataColumn"/> instances for string-based adds and data-bound
        /// auto-generation so every column owned by this grid carries the Telerik-compat surface.
        /// </summary>
        protected internal override DataGridViewColumn CreateColumnInstance (string headerText) => new GridViewDataColumn { HeaderText = headerText };

        /// <summary>Gets the column-chooser object. Non-null opaque stub — legacy code null-checks it before saving/loading layouts.</summary>
        public object ColumnChooser { get; } = new object ();

        /// <summary>Gets or sets whether the grid auto-scrolls. Stored stub — the compat grid manages its own scrollbars.</summary>
        public bool AutoScroll { get; set; } = true;

        /// <summary>Gets or sets how cells enter edit mode.</summary>
        /// <remarks>
        /// Real as of W6 mechanisms (#176), through the grid's <see cref="DataGridView.EditMode"/>:
        /// programmatically is <c>EditProgrammatically</c> (nothing the user does opens an editor),
        /// on single click is <c>EditOnEnter</c> (the cell becoming current opens one), on double click
        /// -- the default -- is <c>EditOnKeystrokeOrF2</c>, so typing and F2 open one as well as a
        /// double-click, as they did before, and on key press is <c>EditOnKeystroke</c>.
        /// </remarks>
        public RadGridViewBeginEditMode BeginEditMode {
            get => begin_edit_mode;
            set {
                begin_edit_mode = value;
                EditMode = value switch {
                    RadGridViewBeginEditMode.BeginEditProgrammatically => DataGridViewEditMode.EditProgrammatically,
                    RadGridViewBeginEditMode.BeginEditOnSingleClick => DataGridViewEditMode.EditOnEnter,
                    RadGridViewBeginEditMode.BeginEditOnKeyPressOrSelectFirstChar => DataGridViewEditMode.EditOnKeystroke,
                    _ => DataGridViewEditMode.EditOnKeystrokeOrF2,
                };
            }
        }

        private RadGridViewBeginEditMode begin_edit_mode = RadGridViewBeginEditMode.BeginEditOnDoubleClick;

        // MasterTemplate.AllowCopyPaste: the copy half gates Ctrl+C through the grid's own copy mode.
        internal void ApplyCopyPaste (CopyPasteMode mode)
            => ClipboardCopyMode = (mode & CopyPasteMode.Copy) == 0
                ? DataGridViewClipboardCopyMode.Disable
                : (mode & CopyPasteMode.CopyHeaderText) != 0
                    ? DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText
                    : DataGridViewClipboardCopyMode.EnableWithAutoHeaderText;

        // TableElement.RowHeight: the template for new rows, and every row already here.
        //
        // The argument is a height as Telerik declares it; Pitch turns it into the laid-out one. Doing
        // that here rather than at the call sites is what keeps the three paths that size rows -- this
        // one, AutoSizeRows, and the cell-formatting one -- from disagreeing by a pixel.
        internal void ApplyRowHeight (int height)
        {
            height = Pitch (height);
            RowTemplate.Height = height;

            // A snapshot: resizing a row can make the grid rebuild its view.
            // A row with a height of its own keeps it, as Telerik's does.
            foreach (var row in base.Rows.Cast<DataGridViewRow> ().ToList ())
                if (!GridViewRowInfo.HasOwnHeight (row))
                    row.Height = height;

            PerformLayout ();
            Invalidate ();
        }

        /// <summary>Gets the editor of the cell being edited, or null.</summary>
        /// <remarks>A combo column's cell is edited with a <see cref="RadDropDownListEditor"/>, reported from
        /// <c>CellBeginEdit</c> until its drop-down closes, as Telerik's is. A text cell's editor is the grid's
        /// own and is not reported.</remarks>
        public IInputEditor? ActiveEditor => active_editor;

        private IInputEditor? active_editor;

        // The one drop-down editor a grid's combo edits share, as Telerik's grid keeps one per editor type.
        private RadDropDownListEditor? combo_editor;

        // The list of the combo drop-down open now, for the tests.
        internal ListBox? OpenComboList { get; private set; }

        /// <summary>Auto-sizes all columns using the specified mode. The mode is advisory in the compat grid; sizing delegates to <see cref="BestFitColumns()"/>.</summary>
        public void BestFitColumns (BestFitColumnMode mode) => BestFitColumns ();

        /// <summary>Gets the number of data rows the grid holds, on every page and whether filtered out or not.</summary>
        public new int RowCount => _master.Count;

        // The data rows the grid holds, in the order it holds them -- Rows.
        internal IReadOnlyList<DataGridViewRow> MasterRows => _master;

        // The data rows on display, in display order -- ChildRows.
        internal List<DataGridViewRow> DisplayedRows ()
        {
            var list = new List<DataGridViewRow> ();
            foreach (var row in base.Rows)
                if (!IsStructuralRow (row))
                    list.Add (row);
            return list;
        }

        // Removes a data row the grid holds, shown or not. A bound row goes from its list, as the Delete key
        // removes one, and the rebind that follows takes it out of the grid.
        internal void RemoveMasterRow (DataGridViewRow row)
        {
            if (DataSource is not null) {
                if (!RemoveBoundItem (row))
                    base.Rows.Remove (row);
                return;
            }

            // On display it goes through the grid's rows; hidden, only the master holds it.
            if (!base.Rows.Remove (row) && _master.Remove (row))
                RebuildView ();
        }

        // Removes every data row, shown or not.
        internal void ClearMasterRows ()
        {
            if (DataSource is null)
                _master.Clear ();

            base.Rows.Clear ();
        }

        // ── Telerik config surface (forwarded to MasterTemplate so grid.X and grid.MasterTemplate.X agree) ──

        /// <summary>Gets or sets whether the "add new row" placeholder is shown.</summary>
        public bool AllowAddNewRow { get => MasterTemplate.AllowAddNewRow; set { MasterTemplate.AllowAddNewRow = value; RebuildView (); Invalidate (); } }
        /// <summary>Gets or sets whether rows can be deleted (via the Delete key).</summary>
        public bool AllowDeleteRow { get => MasterTemplate.AllowDeleteRow; set => MasterTemplate.AllowDeleteRow = value; }

        /// <summary>Gets or sets where the new-row placeholder is shown: above the rows or below them (the default here; Telerik's is above).</summary>
        public SystemRowPosition AddNewRowPosition { get => MasterTemplate.AddNewRowPosition; set => MasterTemplate.AddNewRowPosition = value; }

        /// <summary>Gets or sets whether the user may resize rows by dragging a row header's border. On by default, as Telerik's is.</summary>
        public bool AllowRowResize { get => MasterTemplate.AllowRowResize; set => MasterTemplate.AllowRowResize = value; }
        /// <summary>Gets or sets whether rows can be edited. Setting false makes the grid read-only.</summary>
        public bool AllowEditRow { get => MasterTemplate.AllowEditRow; set { MasterTemplate.AllowEditRow = value; ApplyEditability (); } }

        // Editing is allowed only when not read-only (grid- or template-level) and AllowEditRow is set.
        internal bool CanEditCells => AllowEditRow && !MasterTemplate.ReadOnly && !base.ReadOnly;

        // Reflects the Telerik read-only flags onto the base grid so all edit paths (F2, text, etc.) honor them.
        internal void ApplyEditability () => base.ReadOnly = MasterTemplate.ReadOnly || !MasterTemplate.AllowEditRow;
        /// <summary>Gets or sets whether columns can be reordered by dragging their headers.</summary>
        public bool AllowColumnReorder { get => MasterTemplate.AllowColumnReorder; set => MasterTemplate.AllowColumnReorder = value; }
        /// <summary>Gets or sets whether the column chooser is allowed.</summary>
        public bool AllowColumnChooser { get => MasterTemplate.AllowColumnChooser; set => MasterTemplate.AllowColumnChooser = value; }
        /// <summary>Gets or sets whether multiple rows can be selected.</summary>
        public new bool MultiSelect { get => MasterTemplate.MultiSelect; set { MasterTemplate.MultiSelect = value; base.MultiSelect = value; } }

        internal void SetEngineMultiSelect (bool value) => base.MultiSelect = value;
        /// <summary>Gets or sets the auto-size columns mode. Forwards to MasterGridViewTemplate's own AutoSizeColumnsMode.</summary>
        public new GridViewAutoSizeColumnsMode AutoSizeColumnsMode { get => MasterTemplate.AutoSizeColumnsMode; set => MasterTemplate.AutoSizeColumnsMode = value; }

        /// <summary>Gets or sets whether the in-grid column filtering UI (funnel popups) is enabled.</summary>
        public bool EnableFiltering {
            get => MasterTemplate.EnableFiltering;
            set => MasterTemplate.EnableFiltering = value;   // the template refreshes the layout (filter row)
        }

        /// <summary>Gets or sets whether the filtering row is shown below the headers while filtering is enabled
        /// (Telerik's <c>ShowFilteringRow</c>, on by default; forwards to the master template).</summary>
        public bool ShowFilteringRow {
            get => MasterTemplate.ShowFilteringRow;
            set => MasterTemplate.ShowFilteringRow = value;
        }

        /// <summary>Gets or sets whether the row header column (the current-row indicator left of the cells) is shown
        /// (Telerik's <c>ShowRowHeaderColumn</c>, on by default; forwards to the master template).</summary>
        /// <remarks>It is the grid's row headers, <see cref="DataGridView.RowHeadersVisible"/>, as wide as
        /// <see cref="GridTableElement.RowHeaderColumnWidth"/> says.</remarks>
        public bool ShowRowHeaderColumn {
            get => MasterTemplate.ShowRowHeaderColumn;
            set => MasterTemplate.ShowRowHeaderColumn = value;
        }

        // Telerik draws filter buttons in the header cells only with ShowHeaderCellButtons (Excel-like
        // filtering); otherwise filtering is the filtering row.
        internal bool ShowsHeaderFilterButtons => EnableFiltering && MasterTemplate.ShowHeaderCellButtons;

        // Telerik's header cells keep one line and end a caption that does not fit with "..." (see the renderer).
        internal override bool HeaderWraps => false;

        // Its headers are Telerik's, with their filter buttons, not the WinForms grid's: under the upstream look a caption was
        // laid out as a DataGridViewColumnHeaderCell's, across the filter button, and the header sized and coloured as one.
        internal override bool UsesUpstreamHeaders => false;

        // EnableFiltering / ShowFilteringRow / ShowHeaderCellButtons changed on the template.
        internal void OnFilteringLayoutChanged ()
        {
            if (!ShowFilterRow)
                CloseFilterEditor ();
            RefreshLayout ();
        }

        /// <summary>Gets or sets whether sorting is enabled. When false, header-click sorting is disabled for every column.</summary>
        public bool EnableSorting {
            get => MasterTemplate.EnableSorting;
            set { MasterTemplate.EnableSorting = value; ApplyEnableSorting (); }
        }

        // When sorting is disabled grid-wide, force every column non-sortable (the base only sorts
        // columns whose Sortable flag is true). Applied on set and whenever the column set changes.
        private void ApplyEnableSorting ()
        {
            // MasterTemplate may be null if a base-ctor column change fires before our ctor body runs.
            if (MasterTemplate is null || MasterTemplate.EnableSorting)
                return;

            foreach (DataGridViewColumn column in base.Columns)
                column.Sortable = false;
        }

        /// <inheritdoc/>
        internal override void OnColumnsChanged ()
        {
            base.OnColumnsChanged ();
            ApplyEnableSorting ();
            ApplyAutoSizeColumns ();
            OnPagingLayoutChanged ();
        }

        /// <inheritdoc/>
        protected override void SetBoundsCore (int x, int y, int width, int height, BoundsSpecified specified)
        {
            base.SetBoundsCore (x, y, width, height, specified);
            ApplyAutoSizeColumns ();
        }

        /// <summary>
        /// Sizes visible columns to fill the viewport (by <see cref="DataGridViewColumn.FillWeight"/>) when
        /// <see cref="GridViewTemplate.AutoSizeColumnsMode"/> is <see cref="GridViewAutoSizeColumnsMode.Fill"/>.
        /// Re-entrancy-guarded because setting a column width re-raises the column-changed notification.
        /// </summary>
        internal void ApplyAutoSizeColumns ()
        {
            if (_applyingAutoSize || MasterTemplate is null || MasterTemplate.AutoSizeColumnsMode != GridViewAutoSizeColumnsMode.Fill)
                return;

            var visible = base.Columns.Where (c => c.Visible).ToList ();
            if (visible.Count == 0)
                return;

            var content = GetContentArea ();
            var availableDevice = content.Width - (RowHeadersVisible ? ScaledRowHeadersWidth : 0);
            var available = DeviceToLogicalUnits (availableDevice);
            if (available <= 0)
                return;

            var totalWeight = visible.Sum (c => c.FillWeight <= 0 ? 1f : c.FillWeight);
            if (totalWeight <= 0)
                return;

            _applyingAutoSize = true;
            try {
                var used = 0;
                for (var i = 0; i < visible.Count; i++) {
                    var column = visible[i];
                    int width;
                    if (i == visible.Count - 1) {
                        width = Math.Max (column.MinimumWidth, available - used);
                    } else {
                        var weight = column.FillWeight <= 0 ? 1f : column.FillWeight;
                        width = Math.Max (column.MinimumWidth, (int)(available * (weight / totalWeight)));
                        used += width;
                    }
                    column.Width = width;
                }
            } finally {
                _applyingAutoSize = false;
            }

            Invalidate ();
        }

        // Clamps a GridViewDecimalColumn cell's value to [Minimum, Maximum] and rounds to DecimalPlaces.
        private void NormalizeDecimalCell (int columnIndex, int rowIndex)
        {
            if (columnIndex < 0 || columnIndex >= base.Columns.Count || base.Columns[columnIndex] is not GridViewDecimalColumn dc)
                return;
            if (rowIndex < 0 || rowIndex >= base.Rows.Count)
                return;

            var row = base.Rows[rowIndex];
            if (IsStructuralRow (row) || columnIndex >= row.Cells.Count)
                return;

            var cell = row.Cells[columnIndex];
            if (cell.Value is null)
                return;

            if (!decimal.TryParse (cell.Value.ToString (),
                    NumberStyles.Any | NumberStyles.AllowCurrencySymbol, CultureInfo.CurrentCulture, out var value))
                return;

            var clamped = ClampDecimal (dc, value);
            if (clamped != value)
                cell.Value = clamped;
        }

        // Enforces GridViewTextBoxColumn.MaxInputLength by truncating an over-long value.
        private void NormalizeTextCell (int columnIndex, int rowIndex)
        {
            if (columnIndex < 0 || columnIndex >= base.Columns.Count
                || base.Columns[columnIndex] is not GridViewTextBoxColumn tc || tc.MaxInputLength <= 0)
                return;
            if (rowIndex < 0 || rowIndex >= base.Rows.Count)
                return;

            var row = base.Rows[rowIndex];
            if (IsStructuralRow (row) || columnIndex >= row.Cells.Count)
                return;

            var cell = row.Cells[columnIndex];
            if (cell.Value?.ToString () is string text && text.Length > tc.MaxInputLength)
                cell.Value = text.Substring (0, tc.MaxInputLength);
        }

        /// <summary>Clamps a value to the column's [Minimum, Maximum] range and rounds to its DecimalPlaces.</summary>
        internal static decimal ClampDecimal (GridViewDecimalColumn column, decimal value)
        {
            if (value < column.Minimum)
                value = column.Minimum;
            if (value > column.Maximum)
                value = column.Maximum;

            var places = Math.Min (Math.Max (0, column.DecimalPlaces), 28);
            return Math.Round (value, places, MidpointRounding.AwayFromZero);
        }

        /// <summary>Gets or sets whether grouped data auto-expands. Stub retained for compatibility.</summary>
        public bool AutoExpandGroups { get => MasterTemplate.AutoExpandGroups; set => MasterTemplate.AutoExpandGroups = value; }
        /// <summary>Gets or sets whether the columns the grid is grouped by stay shown (off by default, as Telerik's).</summary>
        public bool ShowGroupedColumns { get => MasterTemplate.ShowGroupedColumns; set => MasterTemplate.ShowGroupedColumns = value; }

        // On by default, as Telerik's are: a RadGridView shows the "drag a column here to group" panel and
        // groups unless the designer turns them off.
        private bool _showGroupPanel = true;
        /// <summary>Gets or sets whether the group panel (drag a column header here to group) is shown.</summary>
        public bool ShowGroupPanel {
            get => _showGroupPanel;
            set {
                if (_showGroupPanel == value)
                    return;
                _showGroupPanel = value;
                RefreshLayout ();
            }
        }

        private bool _enableGrouping = true;
        /// <summary>Gets or sets whether grouping (group panel, right-click "group by", drag-to-group) is enabled.</summary>
        public bool EnableGrouping {
            get => _enableGrouping;
            set {
                _enableGrouping = value;
                if (!value)
                    ClearGrouping ();
            }
        }

        private int _currentPage;
        /// <summary>Gets or sets whether paging is enabled. When on (with a positive <see cref="PageSize"/>), only the current page is shown.</summary>
        public bool EnablePaging {
            get => MasterTemplate.EnablePaging;
            set => MasterTemplate.EnablePaging = value;   // the template resets the page and refreshes the view and panel
        }
        /// <summary>Gets or sets the number of rows per page.</summary>
        public int PageSize {
            get => MasterTemplate.PageSize;
            set => MasterTemplate.PageSize = value;
        }

        // MasterTemplate.EnablePaging or PageSize changed: back to the first page, and the paging panel shown or hidden.
        internal void OnPagingChanged ()
        {
            _currentPage = 0;
            RebuildView ();
            OnPagingLayoutChanged ();
            Invalidate ();
        }
        /// <summary>Whether paging is currently in effect (enabled, positive page size, and not grouping).</summary>
        internal bool PagingActive => MasterTemplate.EnablePaging && MasterTemplate.PageSize > 0 && GroupDescriptors.Count == 0;
        /// <summary>Gets the number of pages given the current filter/search and page size.</summary>
        public int PageCount => PagingActive ? Math.Max (1, (FilteredMaster ().Count + PageSize - 1) / PageSize) : 1;
        /// <summary>Gets or sets the current (0-based) page index.</summary>
        public int CurrentPageIndex { get => _currentPage; set => GoToPage (value); }
        /// <summary>Navigates to the specified (0-based) page, clamped to the valid range.</summary>
        public void GoToPage (int index)
        {
            var clamped = Math.Max (0, Math.Min (index, PageCount - 1));
            if (clamped == _currentPage)
                return;
            _currentPage = clamped;
            RebuildView ();
            Invalidate ();
        }
        /// <summary>Moves to the next page.</summary>
        public void NextPage () => GoToPage (_currentPage + 1);
        /// <summary>Moves to the previous page.</summary>
        public void PrevPage () => GoToPage (_currentPage - 1);

        private bool _enableAlternatingRowColor;
        /// <summary>Gets or sets whether alternating rows are colored. Defaults to false (Telerik default).</summary>
        public bool EnableAlternatingRowColor {
            get => _enableAlternatingRowColor;
            set { _enableAlternatingRowColor = value; Invalidate (); }
        }

        /// <inheritdoc/>
        protected internal override bool AlternatingRowColorsEnabled => _enableAlternatingRowColor;

        // ── Descriptors (also surfaced on MasterTemplate) ──

        /// <summary>Gets the sort descriptors. Changing the collection re-sorts the view.</summary>
        public GridDescriptorCollection<SortDescriptor> SortDescriptors { get; } = new ();
        /// <summary>Gets the group descriptors. Changing the collection re-groups the view.</summary>
        public GridDescriptorCollection<GroupDescriptor> GroupDescriptors { get; } = new ();
        /// <summary>Gets the filter descriptors. Changing the collection re-filters the view.</summary>
        public GridDescriptorCollection<FilterDescriptor> FilterDescriptors { get; } = new ();
        /// <summary>Gets the summary rows shown above the data (grand totals). Changing the collection rebuilds the view.</summary>
        public GridDescriptorCollection<GridViewSummaryRowItem> SummaryRowsTop { get; } = new ();
        /// <summary>Gets the summary rows shown below the data (grand totals). Changing the collection rebuilds the view.</summary>
        public GridDescriptorCollection<GridViewSummaryRowItem> SummaryRowsBottom { get; } = new ();
        /// <summary>Gets the aggregate items shown as a footer under each (leaf) group when grouping is active.</summary>
        public GridDescriptorCollection<GridViewSummaryItem> GroupSummaryItems { get; } = new ();

        /// <inheritdoc/>
        protected override int ContentTopOffset => ShowsGroupPanel ? LogicalToDeviceUnits (GroupPanelLogicalHeight) : 0;

        // Telerik shows the group panel and the filtering row only once the grid has columns: an empty grid
        // waiting for its data is just its "No data to display" text.
        internal bool ShowsGroupPanel => ShowGroupPanel && ((DataGridView) this).Columns.Count > 0;

        internal bool ShowsFilterRow => ShowFilterRow && ((DataGridView) this).Columns.Count > 0;

        /// <summary>The text an empty grid shows in its rows area, as Telerik's does.</summary>
        internal const string NoDataText = "No data to display";

        /// <summary>Logical height of the inline filter row: <see cref="GridTableElement.FilterRowHeight"/>, as Telerik's.</summary>
        /// <remarks>Measured (UI for WinForms 2026.2.520): 26 by default, whatever the font and RowHeight; with AutoSizeRows a
        /// line of the header font plus 3, as the header row, but 22 at least (25 in Segoe UI 12pt, 22 in Microsoft Sans Serif
        /// 12pt and in Segoe UI 8.25pt).</remarks>
        internal int FilterRowLogicalHeight => AutoSizeRows
            ? Math.Max (22, FontHeight ((ColumnHeadersDefaultCellStyle.Font ?? HeaderFallbackFont ().Typeface, ColumnHeadersDefaultCellStyle.FontSize ?? HeaderFallbackFont ().Size)) + 3)
            : TableElement.FilterRowHeight;

        /// <summary>The operator label a column's filtering-row cell leads with, as Telerik's: the operator of the column's
        /// filter ("GreaterThan:"), else the column's default one, Contains for text and Equals for anything else.</summary>
        internal string FilterRowOperatorLabel (DataGridViewColumn column)
        {
            var op = ColumnFilter (column)?.Operator
                ?? (column.ValueType is null || column.ValueType == typeof (string) ? FilterOperator.Contains : FilterOperator.IsEqualTo);

            return op switch {
                FilterOperator.None => "No filter:",
                FilterOperator.IsEqualTo => "Equals:",
                FilterOperator.IsNotEqualTo => "NotEquals:",
                FilterOperator.IsGreaterThan => "GreaterThan:",
                FilterOperator.IsGreaterThanOrEqualTo => "GreaterThanOrEquals:",
                FilterOperator.IsLessThan => "LessThan:",
                FilterOperator.IsLessThanOrEqualTo => "LessThanOrEquals:",
                FilterOperator.IsNotNull => "NotNull:",
                _ => op + ":",   // Contains, NotContains, StartsWith, EndsWith, IsNull: their own names
            };
        }

        /// <summary>The value a column's filtering-row cell shows after its operator: its filter's, if it has one.</summary>
        internal string FilterRowValueText (DataGridViewColumn column)
            => Convert.ToString (ColumnFilter (column)?.Value, CultureInfo.CurrentCulture) ?? string.Empty;

        // The filter a column has of its own (the filtering row's, or one set in code).
        private FilterDescriptor? ColumnFilter (DataGridViewColumn column)
            => FilterDescriptors.Find (f => NameMatches (f.PropertyName, column));

        private bool? _showFilterRow;
        /// <summary>Gets or sets whether the inline filter row (a live per-column quick filter) is shown below the headers.</summary>
        /// <remarks>Unless set, it follows Telerik: shown while <see cref="EnableFiltering"/> and
        /// <see cref="ShowFilteringRow"/> are both on.</remarks>
        public bool ShowFilterRow {
            get => _showFilterRow ?? (EnableFiltering && MasterTemplate.ShowFilteringRow);
            set {
                if (ShowFilterRow == value && _showFilterRow is not null)
                    return;
                _showFilterRow = value;
                if (!value)
                    CloseFilterEditor ();
                RefreshLayout ();
            }
        }

        /// <summary>Device-pixel height of the filter-row band (0 when hidden). Used by the renderer.</summary>
        internal int FilterRowBandHeight => ShowsFilterRow ? LogicalToDeviceUnits (FilterRowLogicalHeight) : 0;

        /// <inheritdoc/>
        protected internal override int HeaderExtraHeight => FilterRowBandHeight;

        // ── Master-detail ──

        private Func<DataGridViewRow, GridChildView?>? _childViewProvider;
        /// <summary>
        /// Gets or sets the provider that supplies a child (detail) view for a master row, enabling
        /// master-detail. When set, each data row shows an expander; expanding injects a drawn child table.
        /// Return null for rows that have no detail.
        /// </summary>
        public Func<DataGridViewRow, GridChildView?>? ChildViewProvider {
            get => _childViewProvider;
            set { _childViewProvider = value; RebuildView (); Invalidate (); }
        }

        /// <summary>Whether a child-view provider is configured (master-detail enabled).</summary>
        internal bool HasChildView => _childViewProvider is not null;

        /// <summary>Returns whether the master row's detail view is currently expanded.</summary>
        internal bool IsRowExpanded (DataGridViewRow row) => _expandedMasters.Contains (row);

        private EventHandler<ChildViewExpandingEventArgs>? _childViewExpanding;
        /// <summary>
        /// Raised before a master row's child view expands. Handlers may set <c>e.Cancel</c> to veto, or
        /// lazily populate the data the <see cref="ChildViewProvider"/> will return for this row.
        /// </summary>
        public event EventHandler<ChildViewExpandingEventArgs>? ChildViewExpanding { add => _childViewExpanding += value; remove => _childViewExpanding -= value; }

        /// <summary>Expands the master row's child/detail view (raises <see cref="ChildViewExpanding"/>).</summary>
        public void ExpandRow (DataGridViewRow row)
        {
            if (row is null || _expandedMasters.Contains (row))
                return;

            if (_childViewExpanding is not null) {
                var args = new ChildViewExpandingEventArgs { Row = new GridViewDataRowInfo (row) };
                _childViewExpanding.Invoke (this, args);
                if (args.Cancel)
                    return;
            }

            _expandedMasters.Add (row);
            RebuildView ();
        }

        /// <summary>Collapses the master row's child/detail view.</summary>
        public void CollapseRow (DataGridViewRow row)
        {
            if (row is not null && _expandedMasters.Remove (row))
                RebuildView ();
        }

        private void ToggleMasterRow (DataGridViewRow row)
        {
            if (_expandedMasters.Contains (row))
                CollapseRow (row);
            else
                ExpandRow (row);
        }

        /// <summary>Appends a new, empty data row (the action behind the "add new row" placeholder) and returns it.</summary>
        public GridViewRowInfo? AddNewRow ()
        {
            if (!ShowNewRow)
                return null;

            var row = new DataGridViewRow ();
            foreach (DataGridViewColumn _ in base.Columns)
                row.Cells.Add (string.Empty);

            _master.Add (row);
            RebuildView ();

            var added = new GridViewDataRowInfo (row);
            DefaultValuesNeeded?.Invoke (this, new GridViewRowEventArgs { Row = added });

            Invalidate ();
            return added;
        }

        private string _searchText = string.Empty;
        /// <summary>
        /// Gets or sets the quick-search text. When non-empty, only rows where some visible column's
        /// display text contains it (case-insensitive) are shown — the Telerik search-row behavior,
        /// combined with any column filters.
        /// </summary>
        public string SearchText {
            get => _searchText;
            set {
                value ??= string.Empty;
                if (_searchText == value)
                    return;
                _searchText = value;
                RebuildView ();
                Invalidate ();
            }
        }

        /// <summary>Sets <see cref="SearchText"/> (Telerik-style search entry point).</summary>
        public void Search (string text) => SearchText = text;

        /// <summary>True when the displayed rows differ from the raw master (any filter, search, sort, group, or summary applied).</summary>
        internal bool HasViewTransform =>
            GroupDescriptors.Count > 0 || SortDescriptors.Count > 0 || FilterDescriptors.Any (f => f.IsActive)
            || SummaryRowsTop.Count > 0 || SummaryRowsBottom.Count > 0 || !string.IsNullOrEmpty (_searchText)
            || _expandedMasters.Count > 0 || ShowNewRow || PagingActive;

        /// <summary>Returns whether the row is an injected group-header row.</summary>
        internal static bool IsGroupRow (DataGridViewRow row) => row.Tag is GridGroupRow;

        /// <summary>Returns whether the row is an injected summary (aggregate) row.</summary>
        internal static bool IsSummaryRow (DataGridViewRow row) => row.Tag is GridSummaryRow;

        /// <summary>Returns whether the row is an injected structural row (group header or summary) rather than data.</summary>
        internal static bool IsStructuralRow (DataGridViewRow row) => row.Tag is GridGroupRow || row.Tag is GridSummaryRow || row.Tag is GridDetailRow || row.Tag is GridNewRow;

        /// <summary>Whether the "add new row" placeholder should be shown (master-detail style, at the end).</summary>
        internal bool ShowNewRow => MasterTemplate is not null && MasterTemplate.AllowAddNewRow && MasterTemplate.AllowEditRow
            && !MasterTemplate.ReadOnly && !base.ReadOnly && base.Columns.Count > 0;

        /// <summary>Returns whether the column currently has an active filter (used by the renderer to highlight the funnel).</summary>
        internal bool ColumnHasActiveFilter (DataGridViewColumn column)
            => FilterDescriptors.Any (f => f.IsActive && NameMatches (f.PropertyName, column));

        /// <summary>Device-pixel height of the group panel band (0 when hidden). Used by the renderer.</summary>
        internal int GroupPanelBandHeight => ShowsGroupPanel ? LogicalToDeviceUnits (GroupPanelLogicalHeight) : 0;

        // ── Public grouping / filtering API ──

        /// <summary>Groups the grid by the named column (appended as the innermost group level).</summary>
        public void GroupByColumn (string columnName, ListSortDirection direction = ListSortDirection.Ascending)
        {
            if (string.IsNullOrEmpty (columnName) || GroupDescriptors.Any (g => NameMatches (g.PropertyName, columnName)))
                return;

            // Honor a column opting out of grouping (Telerik GridViewColumn.AllowGroup).
            if (ColumnByName (columnName) is { } column && !ColumnAllowsGrouping (column))
                return;

            GroupDescriptors.Add (new GroupDescriptor (columnName, direction));
        }

        /// <summary>Returns whether the column permits the end user to filter it.</summary>
        internal static bool ColumnAllowsFiltering (DataGridViewColumn column)
            => column is not GridViewColumn g || g.AllowFiltering;

        /// <summary>Returns whether the column permits the end user to group by it.</summary>
        internal static bool ColumnAllowsGrouping (DataGridViewColumn column)
            => column is not GridViewColumn g || g.AllowGroup;

        /// <summary>Returns whether the column permits the end user to reorder it.</summary>
        internal static bool ColumnAllowsReorder (DataGridViewColumn column)
            => column is not GridViewColumn g || g.AllowReorder;

        /// <summary>Removes the grouping for the named column.</summary>
        public void UngroupColumn (string columnName)
        {
            var existing = GroupDescriptors.Find (g => NameMatches (g.PropertyName, columnName));
            if (existing is not null)
                GroupDescriptors.Remove (existing);
        }

        /// <summary>Removes all grouping.</summary>
        public void ClearGrouping ()
        {
            if (GroupDescriptors.Count == 0)
                return;
            _collapsed.Clear ();
            _seenGroupKeys.Clear ();
            GroupDescriptors.Clear ();
        }

        /// <summary>Clears the filter for the named column.</summary>
        public void ClearColumnFilter (string columnName)
        {
            var existing = FilterDescriptors.Find (f => NameMatches (f.PropertyName, columnName));
            if (existing is not null)
                FilterDescriptors.Remove (existing);
        }

        /// <summary>Expands every group.</summary>
        public void ExpandAllGroups ()
        {
            if (_collapsed.Count == 0)
                return;
            _collapsed.Clear ();
            RebuildView ();
        }

        /// <summary>Collapses every group.</summary>
        public void CollapseAllGroups ()
        {
            if (GroupDescriptors.Count == 0)
                return;

            // Build the full (all-expanded) projection to enumerate every group key, then collapse them.
            var all = BuildDisplayRows (respectCollapse: false);
            foreach (var row in all)
                if (row.Tag is GridGroupRow g)
                    _collapsed.Add (g.Key);

            RebuildView ();
        }

        /// <summary>Auto-sizes every visible column to fit its header and (formatted) cell content.</summary>
        /// <remarks>
        /// As Telerik's, measured on UI for WinForms 2026.2.520 in Microsoft Sans Serif 12pt and Segoe UI 8.25 and 12pt: a
        /// column is as wide as the widest of its caption, its cells and its filtering-row cell, each measured as GDI+
        /// measures text (see <see cref="GdiPlusTextWidth"/>) in the font it is drawn in -- the grid's own once it has one --
        /// and rounded up. A caption takes 4 more, and 15 more in a check-box column, 13 more for its filter button while
        /// the header cells show them, or 18 for its sort glyph while the column is sorted; a cell 4 more; a filtering-row
        /// cell is its operator's label ("Contains:", or "Equals:" in a column of other than text) and 25 more for the
        /// operator button. A check-box column's cells and filtering-row cell take no room of their own.
        /// </remarks>
        public void BestFitColumns ()
        {
            var header_fallback = HeaderFallbackFont ();
            var header_font = ColumnHeadersDefaultCellStyle.Font ?? header_fallback.Typeface;
            var header_size = ColumnHeadersDefaultCellStyle.FontSize ?? header_fallback.Size;
            var cell_fallback = CellFallbackFont ();
            var cell_font = DefaultCellStyle.Font ?? cell_fallback.Typeface;
            var cell_size = DefaultCellStyle.FontSize ?? cell_fallback.Size;
            var filter_row = ShowsFilterRow;

            foreach (DataGridViewColumn column in base.Columns) {
                if (!column.Visible)
                    continue;

                var width = GdiPlusTextWidth (column.HeaderDisplayText, header_font, header_size) + BestFitHeaderRoom (column);
                var columnIndex = column.Index;

                // Check-box columns render a fixed-size glyph, so size to the header only.
                if (!column.DisplaysAsCheckBox && columnIndex >= 0) {
                    if (filter_row && ColumnAllowsFiltering (column))
                        width = Math.Max (width, GdiPlusTextWidth (FilterOperatorLabel (column), cell_font, cell_size) + BestFitFilterCellRoom);

                    foreach (var row in base.Rows) {
                        if (IsStructuralRow (row) || columnIndex >= row.Cells.Count)
                            continue;

                        var text = ComputeFormattedText (row.Cells[columnIndex], column);
                        var w = GdiPlusTextWidth (text, cell_font, cell_size) + BestFitCellRoom;

                        if (w > width)
                            width = w;
                    }
                }

                column.Width = Math.Max (column.MinimumWidth, width);
            }

            Invalidate ();
        }

        // The renderer's insets, in logical pixels: a caption's either side, a cell's text's either side, and the room a
        // header keeps right of its caption for the filter button. Nothing is kept for the sort glyph, which Telerik
        // draws above the caption rather than beside it (see RadGridViewRenderer.RenderSortGlyph).
        internal const int HeaderTextInset = 6;
        internal const int CellTextInset = 4;
        internal const int HeaderFunnelRoom = 26;

        // What Telerik's best fit adds to the measured text, in logical pixels (see BestFitColumns).
        internal const int BestFitCellRoom = 4;
        internal const int BestFitCheckBoxRoom = 15;
        internal const int BestFitFilterButtonRoom = 13;
        internal const int BestFitSortGlyphRoom = 18;
        internal const int BestFitFilterCellRoom = 25;

        // The room Telerik's best fit gives a caption beside its text.
        internal int BestFitHeaderRoom (DataGridViewColumn column)
            => BestFitCellRoom
                + (column.DisplaysAsCheckBox ? BestFitCheckBoxRoom : 0)
                + (ShowsHeaderFilterButtons && ColumnAllowsFiltering (column) ? BestFitFilterButtonRoom
                    : column.Sortable && column.SortOrder != SortOrder.None ? BestFitSortGlyphRoom
                    : 0);

        /// <summary>The label of a column's operator in the filtering row while it has no filter of its own: Telerik's
        /// default operator, Contains for text and Equals for anything else.</summary>
        internal static string FilterOperatorLabel (DataGridViewColumn column)
            => column.ValueType is null || column.ValueType == typeof (string) ? "Contains:" : "Equals:";

        /// <summary>A string's width as GDI+'s <c>Graphics.MeasureString</c> gives it, rounded up, in logical pixels.</summary>
        /// <remarks>GDI+ lays text out with hinted glyphs, unkerned, and a sixth of the em either side. Measured against it
        /// in Microsoft Sans Serif 12pt and Segoe UI 8.25 and 12pt (84 strings), its width is the glyphs' unkerned advance
        /// widths 3% wider, and a third of the em: rounded up, every one came out as GDI+'s.</remarks>
        internal static int GdiPlusTextWidth (string text, RenderTypeface typeface, int size)
        {
            if (string.IsNullOrEmpty (text))
                return 0;

            using var font = new RenderFont (typeface, size);
            return (int) Math.Ceiling (font.MeasureText (text) * 1.03f + size * 0.333f);
        }

        /// <summary>Begins a batch update. Suspends view rebuilds until <see cref="EndUpdate"/>.</summary>
        public new void BeginUpdate () => _suspendRebuild = true;
        /// <summary>Ends a batch update and rebuilds the view.</summary>
        public new void EndUpdate () { _suspendRebuild = false; RebuildView (); Invalidate (); }

        // ── View pipeline ──────────────────────────────────────────────────────

        /// <inheritdoc/>
        /// <summary>Raised when the grid's row collection changes. Mirrors Telerik's RowsChanged.</summary>
        public event EventHandler<GridViewCollectionChangedEventArgs>? RowsChanged;

        /// <summary>
        /// Raised before a column's filter popup is shown. Assigning
        /// <see cref="FilterPopupRequiredEventArgs.FilterPopup"/> suppresses the built-in popup, so an
        /// application can show its own instead.
        /// </summary>
        /// <remarks>
        /// Telerik hands the handler its popup element to customise, and takes back whatever is left in
        /// <c>FilterPopup</c>. There is no element tree here to hand over and no way to host an
        /// arbitrary object as this grid's popup, so the half that is implementable is the half that
        /// matters: the application is told which column was asked for, and can take over by supplying
        /// something. A handler that leaves <c>FilterPopup</c> null gets the built-in popup, unchanged.
        /// </remarks>
        public event EventHandler<FilterPopupRequiredEventArgs>? FilterPopupRequired;

        /// <summary>Raised after a cell edit commits, approximating Telerik's CellValidated sequence.</summary>
        public new event EventHandler<CellValidatedEventArgs>? CellValidated;

        internal override void OnRowsChanged ()
        {
            base.OnRowsChanged ();
            RowsChanged?.Invoke (this, new GridViewCollectionChangedEventArgs ());

            // _master is null only if a base-ctor row change races our field initializers.
            if (_applyingView || _master is null)
                return;

            // The user (or data binding) mutated base.Rows. Recapture the master data rows and re-flow.
            SyncMasterFromDisplay ();

            if (HasViewTransform)
                RebuildView ();
        }

        // Every row the grid holds keeps its cells in step with the columns: the master rows, those the view filters, pages
        // or collapses out of sight among them, and the rows on display, its group headers and summaries.
        internal override IEnumerable<DataGridViewRow> RowsForColumnCells ()
        {
            var seen = new HashSet<DataGridViewRow> (
#if NETSTANDARD2_0
                Majorsilence.Forms.ReferenceEqualityComparer<DataGridViewRow>.Instance);
#else
                ReferenceEqualityComparer.Instance);
#endif

            foreach (var row in _master.Concat (base.RowsForColumnCells ()))
                if (seen.Add (row))
                    yield return row;
        }

        // Captures the current data display rows (excluding injected structural rows) as the new master. An
        // unbound grid whose view hides rows -- paged, filtered, collapsed -- keeps them: a row added or removed
        // through base.Rows changes only what is on display, and recapturing the display alone dropped every
        // hidden row. Rows new to the display go at the end, as Telerik adds them. A bound grid's rows come
        // back from its list whole, so they are recaptured as they are.
        private void SyncMasterFromDisplay ()
        {
            var display = DisplayedRows ();

            if (DataSource is not null || !HasViewTransform || _shown is null) {
                _master.Clear ();
                _master.AddRange (display);
                return;
            }

            var on_display = new HashSet<DataGridViewRow> (display, RowIdentity);
            var kept = _master.Where (row => !_shown.Contains (row) || on_display.Contains (row)).ToList ();
            var held = new HashSet<DataGridViewRow> (kept, RowIdentity);

            kept.AddRange (display.Where (row => !held.Contains (row)));
            _master.Clear ();
            _master.AddRange (kept);
        }

        // Filtered, sorted, paged or grouped, the rows on display are a view of the bound list, not the list.
        internal override bool BoundRowsFollowListOrder => !HasViewTransform;

        // Telerik hides the column the grid is grouped by unless ShowGroupedColumns is set; its IsVisible stays true.
        // The column is the one the grouping reads, the first whose name matches.
        internal override bool HidesColumn (DataGridViewColumn column)
            => !MasterTemplate.ShowGroupedColumns && GroupDescriptors.Count > 0
            && GroupDescriptors.Any (g => ReferenceEquals (ColumnByName (g.PropertyName), column));

        internal override IEnumerable<DataGridViewRow> BoundRows => _master;

        // A refreshed row may now pass the filter, or sort elsewhere.
        internal override void OnBoundRowRefreshed (DataGridViewRow row) => RebuildView ();

        // The data rows the view last put on display; the rest of the master rows it hides.
        private HashSet<DataGridViewRow>? _shown;

        private static IEqualityComparer<DataGridViewRow> RowIdentity =>
#if NETSTANDARD2_0
            Majorsilence.Forms.ReferenceEqualityComparer<DataGridViewRow>.Instance;
#else
            ReferenceEqualityComparer.Instance;
#endif

        // Rebuilds base.Rows from the master set by applying filters, sorting, grouping, and summary rows.
        internal void RebuildView ()
        {
            if (_suspendRebuild || _master is null)
                return;

            var display = HasViewTransform ? BuildDisplayRows (respectCollapse: true) : new List<DataGridViewRow> (_master);

            // Master-detail: inject a child (detail) row after each expanded master row.
            if (HasChildView && _expandedMasters.Count > 0)
                display = InjectDetailRows (display);

            // Grand summary rows are computed over the filtered data set and bracket the display rows.
            if (SummaryRowsTop.Count > 0 || SummaryRowsBottom.Count > 0) {
                var data = FilteredMaster ();
                var combined = new List<DataGridViewRow> ();
                foreach (var summary in SummaryRowsTop)
                    combined.Add (CreateSummaryRow (summary, data));
                combined.AddRange (display);
                foreach (var summary in SummaryRowsBottom)
                    combined.Add (CreateSummaryRow (summary, data));
                display = combined;
            }

            // The "Click here to add a new row" placeholder: above the rows or below them, as AddNewRowPosition says.
            if (ShowNewRow) {
                var new_row = new DataGridViewRow { Tag = new GridNewRow (), Height = RowTemplate.Height };

                if (MasterTemplate.AddNewRowPosition == SystemRowPosition.Top)
                    display.Insert (0, new_row);
                else
                    display.Add (new_row);
            }

            _shown = new HashSet<DataGridViewRow> (display.Where (row => !IsStructuralRow (row)), RowIdentity);

            _applyingView = true;
            try {
                base.Rows.ReplaceAll (display);
            } finally {
                _applyingView = false;
            }
        }

        // Interleaves a detail row after each expanded master row (single hierarchy level).
        private List<DataGridViewRow> InjectDetailRows (List<DataGridViewRow> display)
        {
            var result = new List<DataGridViewRow> (display.Count);

            foreach (var row in display) {
                result.Add (row);

                if (IsStructuralRow (row) || !_expandedMasters.Contains (row))
                    continue;

                var child = _childViewProvider! (row);
                if (child is null)
                    continue;

                result.Add (new DataGridViewRow {
                    Tag = new GridDetailRow { Child = child },
                    Height = ComputeDetailHeight (child)
                });
            }

            return result;
        }

        // Logical height of a detail row: child header + child rows + padding (bounded).
        private static int ComputeDetailHeight (GridChildView child)
        {
            const int childHeaderHeight = 22, childRowHeight = 22, padding = 10;
            var rows = Math.Max (1, child.Rows.Count);
            return Math.Min (320, childHeaderHeight + rows * childRowHeight + padding);
        }

        // The master data rows after applying any active column filters and the quick-search text.
        // How many rows the filter lets through, before paging.
        internal int FilteredMasterCount => FilteredMaster ().Count;

        private List<DataGridViewRow> FilteredMaster ()
        {
            IEnumerable<DataGridViewRow> rows = _master;

            var activeFilters = FilterDescriptors.Where (f => f.IsActive).ToList ();
            if (activeFilters.Count > 0)
                rows = rows.Where (r => PassesFilters (r, activeFilters));

            if (!string.IsNullOrEmpty (_searchText))
                rows = rows.Where (MatchesSearch);

            // EnableCustomFiltering advertises an extension point: the application decides a row's
            // visibility itself. It was stored and read by nothing, and CustomFiltering was never
            // raised, so setting it meant "no filtering beyond the descriptors" -- rows the app
            // intended to hide stayed on screen. This is the one place every row's visibility is
            // decided, so it is the only place the event can honestly be raised from.
            if (EnableCustomFiltering && CustomFiltering is not null)
                rows = rows.Where (PassesCustomFilter);

            return rows.ToList ();
        }

        private bool PassesCustomFilter (DataGridViewRow row)
        {
            var args = new GridViewCustomFilteringEventArgs {
                // Wrapped, not raw: a handler reads cells off it the same way RowFormatting's handler
                // does, and the raw DataGridViewRow is not part of the Telerik surface.
                Row = new GridViewDataRowInfo (row),
                Visible = true,
            };

            OnCustomFiltering (args);

            // Handled is the handler saying "I decided this one"; without it the descriptors' answer
            // (already applied above) stands.
            return !args.Handled || args.Visible;
        }

        // True if any visible column's display text contains the quick-search text.
        private bool MatchesSearch (DataGridViewRow row)
        {
            for (var i = 0; i < base.Columns.Count; i++) {
                if (!base.Columns[i].Visible)
                    continue;
                if (GetCellDisplay (row, i).Contains (_searchText, StringComparison.CurrentCultureIgnoreCase))
                    return true;
            }
            return false;
        }

        // Produces the displayed row list: filtered, sorted, with group-header rows interleaved.
        private List<DataGridViewRow> BuildDisplayRows (bool respectCollapse)
        {
            var list = FilteredMaster ();

            // Sort (group keys first so groups are contiguous, then explicit sort descriptors). Stable.
            if (GroupDescriptors.Count > 0 || SortDescriptors.Count > 0)
                list = StableSort (list);

            // Paging: slice to the current page (paging is disabled while grouping is active).
            if (PagingActive) {
                var pages = Math.Max (1, (list.Count + PageSize - 1) / PageSize);
                if (_currentPage >= pages)
                    _currentPage = pages - 1;
                if (_currentPage < 0)
                    _currentPage = 0;
                list = list.Skip (_currentPage * PageSize).Take (PageSize).ToList ();
            }

            if (GroupDescriptors.Count == 0)
                return list;

            var result = new List<DataGridViewRow> ();
            BuildGroupLevel (list, 0, string.Empty, respectCollapse, result);
            return result;
        }

        // Builds a summary (aggregate) row: a structural row carrying per-column computed display text.
        // groupKey identifies the group being summarised, and is null for a grand total over the whole
        // grid -- which is the distinction GroupSummaryEvaluationEventArgs.Group documents.
        private DataGridViewRow CreateSummaryRow (IEnumerable<GridViewSummaryItem> items, List<DataGridViewRow> data, int level = 0, string? groupKey = null)
        {
            var values = new Dictionary<int, string> ();
            var raw = new Dictionary<int, object?> ();

            foreach (var item in items) {
                var colIndex = ColumnIndexByName (item.Name);
                if (colIndex < 0)
                    continue;
                values[colIndex] = ComputeAggregate (item, colIndex, data, groupKey, out var value);
                raw[colIndex] = value;
            }

            // A cell per column holding the aggregate's value, as a Telerik summary row's cells do; the row is drawn from Values.
            var row = new DataGridViewRow { Tag = new GridSummaryRow { Values = values, Level = level } };

            for (var i = 0; i < base.Columns.Count; i++)
                row.Cells.Add (raw.TryGetValue (i, out var v) ? v : null);

            return row;
        }

        // Computes one aggregate over the column's values across the supplied rows, then formats it.
        private string ComputeAggregate (GridViewSummaryItem item, int colIndex, List<DataGridViewRow> data, string? groupKey, out object? value)
        {
            object? result = item.Aggregate switch {
                GridAggregateFunction.Count => data.Count,
                GridAggregateFunction.First => data.Count > 0 ? GetCellDisplay (data[0], colIndex) : string.Empty,
                GridAggregateFunction.Last => data.Count > 0 ? GetCellDisplay (data[^1], colIndex) : string.Empty,
                GridAggregateFunction.Sum => Numbers (data, colIndex).DefaultIfEmpty (0).Sum (),
                GridAggregateFunction.Average => Numbers (data, colIndex) is var n && n.Count > 0 ? n.Average () : (object?)null,
                GridAggregateFunction.Min => Numbers (data, colIndex) is var n2 && n2.Count > 0 ? n2.Min () : (object?)null,
                GridAggregateFunction.Max => Numbers (data, colIndex) is var n3 && n3.Count > 0 ? n3.Max () : (object?)null,
                _ => null
            };

            var format = item.FormatString;

            // Raised whatever the aggregate came to, including null -- a handler supplying a value the
            // built-in aggregates cannot express (a weighted average, a value from elsewhere) is the
            // main reason Telerik has this event, and skipping the raise when result is null would shut
            // exactly that case out.
            if (GroupSummaryEvaluate is not null) {
                var args = new GroupSummaryEvaluationEventArgs {
                    SummaryItem = item,
                    Group = groupKey is null ? null : FindDataGroup (groupKey),
                    Value = result,
                    FormatString = format,
                };

                GroupSummaryEvaluate.Invoke (this, args);

                result = args.Value;
                format = args.FormatString;
            }

            value = result;

            if (result is null)
                return string.Empty;

            return string.IsNullOrEmpty (format) ? result.ToString () ?? string.Empty : FormatValue (format, result);
        }

        // Numeric cell values for a column (raw value when numeric, else parsed from display text).
        private List<double> Numbers (List<DataGridViewRow> data, int colIndex)
        {
            var result = new List<double> ();
            foreach (var row in data) {
                if (colIndex >= row.Cells.Count)
                    continue;
                var raw = row.Cells[colIndex].Value;
                if (raw is IConvertible && raw is not string && raw is not bool) {
                    try { result.Add (Convert.ToDouble (raw, System.Globalization.CultureInfo.CurrentCulture)); continue; } catch { }
                }
                if (double.TryParse (GetCellDisplay (row, colIndex),
                        System.Globalization.NumberStyles.Any | System.Globalization.NumberStyles.AllowCurrencySymbol,
                        System.Globalization.CultureInfo.CurrentCulture, out var n))
                    result.Add (n);
            }
            return result;
        }

        private bool PassesFilters (DataGridViewRow row, List<FilterDescriptor> filters)
        {
            foreach (var filter in filters) {
                var idx = ColumnIndexByName (filter.PropertyName);
                if (idx < 0)
                    continue;
                if (!filter.Matches (GetCellDisplay (row, idx)))
                    return false;
            }
            return true;
        }

        private List<DataGridViewRow> StableSort (List<DataGridViewRow> rows)
        {
            var indexed = rows.Select ((r, i) => (r, i)).ToList ();
            indexed.Sort ((a, b) => {
                var cmp = CompareGroups (a.r, b.r);

                if (cmp == 0)
                    cmp = (SortDescriptors.Count > 0 ? CompareCustom (a.r, b.r) : null) ?? CompareSorts (a.r, b.r);

                return cmp != 0 ? cmp : a.i.CompareTo (b.i);
            });
            return indexed.Select (t => t.r).ToList ();
        }

        private int CompareGroups (DataGridViewRow a, DataGridViewRow b)
        {
            foreach (var g in GroupDescriptors) {
                var idx = ColumnIndexByName (g.PropertyName);
                if (idx < 0)
                    continue;
                var cmp = FilterDescriptor.Compare (GetCellDisplay (a, idx), GetCellDisplay (b, idx));
                if (g.Direction == ListSortDirection.Descending)
                    cmp = -cmp;
                if (cmp != 0)
                    return cmp;
            }

            return 0;
        }

        private int CompareSorts (DataGridViewRow a, DataGridViewRow b)
        {
            foreach (var s in SortDescriptors) {
                var idx = ColumnIndexByName (s.PropertyName);
                if (idx < 0)
                    continue;
                var cmp = FilterDescriptor.Compare (GetCellDisplay (a, idx), GetCellDisplay (b, idx));
                if (s.Direction == ListSortDirection.Descending)
                    cmp = -cmp;
                if (cmp != 0)
                    return cmp;
            }

            return 0;
        }

        // Recursively emits group-header rows and (when expanded) their children.
        private void BuildGroupLevel (List<DataGridViewRow> rows, int level, string parentKey, bool respectCollapse, List<DataGridViewRow> result)
        {
            if (level >= GroupDescriptors.Count) {
                result.AddRange (rows);
                return;
            }

            var descriptor = GroupDescriptors[level];
            var colIndex = ColumnIndexByName (descriptor.PropertyName);
            var header = ColumnHeaderByName (descriptor.PropertyName);

            foreach (var (value, members) in EnumerateGroupRuns (rows, colIndex)) {
                var key = BuildGroupKey (parentKey, level, value);

                // When AutoExpandGroups is off, a group collapses by default the first time it appears.
                if (respectCollapse && !MasterTemplate.AutoExpandGroups && _seenGroupKeys.Add (key))
                    _collapsed.Add (key);

                var collapsed = respectCollapse && _collapsed.Contains (key);

                var group_info = new GridGroupRow {
                    Field = descriptor.PropertyName,
                    Value = value,
                    Count = members.Count,
                    Level = level,
                    Key = key,
                    Collapsed = collapsed
                };
                var groupRow = new DataGridViewRow { Tag = group_info };
                group_info.HeaderText = GroupHeaderText (descriptor.PropertyName, header, value, key, groupRow);
                result.Add (groupRow);

                if (!collapsed) {
                    BuildGroupLevel (members, level + 1, key, respectCollapse, result);

                    // Group footer: aggregate over the leaf group's rows.
                    if (level == GroupDescriptors.Count - 1 && GroupSummaryItems.Count > 0)
                        result.Add (CreateSummaryRow (GroupSummaryItems, members, level + 1, key));
                }
            }
        }

        // The one definition of "what a group is": a contiguous run of rows sharing a display value.
        // Shared by the row builder above and the DataGroup projection below, so the object model can
        // never describe a different grouping from the one on screen.
        private IEnumerable<(string Value, List<DataGridViewRow> Members)> EnumerateGroupRuns (List<DataGridViewRow> rows, int colIndex)
        {
            // rows are pre-sorted by the group keys, so equal values are contiguous.
            var i = 0;

            while (i < rows.Count) {
                var value = GetCellDisplay (rows[i], colIndex);
                var members = new List<DataGridViewRow> ();

                while (i < rows.Count && string.Equals (GetCellDisplay (rows[i], colIndex), value, StringComparison.CurrentCultureIgnoreCase)) {
                    members.Add (rows[i]);
                    i++;
                }

                yield return (value, members);
            }
        }

        private static string BuildGroupKey (string parentKey, int level, string value)
            => $"{parentKey}/{level}:{value}";

        // ---- the DataGroup projection (RadGridViewCompatGaps.Groups) ----

        // Built from the same filtered+sorted rows BuildDisplayRows starts from, and split by the same
        // EnumerateGroupRuns, so the object model and the painted rows cannot disagree. Collapse state
        // is deliberately NOT consulted while walking: a collapsed group still has its members, and a
        // consumer asking "what is in this group" means the contents, not what happens to be visible.
        private List<DataGroup> BuildDataGroups ()
        {
            if (GroupDescriptors.Count == 0)
                return new List<DataGroup> ();

            var rows = FilteredMaster ();

            if (GroupDescriptors.Count > 0 || SortDescriptors.Count > 0)
                rows = StableSort (rows);

            return BuildDataGroupLevel (rows, 0, string.Empty);
        }

        private List<DataGroup> BuildDataGroupLevel (List<DataGridViewRow> rows, int level, string parentKey)
        {
            var groups = new List<DataGroup> ();

            if (level >= GroupDescriptors.Count)
                return groups;

            var descriptor = GroupDescriptors[level];
            var colIndex = ColumnIndexByName (descriptor.PropertyName);

            foreach (var (value, members) in EnumerateGroupRuns (rows, colIndex)) {
                var key = BuildGroupKey (parentKey, level, value);
                var group = new DataGroup {
                    Owner = this,
                    Key = key,
                    Level = level,
                    HeaderText = value,
                };

                // Every leaf row beneath this group, not just the ones at this level -- which is what
                // ItemCount has to count for a group that has nested groups under it.
                foreach (var member in members)
                    group.Items.Add (new GridViewDataRowInfo (member));

                group.Groups.AddRange (BuildDataGroupLevel (members, level + 1, key));
                groups.Add (group);
            }

            return groups;
        }

        /// <inheritdoc/>
        bool IGridGroupOwner.IsGroupExpanded (DataGroup group)
            => group?.Key is string key && !_collapsed.Contains (key);

        /// <inheritdoc/>
        void IGridGroupOwner.SetGroupExpanded (DataGroup group, bool expanded)
        {
            if (group?.Key is not string key)
                return;

            // The same set ToggleGroupRow and CollapseAllGroups drive, so collapsing through the object
            // model and clicking the group header are the same act -- including the veto, which is why
            // GroupExpanding is raised here too rather than only on the click path.
            if (!RaiseGroupExpanding (group))
                return;

            if (expanded)
                _collapsed.Remove (key);
            else
                _collapsed.Add (key);

            RebuildView ();
        }

        // ── Name / value helpers ──

        internal int ColumnIndexByName (string name)
        {
            // Every name before any header: one column's display name may be another column's name.
            for (var i = 0; i < base.Columns.Count; i++)
                if (NameMatches (name, base.Columns[i].Name) || NameMatches (name, base.Columns[i].DataPropertyName))
                    return i;
            for (var i = 0; i < base.Columns.Count; i++)
                if (NameMatches (name, base.Columns[i].HeaderText))
                    return i;
            return -1;
        }

        private DataGridViewColumn? ColumnByName (string name)
        {
            var idx = ColumnIndexByName (name);
            return idx >= 0 ? base.Columns[idx] : null;
        }

        private string ColumnHeaderByName (string name)
        {
            var col = ColumnByName (name);
            return col is null ? name : (string.IsNullOrEmpty (col.HeaderText) ? col.Name : col.HeaderText);
        }

        // Whether a descriptor's PropertyName names this column: by its name, or by its header when no column has that
        // name -- the rule ColumnIndexByName finds columns by, so a filter on "Name" is not also taken for one on a
        // column headed "Name".
        private bool NameMatches (string name, DataGridViewColumn column)
            => NameMatches (name, column.Name) || NameMatches (name, column.DataPropertyName)
            || (NameMatches (name, column.HeaderText) && ReferenceEquals (ColumnByName (name), column));

        private static bool NameMatches (string a, string b) => string.Equals (a, b, StringComparison.OrdinalIgnoreCase);

        // The display text used for filtering/sorting/grouping (combo FK→name, format strings applied).
        internal string GetCellDisplay (DataGridViewRow row, int columnIndex)
        {
            if (columnIndex < 0 || columnIndex >= row.Cells.Count)
                return string.Empty;
            var column = columnIndex < base.Columns.Count ? base.Columns[columnIndex] : null;
            return ComputeFormattedText (row.Cells[columnIndex], column);
        }

        // Distinct display values for a column (used to populate the filter popup checklist).
        internal List<string> DistinctValues (int columnIndex)
            => _master.Select (r => GetCellDisplay (r, columnIndex))
                      .Distinct (StringComparer.CurrentCultureIgnoreCase)
                      .OrderBy (v => v, StringComparer.CurrentCultureIgnoreCase)
                      .ToList ();

        internal void OnGroupedColumnsShownChanged () => RefreshLayout ();

        private void RefreshLayout ()
        {
            // ContentTopOffset / column set changed: recompute scroll metrics and repaint.
            OnColumnsChanged ();
            RebuildView ();
            Invalidate ();
        }

        // ── Sorting ──

        // Cycles a column's sort: none → ascending → descending → none. When additive (Shift-click) the
        // column joins the existing multi-column sort instead of replacing it.
        // internal, not private: the header-click sort path is otherwise only reachable through a
        // mouse gesture, and RebuildView already sets the precedent for an internal test seam here.
        internal void ToggleSort (int columnIndex, bool additive = false)
        {
            if (columnIndex < 0 || columnIndex >= base.Columns.Count)
                return;

            var column = base.Columns[columnIndex];
            if (!EnableSorting || !column.Sortable)
                return;

            var name = !string.IsNullOrEmpty (column.Name) ? column.Name : column.HeaderText;
            var existing = SortDescriptors.Find (s => NameMatches (s.PropertyName, column));
            var previous = existing?.Direction;

            ListSortDirection? next = previous switch {
                null => ListSortDirection.Ascending,
                ListSortDirection.Ascending => ListSortDirection.Descending,
                _ => null,   // descending cycles back to unsorted
            };

            // One SortChanging for the click, whatever it does to the descriptors; a handler that cancels it keeps
            // the sort as it was -- the application sorting server-side intercepts the click this way.
            var added = next is { } direction ? new SortDescriptor (name, direction) : null;
            var action = added is null ? System.Collections.Specialized.NotifyCollectionChangedAction.Remove
                : existing is null ? System.Collections.Specialized.NotifyCollectionChangedAction.Add
                : System.Collections.Specialized.NotifyCollectionChangedAction.Replace;

            if (!RaiseSortChanging (action, added, existing, columnIndex, name, previous, next))
                return;

            _suspendRebuild = true;
            _sortChangingRaised = true;

            if (!additive)
                SortDescriptors.Clear ();
            else if (existing is not null)
                SortDescriptors.Remove (existing);

            if (added is not null)
                SortDescriptors.Add (added);
            // else: was descending → cycle back to unsorted (leave it removed)

            _sortChangingRaised = false;
            _suspendRebuild = false;
            SyncSortGlyphs ();
            RebuildView ();
        }

        // Set while the grid makes the descriptor changes of a sort it has already announced.
        private bool _sortChangingRaised;

        // Raises SortChanging; false when a handler cancelled it.
        private bool RaiseSortChanging (System.Collections.Specialized.NotifyCollectionChangedAction action, SortDescriptor? added, SortDescriptor? removed,
                                        int columnIndex = -1, string? name = null, ListSortDirection? previous = null, ListSortDirection? next = null)
        {
            var changing = new SortChangingEventArgs {
                ColumnIndex = columnIndex,
                PropertyName = name ?? added?.PropertyName ?? removed?.PropertyName ?? string.Empty,
                OldDirection = previous ?? removed?.Direction,
                NewDirection = next ?? added?.Direction,
                Action = action,
                NewItems = added is null ? null : new[] { added },
                OldItems = removed is null ? null : new[] { removed },
            };

            OnSortChanging (changing);
            return !changing.Cancel;
        }

        // Keeps each column's SortOrder (drawn as the header glyph) in step with the sort descriptors.
        private void SyncSortGlyphs ()
        {
            foreach (DataGridViewColumn column in base.Columns)
                column.SortOrder = SortOrder.None;

            foreach (var s in SortDescriptors) {
                var col = ColumnByName (s.PropertyName);
                if (col is not null)
                    col.SortOrder = s.Direction == ListSortDirection.Ascending ? SortOrder.Ascending : SortOrder.Descending;
            }
        }

        // ── Column reorder ──

        private void MoveColumn (int from, int to)
        {
            if (from == to || from < 0 || to < 0 || from >= base.Columns.Count || to >= base.Columns.Count)
                return;

            var column = base.Columns[from];

            _suspendRebuild = true;
            _applyingView = true;   // suppress master resync while we shuffle cells
            try {
                base.Columns.RemoveAt (from);
                var target = to > from ? to - 1 : to;
                base.Columns.Insert (target, column);

                foreach (var row in _master) {
                    if (from >= row.Cells.Count)
                        continue;
                    var cell = row.Cells[from];
                    row.Cells.RemoveAt (from);
                    row.Cells.Insert (Math.Min (target, row.Cells.Count), cell);
                }
            } finally {
                _applyingView = false;
                _suspendRebuild = false;
            }

            RebuildView ();
            Invalidate ();
        }

        // ── Mouse interaction ──

        private const int DragThreshold = 4;

        /// <inheritdoc/>
        protected override void OnMouseDown (MouseEventArgs e)
        {
            if (Enabled && e.Button == MouseButtons.Left) {
                // The pointer is logical and every rectangle below is device (RC-8): the content area,
                // the header height, the core row/column lookups, the renderer's filter glyphs and group
                // pills. Converted once here. Comparing the logical point directly worked at scale 1
                // and, at scale 2, turned a press on a column divider into a header click (found wiring
                // GridViewColumn.MaxWidth, W6 mechanisms, #176).
                var device = LogicalToDeviceUnits (e.Location);
                var content = GetContentArea ();

                // 0) Paging panel (along the bottom).
                if (ShowsPagingPanel && device.Y >= DeviceClientRectangle.Bottom - ContentBottomOffset) {
                    HandlePagingPanelMouseDown (device);
                    return;
                }

                // 1) Group panel band (above the header).
                if (ShowsGroupPanel && device.Y < content.Top) {
                    HandleGroupPanelMouseDown (device);
                    return;
                }

                // 2) Column header row.
                if (ColumnHeadersVisible) {
                    var headerRect = new Rectangle (content.Left, content.Top, content.Width, ScaledHeaderHeight);

                    if (headerRect.Contains (device)) {
                        // Resize zones still belong to the base grid.
                        if (AllowUserToResizeColumns && NearColumnEdge (device)) {
                            base.OnMouseDown (e);
                            return;
                        }

                        var col = GetColumnAtLocation (device);
                        if (col >= 0) {
                            if (ShowsHeaderFilterButtons && FilterGlyphRects.TryGetValue (col, out var glyph) && glyph.Contains (device)) {
                                ShowFilterPopup (col);
                                return;
                            }

                            // Defer: a plain click sorts on mouse-up; a drag groups/reorders.
                            _headerDragColumn = col;
                            _dragStart = device;
                            DragActive = false;
                        }
                        return;
                    }
                }

                // 2b) Filter row band (below the header): open the inline filter editor for the column.
                if (ShowsFilterRow) {
                    var bandTop = content.Top + (ColumnHeadersVisible ? ScaledHeaderHeight : 0);
                    if (device.Y >= bandTop && device.Y < bandTop + FilterRowBandHeight) {
                        var fcol = GetColumnAtLocation (device);
                        if (fcol >= 0)
                            OpenFilterEditor (fcol);
                        return;
                    }
                }

                var rowIndex = GetRowAtLocation (device);

                // 2c) Master-detail expander zone (left edge of a data row).
                if (HasChildView && rowIndex >= 0 && rowIndex < base.Rows.Count && !IsStructuralRow (base.Rows[rowIndex])) {
                    var zoneLeft = content.Left + (RowHeadersVisible ? ScaledRowHeadersWidth : 0);
                    if (device.X >= zoneLeft && device.X <= zoneLeft + LogicalToDeviceUnits (18)) {
                        ToggleMasterRow (base.Rows[rowIndex]);
                        return;
                    }
                }

                // 2d) A row the user may drag to another place: remember it; the press still selects it.
                _rowDragSource = null;
                _rowDragging = false;

                if (AllowRowReorder && DataSource is null && !HasViewTransform
                    && rowIndex >= 0 && rowIndex < base.Rows.Count && !IsStructuralRow (base.Rows[rowIndex])) {
                    _rowDragSource = base.Rows[rowIndex];
                    _dragStart = device;
                }

                // 3) Structural row: toggle a group header, add a row from the new-row placeholder, else swallow.
                if (rowIndex >= 0 && rowIndex < base.Rows.Count && IsStructuralRow (base.Rows[rowIndex])) {
                    if (IsGroupRow (base.Rows[rowIndex]))
                        ToggleGroupRow (base.Rows[rowIndex]);
                    else if (base.Rows[rowIndex].Tag is GridNewRow)
                        AddNewRow ();
                    return;
                }
            }

            base.OnMouseDown (e);
        }

        /// <inheritdoc/>
        protected override void OnMouseMove (MouseEventArgs e)
        {
            // EnableHotTracking gates a behaviour the engine performs unconditionally. Clearing the
            // hovered row after the base pass is what "off" has to mean, since the highlight is painted
            // from that index.
            if (!EnableHotTracking) {
                base.OnMouseMove (e);
                HoveredRowIndex = -1;
                return;
            }

            if (_rowDragSource is not null && e.Button == MouseButtons.Left) {
                var device = LogicalToDeviceUnits (e.Location);

                if (!_rowDragging && Math.Abs (device.Y - _dragStart.Y) > LogicalToDeviceUnits (DragThreshold))
                    _rowDragging = true;

                if (_rowDragging)
                    return;
            }

            if (_headerDragColumn >= 0 && e.Button == MouseButtons.Left) {
                // Device, as the drag start, the threshold and the drag marker the renderer draws are.
                var device = LogicalToDeviceUnits (e.Location);

                if (!DragActive && (Math.Abs (device.X - _dragStart.X) > LogicalToDeviceUnits (DragThreshold)
                                 || Math.Abs (device.Y - _dragStart.Y) > LogicalToDeviceUnits (DragThreshold)))
                    DragActive = true;

                if (DragActive) {
                    DragLocation = device;
                    var content = GetContentArea ();
                    DragOverGroupPanel = ShowsGroupPanel && EnableGrouping && device.Y < content.Top;
                    DragTargetColumn = DragOverGroupPanel ? -1 : GetColumnAtLocation (device);
                    Invalidate ();
                    return;
                }
            }

            base.OnMouseMove (e);
        }

        /// <inheritdoc/>
        protected override void OnMouseUp (MouseEventArgs e)
        {
            if (_rowDragSource is { } dragged) {
                var moved = _rowDragging;
                _rowDragSource = null;
                _rowDragging = false;

                if (moved) {
                    var target = GetRowAtLocation (LogicalToDeviceUnits (e.Location));

                    if (target >= 0 && target < base.Rows.Count && !IsStructuralRow (base.Rows[target]))
                        MoveRow (dragged, base.Rows[target]);

                    return;
                }
            }

            if (_headerDragColumn >= 0) {
                var col = _headerDragColumn;
                _headerDragColumn = -1;

                if (DragActive) {
                    DragActive = false;

                    if (DragOverGroupPanel) {
                        var column = col < base.Columns.Count ? base.Columns[col] : null;
                        if (column is not null)
                            GroupByColumn (!string.IsNullOrEmpty (column.Name) ? column.Name : column.HeaderText);
                    } else if (AllowColumnReorder && DragTargetColumn >= 0 && DragTargetColumn != col
                               && col < base.Columns.Count && ColumnAllowsReorder (base.Columns[col])) {
                        MoveColumn (col, DragTargetColumn);
                    }

                    DragTargetColumn = -1;
                    DragOverGroupPanel = false;
                    Invalidate ();
                } else {
                    ToggleSort (col, additive: e.Shift);   // plain header click; Shift = multi-column sort
                }
                return;
            }

            base.OnMouseUp (e);
        }

        private DataGridViewRow? _rowDragSource;
        private bool _rowDragging;

        // Moves a row the grid holds to the place of another: the dragged row takes the target's position.
        internal void MoveRow (DataGridViewRow row, DataGridViewRow target)
        {
            if (ReferenceEquals (row, target))
                return;

            var to = _master.IndexOf (target);

            if (to < 0 || !_master.Remove (row))
                return;

            _master.Insert (to, row);
            RebuildView ();

            if (row.Cells.Count > 0)
                base.CurrentCell = row.Cells[0];
        }

        // True when the point is within a few pixels of a visible column's right edge (resize handle).
        private bool NearColumnEdge (Point location)
        {
            var zone = LogicalToDeviceUnits (4);
            foreach (DataGridViewColumn column in base.Columns) {
                if (!column.Visible || column.HeaderBounds.IsEmpty)
                    continue;
                if (Math.Abs (location.X - column.HeaderBounds.Right) <= zone)
                    return true;
            }
            return false;
        }

        // ── Inline filter row ──

        /// <summary>Returns the current quick-filter (Contains) text shown in a column's filter-row cell.</summary>
        internal string CurrentColumnFilterText (int columnIndex)
        {
            if (columnIndex < 0 || columnIndex >= base.Columns.Count)
                return string.Empty;
            var column = base.Columns[columnIndex];
            var existing = FilterDescriptors.Find (f => f.Operator == FilterOperator.Contains && NameMatches (f.PropertyName, column));
            return existing?.Value?.ToString () ?? string.Empty;
        }

        /// <summary>Index of the column whose filter cell is currently being edited, or -1.</summary>
        internal int FilterEditColumn => _filterEditColumn;

        private void OpenFilterEditor (int columnIndex)
        {
            if (columnIndex < 0 || columnIndex >= base.Columns.Count || FindWindow () is null)
                return;

            CloseFilterEditor ();

            _filterEditColumn = columnIndex;
            _filterEditBox = new TextBox { Text = CurrentColumnFilterText (columnIndex) };
            _filterEditBox.Style.Border.Width = 0;
            _filterEditBox.TextChanged += FilterEditBox_TextChanged;
            _filterEditBox.KeyDown += FilterEditBox_KeyDown;

            Controls.Add (_filterEditBox);
            PositionFilterEditor ();
            _filterEditBox.Select ();
            Invalidate ();
        }

        private void CloseFilterEditor ()
        {
            if (_filterEditBox is null)
                return;

            _filterEditBox.TextChanged -= FilterEditBox_TextChanged;
            _filterEditBox.KeyDown -= FilterEditBox_KeyDown;
            Controls.Remove (_filterEditBox);
            _filterEditBox.Dispose ();
            _filterEditBox = null;
            _filterEditColumn = -1;
            Invalidate ();
        }

        // Positions the editor over its filter cell (re-run on paint so it tracks scrolling/resize).
        private void PositionFilterEditor ()
        {
            if (_filterEditBox is null || _filterEditColumn < 0 || _filterEditColumn >= base.Columns.Count)
                return;

            var content = GetContentArea ();
            var x = GetColumnDeviceLeft (_filterEditColumn);
            var y = content.Top + (ColumnHeadersVisible ? ScaledHeaderHeight : 0);
            var w = LogicalToDeviceUnits (base.Columns[_filterEditColumn].Width);

            _filterEditBox.Left = DeviceToLogicalUnits (x) + 1;
            _filterEditBox.Top = DeviceToLogicalUnits (y) + 1;
            _filterEditBox.Width = Math.Max (1, DeviceToLogicalUnits (w) - 2);
            _filterEditBox.Height = Math.Max (1, DeviceToLogicalUnits (FilterRowBandHeight) - 2);
        }

        private void FilterEditBox_TextChanged (object? sender, EventArgs e)
        {
            if (_filterEditColumn >= 0)
                ApplyFilterRowText (_filterEditColumn, _filterEditBox?.Text ?? string.Empty);
        }

        private void FilterEditBox_KeyDown (object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) {
                CloseFilterEditor ();
                e.Handled = true;
            } else if (e.KeyCode == Keys.Escape) {
                var col = _filterEditColumn;
                CloseFilterEditor ();
                if (col >= 0)
                    ApplyFilterRowText (col, string.Empty);   // clear the column's quick filter
                e.Handled = true;
            }
        }

        // Sets (or clears) a column's Contains filter from the filter-row text, live.
        private void ApplyFilterRowText (int columnIndex, string text)
        {
            if (columnIndex < 0 || columnIndex >= base.Columns.Count)
                return;

            var column = base.Columns[columnIndex];
            var name = !string.IsNullOrEmpty (column.Name) ? column.Name : column.HeaderText;
            var existing = FilterDescriptors.Find (f => f.Operator == FilterOperator.Contains && NameMatches (f.PropertyName, column));

            _suspendRebuild = true;
            if (existing is not null)
                FilterDescriptors.Remove (existing);
            if (!string.IsNullOrEmpty (text))
                FilterDescriptors.Add (new FilterDescriptor (name, FilterOperator.Contains, text));
            _suspendRebuild = false;

            RebuildView ();
            Invalidate ();
        }

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            base.OnPaint (e);

            // Keep the inline filter editor aligned with its cell as the grid scrolls/resizes.
            if (_filterEditBox is not null)
                PositionFilterEditor ();
        }

        private void ToggleGroupRow (DataGridViewRow row)
        {
            if (row.Tag is not GridGroupRow info)
                return;

            if (!RaiseGroupExpanding (FindDataGroup (info.Key)))
                return;

            if (!_collapsed.Remove (info.Key))
                _collapsed.Add (info.Key);

            RebuildView ();
        }

        // Test seams for the two paths a mouse reaches: the group-header click and the filter-glyph
        // click. Both sit behind mouse handlers that need a laid-out, hit-tested grid; driving the
        // gesture itself is covered elsewhere, and what these exist for is the event contract.
        //
        // Returns false when there is no group row to toggle, so a fixture that was never grouped fails
        // its test instead of passing it vacuously.
        internal bool DriveFirstGroupToggle ()
        {
            foreach (DataGridViewRow row in base.Rows) {
                if (!IsGroupRow (row))
                    continue;

                ToggleGroupRow (row);
                return true;
            }

            return false;
        }

        internal void DriveFilterPopup (int columnIndex) => ShowFilterPopup (columnIndex);

        // False when a handler cancelled. The DataGroup projection is only built when somebody is
        // listening -- it walks every row, and the common case is no handler at all.
        private bool RaiseGroupExpanding (DataGroup? group)
        {
            if (GroupExpanding is null)
                return true;

            var args = new GroupExpandingEventArgs { DataGroup = group };
            GroupExpanding.Invoke (this, args);

            return !args.Cancel;
        }

        // The projected group carrying this key, at any depth, or null if the projection has no such
        // group (a summary row whose group has since been filtered out, say).
        private DataGroup? FindDataGroup (string key)
            => GroupExpanding is null && GroupSummaryEvaluate is null ? null : FindDataGroup (BuildDataGroups (), key);

        // A group row's text, as Telerik's: "{0}: {1}" over the grouped column's caption and the group's
        // value, with no row count. Measured on Telerik (UI for WinForms 2026.2.520): grouping by a column
        // captioned "Statement Type" gave "Statement Type: Notice of Arrears", after raising
        // GroupSummaryEvaluate for the header -- SummaryItem named for the grouped field, FormatString
        // "{0}: {1}", Value the group's value, Parent the group row -- so a handler can reword it, which
        // applications do by assigning FormatString.
        private string GroupHeaderText (string field, string caption, string value, string key, DataGridViewRow row)
        {
            var format = "{0}: {1}";
            object? shown = value;

            if (GroupSummaryEvaluate is not null) {
                var args = new GroupSummaryEvaluationEventArgs {
                    SummaryItem = new GridViewSummaryItem { Name = field },
                    Group = FindDataGroup (key),
                    Parent = new GridViewGroupRowInfo (row),
                    Value = value,
                    FormatString = format,
                };

                GroupSummaryEvaluate.Invoke (this, args);

                format = args.FormatString;
                shown = args.Value;
            }

            try {
                return string.Format (System.Globalization.CultureInfo.CurrentCulture, format, caption, shown);
            } catch (FormatException) {
                return format;
            }
        }

        private static DataGroup? FindDataGroup (List<DataGroup> groups, string key)
        {
            foreach (var group in groups) {
                if (group.Key as string == key)
                    return group;

                if (FindDataGroup (group.Groups, key) is { } nested)
                    return nested;
            }

            return null;
        }

        private void HandleGroupPanelMouseDown (Point location)
        {
            foreach (var pill in GroupPillLayouts) {
                if (pill.CloseBounds.Contains (location)) {
                    UngroupColumn (pill.Descriptor.PropertyName);
                    return;
                }
                if (pill.Bounds.Contains (location)) {
                    // Toggle this group's direction.
                    pill.Descriptor.Direction = pill.Descriptor.Direction == ListSortDirection.Ascending
                        ? ListSortDirection.Descending : ListSortDirection.Ascending;
                    RebuildView ();
                    return;
                }
            }
        }

        private void ShowFilterPopup (int columnIndex)
        {
            if (columnIndex < 0 || columnIndex >= base.Columns.Count)
                return;

            var column = base.Columns[columnIndex];

            if (FilterPopupRequired is not null) {
                var popupArgs = new FilterPopupRequiredEventArgs { Column = column as GridViewDataColumn };
                FilterPopupRequired.Invoke (this, popupArgs);

                // A Telerik popup (a RadListFilterPopup or a subclass) is shown in place of the built-in one, and
                // what it confirms filters the column.
                if (popupArgs.FilterPopup is BaseFilterPopup supplied) {
                    ShowSuppliedFilterPopup (supplied, column, columnIndex);
                    return;
                }

                // The application supplied its own popup, so showing ours as well would put two filter
                // UIs on screen for one click.
                if (popupArgs.FilterPopup is not null)
                    return;
            }

            var name = !string.IsNullOrEmpty (column.Name) ? column.Name : column.HeaderText;
            var current = FilterDescriptors.Find (f => NameMatches (f.PropertyName, column));

            // Anchor under the funnel glyph (fall back to the header's bottom-left).
            var anchor = FilterGlyphRects.TryGetValue (columnIndex, out var glyph)
                ? new Point (glyph.Left, column.HeaderBounds.Bottom)
                : new Point (column.HeaderBounds.Left, column.HeaderBounds.Bottom);

            RadGridFilterPopup.Show (this, name, DistinctValues (columnIndex), current,
                PointToScreen (anchor), descriptor => {
                    if (current is not null)
                        FilterDescriptors.Remove (current);
                    if (descriptor is not null) {
                        descriptor.PropertyName = name;
                        FilterDescriptors.Add (descriptor);
                    } else {
                        RebuildView ();
                    }
                    Invalidate ();
                });
        }

        // ── Layout persistence (Telerik-shaped XML) ──

        /// <summary>Serializes the column layout, sort/group/filter descriptors to a Telerik-shaped XML string.</summary>
        public string SaveLayoutToString ()
        {
            var doc = new XElement ("RadGridView",
                new XElement ("Columns",
                    base.Columns.Select ((c, i) => new XElement ("Column",
                        new XAttribute ("Name", c.Name ?? string.Empty),
                        new XAttribute ("HeaderText", c.HeaderText ?? string.Empty),
                        new XAttribute ("Width", c.Width),
                        new XAttribute ("Index", i),
                        new XAttribute ("IsVisible", c.IsVisible),
                        new XAttribute ("SortOrder", c.SortOrder)))),
                new XElement ("SortDescriptors",
                    SortDescriptors.Select (s => new XElement ("SortDescriptor",
                        new XAttribute ("PropertyName", s.PropertyName),
                        new XAttribute ("Direction", s.Direction)))),
                new XElement ("GroupDescriptors",
                    GroupDescriptors.Select (g => new XElement ("GroupDescriptor",
                        new XAttribute ("PropertyName", g.PropertyName),
                        new XAttribute ("Direction", g.Direction)))),
                new XElement ("FilterDescriptors",
                    FilterDescriptors.Select (f => new XElement ("FilterDescriptor",
                        new XAttribute ("PropertyName", f.PropertyName),
                        new XAttribute ("Operator", f.Operator),
                        new XAttribute ("Value", f.Value?.ToString () ?? string.Empty),
                        f.SelectedValues is null ? null : new XElement ("SelectedValues",
                            f.SelectedValues.Select (v => new XElement ("Value", v)))))));

            return new XDocument (doc).ToString ();
        }

        /// <summary>Saves the layout (see <see cref="SaveLayoutToString"/>) to the specified file.</summary>
        public void SaveLayout (string fileName) => File.WriteAllText (fileName, SaveLayoutToString ());

        /// <summary>Saves the layout to a stream (Telerik overload used for in-memory persistence).</summary>
        public void SaveLayout (Stream stream)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes (SaveLayoutToString ());
            stream.Write (bytes, 0, bytes.Length);
        }

        /// <summary>Loads the layout from a stream (Telerik overload used for in-memory persistence).</summary>
        /// <summary>Loads the layout from an XmlReader (Telerik overload).</summary>
        public void LoadLayout (System.Xml.XmlReader reader)
        {
            var doc = new System.Xml.XmlDocument ();
            doc.Load (reader);
            LoadLayoutFromString (doc.OuterXml);
        }

        /// <summary>Loads the layout from a stream (Telerik overload used for in-memory persistence).</summary>
        public void LoadLayout (Stream stream)
        {
#if NETSTANDARD2_0
            using var reader = new StreamReader (stream, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: true);
#else
            using var reader = new StreamReader (stream, System.Text.Encoding.UTF8, leaveOpen: true);
#endif
            LoadLayoutFromString (reader.ReadToEnd ());
        }

        /// <summary>Loads layout XML previously produced by <see cref="SaveLayoutToString"/>.</summary>
        public void LoadLayoutFromString (string xml)
        {
            if (string.IsNullOrWhiteSpace (xml))
                return;

            XElement root;
            try {
                root = XDocument.Parse (xml).Root!;
            } catch {
                return;
            }
            if (root is null)
                return;

            _suspendRebuild = true;
            try {
                // A layout saved by Telerik's own grid (RadGridView/MasterTemplate/Columns) -- what an app
                // that ran on Telerik has in its stored layouts.
                if (root.Element ("MasterTemplate") is { } template)
                    ApplyTelerikLayout (root, template);
                else
                    ApplyOwnLayout (root);
            } finally {
                _suspendRebuild = false;
            }

            // A bound grid's rows are refilled for the column set the layout left.
            RefillBoundRows ();
            SyncSortGlyphs ();
            RefreshLayout ();
        }

        // A layout this grid saved itself (SaveLayoutToString): columns, then its descriptors, which it replaces.
        private void ApplyOwnLayout (XElement root)
        {
            // Columns: width / visibility / order.
            var cols = root.Element ("Columns")?.Elements ("Column").ToList () ?? new List<XElement> ();
            foreach (var ce in cols) {
                var col = ColumnByName ((string?)ce.Attribute ("Name") ?? string.Empty);
                if (col is null)
                    continue;
                if (int.TryParse ((string?)ce.Attribute ("Width"), out var w))
                    col.Width = w;
                if (bool.TryParse ((string?)ce.Attribute ("IsVisible"), out var vis))
                    col.Visible = vis;
            }

            // Re-order columns to match the saved Index order.
            var order = cols.OrderBy (ce => (int?)ce.Attribute ("Index") ?? 0)
                            .Select (ce => (string?)ce.Attribute ("Name") ?? string.Empty)
                            .ToList ();
            ApplyColumnOrder (order);

            // Descriptors.
            SortDescriptors.Clear ();
            foreach (var se in root.Element ("SortDescriptors")?.Elements ("SortDescriptor") ?? [])
                SortDescriptors.Add (new SortDescriptor (
                    (string?)se.Attribute ("PropertyName") ?? string.Empty,
                    ParseDirection ((string?)se.Attribute ("Direction"))));

            GroupDescriptors.Clear ();
            foreach (var ge in root.Element ("GroupDescriptors")?.Elements ("GroupDescriptor") ?? [])
                GroupDescriptors.Add (new GroupDescriptor (
                    (string?)ge.Attribute ("PropertyName") ?? string.Empty,
                    ParseDirection ((string?)ge.Attribute ("Direction"))));

            FilterDescriptors.Clear ();
            foreach (var fe in root.Element ("FilterDescriptors")?.Elements ("FilterDescriptor") ?? []) {
                var descriptor = new FilterDescriptor {
                    PropertyName = (string?)fe.Attribute ("PropertyName") ?? string.Empty,
                    Operator = Enum.TryParse<FilterOperator> ((string?)fe.Attribute ("Operator"), out var op) ? op : FilterOperator.None,
                    Value = (string?)fe.Attribute ("Value")
                };
                var values = fe.Element ("SelectedValues");
                if (values is not null)
                    descriptor.SelectedValues = new HashSet<string> (
                        values.Elements ("Value").Select (v => v.Value), StringComparer.CurrentCultureIgnoreCase);
                FilterDescriptors.Add (descriptor);
            }
        }

        /// <summary>Loads layout XML from the specified file.</summary>
        public void LoadLayout (string fileName)
        {
            if (File.Exists (fileName))
                LoadLayoutFromString (File.ReadAllText (fileName));
        }

        private static ListSortDirection ParseDirection (string? value)
            => string.Equals (value, "Descending", StringComparison.OrdinalIgnoreCase)
                ? ListSortDirection.Descending : ListSortDirection.Ascending;

        // Telerik's layout lists one element per column (named for the column's type) in display order,
        // carrying only the properties that differ from their defaults; an absent Width keeps the column's.
        // The layout is the grid's whole column set, as upstream's LoadLayout makes it: a column it names
        // that the grid lacks is created -- on a grid not yet bound, that is every column, and the bind
        // that follows keeps them -- and a column it does not name is removed.
        private void ApplyTelerikColumns (XElement columns)
        {
            var order = new List<string> ();

            foreach (var ce in columns.Elements ()) {
                var name = (string?) ce.Attribute ("Name") ?? (string?) ce.Attribute ("FieldName");
                if (string.IsNullOrEmpty (name))
                    continue;

                order.Add (name!);

                var col = ColumnByName (name!);
                if (col is null) {
                    var created = CreateLayoutColumn (ce.Name.LocalName);
                    created.Name = name!;
                    created.DataPropertyName = (string?) ce.Attribute ("FieldName") ?? name!;
                    created.HeaderText = name!;
                    base.Columns.Add (created);
                    col = created;
                }

                if (col is GridViewColumn telerik && bool.TryParse ((string?) ce.Attribute ("IsAutoGenerated"), out var generated))
                    telerik.IsAutoGenerated = generated;
                if (int.TryParse ((string?) ce.Attribute ("Width"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var w))
                    col.Width = w;
                if (bool.TryParse ((string?) ce.Attribute ("IsVisible"), out var vis))
                    col.Visible = vis;
                if (bool.TryParse ((string?) ce.Attribute ("ReadOnly"), out var read_only))
                    col.ReadOnly = read_only;
                if ((string?) ce.Attribute ("HeaderText") is { } header)
                    col.HeaderText = header;

                // The rest of what the layout says about the column (alignments, format, data type, ...).
                foreach (var attribute in ce.Attributes ())
                    if (!ColumnAttributesSetAbove.Contains (attribute.Name.LocalName))
                        SetLayoutProperty (col, attribute.Name.LocalName, attribute.Value);

                if (col is GridViewColumn rules_column && ce.Element ("ConditionalFormattingObjectList") is { } rules)
                    ApplyLayoutRules (rules_column, rules);
            }

            var named = new HashSet<string> (order, StringComparer.OrdinalIgnoreCase);

            for (var i = base.Columns.Count - 1; i >= 0; i--)
                if (!named.Contains (base.Columns[i].Name))
                    base.Columns.RemoveAt (i);

            ApplyColumnOrder (order);
        }

        // Set by name above, or -- SortOrder -- following from the layout's sort descriptors rather than set.
        private static readonly HashSet<string> ColumnAttributesSetAbove = new (StringComparer.Ordinal) {
            "Name", "FieldName", "IsAutoGenerated", "Width", "IsVisible", "ReadOnly", "HeaderText", "SortOrder",
        };

        // A layout saved by Telerik's grid is its serializer's output: each attribute is a property that differs
        // from its default, on the grid, its MasterTemplate or a column, and loading sets every one of them, as
        // Telerik's LoadLayout does -- measured (UI for WinForms 2026.2.520): a layout carrying the grid's Font,
        // AutoSizeRows and ReadOnly, its template's SelectionMode, AllowAddNewRow and AutoExpandGroups, and its
        // columns' HeaderTextAlignment, TextAlignment, FormatString and DataType set them all, while a property the
        // layout leaves out keeps its value. A column's conditional-formatting rules are replaced by the layout's;
        // the sort descriptors too, when the layout has them, and are kept when it has none.
        private void ApplyTelerikLayout (XElement root, XElement template)
        {
            foreach (var attribute in root.Attributes ())
                SetLayoutProperty (this, attribute.Name.LocalName, attribute.Value);

            // The grid's own property where it has one, as it is what updates the view; the template's otherwise.
            foreach (var attribute in template.Attributes ()) {
                var name = attribute.Name.LocalName;
                if (!SetLayoutProperty (this, name, attribute.Value))
                    SetLayoutProperty (MasterTemplate, name, attribute.Value);
            }

            if (template.Element ("Columns") is { } columns)
                ApplyTelerikColumns (columns);

            if (template.Element ("SortDescriptors") is { } sorts) {
                SortDescriptors.Clear ();
                foreach (var se in sorts.Elements ())
                    SortDescriptors.Add (new SortDescriptor (
                        (string?) se.Attribute ("PropertyName") ?? string.Empty,
                        ParseDirection ((string?) se.Attribute ("Direction"))));
            }
        }

        // A column's rules, as the layout lists them: they replace the ones it had.
        private static void ApplyLayoutRules (GridViewColumn column, XElement rules)
        {
            column.ConditionalFormattingObjectList.Clear ();

            foreach (var re in rules.Elements ()) {
                if (!re.Name.LocalName.EndsWith (nameof (ConditionalFormattingObject), StringComparison.Ordinal))
                    continue;

                var rule = new ConditionalFormattingObject ();
                foreach (var attribute in re.Attributes ())
                    SetLayoutProperty (rule, attribute.Name.LocalName, attribute.Value);
                column.ConditionalFormattingObjectList.Add (rule);
            }
        }

        // Sets the public property a layout attribute names, from its text as Telerik's serializer writes it
        // (invariant culture). False when the target has no such property or the text is not a value of its type.
        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage ("Trimming", "IL2075",
            Justification = "A layout names the properties of the grid, its columns and its rules, which the loader reads by name as Telerik's serializer does; a trimmed app has to root what its layouts set.")]
        private static bool SetLayoutProperty (object target, string name, string text)
        {
            // The most derived declaration: a Telerik property hides the core grid's of the same name (SelectionMode).
            PropertyInfo? property = null;
            for (var type = target.GetType (); type is not null && property is null; type = type.BaseType)
                property = type.GetProperties (BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .FirstOrDefault (p => p.Name == name && p.GetIndexParameters ().Length == 0);

            if (property is null || property.GetSetMethod () is null)
                return false;

            if (!TryParseLayoutValue (text, property.PropertyType, out var value))
                return false;

            property.SetValue (target, value);
            return true;
        }

        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage ("Trimming", "IL2057", Justification = "A layout's Type-valued property names its type as the serializer wrote it.")]
        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage ("Trimming", "IL2067", Justification = "A layout's property types come from the properties it names, which the loader reads by name.")]
        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage ("Trimming", "IL2026", Justification = "A layout value of a type with no built-in parser goes through its TypeConverter, as Telerik's serializer does.")]
        private static bool TryParseLayoutValue (string text, Type type, out object? value)
        {
            value = null;
            type = Nullable.GetUnderlyingType (type) ?? type;

            try {
                if (type == typeof (string))
                    value = text;
                else if (type.IsEnum)
                    value = Enum.Parse (type, text, ignoreCase: true);
                else if (type == typeof (Type))
                    value = Type.GetType (text);
                else if (type == typeof (Color))
                    value = ParseLayoutColor (text);
                else if (type.IsPrimitive || type == typeof (decimal))
                    value = Convert.ChangeType (text, type, CultureInfo.InvariantCulture);
                else if (TypeDescriptor.GetConverter (type) is { } converter && converter.CanConvertFrom (typeof (string)))
                    value = converter.ConvertFromInvariantString (text);
            } catch (Exception e) when (e is FormatException or ArgumentException or InvalidCastException or NotSupportedException or OverflowException) {
                return false;
            }

            return value is not null;
        }

        // A color as the serializer writes one: a name ("BurlyWood"), "r, g, b" or "a, r, g, b", or nothing for Empty.
        private static Color? ParseLayoutColor (string text)
        {
            text = text.Trim ();
            if (text.Length == 0)
                return Color.Empty;

            var parts = text.Split (',');
            if (parts.Length is 3 or 4) {
                var c = parts.Select (p => int.Parse (p.Trim (), CultureInfo.InvariantCulture)).ToArray ();
                return c.Length == 3 ? Color.FromArgb (c[0], c[1], c[2]) : Color.FromArgb (c[0], c[1], c[2], c[3]);
            }

            // An unknown name comes back as a named color with no value (Transparent is the only known one like it).
            var named = Color.FromName (text);
            return named.ToArgb () != 0 || string.Equals (text, nameof (Color.Transparent), StringComparison.OrdinalIgnoreCase) ? named : (Color?) null;
        }

        // The column a layout element names by its type ("Telerik.WinControls.UI.GridViewDecimalColumn").
        private static GridViewDataColumn CreateLayoutColumn (string elementName)
            => elementName.Substring (elementName.LastIndexOf ('.') + 1) switch {
                nameof (GridViewDecimalColumn) => new GridViewDecimalColumn (),
                nameof (GridViewCheckBoxColumn) => new GridViewCheckBoxColumn (),
                nameof (GridViewDateTimeColumn) => new GridViewDateTimeColumn (),
                nameof (GridViewComboBoxColumn) => new GridViewComboBoxColumn (),
                nameof (GridViewImageColumn) => new GridViewImageColumn (),
                nameof (GridViewCommandColumn) => new GridViewCommandColumn (),
                _ => new GridViewTextBoxColumn (),
            };

        private void ApplyColumnOrder (List<string> namesInOrder)
        {
            for (var desired = 0; desired < namesInOrder.Count; desired++) {
                var current = ColumnIndexByName (namesInOrder[desired]);
                if (current >= 0 && current != desired)
                    MoveColumn (current, desired);
            }
        }

        // ── CSV export ──

        /// <summary>
        /// Exports the grid to CSV — visible columns and their formatted display text, in the current
        /// view order (filter/search/sort/group applied; group-header and summary rows excluded).
        /// </summary>
        public string ExportToCsv (bool includeHeaders = true)
        {
            var cols = new List<DataGridViewColumn> ();
            foreach (DataGridViewColumn c in base.Columns)
                if (c.Visible)
                    cols.Add (c);

            var lines = new List<string> ();

            if (includeHeaders)
                lines.Add (string.Join (",", cols.Select (c => CsvEscape (string.IsNullOrEmpty (c.HeaderText) ? c.Name : c.HeaderText))));

            foreach (var row in base.Rows) {
                if (IsStructuralRow (row))
                    continue;
                lines.Add (string.Join (",", cols.Select (c => CsvEscape (GetCellDisplay (row, c.Index)))));
            }

            return string.Join ("\r\n", lines);
        }

        /// <summary>Exports the grid to a CSV file (see <see cref="ExportToCsv(bool)"/>).</summary>
        public void ExportToCsv (string fileName, bool includeHeaders = true)
            => File.WriteAllText (fileName, ExportToCsv (includeHeaders));

        /// <summary>
        /// Exports the current view to an Open XML (.xlsx) workbook (visible columns, formatted text,
        /// current view order; structural rows excluded). No spreadsheet library is required.
        /// </summary>
        public byte[] ExportToXlsxBytes (string sheetName = "Sheet1", bool includeHeaders = true)
        {
            var cols = new List<DataGridViewColumn> ();
            foreach (DataGridViewColumn c in base.Columns)
                if (c.Visible)
                    cols.Add (c);

            List<string>? headers = null;
            if (includeHeaders) {
                headers = new List<string> ();
                foreach (var c in cols)
                    headers.Add (string.IsNullOrEmpty (c.HeaderText) ? c.Name : c.HeaderText);
            }

            var rows = new List<IReadOnlyList<RadGridXlsxExport.Cell>> ();
            foreach (var row in base.Rows) {
                if (IsStructuralRow (row))
                    continue;
                var values = new List<RadGridXlsxExport.Cell> (cols.Count);
                foreach (var c in cols) {
                    var raw = c.Index < row.Cells.Count ? row.Cells[c.Index].Value : null;
                    // Numeric values export as real numbers (Excel right-aligns + supports math); others as text.
                    if (raw is not null and not string and not bool && raw is IConvertible) {
                        try {
                            var n = Convert.ToDouble (raw, CultureInfo.InvariantCulture);
                            values.Add (new RadGridXlsxExport.Cell (n.ToString ("R", CultureInfo.InvariantCulture), true));
                            continue;
                        } catch { }
                    }
                    values.Add (new RadGridXlsxExport.Cell (GetCellDisplay (row, c.Index), false));
                }
                rows.Add (values);
            }

            return RadGridXlsxExport.Build (sheetName, headers, rows);
        }

        /// <summary>Exports the current view to an .xlsx file (see <see cref="ExportToXlsxBytes"/>).</summary>
        public void ExportToXlsx (string fileName, string sheetName = "Sheet1", bool includeHeaders = true)
            => File.WriteAllBytes (fileName, ExportToXlsxBytes (sheetName, includeHeaders));

        // Quotes a CSV field when it contains a comma, quote, or line break (doubling embedded quotes).
        private static string CsvEscape (string value)
        {
            value ??= string.Empty;
            if (value.IndexOfAny (anyOf) >= 0)
                return "\"" + value.Replace ("\"", "\"\"") + "\"";
            return value;
        }

        // ── Clipboard copy ──

        /// <summary>Copies the selected rows to the clipboard as tab-separated text (honors <see cref="DataGridView.ClipboardCopyMode"/>).</summary>
        public void CopySelectionToClipboard ()
        {
            var text = BuildClipboardText ();
            if (!string.IsNullOrEmpty (text))
                Clipboard.SetText (text);
        }

        // Builds the tab-separated clipboard text for the selected (non-structural) rows.
        internal string BuildClipboardText ()
        {
            if (ClipboardCopyMode == DataGridViewClipboardCopyMode.Disable)
                return string.Empty;

            var cols = new List<DataGridViewColumn> ();
            foreach (DataGridViewColumn c in base.Columns)
                if (c.Visible)
                    cols.Add (c);

            var selected = new List<DataGridViewRow> ();
            foreach (var r in base.Rows)
                if (!IsStructuralRow (r) && r.Selected)
                    selected.Add (r);

            if (selected.Count == 0)
                return string.Empty;

            var includeHeaders = ClipboardCopyMode != DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
            var lines = new List<string> ();

            if (includeHeaders)
                lines.Add (string.Join ("\t", cols.Select (c => TabSanitize (string.IsNullOrEmpty (c.HeaderText) ? c.Name : c.HeaderText))));

            foreach (var r in selected)
                lines.Add (string.Join ("\t", cols.Select (c => TabSanitize (GetCellDisplay (r, c.Index)))));

            return string.Join ("\r\n", lines);
        }

        // Replaces tab/newline characters so a field stays on its own TSV column/row.
        private static string TabSanitize (string value)
            => (value ?? string.Empty).Replace ('\t', ' ').Replace ('\r', ' ').Replace ('\n', ' ');

        /// <inheritdoc/>
        protected override void OnKeyDown (KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.C) {
                CopySelectionToClipboard ();
                e.Handled = true;
                return;
            }

            if (e.KeyCode == Keys.Delete && AllowDeleteRow && !MasterTemplate.ReadOnly) {
                DeleteSelectedRows ();
                e.Handled = true;
                return;
            }

            base.OnKeyDown (e);
        }

        // Removes the selected data rows (skips structural rows). Used by the Delete key.
        private void DeleteSelectedRows ()
        {
            var toRemove = new List<DataGridViewRow> ();
            foreach (var row in base.Rows)
                if (!IsStructuralRow (row) && row.Selected)
                    toRemove.Add (row);

            if (toRemove.Count == 0)
                return;

            // Remove from the master set; OnRowsChanged-driven resync + RebuildView refresh the view.
            _suspendRebuild = true;
            foreach (var row in toRemove)
                _master.Remove (row);
            _suspendRebuild = false;
            RebuildView ();
            Invalidate ();
        }

        // ── Events (forwarded from the base grid; see ctor) ──

        private EventHandler<GridViewCellEventArgs>? _cellClick, _commandCellClick, _cellDoubleClick, _cellValueChanged, _valueChanged, _cellEndEdit;
        private EventHandler<GridViewCellCancelEventArgs>? _cellBeginEdit;
        private EventHandler? _selectionChanged;
        private EventHandler<CurrentRowChangedEventArgs>? _currentRowChanged;
        private EventHandler<CurrentColumnChangedEventArgs>? _currentColumnChanged;
        // Tracked so RaiseCurrentRowOrColumnChanged only fires when the row/column actually changed
        // (not on every SelectionChanged, e.g. a same-row multi-select toggle).
        private int _lastCurrentRowIndex = -1, _lastCurrentColumnIndex = -1;

        /// <summary>Raised when a cell is clicked.</summary>
        public new event EventHandler<GridViewCellEventArgs>? CellClick { add => _cellClick += value; remove => _cellClick -= value; }
        /// <summary>Raised on a command-cell (button column) click. Fires alongside <see cref="CellClick"/>.</summary>
        public event EventHandler<GridViewCellEventArgs>? CommandCellClick { add => _commandCellClick += value; remove => _commandCellClick -= value; }
        /// <summary>Raised when a cell is double-clicked.</summary>
        public new event EventHandler<GridViewCellEventArgs>? CellDoubleClick { add => _cellDoubleClick += value; remove => _cellDoubleClick -= value; }
        /// <summary>Raised when a cell value changes.</summary>
        public new event EventHandler<GridViewCellEventArgs>? CellValueChanged { add => _cellValueChanged += value; remove => _cellValueChanged -= value; }
        /// <summary>Raised when a cell value changes (Telerik alias).</summary>
        public event EventHandler<GridViewCellEventArgs>? ValueChanged { add => _valueChanged += value; remove => _valueChanged -= value; }
        /// <summary>Raised when a cell edit completes.</summary>
        public new event EventHandler<GridViewCellEventArgs>? CellEndEdit { add => _cellEndEdit += value; remove => _cellEndEdit -= value; }
        /// <summary>Raised before a cell enters edit mode.</summary>
        public new event EventHandler<GridViewCellCancelEventArgs>? CellBeginEdit { add => _cellBeginEdit += value; remove => _cellBeginEdit -= value; }

        private EventHandler<CellValidatingEventArgs>? _cellValidating;
        private EventHandler<ValueChangingEventArgs>? _valueChanging;
        // The value captured when editing began, used to revert a rejected (CellValidating/ValueChanging-cancelled) edit.
        private object? _editOldValue;
        /// <summary>
        /// Raised after a cell value changes. Set <c>e.Cancel</c> to reject the new value (it reverts to the
        /// prior value); set the row's <c>ErrorText</c> in the handler to show an error indicator.
        /// </summary>
        public new event EventHandler<CellValidatingEventArgs>? CellValidating { add => _cellValidating += value; remove => _cellValidating -= value; }
        /// <summary>
        /// Raised when a cell value is about to change, before <see cref="CellValidating"/>. Set <c>e.Cancel</c>
        /// to reject the new value (it reverts to the prior value).
        /// </summary>
        public event EventHandler<ValueChangingEventArgs>? ValueChanging { add => _valueChanging += value; remove => _valueChanging -= value; }
        /// <summary>Raised when the selection changes.</summary>
        public new event EventHandler? SelectionChanged { add => _selectionChanged += value; remove => _selectionChanged -= value; }
        /// <summary>
        /// Raised once the grid has bound to its <see cref="DataGridView.DataSource"/>, as Telerik's is: on a bind to a source,
        /// with <see cref="System.ComponentModel.ListChangedType.Reset"/>; not for each later change to the list, and not when
        /// the source is cleared.
        /// </summary>
        /// <remarks>Telerik-typed: hides the core grid's event, which follows every list change as upstream WinForms' does.</remarks>
        public new event GridViewBindingCompleteEventHandler? DataBindingComplete;

        /// <summary>Raised when the current row actually changes (not on every selection change; see <see cref="SelectionChanged"/> for that).</summary>
        public event EventHandler<CurrentRowChangedEventArgs>? CurrentRowChanged { add => _currentRowChanged += value; remove => _currentRowChanged -= value; }
        /// <summary>Raised when the current column actually changes.</summary>
        /// <summary>Gets or sets the column of the current cell. Mirrors Telerik's RadGridView.CurrentColumn.</summary>
        public DataGridViewColumn? CurrentColumn {
            get => base.CurrentCell?.ColumnIndex is int ci && ci >= 0 && ci < Columns.Count ? Columns[ci] : null;
            set {
                if (value is null || base.CurrentCell is null)
                    return;
                var ci = Columns.IndexOf (value);
                var ri = base.CurrentCell.RowIndex;
                if (ci >= 0 && ri >= 0 && ri < base.Rows.Count && ci < base.Rows[ri].Cells.Count)
                    base.CurrentCell = base.Rows[ri].Cells[ci];
            }
        }

        /// <summary>Raised when the current column changes.</summary>
        public event EventHandler<CurrentColumnChangedEventArgs>? CurrentColumnChanged { add => _currentColumnChanged += value; remove => _currentColumnChanged -= value; }

        // Raises CurrentRowChanged/CurrentColumnChanged when the underlying current cell's row/column index
        // actually moved since the last call (SelectionChanged fires more often, e.g. multi-select toggles).
        private void RaiseCurrentRowOrColumnChanged ()
        {
            var cell = base.CurrentCell;
            var rowIndex = cell?.RowIndex ?? -1;
            var columnIndex = cell?.ColumnIndex ?? -1;

            if (rowIndex != _lastCurrentRowIndex) {
                var oldRow = RowAt (_lastCurrentRowIndex);
                var newRow = RowAt (rowIndex);
                _lastCurrentRowIndex = rowIndex;
                _currentRowChanged?.Invoke (this, new CurrentRowChangedEventArgs (oldRow, newRow));
            }

            if (columnIndex != _lastCurrentColumnIndex) {
                var oldColumn = _lastCurrentColumnIndex >= 0 && _lastCurrentColumnIndex < base.Columns.Count ? base.Columns[_lastCurrentColumnIndex] : null;
                var newColumn = columnIndex >= 0 && columnIndex < base.Columns.Count ? base.Columns[columnIndex] : null;
                _lastCurrentColumnIndex = columnIndex;
                _currentColumnChanged?.Invoke (this, new CurrentColumnChangedEventArgs (oldColumn, newColumn));
            }
        }

        // ── Bind notifications ──
        //
        // A bind makes the first row current and Telerik announces it, so the idiom of filling a detail
        // pane from CurrentRowChanged/SelectionChanged works on bind as well as on a click. The base grid
        // seeds the current cell silently, which left such panes empty. Measured on UI for WinForms
        // 2026.2.520 (RadGridView on a shown form):
        //
        //   bind with rows                  CurrentRowChanged (old null), CurrentCellChanged,
        //                                   SelectionChanged, DataBindingComplete
        //   rebind, a data row was current  CurrentCellChanged, then the same four as above
        //   bind 0 rows, new row shown      the same four, the new row current
        //   bind 0 rows, no new row         CurrentRowChanged (old and new null) and CurrentCellChanged
        //                                   if a data row was current, then DataBindingComplete
        //   DataSource = null               nothing
        //   the same DataSource again       nothing
        //   ItemAdded / ItemDeleted         no DataBindingComplete; an added row becomes current, raising
        //                                   CurrentRowChanged, CurrentCellChanged, SelectionChanged
        //   grid on a form not yet shown    nothing until it is shown, then the bind's four events
        //   grid never parented             nothing at all
        //
        // A rebind always lands on the first row and first column, whatever was current before. A bind
        // raises no CurrentColumnChanged, so the tracked column is brought up to date silently.

        // A data row was current when the bind started (only tracked while the grid is live).
        private bool _bindHadCurrentDataRow;

        // A bind (or list change) happened before the grid went live; announced when it does.
        private bool _bindAnnouncementPending;

        internal override void OnFullBindStarting ()
        {
            var row = SelectedRowIndex;
            _bindHadCurrentDataRow = Created && row >= 0 && row < base.Rows.Count && !IsStructuralRow (base.Rows[row]);
            ResetCurrentCellSilently ();
        }

        internal override void OnFullBindFinished ()
        {
            DeselectNewRow ();

            if (!Created) {
                _bindAnnouncementPending |= DataSource is not null;
                return;
            }

            if (DataSource is null) {
                SyncTrackedCurrentCell ();
                return;
            }

            AnnounceBoundCurrentRow (_bindHadCurrentDataRow);
        }

        internal override void OnBoundItemAdded (DataGridViewRow? row, DataGridViewRow? previousCurrent)
        {
            var index = row?.Index ?? -1;

            if (!Created || index < 0) {
                SetInitialCurrentCell ();
                DeselectNewRow ();
                return;
            }

            // The added row becomes current, in the column that was current.
            var oldRow = previousCurrent is null || IsStructuralRow (previousCurrent) ? null : new GridViewDataRowInfo (previousCurrent);
            SeedCurrentCellSilently (index, SelectedColumnIndex >= 0 ? SelectedColumnIndex : 0);
            SyncTrackedCurrentCell ();
            _currentRowChanged?.Invoke (this, new CurrentRowChangedEventArgs (oldRow, RowAt (index)));
            CurrentCellChanged?.Invoke (this, new CurrentCellChangedEventArgs ());
            _selectionChanged?.Invoke (this, EventArgs.Empty);
        }

        /// <inheritdoc/>
        protected override void OnDataBindingComplete (DataGridViewBindingCompleteEventArgs e)
        {
            // Not before the grid is live: Telerik's grid raises nothing until it is shown, and then
            // raises the whole bind (OnCreateControl below).
            if (!Created) {
                _bindAnnouncementPending |= DataSource is not null;
                return;
            }

            // Rows added to or removed from the bound list are not a binding completing in Telerik's grid.
            if (e.ListChangedType is ListChangedType.ItemAdded or ListChangedType.ItemDeleted)
                return;

            base.OnDataBindingComplete (e);
            RaiseTelerikDataBindingComplete (e.ListChangedType);
        }

        // The Telerik-typed event: a bind to a source, with Reset; not later list changes, not a cleared source.
        private void RaiseTelerikDataBindingComplete (ListChangedType type)
        {
            if (type == ListChangedType.Reset && DataSource is not null)
                DataBindingComplete?.Invoke (this, new GridViewBindingCompleteEventArgs (type));
        }

        /// <inheritdoc/>
        protected override void OnCreateControl ()
        {
            base.OnCreateControl ();

            if (!_bindAnnouncementPending)
                return;

            _bindAnnouncementPending = false;

            if (DataSource is null)
                return;

            AnnounceBoundCurrentRow (hadCurrentDataRow: false);
            base.OnDataBindingComplete (new DataGridViewBindingCompleteEventArgs (ListChangedType.Reset));
            RaiseTelerikDataBindingComplete (ListChangedType.Reset);
        }

        // Raises the bind's current-row events for the row the bind seeded (see the table above).
        private void AnnounceBoundCurrentRow (bool hadCurrentDataRow)
        {
            var row = SelectedRowIndex;
            var hasRow = row >= 0 && row < base.Rows.Count;
            var hasDataRow = hasRow && !IsStructuralRow (base.Rows[row]);

            SyncTrackedCurrentCell ();

            if (!hasRow && !hadCurrentDataRow)
                return;

            if (hadCurrentDataRow && hasDataRow)
                CurrentCellChanged?.Invoke (this, new CurrentCellChangedEventArgs ());

            _currentRowChanged?.Invoke (this, new CurrentRowChangedEventArgs (null, RowAt (row)));
            CurrentCellChanged?.Invoke (this, new CurrentCellChangedEventArgs ());

            if (hasRow)
                _selectionChanged?.Invoke (this, EventArgs.Empty);
        }

        // The new-row placeholder can be current -- a bind of no rows lands on it -- but Telerik's grid
        // does not count it as selected (SelectedRows is empty).
        private void DeselectNewRow ()
        {
            var row = SelectedRowIndex;

            if (row >= 0 && row < base.Rows.Count && IsStructuralRow (base.Rows[row]))
                ClearSelectionCore ();
        }

        // Brings what RaiseCurrentRowOrColumnChanged compares against up to date -- computed the way it
        // computes it -- so the next click does not re-announce a move the bind already announced.
        private void SyncTrackedCurrentCell ()
        {
            var cell = base.CurrentCell;
            _lastCurrentRowIndex = cell?.RowIndex ?? -1;
            _lastCurrentColumnIndex = cell?.ColumnIndex ?? -1;
        }

        // Raises ValueChanging; if a handler cancels, reverts the cell to the captured old value. Returns true if rejected.
        private bool RaiseValueChanging (int columnIndex, int rowIndex)
        {
            if (_valueChanging is null || rowIndex < 0 || rowIndex >= base.Rows.Count)
                return false;

            var row = base.Rows[rowIndex];
            if (IsStructuralRow (row) || columnIndex < 0 || columnIndex >= row.Cells.Count)
                return false;

            var args = new ValueChangingEventArgs { OldValue = _editOldValue, NewValue = row.Cells[columnIndex].Value };
            _valueChanging.Invoke (this, args);

            if (!args.Cancel)
                return false;

            row.Cells[columnIndex].Value = _editOldValue;   // reject: revert
            Invalidate ();
            return true;
        }

        private EventHandler<GridViewCellFormattingEventArgs>? _cellFormatting, _viewCellFormatting;
        private EventHandler<GridViewRowFormattingEventArgs>? _rowFormatting;

        /// <summary>Raised when a cell is being formatted. Set <c>e.CellElement.BackColor</c>/<c>ForeColor</c> to color the cell.</summary>
        public new event EventHandler<GridViewCellFormattingEventArgs>? CellFormatting { add => _cellFormatting += value; remove => _cellFormatting -= value; }
        /// <summary>Raised when a view cell is being formatted (alias for <see cref="CellFormatting"/>).</summary>
        public event EventHandler<GridViewCellFormattingEventArgs>? ViewCellFormatting { add => _viewCellFormatting += value; remove => _viewCellFormatting -= value; }
        /// <summary>Raised when a row is being formatted. Set <c>e.RowElement.BackColor</c> (with <c>DrawFill=true</c>) to color the row.</summary>
        public event EventHandler<GridViewRowFormattingEventArgs>? RowFormatting { add => _rowFormatting += value; remove => _rowFormatting -= value; }
        private EventHandler<ContextMenuOpeningEventArgs>? _contextMenuOpening;
        private static readonly char[] anyOf = [',', '"', '\r', '\n'];

        /// <summary>
        /// Raised on right-click before the context menu is shown. Handlers populate
        /// <c>e.ContextMenu.Items</c> (with <see cref="RadMenuItem"/>s); the populated menu is then shown.
        /// </summary>
        public event EventHandler<ContextMenuOpeningEventArgs>? ContextMenuOpening { add => _contextMenuOpening += value; remove => _contextMenuOpening -= value; }

        /// <inheritdoc/>
        protected override void OnMouseClick (MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) {
                // Device for the grid's geometry; the menus open at the logical point (RC-8).
                var device = LogicalToDeviceUnits (e.Location);
                var content = GetContentArea ();
                var onHeader = ColumnHeadersVisible
                    && new Rectangle (content.Left, content.Top, content.Width, ScaledHeaderHeight).Contains (device);

                // Built-in header menu (group / sort / filter / best-fit), unless the consumer drives the menu.
                if (onHeader && _contextMenuOpening is null) {
                    ShowHeaderContextMenu (GetColumnAtLocation (device), e.Location);
                    return;
                }

                // Telerik raises ContextMenuOpening on right-click so handlers can build the menu; show it.
                if (_contextMenuOpening is not null) {
                    var args = new ContextMenuOpeningEventArgs { RowElement = RowElementUnder (device) };
                    _contextMenuOpening.Invoke (this, args);

                    if (args.ContextMenu.Items.Count > 0) {
                        var menu = new ContextMenu ();
                        foreach (var item in args.ContextMenu.Items)
                            if (item is MenuItem menuItem)
                                menu.Items.Add (menuItem);

                        if (menu.Items.Count > 0) {
                            menu.Show (this, PointToScreen (e.Location));
                            return;
                        }
                    }
                }
            }

            base.OnMouseClick (e);
        }

        private void ShowHeaderContextMenu (int columnIndex, Point location)
        {
            if (columnIndex < 0 || columnIndex >= base.Columns.Count)
                return;

            var column = base.Columns[columnIndex];
            var name = !string.IsNullOrEmpty (column.Name) ? column.Name : column.HeaderText;
            var menu = new ContextMenu ();

            if (EnableSorting && column.Sortable) {
                menu.Items.Add (new MenuItem ("Sort Ascending", (Majorsilence.Forms.Drawing.Bitmap?)null, (_, _) => SetSort (name, ListSortDirection.Ascending)));
                menu.Items.Add (new MenuItem ("Sort Descending", (Majorsilence.Forms.Drawing.Bitmap?)null, (_, _) => SetSort (name, ListSortDirection.Descending)));
                menu.Items.Add (new MenuItem ("Clear Sorting", (Majorsilence.Forms.Drawing.Bitmap?)null, (_, _) => { SortDescriptors.Clear (); SyncSortGlyphs (); }));
            }

            if (EnableGrouping && ColumnAllowsGrouping (column)) {
                var isGrouped = GroupDescriptors.Any (g => NameMatches (g.PropertyName, name));
                menu.Items.Add (new MenuItem (isGrouped ? "Ungroup This Column" : "Group By This Column", (Majorsilence.Forms.Drawing.Bitmap?)null,
                    (_, _) => { if (isGrouped) UngroupColumn (name); else GroupByColumn (name); }));
                if (GroupDescriptors.Count > 0)
                    menu.Items.Add (new MenuItem ("Clear Grouping", (Majorsilence.Forms.Drawing.Bitmap?)null, (_, _) => ClearGrouping ()));
            }

            if (EnableFiltering && ColumnAllowsFiltering (column)) {
                menu.Items.Add (new MenuItem ("Filter…", (Majorsilence.Forms.Drawing.Bitmap?)null, (_, _) => ShowFilterPopup (columnIndex)));
                if (FilterDescriptors.Any (f => NameMatches (f.PropertyName, name)))
                    menu.Items.Add (new MenuItem ("Clear Filter", (Majorsilence.Forms.Drawing.Bitmap?)null, (_, _) => ClearColumnFilter (name)));
            }

            // Pin submenu-style entries (the API exists via PinPosition; expose it in the UI).
            if (column.Frozen || column.PinnedRight)
                menu.Items.Add (new MenuItem ("Unpin Column", (Majorsilence.Forms.Drawing.Bitmap?)null, (_, _) => SetColumnPin (column, PinnedColumnPosition.None)));
            if (!column.Frozen)
                menu.Items.Add (new MenuItem ("Pin Left", (Majorsilence.Forms.Drawing.Bitmap?)null, (_, _) => SetColumnPin (column, PinnedColumnPosition.Left)));
            if (!column.PinnedRight)
                menu.Items.Add (new MenuItem ("Pin Right", (Majorsilence.Forms.Drawing.Bitmap?)null, (_, _) => SetColumnPin (column, PinnedColumnPosition.Right)));

            menu.Items.Add (new MenuItem ("Best Fit Columns", (Majorsilence.Forms.Drawing.Bitmap?)null, (_, _) => BestFitColumns ()));

            if (AllowColumnChooser)
                menu.Items.Add (new MenuItem ("Column Chooser…", (Majorsilence.Forms.Drawing.Bitmap?)null, (_, _) => RadGridColumnChooser.Show (this, PointToScreen (location))));

            if (menu.Items.Count > 0)
                menu.Show (this, PointToScreen (location));
        }

        // Pins/unpins a column (via PinPosition for GridViewColumn, else the base Frozen/PinnedRight flags).
        private void SetColumnPin (DataGridViewColumn column, PinnedColumnPosition position)
        {
            if (column is GridViewColumn gvc) {
                gvc.PinPosition = position;
            } else {
                column.Frozen = position == PinnedColumnPosition.Left;
                column.PinnedRight = position == PinnedColumnPosition.Right;
            }
            OnColumnsChanged ();
            Invalidate ();
        }

        /// <summary>Shows the column chooser popup, letting the user toggle column visibility.</summary>
        public void ShowColumnChooser ()
        {
            if (FindWindow () is null)
                return;
            RadGridColumnChooser.Show (this, PointToScreen (new Point (0, ColumnHeadersHeight)));
        }

        private void SetSort (string name, ListSortDirection direction)
        {
            var added = new SortDescriptor (name, direction);
            if (!RaiseSortChanging (System.Collections.Specialized.NotifyCollectionChangedAction.Replace, added, SortDescriptors.FirstOrDefault (), name: name, next: direction))
                return;

            _suspendRebuild = true;
            _sortChangingRaised = true;
            SortDescriptors.Clear ();
            SortDescriptors.Add (added);
            _sortChangingRaised = false;
            _suspendRebuild = false;
            SyncSortGlyphs ();
            RebuildView ();
        }

        // Best-effort hit-test: returns a row element for the row whose cell contains the point, or null.
        private GridViewRowElement? RowElementUnder (Point location)
        {
            foreach (var row in base.Rows) {
                if (IsStructuralRow (row))
                    continue;
                foreach (DataGridViewCell cell in row.Cells)
                    if (cell.Bounds.Contains (location))
                        return new GridViewRowElement { RowInfo = new GridViewDataRowInfo (row) };
            }

            return null;
        }

        /// <inheritdoc/>
        protected override void OnDoubleClick (MouseEventArgs e)
        {
            // Don't begin editing on a structural row; toggle a group header, swallow a summary row.
            // The core lookups take device points (RC-8).
            var device = LogicalToDeviceUnits (e.Location);
            var rowIndex = GetRowAtLocation (device);
            if (rowIndex >= 0 && rowIndex < base.Rows.Count && IsStructuralRow (base.Rows[rowIndex])) {
                if (IsGroupRow (base.Rows[rowIndex]))
                    ToggleGroupRow (base.Rows[rowIndex]);
                return;
            }

            // Combo / date columns open a dedicated in-place editor instead of the text editor.
            var colIndex = GetColumnAtLocation (device);
            if (rowIndex >= 0 && colIndex >= 0 && colIndex < base.Columns.Count) {
                if (base.Columns[colIndex] is GridViewComboBoxColumn) {
                    ShowComboEditor (rowIndex, colIndex);
                    return;
                }
                if (base.Columns[colIndex] is GridViewDateTimeColumn) {
                    ShowDateEditor (rowIndex, colIndex);
                    return;
                }
            }

            base.OnDoubleClick (e);
        }

        // Opens the in-place calendar editor for a GridViewDateTimeColumn cell.
        private void ShowDateEditor (int rowIndex, int colIndex)
        {
            if (ReadOnly || FindWindow () is null || rowIndex < 0 || rowIndex >= base.Rows.Count)
                return;

            var row = base.Rows[rowIndex];
            if (IsStructuralRow (row) || colIndex >= row.Cells.Count)
                return;

            var cell = row.Cells[colIndex];
            if (cell.ReadOnly)
                return;

            var current = TryGetCellDate (cell.Value, out var dt) ? dt : (DateTime?)null;
            var anchor = new Point (cell.Bounds.Left, cell.Bounds.Bottom);
            RadGridDateEditor.Show (this, current, PointToScreen (anchor), picked => {
                cell.Value = picked;
                OnCellValueChanged (new DataGridViewCellEventArgs (colIndex, rowIndex));
                Invalidate ();
            });
        }

        /// <summary>Extracts a <see cref="DateTime"/> from a cell value (already a DateTime, or parseable text).</summary>
        internal static bool TryGetCellDate (object? value, out DateTime date)
        {
            if (value is DateTime dt) {
                date = dt;
                return true;
            }
            return DateTime.TryParse (value?.ToString (), CultureInfo.CurrentCulture, DateTimeStyles.None, out date);
        }

        // Opens the in-place combo drop-down for a GridViewComboBoxColumn cell.
        private void ShowComboEditor (int rowIndex, int colIndex)
        {
            if (ReadOnly || FindWindow () is null)
                return;
            if (colIndex < 0 || colIndex >= base.Columns.Count || base.Columns[colIndex] is not GridViewComboBoxColumn combo)
                return;
            if (rowIndex < 0 || rowIndex >= base.Rows.Count)
                return;

            var row = base.Rows[rowIndex];
            if (IsStructuralRow (row) || colIndex >= row.Cells.Count)
                return;

            var cell = row.Cells[colIndex];
            if (cell.ReadOnly)
                return;

            var items = combo.GetEditorItems ();
            if (items.Count == 0)
                return;

            // The edit begins: the editor is the active one while CellBeginEdit runs, and a handler may
            // refuse the edit, as on Telerik's grid.
            var editor = combo_editor ??= new RadDropDownListEditor ();
            editor.Value = cell.Value;
            active_editor = editor;

            if (_cellBeginEdit is not null) {
                var args = new GridViewCellCancelEventArgs { RowIndex = rowIndex, ColumnIndex = colIndex, Row = RowAt (rowIndex), Column = combo };
                _cellBeginEdit.Invoke (this, args);

                if (args.Cancel) {
                    active_editor = null;
                    return;
                }
            }

            var anchor = new Point (cell.Bounds.Left, cell.Bounds.Bottom);
            // The drop-down opens on the editor's value, which a CellBeginEdit handler may have changed, and
            // the value picked is the editor's, then the cell's.
            OpenComboList = RadGridComboEditor.Show (this, items, combo.LookupDisplay (editor.Value), PointToScreen (anchor), cell.Bounds.Width, picked => {
                editor.Value = picked;
                cell.Value = editor.Value;
                OnCellValueChanged (new DataGridViewCellEventArgs (colIndex, rowIndex));
                Invalidate ();
            }, () => {
                OpenComboList = null;

                if (ReferenceEquals (active_editor, editor))
                    active_editor = null;
            });

            if (OpenComboList is null && ReferenceEquals (active_editor, editor))
                active_editor = null;
        }

        /// <inheritdoc/>
        protected internal override void RaiseRowFormatting (DataGridViewRow row, int rowIndex)
        {
            // Structural rows (group headers / summaries) are drawn by the renderer; skip user formatting.
            if (IsStructuralRow (row))
                return;

            // Clear the per-cell colors and text overrides we manage so conditional formatting doesn't
            // leave stale values from a previous frame; alternating-row striping (drawn at row level)
            // still shows through.
            foreach (DataGridViewCell cell in row.Cells) {
                cell.Style.BackgroundColor = null;
                cell.Style.ForegroundColor = null;
                cell.Style.SelectionBackColor = Color.Empty;
                cell.Style.SelectionForeColor = Color.Empty;
                cell.FormattedTextOverride = null;
            }

            // Row-level conditional formatting (rules flagged ApplyToRow).
            ApplyRowConditionalFormatting (row);

            if (_rowFormatting is null)
                return;

            var element = new GridViewRowElement { RowInfo = new GridViewDataRowInfo (row), TableElement = TableElement };
            _rowFormatting.Invoke (this, new GridViewRowFormattingEventArgs { RowElement = element, Row = element.RowInfo });

            if (element.BackColor != Color.Empty) {
                var sk = ToSK (element.BackColor);
                foreach (DataGridViewCell cell in row.Cells)
                    cell.Style.BackgroundPaintColor = sk;
            }

            if (element.ForeColor != Color.Empty) {
                var sk = ToSK (element.ForeColor);
                foreach (DataGridViewCell cell in row.Cells)
                    cell.Style.ForegroundPaintColor = sk;
            }
        }

        /// <inheritdoc/>
        protected internal override void RaiseCellFormatting (DataGridViewRow row, int rowIndex, int columnIndex)
        {
            if (IsStructuralRow (row) || columnIndex < 0 || columnIndex >= row.Cells.Count)
                return;

            var cell = row.Cells[columnIndex];
            var column = columnIndex < base.Columns.Count ? base.Columns[columnIndex] : null;

            var originalText = cell.Value?.ToString () ?? string.Empty;
            var displayText = ComputeFormattedText (cell, column);

            // Cell-level conditional formatting (rules not flagged ApplyToRow). User events override below.
            ApplyCellConditionalFormatting (row, cell, column, displayText);

            // The cell's own Telerik style (row.Cells[i].Style) -- after the rules, before the handlers.
            RadCellStyle.Existing (cell)?.ApplyTo (cell);

            // Raise the Telerik formatting events (handlers may further change Text / colors).
            if (_cellFormatting is not null || _viewCellFormatting is not null) {
                // Financial does e.g. TryCast(e.CellElement, GridCommandCellElement) — construct the
                // concrete element type by column kind so that cast succeeds for the columns it applies to.
                GridViewCellElement element = column switch {
                    GridViewCommandColumn or DataGridViewButtonColumn => new GridCommandCellElement (),
                    GridViewDateTimeColumn => new GridDateTimeCellElement (),
                    GridViewComboBoxColumn => new GridComboBoxCellElement (),
                    _ => new GridDataCellElement ()
                };
                PrepareCellElement (element, DataCellBorderWidth);
                var initial_font = element.Font!;
                element.Value = cell.Value;
                element.Text = displayText;
                element.RowIndex = rowIndex;
                element.ColumnIndex = columnIndex;
                element.ColumnInfo = column as GridViewDataColumn;
                element.RowInfo = new GridViewDataRowInfo (row);

                var args = new GridViewCellFormattingEventArgs {
                    CellElement = element, RowIndex = rowIndex, ColumnIndex = columnIndex,
                    Value = cell.Value, Row = element.RowInfo, Column = column
                };

                _cellFormatting?.Invoke (this, args);
                _viewCellFormatting?.Invoke (this, args);

                displayText = element.Text;

                // Cell formatting overrides any row-level color for this specific cell.
                if (element.BackColor != Color.Empty)
                    cell.Style.BackgroundPaintColor = ToSK (element.BackColor);
                if (element.ForeColor != Color.Empty)
                    cell.Style.ForegroundPaintColor = ToSK (element.ForeColor);

                // Alignment and wrapping reach the cell too (W6 mechanisms, #176). The element starts at
                // MiddleLeft and no wrap, so only a change a handler made is applied -- otherwise every
                // paint would reset a column's own alignment.
                if (element.TextAlignment != ContentAlignment.MiddleLeft)
                    cell.Style.Alignment = (DataGridViewContentAlignment) (int) element.TextAlignment;
                if (element.TextWrap)
                    cell.Style.WrapMode = DataGridViewTriState.True;

                // A handler may style through e.CellElement.Style as well as the element's own colours.
                element.Style.ApplyTo (cell);

                // Its font, padding, fill over the selection, border and the height AutoSizeRows takes from them.
                ApplyFormattedElement (row, cell, element, initial_font);
            } else if (FormattingOf (cell) is { } stale) {
                // The handlers are gone: what they last applied goes with them.
                stale.Fill = null;
                stale.Border = null;
                if (stale.FontApplied) {
                    cell.Style.Font = null;
                    cell.Style.FontSize = null;
                    stale.FontApplied = false;
                    RadCellStyle.Existing (cell)?.ApplyTo (cell);
                }
                if (stale.PaddingApplied) {
                    cell.Style.Padding = Padding.Empty;
                    stale.PaddingApplied = false;
                }
            }

            // Only override the displayed text when formatting actually changed it.
            if (!string.Equals (displayText, originalText, StringComparison.Ordinal))
                cell.FormattedTextOverride = displayText;
        }

        // Applies a column's conditional-formatting rules to its cell: the cell colors, whether or not the rule
        // also colors the row, as Telerik's -- measured (UI for WinForms 2026.2.520), the matching cell of an
        // ApplyToRow rule takes CellBackColor while the rest of the row takes RowBackColor.
        private void ApplyCellConditionalFormatting (DataGridViewRow row, DataGridViewCell cell, DataGridViewColumn? column, string displayText)
        {
            if (column is not GridViewColumn gvc || gvc.ConditionalFormattingObjectList.Count == 0)
                return;

            foreach (var rule in gvc.ConditionalFormattingObjectList) {
                if (!rule.Matches (this, row, displayText))
                    continue;

                SetRuleColors (cell, rule, rule.CellBackColor, rule.CellForeColor);
            }
        }

        // A rule's colors on a cell. A selected row shows them too unless the rule says otherwise, in which case the
        // selection's colors win while it is selected -- Telerik's ApplyOnSelectedRows.
        private static void SetRuleColors (DataGridViewCell cell, ConditionalFormattingObject rule, Color back, Color fore)
        {
            if (back != Color.Empty) {
                cell.Style.BackgroundPaintColor = ToSK (back);
                if (rule.ApplyOnSelectedRows)
                    cell.Style.SelectionBackColor = back;
            }
            if (fore != Color.Empty) {
                cell.Style.ForegroundPaintColor = ToSK (fore);
                if (rule.ApplyOnSelectedRows)
                    cell.Style.SelectionForeColor = fore;
            }
        }

        // Applies every column's ApplyToRow conditional-formatting rules across the whole row.
        private void ApplyRowConditionalFormatting (DataGridViewRow row)
        {
            for (var i = 0; i < base.Columns.Count; i++) {
                if (base.Columns[i] is not GridViewColumn gvc || gvc.ConditionalFormattingObjectList.Count == 0 || i >= row.Cells.Count)
                    continue;

                var text = GetCellDisplay (row, i);

                foreach (var rule in gvc.ConditionalFormattingObjectList) {
                    if (!rule.ApplyToRow || !rule.Matches (this, row, text))
                        continue;

                    // Only the row colors: a rule with none leaves the rest of the row as it is.
                    foreach (DataGridViewCell c in row.Cells)
                        SetRuleColors (c, rule, rule.RowBackColor, rule.RowForeColor);
                }
            }
        }

        // Computes a cell's display text: a combo column resolves the stored value to its display text
        // (foreign-key → name); otherwise the column's FormatString is applied; else the raw value.
        private static string ComputeFormattedText (DataGridViewCell cell, DataGridViewColumn? column)
        {
            if (column is GridViewComboBoxColumn combo && combo.LookupDisplay (cell.Value) is string comboDisplay)
                return comboDisplay;
            if ((cell.Value is null || cell.Value is DBNull) && column is GridViewDataColumn { NullText: { } nullText })
                return nullText;
            if (column is GridViewColumn gvc && !string.IsNullOrEmpty (gvc.FormatString) && cell.Value is not null)
                return FormatValue (gvc.FormatString, cell.Value);
            return cell.Value?.ToString () ?? string.Empty;
        }

        // Applies a Telerik/.NET format string, supporting both composite ("{0:C2}") and bare ("C2") forms.
        private static string FormatValue (string format, object value)
        {
            try {
                return format.Contains ("{0")
                    ? string.Format (format, value)
                    : string.Format ("{0:" + format + "}", value);
            } catch {
                return value?.ToString () ?? string.Empty;
            }
        }

        private static Color ToSK (Color c) => c.ToPaintColor ();

        // Builds a Telerik cell-event-args from row/column indices, reading the underlying grid.
        private GridViewCellEventArgs BuildCellArgs (int columnIndex, int rowIndex)
        {
            object? value = null;
            var rowInfo = RowAt (rowIndex);

            if (rowInfo is not null && columnIndex >= 0 && columnIndex < rowInfo.DataRow.Cells.Count)
                value = rowInfo.DataRow.Cells[columnIndex].Value;

            return new GridViewCellEventArgs {
                ColumnIndex = columnIndex,
                RowIndex = rowIndex,
                Value = value,
                Row = rowInfo,
                Column = columnIndex >= 0 && columnIndex < base.Columns.Count ? base.Columns[columnIndex] : null
            };
        }

        // Wraps the base row at the given index, or null if out of range / a structural row.
        private GridViewDataRowInfo? RowAt (int rowIndex)
            => rowIndex >= 0 && rowIndex < base.Rows.Count && !IsStructuralRow (base.Rows[rowIndex])
                ? new GridViewDataRowInfo (base.Rows[rowIndex]) : null;

        // Reads a cell value by row/column index (null if out of range).
        private object? CellValueAt (int rowIndex, int columnIndex)
        {
            if (rowIndex < 0 || rowIndex >= base.Rows.Count)
                return null;
            var row = base.Rows[rowIndex];
            return columnIndex >= 0 && columnIndex < row.Cells.Count ? row.Cells[columnIndex].Value : null;
        }

        // Raises CellValidating; if a handler cancels, reverts the cell to the captured old value. Returns true if rejected.
        private bool RaiseCellValidating (int columnIndex, int rowIndex)
        {
            if (_cellValidating is null || rowIndex < 0 || rowIndex >= base.Rows.Count)
                return false;

            var row = base.Rows[rowIndex];
            if (IsStructuralRow (row) || columnIndex < 0 || columnIndex >= row.Cells.Count)
                return false;

            var args = new CellValidatingEventArgs {
                RowIndex = rowIndex,
                ColumnIndex = columnIndex,
                Value = row.Cells[columnIndex].Value,
                OldValue = _editOldValue,
                Row = new GridViewDataRowInfo (row),
                Column = columnIndex < base.Columns.Count ? base.Columns[columnIndex] : null
            };
            _cellValidating.Invoke (this, args);

            if (!args.Cancel)
                return false;

            row.Cells[columnIndex].Value = _editOldValue;   // reject: revert
            Invalidate ();
            return true;
        }
    }

    /// <summary>Describes an injected group-header row (stored on <see cref="DataGridViewRow.Tag"/>).</summary>
    internal sealed class GridGroupRow
    {
        public string Field = string.Empty;
        public string HeaderText = string.Empty;
        public string Value = string.Empty;
        public int Count;
        public int Level;
        public string Key = string.Empty;
        public bool Collapsed;
    }

    /// <summary>Describes an injected summary (aggregate) row (stored on <see cref="DataGridViewRow.Tag"/>).</summary>
    internal sealed class GridSummaryRow
    {
        // Display text per column index (columns without a summary item are blank).
        public Dictionary<int, string> Values = new ();
        // Indent level (0 for grand totals; group footers carry their group depth).
        public int Level;
    }

    /// <summary>Describes an injected master-detail child row (stored on <see cref="DataGridViewRow.Tag"/>).</summary>
    internal sealed class GridDetailRow
    {
        public GridChildView Child = null!;
    }

    /// <summary>Marks the injected "click here to add a new row" placeholder (stored on <see cref="DataGridViewRow.Tag"/>).</summary>
    internal sealed class GridNewRow { }

    /// <summary>Layout of a single group-panel "pill", published by the renderer for hit-testing.</summary>
    internal sealed class GroupPillLayout
    {
        public GroupDescriptor Descriptor = null!;
        public Rectangle Bounds;
        public Rectangle CloseBounds;
    }

    /// <summary>
    /// Telerik-compat grid configuration façade. The column/data members forward to the owning
    /// <see cref="RadGridView"/> when attached; Financial's <c>VirtualMasterGridViewTemplate</c> pattern
    /// (inheriting a template class and constructing it standalone, before it's ever attached to a grid)
    /// requires this base to also support a detached instance — see the protected constructor and
    /// <see cref="Attach"/>.
    /// </summary>
    public partial class GridViewTemplate : ISupportInitializeCompat
    {
        // Designer code brackets a grid's MasterTemplate with
        // ((ISupportInitialize)dgv.MasterTemplate).BeginInit()/EndInit() (real Telerik's
        // GridViewTemplate implements ISupportInitialize) -- ISupportInitializeCompat supplies the
        // no-op members so that unconditional cast succeeds instead of throwing InvalidCastException
        // (found opening frmMaintainCustomer, whose grids' MasterTemplate is init-bracketed).
        // MasterGridViewTemplate inherits this.
#if NETSTANDARD2_0
        // Not a Control, so (unlike the Rad controls) it can't inherit the no-op ISupportInitialize
        // from Majorsilence.Forms.Control; the netstandard2.0 runtime has no default interface members,
        // so the no-ops are declared here directly.
        void System.ComponentModel.ISupportInitialize.BeginInit () { }
        void System.ComponentModel.ISupportInitialize.EndInit () { }
#endif

        // Not readonly: detached instances (see the protected ctor) attach to a grid later via Attach().
        private RadGridView? _grid;

        // Local backing used only while detached; once attached, the grid's own collections/values are
        // the source of truth (and these become unreachable dead storage, which is fine for a compat shim).
        // Columns has no detached fallback (Columns throws instead, per the compat-layer design) since a
        // standalone DataGridViewColumnCollection needs an owning grid to construct.
        private GridDescriptorCollection<SortDescriptor>? _detachedSort;
        private GridDescriptorCollection<GroupDescriptor>? _detachedGroup;
        private GridDescriptorCollection<FilterDescriptor>? _detachedFilter;
        private GridDescriptorCollection<GridViewSummaryRowItem>? _detachedSummaryBottom;
        private GridDescriptorCollection<GridViewSummaryRowItem>? _detachedSummaryTop;

        internal GridViewTemplate (RadGridView grid) => _grid = grid;

        /// <summary>Initializes a detached template, not yet associated with a <see cref="RadGridView"/>. Used by subclasses constructed standalone (e.g. before being assigned to a grid's designer-generated template).</summary>
        protected GridViewTemplate () { }

        /// <summary>Associates this (previously detached) template with a grid. Subsequent member access forwards to the grid.</summary>
        internal void Attach (RadGridView grid) => _grid = grid;

        // The grid this template belongs to, or null while detached.
        internal RadGridView? Grid => _grid;

        /// <summary>Gets the columns of the grid (Telerik-typed, matching <see cref="RadGridView.Columns"/>). Throws if the template is not yet attached to a <see cref="RadGridView"/>.</summary>
        public GridViewColumnCollection Columns => _grid?.Columns ?? throw new InvalidOperationException ("GridViewTemplate is not attached to a RadGridView");
        /// <summary>Gets or sets the view definition (assigning a <see cref="TableViewDefinition"/> is a no-op).</summary>
        public object? ViewDefinition { get; set; }
        /// <summary>Gets or sets whether a new-row entry is shown.</summary>
        public bool AllowAddNewRow { get; set; } = true;
        /// <summary>Gets or sets whether rows can be deleted.</summary>
        public bool AllowDeleteRow { get; set; } = true;

        // Bottom, where Telerik's default is Top: the compat grid counts the placeholder among its rows by
        // display index (CurrentRow, row indexes, the first row a bound grid makes current), so one above the
        // data would move every one of them. Top is shown when it is asked for.
        private SystemRowPosition add_new_row_position = SystemRowPosition.Bottom;

        /// <summary>Gets or sets where the new-row placeholder is shown: above the rows or below them (the default here; Telerik's is above).</summary>
        public SystemRowPosition AddNewRowPosition {
            get => add_new_row_position;
            set {
                if (add_new_row_position == value)
                    return;

                add_new_row_position = value;

                if (_grid is { } grid) {
                    grid.RebuildView ();
                    grid.Invalidate ();
                }
            }
        }

        private bool allow_row_resize = true;

        /// <summary>Gets or sets whether the user may resize rows by dragging a row header's border. On by default, as Telerik's is.</summary>
        /// <remarks>On an attached template this is the grid's own <see cref="DataGridView.AllowUserToResizeRows"/>, which the row-resize drag consults.</remarks>
        public bool AllowRowResize {
            get => _grid?.AllowUserToResizeRows ?? allow_row_resize;
            set {
                allow_row_resize = value;

                if (_grid is { } grid)
                    grid.AllowUserToResizeRows = value;
            }
        }

        /// <summary>Gets the master template of the hierarchy this template belongs to: the grid's <see cref="RadGridView.MasterTemplate"/>, or this template itself for a detached master.</summary>
        public MasterGridViewTemplate? MasterTemplate => _grid?.MasterTemplate ?? this as MasterGridViewTemplate;
        /// <summary>Gets or sets whether rows can be edited.</summary>
        public bool AllowEditRow { get; set; } = true;
        /// <summary>Gets or sets whether columns can be reordered.</summary>
        public bool AllowColumnReorder { get; set; } = true;
        /// <summary>Gets or sets whether the column chooser is allowed.</summary>
        public bool AllowColumnChooser { get; set; }
        private bool _enableFiltering;
        /// <summary>Gets or sets whether filtering is enabled.</summary>
        public bool EnableFiltering {
            get => _enableFiltering;
            set {
                if (_enableFiltering == value)
                    return;
                _enableFiltering = value;
                _grid?.OnFilteringLayoutChanged ();
            }
        }
        /// <summary>Gets or sets whether sorting is enabled.</summary>
        public bool EnableSorting { get; set; } = true;
        /// <summary>Gets or sets whether grouped data auto-expands.</summary>
        public bool AutoExpandGroups { get; set; } = true;
        private bool _showGroupedColumns;
        /// <summary>Gets or sets whether the columns the grid is grouped by stay shown; off by default, as Telerik's,
        /// which hides a grouped column while keeping its IsVisible true.</summary>
        public bool ShowGroupedColumns {
            get => _showGroupedColumns;
            set {
                if (_showGroupedColumns == value)
                    return;
                _showGroupedColumns = value;
                _grid?.OnGroupedColumnsShownChanged ();
            }
        }
        private bool _multiSelect;
        /// <summary>Gets or sets whether multiple rows can be selected.</summary>
        /// <remarks>On the master template this is the grid's own <see cref="RadGridView.MultiSelect"/>
        /// (W6 mechanisms, #176: designer code sets <c>MasterTemplate.MultiSelect</c>, and the grid never saw it).</remarks>
        public bool MultiSelect {
            get => _multiSelect;
            set {
                _multiSelect = value;
                if (_grid is { } grid && ReferenceEquals (grid.MasterTemplate, this))
                    grid.SetEngineMultiSelect (value);
            }
        }
        /// <summary>Gets or sets whether the user can drag-reorder rows. Stub.</summary>
        public bool AllowRowReorder { get; set; }
        private bool _readOnly;
        /// <summary>Gets or sets whether the grid is read-only.</summary>
        public bool ReadOnly { get => _readOnly; set { _readOnly = value; _grid?.ApplyEditability (); } }
        private GridViewAutoSizeColumnsMode _autoSizeColumnsMode = GridViewAutoSizeColumnsMode.None;
        /// <summary>Gets or sets the auto-size columns mode. <see cref="GridViewAutoSizeColumnsMode.Fill"/> sizes visible columns to fill the viewport.</summary>
        public GridViewAutoSizeColumnsMode AutoSizeColumnsMode {
            get => _autoSizeColumnsMode;
            set { _autoSizeColumnsMode = value; _grid?.ApplyAutoSizeColumns (); }
        }
        private bool _enablePaging;
        /// <summary>Gets or sets whether paging is enabled: the rows shown a page at a time, with the paging panel below them.</summary>
        public bool EnablePaging {
            get => _enablePaging;
            set {
                if (_enablePaging == value)
                    return;
                _enablePaging = value;
                _grid?.OnPagingChanged ();
            }
        }
        private int _pageSize = 20;
        /// <summary>Gets or sets the rows to a page: 20 unless set, as Telerik's.</summary>
        public int PageSize {
            get => _pageSize;
            set {
                value = Math.Max (0, value);
                if (_pageSize == value)
                    return;
                _pageSize = value;
                _grid?.OnPagingChanged ();
            }
        }
        /// <summary>Gets the sort descriptors (the grid's own collection when attached; a standalone one otherwise).</summary>
        public GridDescriptorCollection<SortDescriptor> SortDescriptors => _grid?.SortDescriptors ?? (_detachedSort ??= new ());
        /// <summary>Gets the group descriptors (the grid's own collection when attached; a standalone one otherwise).</summary>
        public GridDescriptorCollection<GroupDescriptor> GroupDescriptors => _grid?.GroupDescriptors ?? (_detachedGroup ??= new ());
        /// <summary>Gets the filter descriptors (the grid's own collection when attached; a standalone one otherwise).</summary>
        public GridDescriptorCollection<FilterDescriptor> FilterDescriptors => _grid?.FilterDescriptors ?? (_detachedFilter ??= new ());
        /// <summary>Gets the summary rows shown below the data (the grid's own collection when attached; a standalone one otherwise).</summary>
        public GridDescriptorCollection<GridViewSummaryRowItem> SummaryRowsBottom => _grid?.SummaryRowsBottom ?? (_detachedSummaryBottom ??= new ());
        /// <summary>Gets the summary rows shown above the data (the grid's own collection when attached; a standalone one otherwise).</summary>
        public GridDescriptorCollection<GridViewSummaryRowItem> SummaryRowsTop => _grid?.SummaryRowsTop ?? (_detachedSummaryTop ??= new ());

        /// <summary>Auto-sizes columns. No-op when detached.</summary>
        public void BestFitColumns () => _grid?.BestFitColumns ();
        /// <summary>Refreshes the grid. No-op when detached.</summary>
        public void Refresh () => _grid?.Invalidate ();
        /// <summary>Expands all groups. No-op when detached.</summary>
        public void ExpandAllGroups () => _grid?.ExpandAllGroups ();
        /// <summary>Collapses all groups. No-op when detached.</summary>
        public void CollapseAllGroups () => _grid?.CollapseAllGroups ();
    }

    /// <summary>
    /// Telerik-compat master (top-level) grid template. Financial subclasses this directly
    /// (<c>VirtualMasterGridViewTemplate : MasterGridViewTemplate</c>), constructing an instance before
    /// it is attached to a <see cref="RadGridView"/> — hence the public parameterless constructor
    /// alongside the internal attached one used by <see cref="RadGridView"/> itself.
    /// </summary>
    public partial class MasterGridViewTemplate : GridViewTemplate
    {
        /// <summary>Synchronization service (stub).</summary>
        public object? SynchronizationService => null;

        /// <summary>Gets the summary rows shown at each group header. Stub list -- the compat grid does not render group summary rows.</summary>
        public List<GridViewSummaryRowItem> SummaryRowGroupHeaders { get; } = new ();

        /// <summary>Gets the template's data view (stub; the compat grid binds DataSource directly).</summary>
        public object? DataView => null;

        /// <summary>Gets or sets whether columns can be dragged to the group panel. Stored for compat.</summary>
        public bool AllowDragToGroup { get; set; } = true;

        /// <summary>Gets or sets paging-before-grouping. Stored for Telerik compat.</summary>
        public bool PagingBeforeGrouping { get; set; }

        /// <summary>Gets or sets virtual-mode data-operation strictness. Stored for Telerik compat.</summary>
        public bool ThrowExceptionOnDataOperationInVirtualMode { get; set; }

        private bool _showHeaderCellButtons;
        /// <summary>Gets or sets whether header cells show filter buttons (Telerik's Excel-like filtering) while
        /// filtering is enabled. Off by default, as Telerik's is: filtering is then the filtering row.</summary>
        public bool ShowHeaderCellButtons {
            get => _showHeaderCellButtons;
            set {
                if (_showHeaderCellButtons == value)
                    return;
                _showHeaderCellButtons = value;
                Grid?.OnFilteringLayoutChanged ();
            }
        }

        private bool _showFilteringRow = true;
        /// <summary>Gets or sets whether the filtering row is shown while filtering is enabled. On by default, as
        /// Telerik's is.</summary>
        public bool ShowFilteringRow {
            get => _showFilteringRow;
            set {
                if (_showFilteringRow == value)
                    return;
                _showFilteringRow = value;
                Grid?.OnFilteringLayoutChanged ();
            }
        }

        private bool _showRowHeaderColumn = true;
        /// <summary>Gets or sets whether the row header column is shown. On by default, as Telerik's is.</summary>
        /// <remarks>The grid's row headers (<see cref="DataGridView.RowHeadersVisible"/>), so either says the same.</remarks>
        public bool ShowRowHeaderColumn {
            get => Grid is { } grid ? ((DataGridView) grid).RowHeadersVisible : _showRowHeaderColumn;
            set {
                _showRowHeaderColumn = value;
                if (Grid is { } grid)
                    ((DataGridView) grid).RowHeadersVisible = value;
            }
        }

        /// <summary>Initializes a new, detached instance. Attach it to a grid via the grid's designer-generated template assignment.</summary>
        public MasterGridViewTemplate () : base () { }

        internal MasterGridViewTemplate (RadGridView grid) : base (grid) { }

        /// <summary>Gets or sets when the horizontal scroll bar shows. AutoHide by default, as Telerik's.</summary>
        /// <remarks>AlwaysHide takes the bar away; AutoHide and AlwaysShow both show it when the columns overflow.</remarks>
        public ScrollState HorizontalScrollState {
            get => horizontal_scroll_state;
            set {
                horizontal_scroll_state = value;
                Grid?.ApplyScrollStates ();
            }
        }

        private ScrollState horizontal_scroll_state = ScrollState.AutoHide;
        /// <summary>Gets or sets whether the user may copy cells out of the grid and paste them in.</summary>
        /// <remarks>Copy is real as of W6 mechanisms (#176): without <see cref="CopyPasteMode.Copy"/>,
        /// Ctrl+C and Ctrl+Insert put nothing on the clipboard. Paste is not implemented -- the grid has
        /// no paste into cells -- so the flag's paste half has nothing to gate.</remarks>
        public CopyPasteMode AllowCopyPaste {
            get => allow_copy_paste;
            set {
                allow_copy_paste = value;
                Grid?.ApplyCopyPaste (value);
            }
        }

        private CopyPasteMode allow_copy_paste = CopyPasteMode.All;
    }

    /// <summary>Telerik-compat view definition. Assignable to <see cref="GridViewTemplate.ViewDefinition"/> as a no-op.</summary>
    public class TableViewDefinition { }

    // ── Column types ──────────────────────────────────────────────────────────

    /// <summary>
    /// Telerik-compat column collection over the underlying <see cref="DataGridViewColumnCollection"/>.
    /// The indexers and enumerator yield <see cref="GridViewDataColumn"/> — safe because
    /// <see cref="RadGridView.CreateColumnInstance"/> makes every grid-created column a
    /// GridViewDataColumn and designer code adds Telerik column types.
    /// </summary>
    public class GridViewColumnCollection : IEnumerable<GridViewDataColumn>
    {
        private readonly DataGridViewColumnCollection _columns;

        internal GridViewColumnCollection (DataGridViewColumnCollection columns) => _columns = columns;

        /// <summary>Gets the number of columns.</summary>
        public int Count => _columns.Count;

        /// <summary>Gets the column at the specified index.</summary>
        public GridViewDataColumn this[int index] => (GridViewDataColumn)_columns[index];

        /// <summary>Gets the column with the specified name (Name or header text), or null.</summary>
        public GridViewDataColumn? this[string name] => (GridViewDataColumn?)_columns[name];

        /// <summary>Returns true if a column with the given name exists.</summary>
        public bool Contains (string name) => _columns.Contains (name);

        /// <summary>Adds the specified column.</summary>
        public void Add (DataGridViewColumn column) => _columns.Add (column);

        /// <summary>Adds a column with the specified header text.</summary>
        public GridViewDataColumn Add (string headerText) => (GridViewDataColumn)_columns.Add (headerText);

        /// <summary>Adds a column with the specified internal name and header text.</summary>
        public GridViewDataColumn Add (string name, string headerText)
            // Telerik's overload returns the column; the core one returns its index, as WinForms' does.
            => (GridViewDataColumn)_columns[_columns.Add (name, headerText)];

        /// <summary>Adds a range of columns.</summary>
        public void AddRange (params DataGridViewColumn[] columns) => _columns.AddRange (columns);

        /// <summary>Removes the specified column.</summary>
        public void Remove (DataGridViewColumn column) => _columns.Remove (column);

        /// <summary>Removes the column with the specified name (Name or header text), if present. Mirrors Telerik's Columns.Remove(string).</summary>
        public void Remove (string name)
        {
            var column = _columns[name];

            if (column is not null)
                _columns.Remove (column);
        }

        /// <summary>Removes the column at the specified index.</summary>
        public void RemoveAt (int index) => _columns.RemoveAt (index);

        /// <summary>Removes all columns.</summary>
        public void Clear () => _columns.Clear ();

        /// <summary>Returns the index of the specified column, or -1.</summary>
        public int IndexOf (DataGridViewColumn column) => _columns.IndexOf (column);

        /// <summary>Inserts the specified column at the given display position.</summary>
        public void Insert (int index, DataGridViewColumn column) => _columns.Insert (index, column);

        /// <summary>Moves a column to a new display position. Mirrors Telerik's Columns.Move.</summary>
        public void Move (int fromIndex, int toIndex) => _columns.Move (fromIndex, toIndex);

        /// <inheritdoc/>
        public IEnumerator<GridViewDataColumn> GetEnumerator ()
        {
            foreach (var column in _columns)
                yield return (GridViewDataColumn)column;
        }

        IEnumerator IEnumerable.GetEnumerator () => GetEnumerator ();
    }

    /// <summary>Base Telerik-compat grid column. Adds the Telerik column member names on top of <see cref="DataGridViewColumn"/>.</summary>
    public class GridViewColumn : DataGridViewColumn
    {
        // Telerik shows an unformatted value as "{0}" does -- a date with its time, even at midnight -- not
        // through the WinForms grid's TypeConverter.
        internal override bool DisplaysThroughTypeConverter => false;

        /// <summary>Initializes a new instance of the <see cref="GridViewColumn"/> class.</summary>
        /// <remarks>Telerik centres a column's header text (HeaderTextAlignment defaults to MiddleCenter);
        /// the WinForms default this inherited put every header at the left.</remarks>
        public GridViewColumn ()
        {
            HeaderAlignment = ContentAlignment.MiddleCenter;
        }

        /// <summary>Gets or sets the sort order shown for this column, using Telerik's <see cref="RadSortOrder"/> (forwards to the base WinForms-typed SortOrder; the enum values align).</summary>
        public new RadSortOrder SortOrder {
            get => (RadSortOrder)(int)base.SortOrder;
            set => base.SortOrder = (SortOrder)(int)value;
        }

        /// <summary>Gets or sets whether this column holds the grid's current cell.</summary>
        /// <remarks>Real as of W6 mechanisms (#176): read from the current cell, and setting it moves the
        /// current cell into this column on the current row.</remarks>
        public bool IsCurrent {
            get => DataGridView?.CurrentCell is { } cell && cell.ColumnIndex == Index;
            set {
                if (!value || DataGridView is not { CurrentCell: { } current } grid || Index < 0)
                    return;

                var row = grid.Rows[current.RowIndex];

                // A row gets its cells lazily; one this column has never touched is padded, as the
                // grid's own commit path pads it.
                while (row.Cells.Count <= Index)
                    row.Cells.Add (new DataGridViewCell ());

                grid.CurrentCell = row.Cells[Index];
            }
        }

        /// <summary>Gets or sets the widest a user may drag the column; zero or less for no limit.</summary>
        /// <remarks>Real as of W6 mechanisms (#176): the grid's column-resize drag stops at it.</remarks>
        public int MaxWidth { get; set; }

        internal override int MaximumResizeWidth => MaxWidth > 0 ? MaxWidth : int.MaxValue;

        /// <summary>Gets or sets whether the grid generated this column from its data source.</summary>
        /// <remarks>A generated column whose field a later data source lacks is removed when that source
        /// is bound; a column the app added stays, empty.</remarks>
        public bool IsAutoGenerated { get; set; }

        // IsVisible now lives on DataGridViewColumn itself (Telerik alias of Visible).
        // FieldName now lives on DataGridViewColumn itself (Telerik alias of DataPropertyName).
        /// <summary>Gets or sets the column name used by data binding (Telerik alias for <see cref="DataGridViewColumn.Name"/>).</summary>
        public string ColumnName {
            get => Name;
            set => Name = value;
        }
        // FormatString now lives on DataGridViewColumn itself.
        /// <summary>Gets or sets the cell text alignment (forwards to the rendered cell alignment).</summary>
        public ContentAlignment TextAlignment {
            get => DefaultCellStyleAlignment;
            set => DefaultCellStyleAlignment = value;
        }
        /// <summary>Gets or sets the header text alignment (forwards to the rendered header alignment).</summary>
        public ContentAlignment HeaderTextAlignment {
            get => HeaderAlignment;
            set => HeaderAlignment = value;
        }
        /// <summary>Gets or sets whether the column appears in the column chooser. Stub.</summary>
        public bool VisibleInColumnChooser { get; set; } = true;
        private PinnedColumnPosition _pinPosition;
        /// <summary>Gets or sets the pinned position. <see cref="PinnedColumnPosition.Left"/> freezes the column to the left; <see cref="PinnedColumnPosition.Right"/> pins it to the right.</summary>
        public PinnedColumnPosition PinPosition {
            get => _pinPosition;
            set {
                _pinPosition = value;
                Frozen = value == PinnedColumnPosition.Left;
                PinnedRight = value == PinnedColumnPosition.Right;
            }
        }
        /// <summary>Gets or sets whether text wraps. Stub.</summary>
        public bool WrapText { get; set; }
        /// <summary>Gets or sets whether reordering is allowed. Stub.</summary>
        public bool AllowReorder { get; set; } = true;
        // AllowFiltering now lives on DataGridViewColumn itself.
        /// <summary>Gets or sets whether this column can be sorted (forwards to the base sortable flag).</summary>
        public bool AllowSort {
            get => Sortable;
            set => Sortable = value;
        }
        /// <summary>Gets or sets whether this column can be grouped. Stub.</summary>
        public bool AllowGroup { get; set; } = true;
        /// <summary>Gets or sets whether this column can be hidden by the user. Stub.</summary>
        public bool AllowHide { get; set; } = true;
        /// <summary>Gets or sets whether the filter expression editor is available for this column. Stub.</summary>
        public bool EnableExpressionEditor { get; set; } = true;
        // DataType now lives on DataGridViewColumn itself (Telerik alias of ValueType).
        /// <summary>Gets the conditional-formatting rules applied to this column's cells.</summary>
        public List<ConditionalFormattingObject> ConditionalFormattingObjectList { get; } = new ();

        /// <summary>Auto-sizes this column to its content. Stub.</summary>
        public void BestFit () { }
        /// <summary>Sets the display ordinal. Stub maps to <see cref="DataGridViewColumn.DisplayIndex"/>.</summary>
        public void SetOrdinal (int ordinal) => DisplayIndex = ordinal;
    }

    /// <summary>Where a grid shows its new-row placeholder. Compat for Telerik's SystemRowPosition.</summary>
    public enum SystemRowPosition
    {
        /// <summary>Above the rows.</summary>
        Top = 0,
        /// <summary>Below the rows.</summary>
        Bottom = 1
    }

    /// <summary>Telerik-compat data column base.</summary>
    public class GridViewDataColumn : GridViewColumn
    {
        private object? null_value;

        /// <summary>Gets or sets what a cell of this column shows when its value is null or <see cref="DBNull"/>.</summary>
        /// <remarks>
        /// As Telerik's (measured on UI.for.WinForms 2026.2.520): null shows an empty cell; a numeric column
        /// shows the value as one of its own numbers, and a value that is not a number throws
        /// <see cref="FormatException"/> when it is set; a date column accepts a date or text but does not
        /// show it, and throws <see cref="FormatException"/> for anything else.
        /// </remarks>
        public object? NullValue {
            get => null_value;
            set {
                if (value is not null) {
                    if (IsDateColumn) {
                        if (value is not string && value is not DateTime)
                            throw new FormatException ("Converter cannot process the value with this parameters.");
                    } else if (NumericType is { } numeric) {
                        try {
                            Convert.ChangeType (value, numeric, System.Globalization.CultureInfo.CurrentCulture);
                        } catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException) {
                            throw new FormatException ("Converter cannot process the value with this parameters.", ex);
                        }
                    }
                }

                null_value = value;
                DataGridView?.Invalidate ();
            }
        }

        private bool IsDateColumn => this is GridViewDateTimeColumn || ValueType == typeof (DateTime) || ValueType == typeof (DateTime?);

        private Type? NumericType {
            get {
                var type = ValueType is { } t ? Nullable.GetUnderlyingType (t) ?? t : null;

                return type is not null && type != typeof (char) && type != typeof (bool) && (type.IsPrimitive || type == typeof (decimal)) ? type : null;
            }
        }

        // The text a null cell of this column shows, or null when the column shows nothing of its own.
        internal string? NullText {
            get {
                if (null_value is null || IsDateColumn)
                    return null;

                var value = NumericType is { } numeric
                    ? Convert.ChangeType (null_value, numeric, System.Globalization.CultureInfo.CurrentCulture)
                    : null_value;

                return value?.ToString () ?? string.Empty;
            }
        }
    }

    /// <summary>Telerik-compat text column.</summary>
    public class GridViewTextBoxColumn : GridViewDataColumn
    {
        /// <summary>Initializes a new instance.</summary>
        public GridViewTextBoxColumn () { }
        /// <summary>Initializes a new instance bound to the specified field.</summary>
        public GridViewTextBoxColumn (string fieldName) { FieldName = fieldName; Name = fieldName; }
        /// <summary>Gets or sets the maximum input length. Stub.</summary>
        public int MaxInputLength { get; set; }
        /// <summary>Gets or sets the maximum text length (Telerik compat alias of MaxInputLength). Stub.</summary>
        public int MaxLength { get => MaxInputLength; set => MaxInputLength = value; }
    }

    /// <summary>Telerik-compat combo-box column.</summary>
    public class GridViewComboBoxColumn : GridViewDataColumn
    {
        /// <summary>Initializes a new instance.</summary>
        public GridViewComboBoxColumn () { }
        /// <summary>Initializes a new instance bound to the specified field.</summary>
        public GridViewComboBoxColumn (string fieldName) { FieldName = fieldName; Name = fieldName; }
        /// <summary>Gets or sets the data source for the drop-down.</summary>
        public object? DataSource { get; set; }
        /// <summary>Gets or sets the display member.</summary>
        public string DisplayMember { get; set; } = string.Empty;
        /// <summary>Gets or sets the value member.</summary>
        public string ValueMember { get; set; } = string.Empty;

        private object? _cachedSource;
        private Dictionary<string, string>? _lookup;

        /// <summary>
        /// Resolves a stored cell value to its display text using <see cref="DataSource"/>,
        /// <see cref="ValueMember"/> and <see cref="DisplayMember"/> (the foreign-key-to-name lookup a
        /// Telerik combo column performs). Returns null if no mapping applies. Result is cached per
        /// DataSource reference.
        /// </summary>
        internal string? LookupDisplay (object? value)
        {
            if (value is null || DataSource is null || string.IsNullOrEmpty (ValueMember) || string.IsNullOrEmpty (DisplayMember))
                return null;

            if (!ReferenceEquals (_cachedSource, DataSource) || _lookup is null) {
                _lookup = BuildLookup ();
                _cachedSource = DataSource;
            }

            return _lookup is not null && _lookup.TryGetValue (value.ToString () ?? string.Empty, out var display) ? display : null;
        }

        /// <summary>
        /// Returns the (underlying value, display text) pairs from the drop-down's DataSource, used to
        /// populate the in-place combo editor.
        /// </summary>
        internal List<(object? Value, string Display)> GetEditorItems ()
        {
            var result = new List<(object?, string)> ();
            var items = AsEnumerable (DataSource);
            if (items is null || string.IsNullOrEmpty (ValueMember) || string.IsNullOrEmpty (DisplayMember))
                return result;

            foreach (var item in items) {
                if (item is null)
                    continue;
                var value = GetMemberValue (item, ValueMember);
                var display = GetMemberValue (item, DisplayMember)?.ToString ();
                if (display is not null)
                    result.Add ((value, display));
            }

            return result;
        }

        private Dictionary<string, string>? BuildLookup ()
        {
            var items = AsEnumerable (DataSource);
            if (items is null)
                return null;

            var map = new Dictionary<string, string> ();

            foreach (var item in items) {
                if (item is null)
                    continue;

                var key = GetMemberValue (item, ValueMember)?.ToString ();
                var display = GetMemberValue (item, DisplayMember)?.ToString ();

                if (key is not null && display is not null)
                    map[key] = display;
            }

            return map;
        }

        // Normalizes the common DataSource shapes (DataTable / DataView / IListSource / IEnumerable) to items.
        private static IEnumerable? AsEnumerable (object? source) => source switch {
            System.Data.DataTable t => t.Rows.Cast<System.Data.DataRow> (),
            System.Data.DataView v => v.Cast<System.Data.DataRowView> (),
            System.ComponentModel.IListSource ls => ls.GetList (),
            IEnumerable e => e,
            _ => null
        };

        // Reads a named member, supporting DataRow/DataRowView columns and CLR properties.
        // The CLR-property path reflects over the bound item's runtime type, which trimming
        // cannot analyze statically; the consumer is responsible for preserving bound types.
        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage ("Trimming", "IL2075",
            Justification = "Data binding reflects over the user-supplied item type, which cannot be statically annotated.")]
        private static object? GetMemberValue (object item, string member)
        {
            try {
                switch (item) {
                    case System.Data.DataRowView drv:
                        return drv.Row.Table.Columns.Contains (member) ? drv[member] : null;
                    case System.Data.DataRow dr:
                        return dr.Table.Columns.Contains (member) ? dr[member] : null;
                    default:
                        return item.GetType ().GetProperty (member)?.GetValue (item);
                }
            } catch {
                return null;
            }
        }
    }

    /// <summary>Telerik-compat image column. Renders its cells as images through the DisplaysAsImage
    /// hook, while still being a <see cref="GridViewDataColumn"/> so it belongs in RadGridView's Columns
    /// collection -- which a DataGridViewImageColumn cannot be.</summary>
    public class GridViewImageColumn : GridViewDataColumn
    {
        /// <summary>Initializes a new instance.</summary>
        public GridViewImageColumn () { }
        /// <summary>Initializes a new instance bound to the specified field.</summary>
        public GridViewImageColumn (string fieldName) { FieldName = fieldName; Name = fieldName; }

        /// <inheritdoc/>
        /// <remarks>
        /// No column-level fallback image: the cells carry their own values, which is the shape a bound
        /// image column takes. Adding a settable Image here would be API nothing reads.
        /// </remarks>
        protected internal override bool DisplaysAsImage => true;
    }

    /// <summary>Telerik-compat check-box column.</summary>
    public class GridViewCheckBoxColumn : GridViewDataColumn
    {
        /// <summary>Initializes a new instance.</summary>
        public GridViewCheckBoxColumn () { }
        /// <summary>Initializes a new instance bound to the specified field.</summary>
        public GridViewCheckBoxColumn (string fieldName) { FieldName = fieldName; Name = fieldName; }

        /// <inheritdoc/>
        protected internal override bool DisplaysAsCheckBox => true;
    }

    /// <summary>Telerik-compat decimal column.</summary>
    public class GridViewDecimalColumn : GridViewDataColumn
    {
        /// <summary>Initializes a new instance.</summary>
        /// <remarks>Right-aligned, as Telerik's decimal column is by default.</remarks>
        public GridViewDecimalColumn () { TextAlignment = ContentAlignment.MiddleRight; }
        /// <summary>Initializes a new instance bound to the specified field.</summary>
        public GridViewDecimalColumn (string fieldName) : this () { FieldName = fieldName; Name = fieldName; }
        /// <summary>Gets or sets the number of decimal places. Stub.</summary>
        public int DecimalPlaces { get; set; } = 2;
        /// <summary>Gets or sets the maximum value. Stub.</summary>
        public decimal Maximum { get; set; } = decimal.MaxValue;
        /// <summary>Gets or sets the minimum value. Stub.</summary>
        public decimal Minimum { get; set; } = decimal.MinValue;
    }

    /// <summary>Telerik-compat date/time column.</summary>
    public class GridViewDateTimeColumn : GridViewDataColumn
    {
        /// <summary>Initializes a new instance.</summary>
        public GridViewDateTimeColumn () { }
        /// <summary>Initializes a new instance bound to the specified field.</summary>
        public GridViewDateTimeColumn (string fieldName) { FieldName = fieldName; Name = fieldName; }
    }

    /// <summary>Telerik-compat command (button) column. Cells format as a <see cref="GridCommandCellElement"/>.</summary>
    public class GridViewCommandColumn : GridViewDataColumn
    {
        /// <summary>Initializes a new instance.</summary>
        public GridViewCommandColumn () { }
        /// <summary>Initializes a new instance bound to the specified field.</summary>
        public GridViewCommandColumn (string fieldName) { FieldName = fieldName; Name = fieldName; }
        /// <summary>Gets or sets whether every button shows <see cref="DefaultText"/> rather than its cell's value.</summary>
        /// <remarks>Real as of W6 mechanisms (#176); see <see cref="DefaultText"/>.</remarks>
        public bool UseDefaultText {
            get => use_default_text;
            set {
                use_default_text = value;
                DataGridView?.Invalidate ();
            }
        }

        private bool use_default_text;

        /// <summary>Gets or sets the caption a button shows when <see cref="UseDefaultText"/> is set, or its cell is empty.</summary>
        /// <remarks>Real as of W6 mechanisms (#176): the column's cells now draw as buttons -- they drew
        /// as plain text before -- captioned with the cell's value, or with this.</remarks>
        public string DefaultText {
            get => default_text;
            set {
                default_text = value ?? string.Empty;
                DataGridView?.Invalidate ();
            }
        }

        private string default_text = string.Empty;

        /// <inheritdoc/>
        protected internal override string? ButtonCaptionFor (string value)
            => use_default_text || string.IsNullOrEmpty (value) ? default_text : value;
        /// <summary>Gets or sets whether overlong button text is trimmed with an ellipsis. Stored stub.</summary>
        public bool AutoEllipsis { get; set; }
        /// <summary>Gets or sets the image shown on the command button. Stub.</summary>
        public Majorsilence.Forms.Drawing.Image? Image { get; set; }
        /// <summary>Gets or sets the alignment of the image on the command button. Stub.</summary>
        public ContentAlignment ImageAlignment { get; set; }
        /// <summary>Gets or sets how the image is drawn on the command button. Stub.</summary>
        public ImageLayout ImageLayout { get; set; }
        /// <summary>Gets or sets the relative position of text and image on the command button. Stub.</summary>
        public TextImageRelation TextImageRelation { get; set; }
    }

    // ── Row / cell wrappers ────────────────────────────────────────────────────

    /// <summary>
    /// Telerik-compat row collection over the underlying <see cref="DataGridViewRowCollection"/>.
    /// The indexer and enumerator yield <see cref="GridViewRowInfo"/> for data rows only (injected
    /// group-header rows are skipped), while Count/Add/Clear/Remove operate on the real grid rows.
    /// </summary>
    public class GridViewRowInfoCollection : IEnumerable<GridViewRowInfo>
    {
        private readonly RadGridView _grid;
        private readonly bool _displayed;
        private readonly DataGridViewRowCollection _rows;

        // Every data row the grid holds (Rows), or those on display (ChildRows).
        internal GridViewRowInfoCollection (RadGridView grid, bool displayed)
        {
            _grid = grid;
            _displayed = displayed;
            _rows = ((DataGridView) grid).Rows;
        }

        // The underlying data rows: the grid's, in the order it holds them, or those on display in display order.
        private IReadOnlyList<DataGridViewRow> DataRows => _displayed ? _grid.DisplayedRows () : _grid.MasterRows;

        /// <summary>Gets the number of data rows.</summary>
        public int Count => DataRows.Count;

        /// <summary>Gets the data row at the specified index as a <see cref="GridViewRowInfo"/>.</summary>
        public GridViewRowInfo this[int index] => new GridViewDataRowInfo (DataRows[index]);

        /// <summary>Adds a row with the specified cell values.</summary>
        public void Add (params object[] values) => _rows.Add (values);

        /// <summary>Adds the specified row.</summary>
        public void Add (DataGridViewRow row) => _rows.Add (row);

        /// <summary>Adds the specified row info's underlying row (pairs with <see cref="NewRow"/>).</summary>
        public void Add (GridViewRowInfo row) => _rows.Add (row.DataRow);

        /// <summary>Creates a detached row suitable for populating and passing to <see cref="Add(GridViewRowInfo)"/>. Mirrors Telerik's Rows.NewRow.</summary>
        public GridViewRowInfo NewRow () => new GridViewDataRowInfo (new DataGridViewRow ());

        /// <summary>Creates a new row, adds it to the grid, and returns it. Mirrors Telerik's Rows.AddNew.</summary>
        public GridViewRowInfo AddNew ()
        {
            var row = new DataGridViewRow ();
            _rows.Add (row);
            return new GridViewDataRowInfo (row);
        }

        /// <summary>Returns the index of the row info's underlying row among the data rows, or -1.</summary>
        public int IndexOf (GridViewRowInfo row)
        {
            if (row is null)
                return -1;

            var rows = DataRows;
            for (var i = 0; i < rows.Count; i++)
                if (ReferenceEquals (rows[i], row.DataRow))
                    return i;

            return -1;
        }

        /// <summary>Removes the specified row.</summary>
        public void Remove (GridViewRowInfo row) => _grid.RemoveMasterRow (row.DataRow);

        /// <summary>Removes the data row at the specified index.</summary>
        public void RemoveAt (int index) => _grid.RemoveMasterRow (DataRows[index]);

        /// <summary>Removes all rows.</summary>
        public void Clear () => _grid.ClearMasterRows ();

        /// <inheritdoc/>
        public IEnumerator<GridViewRowInfo> GetEnumerator ()
        {
            foreach (var row in DataRows)
                yield return new GridViewDataRowInfo (row);
        }

        IEnumerator IEnumerable.GetEnumerator () => GetEnumerator ();
    }

    /// <summary>Telerik-compat row info. Wraps a <see cref="DataGridViewRow"/>.</summary>
    public class GridViewRowInfo
    {
        /// <summary>Gets or sets whether this row holds the grid's current cell.</summary>
        /// <remarks>Real as of W6 mechanisms (#176): read from the current cell, and setting it moves the
        /// current cell into this row, keeping its column.</remarks>
        public bool IsCurrent {
            get => _row.DataGridView?.CurrentCell is { } cell && cell.RowIndex == _row.Index;
            set {
                if (!value || _row.DataGridView is not { } grid || _row.Index < 0)
                    return;

                var column = Math.Max (grid.CurrentCell?.ColumnIndex ?? 0, 0);

                // A row gets its cells lazily; the kept column is padded in if this row lacks it.
                while (_row.Cells.Count <= column)
                    _row.Cells.Add (new DataGridViewCell ());

                grid.CurrentCell = _row.Cells[column];
            }
        }

        /// <summary>Telerik compat: whether the row is pinned to the top/bottom. Stored (compat grid does not pin).</summary>
        public bool IsPinned { get; set; }

        private readonly DataGridViewRow _row;

        internal GridViewRowInfo (DataGridViewRow row) => _row = row;

        /// <summary>Gets the underlying row.</summary>
        public DataGridViewRow DataRow => _row;

        // The height a row was given of its own. A row info is made afresh on every access, so the value is
        // kept beside the underlying row, which is the same object for as long as the row is in the grid.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridViewRow, System.Runtime.CompilerServices.StrongBox<int>> own_heights = new ();

        // The least a row with a height of its own is drawn at (Telerik's GridViewRowInfo.MinHeight default).
        internal const int MinimumOwnHeight = 5;

        // Whether the row has a height of its own, which a new TableElement.RowHeight leaves alone.
        internal static bool HasOwnHeight (DataGridViewRow row) => own_heights.TryGetValue (row, out var height) && height.Value > 0;

        /// <summary>Gets or sets the row's own height; -1 (the default), or zero, draws it at the grid's row height.</summary>
        /// <remarks>As Telerik's (measured on UI.for.WinForms 2026.2.520): the value reads back as set; a
        /// positive height is drawn at no less than 5; a row with one keeps it when the grid's row height
        /// changes, and through sorting. It is laid out a pixel under what it was given, as every row is --
        /// a row given 60 draws 60 tall and the row after it starts 59 lower, the two sharing a border
        /// (probes/wfrowheight). The value this answers is the one that was set, not the laid-out one.</remarks>
        public int Height {
            get => own_heights.TryGetValue (_row, out var height) ? height.Value : -1;
            set {
                own_heights.GetValue (_row, _ => new System.Runtime.CompilerServices.StrongBox<int> ()).Value = value;

                if (value > 0)
                    _row.Height = Math.Max (RadGridView.Pitch (value), MinimumOwnHeight);
                else if (_row.DataGridView is { } grid)
                    _row.Height = grid.RowTemplate.Height;
            }
        }

        /// <summary>Gets the template the row belongs to: the grid's <see cref="RadGridView.MasterTemplate"/>, or null for a row not in a grid.</summary>
        public GridViewTemplate? ViewTemplate => (_row.DataGridView as RadGridView)?.MasterTemplate;
        /// <summary>Gets the cells of the row, accessible by column name or index.</summary>
        public GridViewCellCollection Cells => new GridViewCellCollection (_row);
        /// <summary>Gets the row index.</summary>
        public int Index => _row.Index;
        /// <summary>Gets or sets whether the row is selected.</summary>
        public bool IsSelected {
            get => _row.Selected;
            set => _row.Selected = value;
        }
        /// <summary>Gets or sets whether the row is selected.</summary>
        public bool Selected {
            get => _row.Selected;
            set => _row.Selected = value;
        }
        /// <summary>Gets the bound data item.</summary>
        public object? DataBoundItem => _row.DataBoundItem;
        /// <summary>Gets or sets whether the row is read-only.</summary>
        public bool ReadOnly {
            get => _row.ReadOnly;
            set => _row.ReadOnly = value;
        }
        /// <summary>Gets whether this is the new-row placeholder.</summary>
        public bool IsNewRow => _row.IsNewRow;
        /// <summary>Gets or sets whether the row is visible (forwards to the underlying row).</summary>
        public bool IsVisible {
            get => _row.Visible;
            set => _row.Visible = value;
        }
        /// <summary>Gets or sets the row tag.</summary>
        public object? Tag {
            get => _row.Tag;
            set => _row.Tag = value;
        }

        /// <summary>Gets the parent row (the group-header row when grouped), or null. Stub — the compat grid does not track row parents.</summary>
        public GridViewRowInfo? Parent => null;

        /// <summary>Deletes this row from the grid.</summary>
        public void Delete () => _row.DataGridView?.Rows.Remove (_row);

        /// <summary>
        /// Implicitly wraps a <see cref="DataGridViewRow"/> as a row info. Lets WinForms migration
        /// code assign grid rows to Telerik-typed GridViewRowInfo variables directly.
        /// </summary>
        public static implicit operator GridViewRowInfo (DataGridViewRow row) => new GridViewDataRowInfo (row);
    }

    /// <summary>
    /// Telerik-compat data row info — the concrete type constructed for ordinary (non-group-header) rows,
    /// so Financial's <c>TryCast(row, GridViewDataRowInfo)</c> succeeds.
    /// </summary>
    public class GridViewDataRowInfo : GridViewRowInfo
    {
        internal GridViewDataRowInfo (DataGridViewRow row) : base (row) { }
    }

    /// <summary>
    /// Telerik-compat group-header row info — the concrete type constructed for injected group-header rows.
    /// </summary>
    public class GridViewGroupRowInfo : GridViewRowInfo
    {
        /// <summary>The group descriptor/content this row represents (stub).</summary>
        public object? Group { get; set; }

        internal GridViewGroupRowInfo (DataGridViewRow row) : base (row) { }

        /// <summary>Gets the group header text (e.g. "Field: Value").</summary>
        public string HeaderText => DataRow.Tag is GridGroupRow g ? g.HeaderText : string.Empty;

        /// <summary>Gets the data rows under this group header. Empty stub — the compat grid does not track group children.</summary>
        public System.Collections.Generic.List<GridViewRowInfo> ChildRows { get; } = new ();
    }

    /// <summary>Telerik-compat cell collection over a <see cref="DataGridViewRow"/>.</summary>
    public class GridViewCellCollection
    {
        /// <summary>The number of cells. Mirrors Telerik's collection surface.</summary>
        public int Count => _row.Cells.Count;

        private readonly DataGridViewRow _row;

        internal GridViewCellCollection (DataGridViewRow row) => _row = row;

        /// <summary>Gets the cell for the specified column name.</summary>
        public GridViewCellInfo this[string columnName] {
            get {
                var existing = _row.Cells[columnName];
                if (existing is not null)
                    return new GridViewCellInfo (existing);

                // The cell doesn't exist yet. Pad the row with empty cells up to the column's index so
                // cells stay aligned with columns regardless of the order they're first accessed in.
                var dgv = _row.DataGridView;
                var colIndex = -1;
                if (dgv is not null) {
                    // Every name before any header, as ColumnIndexByName.
                    for (var i = 0; i < dgv.Columns.Count && colIndex < 0; i++) {
                        var col = dgv.Columns[i];
                        if (string.Equals (col.Name, columnName, StringComparison.OrdinalIgnoreCase)
                            || string.Equals (col.DataPropertyName, columnName, StringComparison.OrdinalIgnoreCase))
                            colIndex = i;
                    }

                    for (var i = 0; i < dgv.Columns.Count && colIndex < 0; i++)
                        if (string.Equals (dgv.Columns[i].HeaderText, columnName, StringComparison.OrdinalIgnoreCase))
                            colIndex = i;
                }

                if (colIndex < 0)
                    colIndex = _row.Cells.Count;

                while (_row.Cells.Count <= colIndex)
                    _row.Cells.Add (string.Empty);

                return new GridViewCellInfo (_row.Cells[colIndex]);
            }
        }

        /// <summary>Gets the cell at the specified index.</summary>
        public GridViewCellInfo this[int index] => new GridViewCellInfo (_row.Cells[index]);

        /// <summary>Enumerates the cells.</summary>
        public IEnumerator<GridViewCellInfo> GetEnumerator ()
        {
            foreach (DataGridViewCell cell in _row.Cells)
                yield return new GridViewCellInfo (cell);
        }
    }

    /// <summary>Telerik-compat cell info. Wraps a <see cref="DataGridViewCell"/>.</summary>
    public class GridViewCellInfo
    {
        /// <summary>Whether the cell is selected (the same state as <see cref="Selected"/>).</summary>
        public bool IsSelected {
            get => _cell.Selected;
            set => _cell.Selected = value;
        }

        private readonly DataGridViewCell _cell;

        internal GridViewCellInfo (DataGridViewCell cell) => _cell = cell;

        /// <summary>Gets or sets the cell value.</summary>
        public object? Value {
            get => _cell.Value;
            set => _cell.Value = value;
        }
        /// <summary>Gets the owning column.</summary>
        public DataGridViewColumn? ColumnInfo => _cell.OwningColumn;
        /// <summary>Gets the cell's own style. The same object every time for the same cell; see <see cref="RadCellStyle"/>.</summary>
        public RadCellStyle Style => RadCellStyle.For (_cell);
        /// <summary>Gets or sets whether the cell is read-only.</summary>
        public bool ReadOnly {
            get => _cell.ReadOnly;
            set => _cell.ReadOnly = value;
        }
        /// <summary>Gets or sets whether the cell is selected.</summary>
        public bool Selected {
            get => _cell.Selected;
            set => _cell.Selected = value;
        }
        /// <summary>Telerik compat: whether this is the grid's current cell. Setting it true makes it current.</summary>
        public bool IsCurrent {
            get => _cell.DataGridView is { } grid && ReferenceEquals (grid.CurrentCell, _cell);
            set {
                if (value && _cell.DataGridView is { } grid)
                    grid.CurrentCell = _cell;
            }
        }
        /// <summary>Telerik compat: ends edit mode on the cell. Stub (compat cells are not in edit mode).</summary>
        public bool EndEdit () => true;
    }

    /// <summary>Provides data for the grid's current-cell change. Mirrors Telerik's shape.</summary>
    public class CurrentCellChangedEventArgs : EventArgs
    {
        /// <summary>The previously current cell, when known.</summary>
        public GridViewCellInfo? OldCell { get; set; }

        /// <summary>The newly current cell, when known.</summary>
        public GridViewCellInfo? NewCell { get; set; }
    }
}
