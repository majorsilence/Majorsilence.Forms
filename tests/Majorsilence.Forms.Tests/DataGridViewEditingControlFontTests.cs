using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Renderers;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // #847. The text box a cell is edited in drew its text in the default 8.25pt font whatever font the cell itself
    // was drawn in: a grid given a 16pt font showed 21px values and an 11px editor.
    //
    // Upstream's editing control takes the cell style's Font, and upstream's cell style always has one: an unset
    // DefaultCellStyle.Font is the grid's Font. Here an unset style font stays unset -- the renderer falls back to
    // the grid's ambient or theme font as it paints -- so the editor was handed nothing and assigned itself the
    // application's default font.
    [Collection ("Headless")]
    public class DataGridViewEditingControlFontTests
    {
        private static (Form form, DataGridView grid) Grid (Action<DataGridView> style, DataGridViewColumn? column = null)
        {
            HeadlessRenderer.Use ();

            var form = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size (600, 200) };
            var grid = new DataGridView { Location = new Point (0, 0), Size = new Size (600, 200), AllowUserToAddRows = false };

            if (column is null)
                grid.Columns.Add ("Amount", "Amount");
            else
                grid.Columns.Add (column);

            style (grid);
            form.Controls.Add (grid);
            form.Show ();
            grid.Rows.Add ("1.18");
            grid.CurrentCell = grid.Rows[0].Cells[0];
            HeadlessRenderer.CapturePng (form);

            return (form, grid);
        }

        // The font the renderer draws the cell's text in.
        private static (string Family, int Size) Painted (DataGridView grid)
        {
            var (face, size) = grid.CellFont (DataGridViewRenderer.WithInherited (grid.Rows[0].Cells[0]));
            return (face.FamilyName, size);
        }

        private static (string Family, int Size) Editing (DataGridView grid)
        {
            Assert.True (grid.BeginEdit (true));
            var editor = Assert.IsAssignableFrom<Control> (grid.EditingControl);
            return (editor.GetEffectiveFont ().FamilyName, editor.GetEffectiveFontSize ());
        }

        private static int Pixels (float points) => (int) Math.Round (points * 96 / 72);

        [Fact]
        public void A_grid_given_a_font_edits_in_it ()
        {
            var (form, grid) = Grid (g => g.Font = new Majorsilence.Forms.Drawing.Font ("Arial", 16f));

            try {
                // The cell is drawn in the grid's font, so that is the size to match.
                Assert.Equal (Pixels (16f), Painted (grid).Size);
                Assert.Equal (Painted (grid), Editing (grid));
            } finally {
                form.Dispose ();
            }
        }

        [Fact]
        public void A_default_cell_style_font_reaches_the_editor ()
        {
            var (form, grid) = Grid (g => g.DefaultCellStyle = new DataGridViewCellStyle { Font = new Majorsilence.Forms.Drawing.Font ("Arial", 16f) });

            try {
                Assert.Equal (Pixels (16f), Painted (grid).Size);
                Assert.Equal (Painted (grid), Editing (grid));
            } finally {
                form.Dispose ();
            }
        }

        [Fact]
        public void A_default_cell_style_font_size_reaches_the_editor ()
        {
            var (form, grid) = Grid (g => g.DefaultCellStyle.FontSize = 22);

            try {
                Assert.Equal (22, Painted (grid).Size);
                Assert.Equal (Painted (grid), Editing (grid));
            } finally {
                form.Dispose ();
            }
        }

        // Nothing chose a font: the cells draw the theme's item font, which is not the size a bare text box draws.
        [Fact]
        public void A_grid_given_no_font_edits_in_the_font_its_cells_are_drawn_in ()
        {
            var (form, grid) = Grid (g => { });

            try {
                Assert.Equal (Theme.ItemFontSize, Painted (grid).Size);
                Assert.Equal (Painted (grid), Editing (grid));
            } finally {
                form.Dispose ();
            }
        }

        // A font set further down the cascade already reached the editor; it still does, and still wins over the grid's.
        [Fact]
        public void A_column_style_font_wins_over_the_grid_font ()
        {
            var (form, grid) = Grid (g => {
                g.Font = new Majorsilence.Forms.Drawing.Font ("Arial", 16f);
                g.Columns[0].DefaultCellStyle.Font = new Majorsilence.Forms.Drawing.Font ("Arial", 24f);
            });

            try {
                Assert.Equal (Pixels (24f), Painted (grid).Size);
                Assert.Equal (Painted (grid), Editing (grid));
            } finally {
                form.Dispose ();
            }
        }

        [Fact]
        public void A_combo_box_cell_edits_in_the_cell_font_too ()
        {
            var column = new DataGridViewComboBoxColumn { Name = "Amount", HeaderText = "Amount" };
            column.Items.Add ("1.18");
            column.Items.Add ("2.36");

            var (form, grid) = Grid (g => g.Font = new Majorsilence.Forms.Drawing.Font ("Arial", 16f), column);

            try {
                Assert.Equal (Pixels (16f), Painted (grid).Size);
                Assert.Equal (Painted (grid), Editing (grid));
            } finally {
                form.Dispose ();
            }
        }

        // The cell's font is where the editor starts, not where it has to stay: EditingControlShowing is upstream's
        // place to restyle the editor, and it runs after the font is applied.
        [Fact]
        public void A_font_an_EditingControlShowing_handler_sets_is_kept ()
        {
            var (form, grid) = Grid (g => g.Font = new Majorsilence.Forms.Drawing.Font ("Arial", 16f));

            try {
                grid.EditingControlShowing += (o, e) => e.Control!.Font = new Majorsilence.Forms.Drawing.Font ("Arial", 30f);

                Assert.Equal (Pixels (30f), Editing (grid).Size);
            } finally {
                form.Dispose ();
            }
        }
    }
}
