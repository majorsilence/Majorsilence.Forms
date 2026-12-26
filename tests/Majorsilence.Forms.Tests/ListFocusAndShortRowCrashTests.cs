using System.Drawing;
using Xunit;

namespace Majorsilence.Forms.Tests;

public class ListFocusAndShortRowCrashTests
{
    [Fact]
    public void DownInAListWithNothingSelectedSelectsTheFirstItem ()
    {
        var list = new ListBox ();
        list.Items.Add ("Apple");
        list.Items.Add ("Banana");
        list.Items.Add ("Carrot");

        list.RaiseKeyDown (new KeyEventArgs (Keys.Down));

        Assert.Equal (0, list.SelectedIndex);
    }

    [Fact]
    public void DownInAnEmptyListSelectsNothing ()
    {
        var list = new ListBox ();

        list.RaiseKeyDown (new KeyEventArgs (Keys.Down));

        Assert.Equal (-1, list.SelectedIndex);
    }

    [Theory]
    [InlineData (Keys.Down | Keys.Shift)]
    [InlineData (Keys.ShiftKey | Keys.Shift)]
    public void ShiftInAnEmptyMultiSelectListSelectsNothing (Keys keys)
    {
        var list = new ListBox { SelectionMode = SelectionMode.MultiExtended };

        list.RaiseKeyDown (new KeyEventArgs (keys));

        Assert.Equal (-1, list.SelectedIndex);
    }

    [Fact]
    public void ShiftByItselfSelectsNothing ()
    {
        var list = new ListBox { SelectionMode = SelectionMode.MultiExtended };
        list.Items.Add ("Apple");

        list.RaiseKeyDown (new KeyEventArgs (Keys.ShiftKey | Keys.Shift));

        Assert.Equal (-1, list.SelectedIndex);
    }

    [Fact]
    public void InsertingAboveTheFocusedItemKeepsItFocused ()
    {
        var list = new ListBox ();
        list.Items.Add ("Banana");
        list.Items.Insert (0, "Apple");

        Assert.Equal (1, list.Items.FocusedIndex);
    }

    [Fact]
    public void ToolTipOverACellTheRowDoesNotHaveUsesTheColumns ()
    {
        var grid = new DataGridView { Size = new Size (400, 200) };
        grid.Columns.Add ("a", "A");
        grid.Columns.Add ("b", "B");
        grid.Columns[1].ToolTipText = "Column B";
        grid.Rows.Add ("x");
        Assert.Single (grid.Rows[0].Cells);

        var cell = grid.GetCellDisplayRectangle (1, 0, false);
        var at = new Point (cell.Left + cell.Width / 2, cell.Top + cell.Height / 2);

        Assert.Equal ("Column B", grid.GetToolTipText (at));
    }
}
