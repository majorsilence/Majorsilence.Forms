using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // #896: beginning an edit moved the cell's text up and drew a blue line under it. The editor was a text box of its
    // own -- the Windows 11 field, its focus underline and a height forced to its font's -- where upstream's cell gives
    // it BorderStyle.None and places it so the text stays where the cell drew it.
    [Collection ("Headless")]
    public class DataGridViewEditingControlLookTests : IDisposable
    {
        private const int FormWidth = 300;
        private const int FormHeight = 160;

        private static readonly SKColor UpstreamFocusBottom = new (0x00, 0x67, 0xC0);
        private static readonly SKColor ThemeFocus = new (0x00, 0x78, 0xD4);

        public void Dispose ()
        {
            GC.SuppressFinalize (this);
            Application.SetDefaultFont (null!);
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        private static (Form form, DataGridView grid) Grid (bool upstreamLook, DataGridViewContentAlignment alignment, int rowHeight, Padding padding = default, float fontSize = 12f)
        {
            if (upstreamLook)
                Application.SetDefaultFont (new Majorsilence.Forms.Drawing.Font (Control.DefaultFont.Name, 9f));

            HeadlessRenderer.Use ();

            var form = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size (FormWidth, FormHeight) };
            var grid = new DataGridView { Size = form.ClientSize, AllowUserToAddRows = false };
            grid.Columns.Add ("Value", "Value");
            grid.Columns[0].Width = 180;

            // Red text on white whether selected or not, so the text can be told from the caret and the grid lines.
            grid.DefaultCellStyle = new DataGridViewCellStyle {
                Font = new Majorsilence.Forms.Drawing.Font (Control.DefaultFont.Name, fontSize),
                Alignment = alignment,
                Padding = padding,
                BackColor = Color.White,
                SelectionBackColor = Color.White,
                ForeColor = Color.Red,
                SelectionForeColor = Color.Red,
            };

            form.Controls.Add (grid);
            form.Show ();
            grid.Rows.Add ("65.00");
            grid.Rows[0].Height = rowHeight;
            grid.CurrentCell = grid.Rows[0].Cells[0];

            return (form, grid);
        }

        // The bounds of the red text, in device pixels.
        private static Rectangle TextInk (Form form)
        {
            using var bitmap = SKBitmap.Decode (HeadlessRenderer.CapturePng (form, FormWidth, FormHeight));
            int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;

            for (var y = 0; y < bitmap.Height; y++)
                for (var x = 0; x < bitmap.Width; x++) {
                    var p = bitmap.GetPixel (x, y);

                    if (p.Red < 200 || p.Green > 128 || p.Blue > 128)
                        continue;

                    left = Math.Min (left, x);
                    top = Math.Min (top, y);
                    right = Math.Max (right, x);
                    bottom = Math.Max (bottom, y);
                }

            Assert.True (right >= 0, "no text was drawn");
            return Rectangle.FromLTRB (left, top, right + 1, bottom + 1);
        }

        private static bool Shows (Form form, SKColor colour)
        {
            using var bitmap = SKBitmap.Decode (HeadlessRenderer.CapturePng (form, FormWidth, FormHeight));

            for (var y = 0; y < bitmap.Height; y++)
                for (var x = 0; x < bitmap.Width; x++)
                    if (bitmap.GetPixel (x, y) == colour)
                        return true;

            return false;
        }

        [Theory]
        [InlineData (true, DataGridViewContentAlignment.MiddleLeft, 24)]
        [InlineData (true, DataGridViewContentAlignment.MiddleRight, 24)]
        [InlineData (true, DataGridViewContentAlignment.MiddleCenter, 24)]
        [InlineData (true, DataGridViewContentAlignment.MiddleRight, 20)]
        [InlineData (true, DataGridViewContentAlignment.MiddleRight, 60)]
        [InlineData (true, DataGridViewContentAlignment.TopLeft, 60)]
        [InlineData (true, DataGridViewContentAlignment.BottomRight, 60)]
        [InlineData (true, DataGridViewContentAlignment.NotSet, 60)]
        [InlineData (false, DataGridViewContentAlignment.MiddleRight, 24)]
        [InlineData (false, DataGridViewContentAlignment.BottomLeft, 60)]
        public void The_text_stays_where_the_cell_drew_it (bool upstreamLook, DataGridViewContentAlignment alignment, int rowHeight)
            => AssertTextStays (Grid (upstreamLook, alignment, rowHeight));

        [Fact]
        public void The_text_stays_inside_the_cells_padding ()
            => AssertTextStays (Grid (true, DataGridViewContentAlignment.TopLeft, 60, new Padding (20, 10, 0, 0)));

        private static void AssertTextStays ((Form form, DataGridView grid) made)
        {
            var (form, grid) = made;

            try {
                var cell = TextInk (form);
                Assert.True (grid.BeginEdit (false));
                var editor = TextInk (form);

                // A pixel each way for the two text paths rounding differently, more where a logical pixel is.
                var tolerance = (int) Math.Ceiling (form.DeviceDpi / 96f);
                Assert.True (Math.Abs (cell.Top - editor.Top) <= tolerance && Math.Abs (cell.Bottom - editor.Bottom) <= tolerance
                    && Math.Abs (cell.Left - editor.Left) <= tolerance && Math.Abs (cell.Right - editor.Right) <= tolerance,
                    $"cell text {cell}, editor text {editor}");
            } finally {
                form.Dispose ();
            }
        }

        // The caret after right-aligned text has the cell's inset to stand in, inside what the editor clips to.
        [Fact]
        public void The_caret_after_right_aligned_text_is_visible ()
        {
            var (form, grid) = Grid (true, DataGridViewContentAlignment.MiddleRight, 24);

            try {
                Assert.True (grid.BeginEdit (false));
                var editor = Assert.IsType<DataGridViewTextBoxEditingControl> (grid.EditingControl);
                editor.SelectionStart = editor.Text.Length;
                var caret = editor.CaretRectangle (editor.Text.Length);

                Assert.False (caret.IsEmpty);
                Assert.True (caret.Right <= editor.TextClipRectangle.Right, $"caret {caret}, clip {editor.TextClipRectangle}");
            } finally {
                form.Dispose ();
            }
        }

        [Fact]
        public void The_editor_has_no_upstream_focus_underline ()
        {
            var (form, grid) = Grid (true, DataGridViewContentAlignment.MiddleRight, 24);

            try {
                Assert.True (grid.BeginEdit (false));
                Assert.True (grid.EditingControl!.Focused);
                Assert.Equal (BorderStyle.None, Assert.IsType<DataGridViewTextBoxEditingControl> (grid.EditingControl).BorderStyle);
                Assert.False (Shows (form, UpstreamFocusBottom));
            } finally {
                form.Dispose ();
            }
        }

        [Fact]
        public void The_editor_does_not_take_the_themes_focus_border ()
        {
            Theme.LoadFromCss ("TextBox:focus { border: 1px solid #0078d4; }");
            var (form, grid) = Grid (false, DataGridViewContentAlignment.MiddleRight, 24);

            try {
                Assert.True (grid.BeginEdit (false));
                Assert.True (grid.EditingControl!.Focused);

                // Its edge, rather than anywhere: the grid may use the same accent elsewhere.
                using var bitmap = SKBitmap.Decode (HeadlessRenderer.CapturePng (form, FormWidth, FormHeight));
                var scale = bitmap.Width / (float) FormWidth;
                var editor = grid.EditingControl;
                Assert.NotEqual (ThemeFocus, bitmap.GetPixel ((int) (editor.Left * scale), (int) ((editor.Top + editor.Height / 2) * scale)));
            } finally {
                form.Dispose ();
            }
        }

        // The editor covers the cell, whatever its font's height, and still does once a resize has moved it.
        [Fact]
        public void The_editor_fills_a_tall_cell ()
        {
            var (form, grid) = Grid (true, DataGridViewContentAlignment.MiddleRight, 60);

            try {
                Assert.True (grid.BeginEdit (false));
                Assert.Equal (58, grid.EditingControl!.Height);
            } finally {
                form.Dispose ();
            }
        }
    }
}
