using System.ComponentModel;
using System.Data;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Majorsilence.Forms.Telerik;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // Exercises the interactive RadGridView pipeline (filtering, sorting, grouping, collapse/expand, and
    // layout XML persistence) at the model level — no rendering required, so these run on the headless
    // backend. ChildRows are the data rows on display (group-header rows and collapsed children are
    // excluded), which makes the view transform observable; Rows and RowCount are every row, as Telerik's.
    public class RadGridViewTests
    {
        private static DataTable Depts ()
        {
            var depts = new DataTable ();
            depts.Columns.Add ("DeptId", typeof (int));
            depts.Columns.Add ("DeptName", typeof (string));
            depts.Rows.Add (1, "Engineering");
            depts.Rows.Add (2, "Design");
            depts.Rows.Add (3, "Support");
            return depts;
        }

        private static RadGridView MakeGrid ()
        {
            var grid = new RadGridView ();
            grid.Columns.Add (new GridViewTextBoxColumn ("Name") { HeaderText = "Name", Width = 150 });
            grid.Columns.Add (new GridViewComboBoxColumn ("Dept") {
                HeaderText = "Department", Width = 150,
                DataSource = Depts (), ValueMember = "DeptId", DisplayMember = "DeptName"
            });
            grid.Columns.Add (new GridViewDecimalColumn ("Salary") { HeaderText = "Salary", Width = 120, FormatString = "C0" });
            return grid;
        }

        private static void AddRow (RadGridView grid, string name, int dept, decimal salary)
        {
            grid.Rows.Add ();
            var row = grid.Rows[grid.RowCount - 1];
            row.Cells["Name"].Value = name;
            row.Cells["Dept"].Value = dept;
            row.Cells["Salary"].Value = salary;
        }

        private static RadGridView Populated ()
        {
            var grid = MakeGrid ();
            AddRow (grid, "Alice", 1, 85000m);
            AddRow (grid, "Bob", 2, 48000m);
            AddRow (grid, "Carol", 1, 64000m);
            AddRow (grid, "Dave", 3, 105000m);
            AddRow (grid, "Eve", 2, 42500m);
            return grid;
        }

        private static string Name (RadGridView grid, int i) => grid.ChildRows[i].Cells["Name"].Value?.ToString () ?? "";

        // Binding a RadGridView auto-generates its columns. They must be Telerik-shaped: Columns is
        // typed as GridViewDataColumn, so a base WinForms column makes the indexer and the enumerator
        // throw InvalidCastException the moment app code formats the grid after binding.
        [Fact]
        public void The_grid_below_its_last_row_is_not_the_WinForms_workspace ()
        {
            // Telerik's grid is white below its rows. The WinForms grid underneath defaults to ControlDark.
            Assert.True (new RadGridView ().BackgroundColor.IsEmpty);
        }

        [Fact]
        public void BoundColumns_AreTelerikShaped ()
        {
            var table = new DataTable ();
            table.Columns.Add ("Code", typeof (string));
            table.Columns.Add ("Active", typeof (bool));
            table.Columns.Add ("Amount", typeof (decimal));
            table.Columns.Add ("Posted", typeof (System.DateTime));
            table.Rows.Add ("A1", true, 10.5m, System.DateTime.Today);

            using var grid = new RadGridView { AutoGenerateColumns = true, DataSource = table };

            Assert.Equal (4, grid.Columns.Count);

            // The indexer, by name and by position, and the enumerator: each one used to throw.
            Assert.NotNull (grid.Columns["Code"]);
            Assert.NotNull (grid.Columns[0]);
            // Assert.All enumerates, which is the GetEnumerator path that used to throw.
            Assert.All (grid.Columns, c => Assert.IsAssignableFrom<GridViewDataColumn> (c));

            // Per-type shapes, so a bool still renders as a checkbox and a date still formats as one.
            Assert.IsType<GridViewCheckBoxColumn> (grid.Columns["Active"]);
            Assert.IsType<GridViewDecimalColumn> (grid.Columns["Amount"]);
            Assert.IsType<GridViewDateTimeColumn> (grid.Columns["Posted"]);
        }

        // An image member used to be the one type that stayed a base WinForms column, because the
        // renderer selected the image path on the concrete DataGridViewImageColumn type -- which cannot
        // also be a GridViewDataColumn. The renderer now routes on a column-level hook instead.
        [Fact]
        public void Bound_image_columns_are_Telerik_shaped_too ()
        {
            var table = new DataTable ();
            table.Columns.Add ("Code", typeof (string));
            table.Columns.Add ("Photo", typeof (byte[]));
            table.Rows.Add ("A1", new byte[] { 1, 2, 3 });

            using var grid = new RadGridView { AutoGenerateColumns = true, DataSource = table };

            Assert.Equal (2, grid.Columns.Count);
            Assert.All (grid.Columns, c => Assert.IsAssignableFrom<GridViewDataColumn> (c));
            Assert.IsType<GridViewImageColumn> (grid.Columns["Photo"]);
        }

        [Fact]
        public void DataRows_Unaffected_WithoutTransform ()
        {
            using var grid = Populated ();
            Assert.Equal (5, grid.ChildRows.Count);
            Assert.Equal ("Alice", Name (grid, 0));
            Assert.Equal ("Eve", Name (grid, 4));
        }

        [Fact]
        public void Filter_DistinctValues_RestrictsRows ()
        {
            using var grid = Populated ();

            grid.FilterDescriptors.Add (new FilterDescriptor {
                PropertyName = "Name",
                SelectedValues = new System.Collections.Generic.HashSet<string> (System.StringComparer.CurrentCultureIgnoreCase) { "Alice", "Bob" }
            });

            Assert.Equal (2, grid.ChildRows.Count);

            grid.FilterDescriptors.Clear ();
            Assert.Equal (5, grid.ChildRows.Count);
        }

        [Fact]
        public void Filter_NumericCondition_HandlesCurrencyFormat ()
        {
            using var grid = Populated ();

            // Salary renders as "$85,000" (C0) but the < 60000 condition must still compare numerically.
            grid.FilterDescriptors.Add (new FilterDescriptor ("Salary", FilterOperator.IsLessThan, 60000));

            Assert.Equal (2, grid.ChildRows.Count); // Bob 48000, Eve 42500
            foreach (var row in grid.ChildRows)
                Assert.True ((decimal)row.Cells["Salary"].Value! < 60000);
        }

        [Fact]
        public void Sort_Ascending_And_Descending ()
        {
            using var grid = Populated ();

            grid.SortDescriptors.Add (new SortDescriptor ("Salary", ListSortDirection.Ascending));
            Assert.Equal ("Eve", Name (grid, 0));   // 42500
            Assert.Equal ("Dave", Name (grid, 4));  // 105000

            grid.SortDescriptors.Clear ();
            grid.SortDescriptors.Add (new SortDescriptor ("Salary", ListSortDirection.Descending));
            Assert.Equal ("Dave", Name (grid, 0));
            Assert.Equal ("Eve", Name (grid, 4));
        }

        [Fact]
        public void Group_KeepsDataRowCount_AndIsContiguous ()
        {
            using var grid = Populated ();
            grid.EnableGrouping = true;
            grid.GroupByColumn ("Dept");

            // All five data rows are still displayed (groups expanded by default).
            Assert.Equal (5, grid.ChildRows.Count);

            // Groups ordered ascending by department NAME: Design(2), Engineering(1), Support(3).
            // So the first rows belong to Design (dept 2).
            Assert.Equal (2, (int)grid.ChildRows[0].Cells["Dept"].Value!);
            Assert.Equal (2, (int)grid.ChildRows[1].Cells["Dept"].Value!);
            Assert.Equal (1, (int)grid.ChildRows[2].Cells["Dept"].Value!);
        }

        // ---- W6.1 / #176: CurrentRowChanging, the bypassed unsaved-changes guard ----

        // RadGridView.Rows is shadowed and yields Telerik GridViewCellInfo, so moving the current
        // cell goes through the base grid's own collection.
        [Fact]
        public void Moving_the_current_row_raises_CurrentRowChanging ()
        {
            using var grid = Populated ();
            grid.CurrentCell = ((DataGridView)grid).Rows[0].Cells[0];

            CurrentRowChangingEventArgs? seen = null;
            grid.CurrentRowChanging += (_, e) => seen = e;

            grid.CurrentCell = ((DataGridView)grid).Rows[2].Cells[0];

            Assert.NotNull (seen);
            Assert.Equal ("Alice", seen!.OldRow?.Cells["Name"].Value?.ToString ());
            Assert.Equal ("Carol", seen.NewRow?.Cells["Name"].Value?.ToString ());
        }

        [Fact]
        public void A_handler_can_keep_the_current_row ()
        {
            // The unsaved-changes guard: "you have unsaved edits, stay on this row?" The handler never
            // ran, so the veto never happened and the move always went through.
            using var grid = Populated ();
            grid.CurrentCell = ((DataGridView)grid).Rows[0].Cells[0];
            grid.CurrentRowChanging += (_, e) => e.Cancel = true;

            grid.CurrentCell = ((DataGridView)grid).Rows[2].Cells[0];

            Assert.Equal (0, grid.CurrentCell?.RowIndex);
        }

        [Fact]
        public void Moving_within_the_same_row_does_not_raise_it ()
        {
            // It is a ROW change event. Raising it on a column move would fire the unsaved-changes
            // prompt every time the user tabbed sideways.
            using var grid = Populated ();
            grid.CurrentCell = ((DataGridView)grid).Rows[0].Cells[0];
            var raised = 0;
            grid.CurrentRowChanging += (_, _) => raised++;

            grid.CurrentCell = ((DataGridView)grid).Rows[0].Cells[1];

            Assert.Equal (0, raised);
            Assert.Equal (1, grid.CurrentCell?.ColumnIndex);
        }

        [Fact]
        public void The_row_still_moves_with_no_handler ()
        {
            // GUARD, not proof: a seam defaulting to false would freeze the current row entirely,
            // which is far worse than the bug being fixed.
            using var grid = Populated ();
            grid.CurrentCell = ((DataGridView)grid).Rows[0].Cells[0];

            grid.CurrentCell = ((DataGridView)grid).Rows[2].Cells[0];

            Assert.Equal (2, grid.CurrentCell?.RowIndex);
        }

        [Fact]
        public void A_veto_leaves_CurrentRowChanged_unraised ()
        {
            // The pair has to agree: announcing a completed change that was vetoed is the failure the
            // ordering of this seam exists to avoid.
            using var grid = Populated ();
            grid.CurrentCell = ((DataGridView)grid).Rows[0].Cells[0];
            grid.CurrentRowChanging += (_, e) => e.Cancel = true;
            var changed = 0;
            grid.CurrentRowChanged += (_, _) => changed++;

            grid.CurrentCell = ((DataGridView)grid).Rows[2].Cells[0];

            Assert.Equal (0, changed);
        }

        // ---- W6.1 / #176: the enable-flags, stored and read by nothing ----

        [Fact]
        public void CustomFiltering_decides_a_rows_visibility ()
        {
            // EnableCustomFiltering advertised an extension point whose event never fired, so setting
            // it meant "no filtering beyond the descriptors" and rows the app meant to hide stayed on
            // screen.
            using var grid = Populated ();
            grid.EnableCustomFiltering = true;
            grid.CustomFiltering += (_, e) => {
                var row = (GridViewRowInfo)e.Row!;

                if (row.Cells["Name"].Value?.ToString () == "Bob") {
                    e.Visible = false;
                    e.Handled = true;
                }
            };

            grid.RebuildView ();

            Assert.Equal (4, grid.ChildRows.Count);
            Assert.DoesNotContain ("Bob", Enumerable.Range (0, grid.ChildRows.Count).Select (i => Name (grid, i)));
        }

        [Fact]
        public void CustomFiltering_is_not_consulted_when_the_flag_is_off ()
        {
            // The flag has to gate it, or an application that wired a handler defensively loses rows it
            // never asked to lose.
            using var grid = Populated ();
            var raised = 0;
            grid.CustomFiltering += (_, _) => raised++;

            grid.RebuildView ();

            Assert.Equal (0, raised);
            Assert.Equal (5, grid.ChildRows.Count);
        }

        [Fact]
        public void An_unhandled_CustomFiltering_leaves_the_descriptors_answer_alone ()
        {
            // GUARD, not proof: a handler that inspects without deciding must not hide everything.
            using var grid = Populated ();
            grid.EnableCustomFiltering = true;
            grid.CustomFiltering += (_, _) => { };

            grid.RebuildView ();

            Assert.Equal (5, grid.ChildRows.Count);
        }

        [Fact]
        public void SortChanging_can_veto_a_header_click_sort ()
        {
            // The sharpest of the six: the app sorts server-side and intercepts the click, and the grid
            // silently sorted the page client-side instead. A wrong answer, not a missing callback.
            using var grid = Populated ();
            grid.EnableCustomSorting = true;
            grid.SortChanging += (_, e) => e.Cancel = true;

            grid.ToggleSort (grid.Columns["Salary"]!.Index);

            Assert.Empty (grid.SortDescriptors);
            Assert.Equal ("Alice", Name (grid, 0));
        }

        [Fact]
        public void SortChanging_says_which_column_and_which_direction ()
        {
            // Cancel alone makes the extension point useless -- a handler cannot sort server-side
            // without knowing what it was asked to sort.
            using var grid = Populated ();
            grid.EnableCustomSorting = true;
            SortChangingEventArgs? seen = null;
            grid.SortChanging += (_, e) => seen = e;

            grid.ToggleSort (grid.Columns["Salary"]!.Index);

            Assert.NotNull (seen);
            Assert.Equal ("Salary", seen!.PropertyName);
            Assert.Null (seen.OldDirection);
            Assert.Equal (ListSortDirection.Ascending, seen.NewDirection);
        }

        [Fact]
        public void SortChanging_is_raised_without_EnableCustomSorting ()
        {
            // Measured on Telerik UI.for.WinForms 2026.2.520: SortChanging fires for SortDescriptors.Add,
            // SortDescriptors.Clear and a column's SortOrder alike, with EnableCustomSorting false or true.
            // This used to pin the opposite -- an assumption, not a measurement.
            using var grid = Populated ();
            var raised = 0;
            grid.SortChanging += (_, _) => raised++;

            grid.ToggleSort (grid.Columns["Salary"]!.Index);

            Assert.Equal (1, raised);
            Assert.Single (grid.SortDescriptors);
        }

        [Fact]
        public void AllowColumnResize_forwards_to_the_engine ()
        {
            using var grid = Populated ();

            grid.AllowColumnResize = false;

            Assert.False (grid.AllowUserToResizeColumns);

            grid.AllowUserToResizeColumns = true;

            Assert.True (grid.AllowColumnResize);
        }

        [Fact]
        public void AllowAutoSizeColumns_forwards_to_the_mode_that_already_worked ()
        {
            // Not merely inert: redundant with AutoSizeColumnsMode, which already does this, so the two
            // could disagree.
            using var grid = Populated ();

            grid.AllowAutoSizeColumns = true;

            Assert.Equal (GridViewAutoSizeColumnsMode.Fill, grid.AutoSizeColumnsMode);

            grid.AutoSizeColumnsMode = GridViewAutoSizeColumnsMode.None;

            Assert.False (grid.AllowAutoSizeColumns);
        }

        // ---- W6.1 / #176: RadGridView.Groups, which returned Array.Empty while grouping worked ----

        [Fact]
        public void Groups_is_empty_when_nothing_is_grouped ()
        {
            using var grid = Populated ();

            Assert.Empty (grid.Groups);
        }

        [Fact]
        public void Groups_projects_the_groups_the_grid_is_showing ()
        {
            // The whole finding: the grid groups, and the object model exposing the groups was empty,
            // so a consumer counting or labelling them silently saw nothing.
            using var grid = Populated ();
            grid.EnableGrouping = true;
            grid.GroupByColumn ("Dept");

            var groups = grid.Groups.ToList ();

            // Three departments in the fixture: 1 (Alice, Carol), 2 (Bob, Eve), 3 (Dave).
            Assert.Equal (3, groups.Count);
            Assert.Equal (5, groups.Sum (g => g.ItemCount));
            Assert.All (groups, g => Assert.Equal (0, g.Level));
        }

        [Fact]
        public void A_group_carries_its_own_rows ()
        {
            using var grid = Populated ();
            grid.EnableGrouping = true;
            grid.GroupByColumn ("Dept");

            // Department 3 has exactly one member, Dave -- a group whose contents are checkable
            // without depending on the ordering of the others.
            var single = grid.Groups.Single (g => g.ItemCount == 1);

            Assert.Equal ("Dave", single[0].Cells["Name"].Value?.ToString ());
        }

        [Fact]
        public void Groups_nest_when_there_is_more_than_one_descriptor ()
        {
            // The grid has always grouped to any depth; DataGroup was flat, so multi-level grouping
            // could not be described at all even once the projection existed.
            using var grid = Populated ();
            grid.EnableGrouping = true;
            grid.GroupByColumn ("Dept");
            grid.GroupByColumn ("Name");

            var top = grid.Groups.ToList ();

            Assert.Equal (3, top.Count);
            Assert.All (top, g => Assert.NotEmpty (g.Groups));
            Assert.All (top, g => Assert.All (g.Groups, inner => Assert.Equal (1, inner.Level)));

            // Every leaf row appears once, at the bottom of the tree.
            Assert.Equal (5, top.Sum (g => g.Groups.Sum (inner => inner.ItemCount)));
        }

        [Fact]
        public void Collapsing_through_the_object_model_collapses_the_grid ()
        {
            // IsExpanded used to be a bool on a detached object: Collapse() flipped it and the grid
            // carried on showing every row.
            using var grid = Populated ();
            grid.EnableGrouping = true;
            grid.GroupByColumn ("Dept");

            Assert.Equal (5, grid.ChildRows.Count);

            var single = grid.Groups.Single (g => g.ItemCount == 1);
            single.Collapse ();

            Assert.Equal (4, grid.ChildRows.Count);
            Assert.False (grid.Groups.Single (g => Equals (g.Key, single.Key)).IsExpanded);
        }

        [Fact]
        public void The_object_model_reports_a_collapse_made_on_the_grid ()
        {
            // The other direction: collapsing through the grid has to show up here, or the two are
            // separate states that agree only by luck.
            using var grid = Populated ();
            grid.EnableGrouping = true;
            grid.GroupByColumn ("Dept");

            grid.CollapseAllGroups ();

            Assert.All (grid.Groups, g => Assert.False (g.IsExpanded));

            grid.ExpandAllGroups ();

            Assert.All (grid.Groups, g => Assert.True (g.IsExpanded));
        }

        [Fact]
        public void CollapseAll_HidesChildren_ExpandAll_Restores ()
        {
            using var grid = Populated ();
            grid.EnableGrouping = true;
            grid.GroupByColumn ("Dept");

            grid.CollapseAllGroups ();
            Assert.Equal (0, grid.ChildRows.Count); // only (hidden) group headers remain

            grid.ExpandAllGroups ();
            Assert.Equal (5, grid.ChildRows.Count);
        }

        [Fact]
        public void Group_Then_Ungroup_Restores ()
        {
            using var grid = Populated ();
            grid.EnableGrouping = true;
            grid.GroupByColumn ("Dept");
            grid.ClearGrouping ();

            Assert.Equal (5, grid.ChildRows.Count);
            Assert.Empty (grid.GroupDescriptors);
            Assert.Equal ("Alice", Name (grid, 0)); // original order restored
        }

        [Fact]
        public void Layout_RoundTrips_Descriptors_And_ColumnWidths ()
        {
            using var source = Populated ();
            source.SortDescriptors.Add (new SortDescriptor ("Salary", ListSortDirection.Descending));
            source.GroupByColumn ("Dept");
            source.FilterDescriptors.Add (new FilterDescriptor ("Salary", FilterOperator.IsLessThan, 60000));
            source.Columns["Name"]!.Width = 222;

            var xml = source.SaveLayoutToString ();

            using var target = MakeGrid ();
            AddRow (target, "Alice", 1, 85000m);
            AddRow (target, "Bob", 2, 48000m);
            target.LoadLayoutFromString (xml);

            Assert.Single (target.SortDescriptors);
            Assert.Equal ("Salary", target.SortDescriptors[0].PropertyName);
            Assert.Equal (ListSortDirection.Descending, target.SortDescriptors[0].Direction);

            Assert.Single (target.GroupDescriptors);
            Assert.Equal ("Dept", target.GroupDescriptors[0].PropertyName);

            Assert.Single (target.FilterDescriptors);
            Assert.True (target.FilterDescriptors[0].IsActive);

            Assert.Equal (222, target.Columns["Name"]!.Width);
        }

        [Fact]
        public void Layout_RestoresColumnOrder ()
        {
            using var grid = MakeGrid ();
            // Craft a layout that reorders the columns to Salary, Name, Dept.
            var xml =
                "<RadGridView><Columns>" +
                "<Column Name=\"Salary\" Width=\"120\" Index=\"0\" IsVisible=\"true\" SortOrder=\"None\" />" +
                "<Column Name=\"Name\" Width=\"150\" Index=\"1\" IsVisible=\"true\" SortOrder=\"None\" />" +
                "<Column Name=\"Dept\" Width=\"150\" Index=\"2\" IsVisible=\"true\" SortOrder=\"None\" />" +
                "</Columns></RadGridView>";

            grid.LoadLayoutFromString (xml);

            Assert.Equal ("Salary", grid.Columns[0].Name);
            Assert.Equal ("Name", grid.Columns[1].Name);
            Assert.Equal ("Dept", grid.Columns[2].Name);
        }

        [Fact]
        public void A_layout_saved_by_Telerik_orders_sizes_and_captions_the_columns ()
        {
            // Telerik's own layout XML, as an app that ran on Telerik has stored it: one element per column in
            // display order, with only the properties that differ from their defaults. It was ignored, so a
            // bound check-box column the layout puts first stayed last, out of view, and no saved width applied.
            var table = new DataTable ();
            table.Columns.Add ("receiptnum", typeof (string));
            table.Columns.Add ("clerk", typeof (string));
            table.Columns.Add ("Deposit", typeof (bool));
            table.Rows.Add ("2020477249", "RO", true);

            using var grid = new RadGridView { DataSource = table };
            var deposit_width = grid.Columns["Deposit"]!.Width;

            grid.LoadLayoutFromString (
                "<RadGridView Cursor=\"Default\"><MasterTemplate AllowAddNewRow=\"False\"><Columns>" +
                "<Telerik.WinControls.UI.GridViewCheckBoxColumn FieldName=\"Deposit\" Name=\"Deposit\" IsVisible=\"True\" HeaderText=\"Include\" />" +
                "<Telerik.WinControls.UI.GridViewTextBoxColumn Width=\"91\" FieldName=\"receiptnum\" Name=\"receiptnum\" IsVisible=\"True\" ReadOnly=\"True\" HeaderText=\"Receipt\" />" +
                "<Telerik.WinControls.UI.GridViewTextBoxColumn FieldName=\"clerk\" Name=\"clerk\" IsVisible=\"False\" HeaderText=\"clerk\" />" +
                "</Columns></MasterTemplate></RadGridView>");

            Assert.Equal (new[] { "Deposit", "receiptnum", "clerk" }, grid.Columns.Select (c => c.Name).ToArray ());
            Assert.Equal ("Include", grid.Columns["Deposit"]!.HeaderText);
            Assert.Equal (deposit_width, grid.Columns["Deposit"]!.Width);
            Assert.Equal (91, grid.Columns["receiptnum"]!.Width);
            Assert.True (grid.Columns["receiptnum"]!.ReadOnly);
            Assert.Equal ("Receipt", grid.Columns["receiptnum"]!.HeaderText);
            Assert.False (grid.Columns["clerk"]!.IsVisible);
        }

        [Fact]
        public void An_unformatted_date_shows_its_time_as_Telerik_shows_it ()
        {
            // Telerik formats a value as "{0}" does, so a midnight date keeps its time; the WinForms grid's
            // TypeConverter drops it, which is what a bound date column showed here.
            var table = new DataTable ();
            table.Columns.Add ("date", typeof (DateTime));
            var midnight = new DateTime (2020, 12, 7);
            table.Rows.Add (midnight);

            using var grid = new RadGridView { DataSource = table };

            Assert.Equal (midnight.ToString (), ((DataGridView) grid).Rows[0].Cells["date"]!.FormattedValue);
        }

        [Fact]
        public void A_decimal_column_is_right_aligned_by_default ()
        {
            // As Telerik's GridViewDecimalColumn is: a stored layout that never mentions TextAlignment still
            // shows amounts at the right of the cell.
            Assert.Equal (ContentAlignment.MiddleRight, new GridViewDecimalColumn ("Amount").TextAlignment);

            var table = new DataTable ();
            table.Columns.Add ("amount", typeof (decimal));
            using var grid = new RadGridView { DataSource = table };
            Assert.Equal (ContentAlignment.MiddleRight, grid.Columns["amount"]!.TextAlignment);
        }

        [Fact]
        public void ShowGroupPanel_TogglesContentOffset ()
        {
            // Shown by default, as Telerik's is.
            using var grid = Populated ();
            Assert.True (grid.GroupPanelBandHeight > 0);

            grid.ShowGroupPanel = false;
            Assert.Equal (0, grid.GroupPanelBandHeight);
        }

        private static GridSummaryRow SummaryRow (RadGridView grid)
        {
            var dgv = (DataGridView)grid;
            return (GridSummaryRow)dgv.Rows.First (RadGridView.IsSummaryRow).Tag!;
        }

        [Fact]
        public void SummaryRow_ComputesAggregates_OverData ()
        {
            using var grid = Populated ();
            grid.SummaryRowsBottom.Add (new GridViewSummaryRowItem (
                new GridViewSummaryItem ("Name", GridAggregateFunction.Count),
                new GridViewSummaryItem ("Salary", GridAggregateFunction.Sum)));

            var tag = SummaryRow (grid);
            Assert.Equal ("5", tag.Values[0]);          // Count of 5 rows
            Assert.Equal ("344500", tag.Values[2]);     // 85000+48000+64000+105000+42500

            // Summary rows do not count as data rows.
            Assert.Equal (5, grid.ChildRows.Count);
        }

        [Fact]
        public void SummaryRow_RespectsActiveFilter ()
        {
            using var grid = Populated ();
            grid.FilterDescriptors.Add (new FilterDescriptor ("Salary", FilterOperator.IsLessThan, 60000));
            grid.SummaryRowsBottom.Add (new GridViewSummaryRowItem (
                new GridViewSummaryItem ("Name", GridAggregateFunction.Count),
                new GridViewSummaryItem ("Salary", GridAggregateFunction.Sum)));

            var tag = SummaryRow (grid);
            Assert.Equal ("2", tag.Values[0]);          // Bob + Eve
            Assert.Equal ("90500", tag.Values[2]);      // 48000 + 42500
        }

        [Fact]
        public void SummaryItem_FormatString_Applied ()
        {
            using var grid = Populated ();
            grid.SummaryRowsTop.Add (new GridViewSummaryRowItem (
                new GridViewSummaryItem ("Salary", GridAggregateFunction.Average, "Avg: {0:N0}")));

            var tag = SummaryRow (grid);
            Assert.Equal ("Avg: 68,900", tag.Values[2]); // (344500/5)
        }

        [Fact]
        public void ExportToXlsx_ProducesReadableWorkbook ()
        {
            using var grid = Populated ();
            grid.SortDescriptors.Add (new SortDescriptor ("Salary", ListSortDirection.Ascending));

            var bytes = grid.ExportToXlsxBytes ("Employees");
            using var ms = new MemoryStream (bytes);
            using var zip = new ZipArchive (ms, ZipArchiveMode.Read);

            Assert.NotNull (zip.GetEntry ("[Content_Types].xml"));
            Assert.NotNull (zip.GetEntry ("xl/_rels/workbook.xml.rels"));

            var sheet = zip.GetEntry ("xl/worksheets/sheet1.xml");
            Assert.NotNull (sheet);
            using (var reader = new StreamReader (sheet!.Open ())) {
                var xml = reader.ReadToEnd ();
                Assert.Contains ("<t xml:space=\"preserve\">Name</t>", xml);  // header cell
                Assert.Contains ("Eve", xml);                                  // a data value (lowest salary, first)
            }

            using (var wb = new StreamReader (zip.GetEntry ("xl/workbook.xml")!.Open ()))
                Assert.Contains ("Employees", wb.ReadToEnd ());                 // sheet name
        }

        [Fact]
        public void Xlsx_ColumnName_Encoding ()
        {
            Assert.Equal ("A", RadGridXlsxExport.ColumnName (0));
            Assert.Equal ("Z", RadGridXlsxExport.ColumnName (25));
            Assert.Equal ("AA", RadGridXlsxExport.ColumnName (26));
            Assert.Equal ("AB", RadGridXlsxExport.ColumnName (27));
        }

        [Fact]
        public void Clipboard_CopiesSelectedRowsAsTsv ()
        {
            using var grid = Populated ();
            grid.Rows[0].Selected = true;   // Alice
            grid.Rows[2].Selected = true;   // Carol

            var lines = grid.BuildClipboardText ().Replace ("\r\n", "\n").Split ('\n');
            Assert.Equal ("Name\tDepartment\tSalary", lines[0]);   // auto headers (default mode)
            Assert.Equal (3, lines.Length);                         // header + 2 selected
            Assert.StartsWith ("Alice\t", lines[1]);
            Assert.StartsWith ("Carol\t", lines[2]);

            // Without headers.
            grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
            var noHeader = grid.BuildClipboardText ().Replace ("\r\n", "\n").Split ('\n');
            Assert.Equal (2, noHeader.Length);
            Assert.StartsWith ("Alice\t", noHeader[0]);

            // Disabled.
            grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
            Assert.Equal (string.Empty, grid.BuildClipboardText ());
        }

        [Fact]
        public void DateColumn_TryGetCellDate_FromDateTimeOrText ()
        {
            var dt = new System.DateTime (2026, 6, 21);

            Assert.True (RadGridView.TryGetCellDate (dt, out var a));
            Assert.Equal (dt, a);

            Assert.True (RadGridView.TryGetCellDate ("2026-06-21", out var b));
            Assert.Equal (dt, b.Date);

            Assert.False (RadGridView.TryGetCellDate ("not a date", out _));
            Assert.False (RadGridView.TryGetCellDate (null, out _));
        }

        [Fact]
        public void ComboColumn_EditorItems_AndValueRoundTrip ()
        {
            using var grid = Populated ();
            var combo = (GridViewComboBoxColumn)grid.Columns["Dept"]!;

            var items = combo.GetEditorItems ();
            Assert.Equal (3, items.Count);                                   // Engineering, Design, Support
            Assert.Contains (items, p => p.Display == "Engineering");

            // Picking "Support" stores the underlying value (DeptId 3) the editor would write back.
            var support = items.First (p => p.Display == "Support");
            grid.Rows[0].Cells["Dept"].Value = support.Value;
            Assert.Equal ("3", grid.Rows[0].Cells["Dept"].Value?.ToString ());
        }

        [Fact]
        public void ExportToCsv_EscapesAndRespectsView ()
        {
            using var grid = Populated ();
            grid.Rows[0].Cells["Name"].Value = "Alice, J.";   // embedded comma forces quoting
            grid.SortDescriptors.Add (new SortDescriptor ("Salary", ListSortDirection.Ascending));

            var csv = grid.ExportToCsv ();
            var lines = csv.Replace ("\r\n", "\n").Split ('\n');

            Assert.Equal ("Name,Department,Salary", lines[0]);   // headers from HeaderText
            Assert.Equal (6, lines.Length);                       // header + 5 data rows (no structural rows)
            Assert.StartsWith ("Eve,", lines[1]);                 // lowest salary first (sorted view)
            Assert.Contains ("\"Alice, J.\"", csv);               // comma field is quoted
            Assert.Contains ("Design", csv);                      // combo column exports the display name
        }

        [Fact]
        public void Search_FiltersAcrossColumns ()
        {
            using var grid = Populated ();

            grid.Search ("ali");                 // matches "Alice" in the Name column
            Assert.Equal (1, grid.ChildRows.Count);
            Assert.Equal ("Alice", Name (grid, 0));

            grid.Search ("Engineering");         // matches the Dept combo display (dept 1 → Alice, Carol)
            Assert.Equal (2, grid.ChildRows.Count);

            grid.SearchText = string.Empty;      // cleared → all rows
            Assert.Equal (5, grid.ChildRows.Count);
        }

        [Fact]
        public void GroupFooters_AggregatePerGroup ()
        {
            using var grid = Populated ();
            grid.EnableGrouping = true;
            grid.GroupByColumn ("Dept");
            grid.GroupSummaryItems.Add (new GridViewSummaryItem ("Salary", GridAggregateFunction.Sum));

            var dgv = (DataGridView)grid;
            var salaryCol = grid.ColumnIndexByName ("Salary");

            // One footer per leaf group, in group order (Design, Engineering, Support).
            var footers = dgv.Rows
                .Where (RadGridView.IsSummaryRow)
                .Select (r => ((GridSummaryRow)r.Tag!).Values[salaryCol])
                .ToList ();

            Assert.Equal (new[] { "90500", "149000", "105000" }, footers);
            // Design: Bob 48000 + Eve 42500; Engineering: Alice 85000 + Carol 64000; Support: Dave 105000.
        }

        [Fact]
        public void Column_AllowGroup_False_BlocksGrouping ()
        {
            using var grid = Populated ();
            grid.EnableGrouping = true;
            ((GridViewColumn)grid.Columns["Dept"]!).AllowGroup = false;

            grid.GroupByColumn ("Dept");
            Assert.Empty (grid.GroupDescriptors);
        }

        [Fact]
        public void Column_AllowFiltering_Honored ()
        {
            using var grid = Populated ();
            var col = (GridViewColumn)grid.Columns["Name"]!;

            Assert.True (RadGridView.ColumnAllowsFiltering (col));
            col.AllowFiltering = false;
            Assert.False (RadGridView.ColumnAllowsFiltering (col));
        }

        [Fact]
        public void AlternatingRowColor_DefaultsOff_AndToggles ()
        {
            using var grid = Populated ();
            Assert.False (grid.EnableAlternatingRowColor);
            Assert.False (((DataGridView)grid).AlternatingRowColorsEnabled);

            grid.EnableAlternatingRowColor = true;
            Assert.True (((DataGridView)grid).AlternatingRowColorsEnabled);
        }

        [Fact]
        public void ConditionalFormatting_Cell_ColorsMatchingCell ()
        {
            using var grid = Populated ();
            var salary = (GridViewColumn)grid.Columns["Salary"]!;
            salary.ConditionalFormattingObjectList.Add (
                new ConditionalFormattingObject ("big", ConditionTypes.Greater, "100000") { CellBackColor = System.Drawing.Color.Red });

            var dgv = (DataGridView)grid;
            var col = grid.ColumnIndexByName ("Salary");

            var dave = dgv.Rows[3];     // 105000 → matches
            grid.RaiseRowFormatting (dave, 3);
            grid.RaiseCellFormatting (dave, 3, col);
            Assert.Equal (new SkiaSharp.SKColor (255, 0, 0), dave.Cells[col].Style.BackgroundPaintColor?.ToSKColor ());

            var bob = dgv.Rows[1];      // 48000 → no match
            grid.RaiseRowFormatting (bob, 1);
            grid.RaiseCellFormatting (bob, 1, col);
            Assert.Null (bob.Cells[col].Style.BackgroundColor);
        }

        [Fact]
        public void ConditionalFormatting_ApplyToRow_ColorsWholeRow ()
        {
            using var grid = Populated ();
            var salary = (GridViewColumn)grid.Columns["Salary"]!;
            salary.ConditionalFormattingObjectList.Add (
                new ConditionalFormattingObject ("hl", ConditionTypes.Greater, "100000", "", applyToRow: true) {
                    RowBackColor = System.Drawing.Color.Yellow
                });

            var dgv = (DataGridView)grid;
            var dave = dgv.Rows[3];
            grid.RaiseRowFormatting (dave, 3);

            var yellow = new SkiaSharp.SKColor (255, 255, 0);
            foreach (DataGridViewCell cell in dave.Cells)
                Assert.Equal (yellow, cell.Style.BackgroundPaintColor?.ToSKColor ());
        }

        [Fact]
        public void AutoSizeColumns_Fill_FillsViewportWidth ()
        {
            using var grid = Populated ();
            grid.Width = 600;
            grid.Height = 300;
            grid.MasterTemplate.AutoSizeColumnsMode = GridViewAutoSizeColumnsMode.Fill;

            var availableDevice = grid.GetContentArea ().Width - (grid.RowHeadersVisible ? grid.ScaledRowHeadersWidth : 0);
            var available = grid.DeviceToLogicalUnits (availableDevice);
            Assert.True (available > 0);

            var sum = grid.Columns.Where (c => c.Visible).Sum (c => c.Width);
            Assert.Equal (available, sum);
        }

        [Fact]
        public void MultiColumnSort_SortsByPrimaryThenSecondary ()
        {
            using var grid = Populated ();
            // Primary: Department (ascending by name → Design before Engineering).
            grid.SortDescriptors.Add (new SortDescriptor ("Dept", ListSortDirection.Ascending));
            // Secondary: Salary descending within each department.
            grid.SortDescriptors.Add (new SortDescriptor ("Salary", ListSortDirection.Descending));

            Assert.Equal ("Bob", Name (grid, 0));    // Design, 48000
            Assert.Equal ("Eve", Name (grid, 1));    // Design, 42500
            Assert.Equal ("Alice", Name (grid, 2));  // Engineering, 85000
            Assert.Equal ("Carol", Name (grid, 3));  // Engineering, 64000
            Assert.Equal ("Dave", Name (grid, 4));   // Support, 105000
        }

        [Fact]
        public void DecimalColumn_ClampsAndRounds ()
        {
            var col = new GridViewDecimalColumn ("X") { Minimum = 0m, Maximum = 100m, DecimalPlaces = 1 };

            Assert.Equal (100m, RadGridView.ClampDecimal (col, 150m));  // above max
            Assert.Equal (0m, RadGridView.ClampDecimal (col, -5m));     // below min
            Assert.Equal (12.3m, RadGridView.ClampDecimal (col, 12.34m));
            Assert.Equal (12.4m, RadGridView.ClampDecimal (col, 12.35m)); // round away from zero
        }

        [Fact]
        public void ShowColumnChooser_WithoutWindow_DoesNotThrow ()
        {
            using var grid = Populated ();
            grid.AllowColumnChooser = true;
            grid.ShowColumnChooser (); // no parent window → safe no-op
        }

        [Fact]
        public void FrozenColumns_WidthAndLayout ()
        {
            using var grid = MakeGrid (); // Name(150), Dept(150), Salary(120)
            grid.Width = 600;
            grid.Height = 300;

            grid.Columns["Name"]!.Frozen = true;
            Assert.Equal (grid.LogicalToDeviceUnits (150), grid.FrozenColumnsWidth);

            // The non-frozen column starts immediately after the frozen band.
            Assert.Equal (grid.GetColumnDeviceLeft (0) + grid.FrozenColumnsWidth, grid.GetColumnDeviceLeft (1));

            // PinPosition.Left is the Telerik way to freeze a column.
            var pinned = (GridViewColumn)grid.Columns["Dept"]!;
            pinned.PinPosition = PinnedColumnPosition.Left;
            Assert.True (pinned.Frozen);

            // Two frozen columns sum their widths.
            Assert.Equal (grid.LogicalToDeviceUnits (300), grid.FrozenColumnsWidth);
            Assert.Equal (grid.GetColumnDeviceLeft (0) + grid.FrozenColumnsWidth, grid.GetColumnDeviceLeft (2));
        }

        [Fact]
        public void Editability_FlagsGateBaseReadOnly ()
        {
            using var grid = Populated ();
            Assert.True (grid.CanEditCells);

            grid.AllowEditRow = false;
            Assert.True (((DataGridView)grid).ReadOnly);
            Assert.False (grid.CanEditCells);

            grid.AllowEditRow = true;
            Assert.False (((DataGridView)grid).ReadOnly);

            grid.MasterTemplate.ReadOnly = true;
            Assert.True (((DataGridView)grid).ReadOnly);
            Assert.False (grid.CanEditCells);
        }

        [Fact]
        public void AutoExpandGroups_False_StartsCollapsed ()
        {
            using var grid = Populated ();
            grid.EnableGrouping = true;
            grid.MasterTemplate.AutoExpandGroups = false;
            grid.GroupByColumn ("Dept");

            Assert.Equal (0, grid.ChildRows.Count);   // every group starts collapsed
            grid.ExpandAllGroups ();
            Assert.Equal (5, grid.ChildRows.Count);
        }

        [Fact]
        public void Xlsx_ExportsNumericCellsAsNumbers ()
        {
            using var grid = Populated ();
            var bytes = grid.ExportToXlsxBytes ();
            using var ms = new MemoryStream (bytes);
            using var zip = new ZipArchive (ms, ZipArchiveMode.Read);
            using var reader = new StreamReader (zip.GetEntry ("xl/worksheets/sheet1.xml")!.Open ());
            var xml = reader.ReadToEnd ();

            Assert.Contains ("<v>85000</v>", xml);                          // Salary as a real number
            Assert.Contains ("<t xml:space=\"preserve\">Alice</t>", xml);   // text stays inline string
        }

        [Fact]
        public void AddNewRow_PlaceholderAndAppend ()
        {
            using var grid = Populated ();
            var dgv = (DataGridView)grid;

            Assert.True (grid.ShowNewRow);                                  // on by default (Telerik)
            Assert.Contains (dgv.Rows, r => r.Tag is GridNewRow);

            var before = grid.ChildRows.Count;
            grid.AddNewRow ();
            Assert.Equal (before + 1, grid.ChildRows.Count);

            grid.AllowAddNewRow = false;
            Assert.DoesNotContain (dgv.Rows, r => r.Tag is GridNewRow);
        }

        [Fact]
        public void Paging_SlicesRows ()
        {
            using var grid = Populated ();   // 5 data rows
            grid.PageSize = 2;
            grid.EnablePaging = true;

            Assert.Equal (3, grid.PageCount);   // ceil(5/2)
            Assert.Equal (2, grid.ChildRows.Count);    // page 0

            grid.NextPage ();
            Assert.Equal (2, grid.ChildRows.Count);    // page 1

            grid.GoToPage (2);
            Assert.Equal (1, grid.ChildRows.Count);    // last page
        }

        [Fact]
        public void Filter_TwoConditions_AndOr ()
        {
            var between = new FilterDescriptor ("Salary", FilterOperator.IsGreaterThan, 40000) {
                SecondOperator = FilterOperator.IsLessThan, SecondValue = 60000, CombineWithOr = false
            };
            Assert.True (between.Matches ("48000"));
            Assert.False (between.Matches ("85000"));

            var either = new FilterDescriptor ("Salary", FilterOperator.IsLessThan, 45000) {
                SecondOperator = FilterOperator.IsGreaterThan, SecondValue = 80000, CombineWithOr = true
            };
            Assert.True (either.Matches ("42500"));
            Assert.True (either.Matches ("85000"));
            Assert.False (either.Matches ("64000"));
        }

        [Fact]
        public void ChildViewExpanding_CanCancel ()
        {
            using var grid = Populated ();
            grid.ChildViewProvider = _ => new GridChildView ("X");
            grid.ChildViewExpanding += (_, ev) => ev.Cancel = true;

            var alice = ((DataGridView)grid).Rows[0];
            grid.ExpandRow (alice);
            Assert.False (grid.IsRowExpanded (alice));
        }

        [Fact]
        public void MasterDetail_ExpandInjectsDetailRow ()
        {
            using var grid = Populated ();
            grid.Width = 800;
            grid.Height = 400;
            grid.ChildViewProvider = _ => {
                var view = new GridChildView ("Project", "Hours");
                view.AddRow ("Apollo", "40");
                view.AddRow ("Zephyr", "12");
                return view;
            };

            var dgv = (DataGridView)grid;
            var alice = dgv.Rows[0];

            grid.ExpandRow (alice);
            Assert.True (grid.IsRowExpanded (alice));
            Assert.Same (alice, dgv.Rows[0]);
            Assert.IsType<GridDetailRow> (dgv.Rows[1].Tag);             // detail row follows its master
            Assert.Single (dgv.Rows, r => r.Tag is GridDetailRow);
            Assert.Equal (5, grid.ChildRows.Count);                            // detail isn't a data row

            // Render with an expanded detail + expander glyphs must not throw.
            var info = new SkiaSharp.SKImageInfo (800, 400);
            using (var bmp = new SkiaSharp.SKBitmap (info))
            using (var canvas = new SkiaSharp.SKCanvas (bmp))
                Majorsilence.Forms.Renderers.RenderManager.Render (grid, new PaintEventArgs (Majorsilence.Forms.Drawing.Rendering.RenderSurfaceInfo.FromSkia (info), new Majorsilence.Forms.Drawing.Rendering.RenderCanvas (canvas), 1.0));

            grid.CollapseRow (alice);
            Assert.False (grid.IsRowExpanded (alice));
            Assert.DoesNotContain (dgv.Rows, r => r.Tag is GridDetailRow);
            Assert.Equal (5, grid.ChildRows.Count);
        }

        [Fact]
        public void FilterRow_ReservesBand_AndReportsText ()
        {
            using var grid = Populated ();
            var baseOffset = grid.RowsTopOffset;

            grid.ShowFilterRow = true;
            Assert.True (grid.FilterRowBandHeight > 0);
            Assert.Equal (baseOffset + grid.FilterRowBandHeight, grid.RowsTopOffset);

            // A Contains filter (what the filter row creates) surfaces as the column's filter-cell text.
            grid.FilterDescriptors.Add (new FilterDescriptor ("Name", FilterOperator.Contains, "ali"));
            Assert.Equal ("ali", grid.CurrentColumnFilterText (grid.ColumnIndexByName ("Name")));
            Assert.Equal (string.Empty, grid.CurrentColumnFilterText (grid.ColumnIndexByName ("Salary")));
            Assert.Equal (1, grid.ChildRows.Count); // live filter applied → only Alice
        }

        [Fact]
        public void RightPinnedColumns_LayoutAndPinState ()
        {
            using var grid = MakeGrid (); // Name(150), Dept(150), Salary(120)
            grid.Width = 600;
            grid.Height = 300;

            var salary = (GridViewColumn)grid.Columns["Salary"]!;
            salary.PinPosition = PinnedColumnPosition.Right;
            Assert.True (salary.PinnedRight);
            Assert.False (salary.Frozen);
            Assert.Equal (grid.LogicalToDeviceUnits (120), grid.RightPinnedColumnsWidth);

            // A right-pinned column sits against the right edge of the content area.
            var content = grid.GetContentArea ();
            Assert.Equal (content.Right - grid.RightPinnedColumnsWidth, grid.GetColumnDeviceLeft (2));

            // Switching pin position is mutually exclusive.
            salary.PinPosition = PinnedColumnPosition.Left;
            Assert.True (salary.Frozen);
            Assert.False (salary.PinnedRight);
            salary.PinPosition = PinnedColumnPosition.None;
            Assert.False (salary.Frozen);
            Assert.False (salary.PinnedRight);
            Assert.Equal (0, grid.RightPinnedColumnsWidth);
        }

        [Fact]
        public void RowValidating_IsRaisedByTheRowCommitCycle_AndCanCancel ()
        {
            using var grid = Populated ();
            var dgv = (DataGridView)grid;
            dgv.SelectedRowIndex = 0;

            var seen = new List<string?> ();
            var cancel = false;

            grid.RowValidating += (o, e) => {
                seen.Add (e.Row?.Cells["Name"].Value?.ToString ());
                e.Cancel = cancel;
            };

            dgv.SelectedRowIndex = 1;
            Assert.Equal (["Alice"], seen);
            Assert.Equal (1, dgv.SelectedRowIndex);

            // A cancelling handler keeps the row current, as in Telerik.
            cancel = true;
            dgv.SelectedRowIndex = 2;
            Assert.Equal (["Alice", "Bob"], seen);
            Assert.Equal (1, dgv.SelectedRowIndex);
        }

        [Fact]
        public void Renders_WithGroupPanel_Filter_And_Groups_WithoutThrowing ()
        {
            using var grid = Populated ();
            grid.Width = 800;
            grid.Height = 400;
            grid.ShowGroupPanel = true;
            grid.ShowFilterRow = true;
            grid.EnableFiltering = true;
            grid.MasterTemplate.ShowHeaderCellButtons = true;   // the header funnels (Excel-like filtering)
            grid.EnableGrouping = true;
            grid.GroupByColumn ("Dept");
            grid.SortDescriptors.Add (new SortDescriptor ("Salary", ListSortDirection.Descending));
            grid.FilterDescriptors.Add (new FilterDescriptor ("Salary", FilterOperator.IsGreaterThan, 40000));
            grid.SummaryRowsBottom.Add (new GridViewSummaryRowItem (
                new GridViewSummaryItem ("Salary", GridAggregateFunction.Sum, "C0")));
            ((GridViewColumn)grid.Columns["Name"]!).WrapText = true; // exercise the wrap path
            grid.Columns["Name"]!.Frozen = true;                    // exercise the frozen-column render path
            ((GridViewColumn)grid.Columns["Salary"]!).PinPosition = PinnedColumnPosition.Right; // right-pin render path

            var info = new SkiaSharp.SKImageInfo (800, 400);
            using var bitmap = new SkiaSharp.SKBitmap (info);
            using var canvas = new SkiaSharp.SKCanvas (bitmap);
            var e = new PaintEventArgs (Majorsilence.Forms.Drawing.Rendering.RenderSurfaceInfo.FromSkia (info), new Majorsilence.Forms.Drawing.Rendering.RenderCanvas (canvas), 1.0);

            // Expanded render populates the renderer's hit-test rects (pills + filter glyphs).
            Majorsilence.Forms.Renderers.RenderManager.Render (grid, e);
            Assert.NotEmpty (grid.GroupPillLayouts);
            Assert.NotEmpty (grid.FilterGlyphRects);

            // Collapsed groups must also render cleanly.
            grid.CollapseAllGroups ();
            Majorsilence.Forms.Renderers.RenderManager.Render (grid, e);
        }
    }
}
