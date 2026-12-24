using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Telerik;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // #846. A new grid's DefaultCellStyle read as nothing at all: BackColor and ForeColor Empty, the selection colours
    // Empty, Alignment and WrapMode NotSet. Upstream's never does -- its getter fills in whatever was not assigned --
    // so code that paints with DefaultCellStyle.BackColor, or puts a cell back to it, got a transparent colour here.
    //
    // The unset values still stay out of the style cascade: a cell with no colour of its own has to keep showing the
    // row behind it (hover, alternating rows, a theme's fill), which a colour handed down the cascade would paint over.
    [Collection ("Headless")]
    public class DataGridViewDefaultCellStyleTests
    {
        private static (Form form, DataGridView grid) Grid (Action<DataGridView>? setup = null)
        {
            HeadlessRenderer.Use ();

            var form = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size (400, 200) };
            var grid = new DataGridView { Location = new Point (0, 0), Size = new Size (400, 200), AllowUserToAddRows = false };
            grid.Columns.Add ("Name", "Name");
            grid.Columns[0].Width = 200;
            setup?.Invoke (grid);
            form.Controls.Add (grid);
            form.Show ();
            grid.Rows.Add ("one");
            grid.Rows.Add ("two");
            grid.ClearSelection ();

            return (form, grid);
        }

        // The colour drawn behind a cell, read near the cell's right edge where no text reaches. The back buffer is
        // in device pixels, so the cell's logical rectangle is scaled onto it.
        private static int PaintedBehind (Form form, DataGridView grid, int rowIndex)
        {
            HeadlessRenderer.CapturePng (form);
            HeadlessRenderer.CapturePng (form);

            var buffer = typeof (Control).GetMethod ("GetBackBuffer",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var bitmap = (SkiaSharp.SKBitmap) buffer.Invoke (grid, null)!;

            var scale = bitmap.Width / (double) grid.Width;
            var cell = grid.GetCellDisplayRectangle (0, rowIndex, false);
            var pixel = bitmap.GetPixel ((int) Math.Round ((cell.Right - 8) * scale), (int) Math.Round ((cell.Top + cell.Height / 2) * scale));

            return Color.FromArgb (pixel.Alpha, pixel.Red, pixel.Green, pixel.Blue).ToArgb ();
        }

        // The issue's own lines: a grid that was only constructed.
        [Fact]
        public void A_new_grid_s_default_cell_style_reads_as_set ()
        {
            using var grid = new DataGridView ();
            var style = grid.DefaultCellStyle;

            Assert.False (style.BackColor.IsEmpty);
            Assert.False (style.ForeColor.IsEmpty);
            Assert.False (style.SelectionBackColor.IsEmpty);
            Assert.False (style.SelectionForeColor.IsEmpty);
            Assert.Equal (DataGridViewContentAlignment.MiddleLeft, style.Alignment);
            Assert.Equal (DataGridViewTriState.False, style.WrapMode);

            // Usable: the text can be told from what it is drawn on, selected or not.
            Assert.NotEqual (style.BackColor.ToArgb (), style.ForeColor.ToArgb ());
            Assert.NotEqual (style.SelectionBackColor.ToArgb (), style.SelectionForeColor.ToArgb ());
        }

        [Fact]
        public void The_colours_are_the_ones_the_grid_draws ()
        {
            var (form, grid) = Grid ();

            try {
                Assert.Equal (grid.DefaultCellStyle.BackColor.ToArgb (), PaintedBehind (form, grid, 0));

                grid.Rows[0].Selected = true;

                Assert.Equal (grid.DefaultCellStyle.SelectionBackColor.ToArgb (), PaintedBehind (form, grid, 0));
                Assert.NotEqual (grid.DefaultCellStyle.BackColor.ToArgb (), grid.DefaultCellStyle.SelectionBackColor.ToArgb ());
            } finally {
                form.Dispose ();
            }
        }

        // Upstream's default ForeColor is the control's own; here both colours follow the control's, because both are
        // what the cells are then drawn with.
        [Fact]
        public void They_follow_the_grid_s_own_colours ()
        {
            var (form, grid) = Grid (g => {
                g.BackColor = Color.FromArgb (255, 250, 200, 140);
                g.ForeColor = Color.FromArgb (255, 80, 0, 120);
            });

            try {
                Assert.Equal (Color.FromArgb (255, 250, 200, 140).ToArgb (), grid.DefaultCellStyle.BackColor.ToArgb ());
                Assert.Equal (Color.FromArgb (255, 80, 0, 120).ToArgb (), grid.DefaultCellStyle.ForeColor.ToArgb ());
                Assert.Equal (grid.DefaultCellStyle.BackColor.ToArgb (), PaintedBehind (form, grid, 0));

                // Read each time, not kept from the first read.
                grid.ForeColor = Color.FromArgb (255, 0, 90, 0);
                Assert.Equal (Color.FromArgb (255, 0, 90, 0).ToArgb (), grid.DefaultCellStyle.ForeColor.ToArgb ());
            } finally {
                form.Dispose ();
            }
        }

        [Fact]
        public void An_assigned_value_is_the_one_reported_and_unsetting_it_brings_the_default_back ()
        {
            using var grid = new DataGridView ();
            var style = grid.DefaultCellStyle;
            var (back, selection) = (style.BackColor, style.SelectionBackColor);

            style.BackColor = Color.LightYellow;
            style.SelectionBackColor = Color.DarkGreen;
            style.Alignment = DataGridViewContentAlignment.MiddleRight;
            style.WrapMode = DataGridViewTriState.True;

            Assert.Equal (Color.LightYellow, style.BackColor);
            Assert.Equal (Color.DarkGreen, style.SelectionBackColor);
            Assert.Equal (DataGridViewContentAlignment.MiddleRight, style.Alignment);
            Assert.Equal (DataGridViewTriState.True, style.WrapMode);

            style.BackColor = Color.Empty;
            style.SelectionBackColor = Color.Empty;
            style.Alignment = DataGridViewContentAlignment.NotSet;
            style.WrapMode = DataGridViewTriState.NotSet;

            Assert.Equal (back, style.BackColor);
            Assert.Equal (selection, style.SelectionBackColor);
            Assert.Equal (DataGridViewContentAlignment.MiddleLeft, style.Alignment);
            Assert.Equal (DataGridViewTriState.False, style.WrapMode);
        }

        // What the grid itself reads is still "nothing assigned": the values are not handed down the cascade, where a
        // cell colour is painted over the row's, and a copy of the style carries only what was assigned.
        [Fact]
        public void Unset_values_stay_out_of_the_cascade_and_out_of_copies ()
        {
            var (form, grid) = Grid ();

            try {
                var inherited = grid.Rows[0].Cells[0].InheritedStyle;
                Assert.True (inherited.BackColor.IsEmpty);
                Assert.True (inherited.ForeColor.IsEmpty);
                Assert.True (inherited.SelectionBackColor.IsEmpty);
                Assert.Equal (DataGridViewContentAlignment.NotSet, inherited.Alignment);

                DataGridViewCellStyle converted = grid.DefaultCellStyle;
                Assert.True (converted.BackColor.IsEmpty);
                Assert.Equal (DataGridViewTriState.NotSet, converted.WrapMode);

                var clone = grid.DefaultCellStyle.Clone ();
                Assert.True (clone.BackColor.IsEmpty);
                Assert.True (clone.SelectionForeColor.IsEmpty);
                Assert.Null (grid.DefaultCellStyle.BackgroundColor);

                // Reading the style changed nothing about how a row under the pointer is drawn.
                var plain = PaintedBehind (form, grid, 0);
                grid.RaiseMouseMove (new MouseEventArgs (MouseButtons.None, 0,
                    grid.GetCellDisplayRectangle (0, 0, false).Left + 20, grid.GetCellDisplayRectangle (0, 0, false).Top + 5, 0));
                Assert.NotEqual (plain, PaintedBehind (form, grid, 0));
            } finally {
                form.Dispose ();
            }
        }

        [Fact]
        public void A_style_assigned_to_the_grid_reads_as_set_and_the_one_it_replaced_no_longer_does ()
        {
            using var grid = new DataGridView ();
            var original = grid.DefaultCellStyle;

            grid.DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight };

            Assert.False (grid.DefaultCellStyle.BackColor.IsEmpty);
            Assert.Equal (DataGridViewContentAlignment.MiddleRight, grid.DefaultCellStyle.Alignment);
            Assert.Equal (DataGridViewTriState.False, grid.DefaultCellStyle.WrapMode);

            Assert.True (original.BackColor.IsEmpty);
            Assert.Equal (DataGridViewContentAlignment.NotSet, original.Alignment);
        }

        // Upstream: assigning null puts the default style back.
        [Fact]
        public void Assigning_null_puts_back_a_style_with_nothing_set ()
        {
            using var grid = new DataGridView ();
            grid.DefaultCellStyle.BackColor = Color.LightYellow;

            grid.DefaultCellStyle = null;

            Assert.NotNull (grid.DefaultCellStyle);
            Assert.Null (grid.DefaultCellStyle.BackgroundColor);
            Assert.False (grid.DefaultCellStyle.BackColor.IsEmpty);
            Assert.NotEqual (Color.LightYellow.ToArgb (), grid.DefaultCellStyle.BackColor.ToArgb ());
        }

        // Only a grid's DefaultCellStyle: the other grid-level styles are unset upstream too, and a cell's own is its own.
        [Fact]
        public void The_other_cell_styles_still_read_as_unset ()
        {
            var (form, grid) = Grid ();

            try {
                Assert.True (grid.RowsDefaultCellStyle.BackColor.IsEmpty);
                Assert.True (grid.AlternatingRowsDefaultCellStyle.BackColor.IsEmpty);
                Assert.True (grid.Rows[0].Cells[0].Style.BackColor.IsEmpty);
                Assert.Equal (DataGridViewContentAlignment.NotSet, grid.RowsDefaultCellStyle.Alignment);
            } finally {
                form.Dispose ();
            }
        }

        [Fact]
        public void It_describes_itself_as_upstream_s_does ()
        {
            using var grid = new DataGridView ();
            var style = grid.DefaultCellStyle;
            var text = style.ToString ();

            Assert.StartsWith ("DataGridViewCellStyle { BackColor=", text);
            Assert.Contains ($"BackColor={style.BackColor}, ForeColor={style.ForeColor}, SelectionBackColor={style.SelectionBackColor}, SelectionForeColor={style.SelectionForeColor}, Font=[Font: ", text);
            Assert.EndsWith ("WrapMode=False, Alignment=MiddleLeft }", text);

            style.BackColor = Color.Red;
            style.Alignment = DataGridViewContentAlignment.BottomRight;

            Assert.Contains ("BackColor=Color [Red],", style.ToString ());
            Assert.EndsWith ("Alignment=BottomRight }", style.ToString ());
        }

        [Fact]
        public void A_cell_style_lists_what_it_sets_in_upstream_s_form ()
        {
            Assert.Equal ("DataGridViewCellStyle { }", new DataGridViewCellStyle ().ToString ());

            var style = new DataGridViewCellStyle {
                BackColor = Color.Red,
                Format = "C2",
                WrapMode = DataGridViewTriState.True,
                Alignment = DataGridViewContentAlignment.MiddleRight,
                Padding = new Padding (1, 2, 3, 4),
            };

            Assert.Equal ("DataGridViewCellStyle { BackColor=Color [Red], Format=C2, WrapMode=True, Alignment=MiddleRight, Padding=" + new Padding (1, 2, 3, 4) + " }",
                style.ToString ());
        }

        // One style object can be two of a grid's styles. What the default cell style reads as while unset is for
        // an application to read; the header must go on seeing its own unset WrapMode, which wraps.
        [Fact]
        public void A_header_style_that_is_also_the_default_cell_style_still_wraps ()
        {
            using var grid = new DataGridView ();
            Assert.True (grid.HeaderWraps);

            grid.DefaultCellStyle = grid.ColumnHeadersDefaultCellStyle;

            Assert.Equal (DataGridViewTriState.False, grid.DefaultCellStyle.WrapMode);
            Assert.True (grid.HeaderWraps);

            grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            Assert.False (grid.HeaderWraps);
        }

        // One style object can be two grids' default cell style. It has one answer to give, and gives the grid's it
        // was given to first for as long as that grid keeps it; a grid letting go of it takes only its own answer away.
        [Fact]
        public void A_style_two_grids_share_goes_on_reading_as_set_when_one_of_them_lets_go_of_it ()
        {
            var navy = Color.FromArgb (255, 0, 0, 128);
            var maroon = Color.FromArgb (255, 128, 0, 0);
            using var first = new DataGridView { ForeColor = navy };
            using var second = new DataGridView { ForeColor = maroon };
            var shared = first.DefaultCellStyle;

            second.DefaultCellStyle = shared;
            Assert.Equal (navy.ToArgb (), shared.ForeColor.ToArgb ());

            second.DefaultCellStyle = null;
            Assert.Equal (navy.ToArgb (), shared.ForeColor.ToArgb ());
            Assert.Equal (DataGridViewContentAlignment.MiddleLeft, shared.Alignment);
            Assert.Equal (maroon.ToArgb (), second.DefaultCellStyle.ForeColor.ToArgb ());

            // The other way round: the first grid lets go, and the style answers for the grid that still has it.
            second.DefaultCellStyle = shared;
            first.DefaultCellStyle = null;
            Assert.Equal (maroon.ToArgb (), shared.ForeColor.ToArgb ());

            second.DefaultCellStyle = null;
            Assert.True (shared.ForeColor.IsEmpty);
        }

        [Fact]
        public void A_disposed_grid_no_longer_answers_for_its_style ()
        {
            var grid = new DataGridView ();
            var style = grid.DefaultCellStyle;
            Assert.False (style.BackColor.IsEmpty);

            grid.Dispose ();

            Assert.True (style.BackColor.IsEmpty);
        }

        private sealed class GridWithNoSelectionTextColour : DataGridView
        {
            internal override Color? SelectionForegroundFallback => null;
        }

        // A selection with no text colour of its own leaves the cell's text colour on the highlight, and that is the
        // one assigned to this style before it is the grid's.
        [Fact]
        public void With_no_selection_text_colour_it_reads_as_the_cell_s_text_colour ()
        {
            var navy = Color.FromArgb (255, 0, 0, 128);
            using var grid = new GridWithNoSelectionTextColour { ForeColor = navy };

            Assert.Equal (navy.ToArgb (), grid.DefaultCellStyle.SelectionForeColor.ToArgb ());

            grid.DefaultCellStyle.ForeColor = Color.Red;

            Assert.Equal (Color.Red.ToArgb (), grid.DefaultCellStyle.SelectionForeColor.ToArgb ());
        }

        // A Telerik-compatible grid chooses its own selection colours unless the application set one on this style. It
        // asked the style whether one was set, which the style now always answers with a colour.
        [Fact]
        public void A_RadGridView_keeps_its_own_selection_colours_until_one_is_assigned ()
        {
            using var grid = new RadGridView ();
            var telerik = grid.SelectionBackgroundFallback;

            Assert.NotEqual (DataGridView.DefaultSelectionStyle.GetBackgroundColor ().ToArgb (), telerik.ToArgb ());
            Assert.False (grid.DefaultCellStyle.SelectionBackColor.IsEmpty);

            grid.DefaultCellStyle.SelectionBackColor = Color.DarkGreen;

            Assert.Equal (DataGridView.DefaultSelectionStyle.GetBackgroundColor ().ToArgb (), grid.SelectionBackgroundFallback.ToArgb ());
            Assert.Equal (Color.DarkGreen, grid.DefaultCellStyle.SelectionBackColor);
        }
    }
}
