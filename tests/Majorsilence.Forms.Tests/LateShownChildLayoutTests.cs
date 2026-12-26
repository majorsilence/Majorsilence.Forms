using System;
using System.Linq;
using Xunit;

namespace Majorsilence.Forms.Tests;

// A page built on its own and then dropped into a window that is already showing, as the gallery does it.
public class LateShownChildLayoutTests
{
    // Closed afterwards: a form left open is one the next test finds in Application.OpenForms.
    private static void ShowLate<T> (T control, Action<T> check) where T : Control
    {
        using var form = new Form ();
        form.Show ();

        try {
            var page = new Panel ();
            page.Controls.Add (control);
            page.Dock = DockStyle.Fill;
            form.Controls.Add (page);

            check (control);
        } finally {
            form.Close ();
        }
    }

    [Fact]
    public void ComboBoxTextAreaSitsInsideItsBorder ()
        => ShowLate (new ComboBox { Left = 10, Top = 35 }, combo => {
            Assert.Equal (combo.EditAreaLogicalBounds, combo.EditRegion.Bounds);
            Assert.True (combo.EditRegion.Left > 0 && combo.EditRegion.Top > 0);
        });

    [Fact]
    public void ASquashedComboBoxHasNoNegativeTextArea ()
        => ShowLate (new ComboBox { Left = 10, Top = 35, Height = 1 }, combo => {
            Assert.True (combo.EditAreaLogicalBounds.Height >= 0);
        });

    [Fact]
    public void NumericUpDownButtonsSitAtItsEdge ()
        => ShowLate (new NumericUpDown { Left = 10, Top = 35, Width = 120 }, spin => {
            var buttons = spin.Controls.GetAllControls ().Single (c => c.GetType ().Name.Contains ("Button"));

            Assert.Equal (spin.Width, buttons.Right);
        });
}
