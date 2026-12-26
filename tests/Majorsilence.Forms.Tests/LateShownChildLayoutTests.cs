using System.Linq;
using Xunit;

namespace Majorsilence.Forms.Tests;

// A page built on its own and then dropped into a window that is already showing, as the gallery does it.
public class LateShownChildLayoutTests
{
    private static T ShowLate<T> (T control) where T : Control
    {
        var form = new Form ();
        form.Show ();

        var page = new Panel ();
        page.Controls.Add (control);
        page.Dock = DockStyle.Fill;
        form.Controls.Add (page);

        return control;
    }

    [Fact]
    public void ComboBoxTextAreaSitsInsideItsBorder ()
    {
        var combo = ShowLate (new ComboBox { Left = 10, Top = 35 });

        Assert.Equal (combo.EditAreaLogicalBounds, combo.EditRegion.Bounds);
        Assert.True (combo.EditRegion.Left > 0 && combo.EditRegion.Top > 0);
    }

    [Fact]
    public void NumericUpDownButtonsSitAtItsEdge ()
    {
        var spin = ShowLate (new NumericUpDown { Left = 10, Top = 35, Width = 120 });
        var buttons = spin.Controls.GetAllControls ().Single (c => c.GetType ().Name.Contains ("Button"));

        Assert.Equal (spin.Width, buttons.Right);
    }
}
