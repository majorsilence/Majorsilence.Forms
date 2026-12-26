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

    [Fact]
    public void InsertingAboveTheFocusedItemKeepsItFocused ()
    {
        var list = new ListBox ();
        list.Items.Add ("Banana");
        list.Items.Insert (0, "Apple");

        Assert.Equal (1, list.Items.FocusedIndex);
    }

    [Fact]
    public void ToolTipOverACellTheRowDoesNotHaveYetUsesTheColumns ()
    {
        var grid = new DataGridView { Size = new Size (400, 200) };
        grid.Columns.Add ("a", "A");
        grid.Rows.Add ("x");
        grid.Columns.Add ("b", "B");
        grid.Columns[1].ToolTipText = "Column B";

        var cell = grid.GetCellDisplayRectangle (1, 0, false);
        var at = new Point (cell.Left + cell.Width / 2, cell.Top + cell.Height / 2);

        Assert.Equal ("Column B", grid.GetToolTipText (at));
    }
}
