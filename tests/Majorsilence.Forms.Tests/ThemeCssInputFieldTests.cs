using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // What a theme can say about the input fields beyond TextBox -- :focus and padding-inline -- and about a grid's empty area.
    [Collection ("Headless")]
    public class ThemeCssInputFieldTests : IDisposable
    {
        private static readonly SKColor Ring = new (0xfe, 0x01, 0x7f);   // a colour no theme uses

        public ThemeCssInputFieldTests ()
        {
            HeadlessRenderer.Use ();
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        public void Dispose ()
        {
            GC.SuppressFinalize (this);
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        private static Control Create (string type) => type switch {
            "TextBox" => new TextBox { Text = "H" },
            "ComboBox" => Combo (ComboBoxStyle.DropDown),
            "ComboBoxList" => Combo (ComboBoxStyle.DropDownList),
            "NumericUpDown" => new NumericUpDown { Value = 1 },
            _ => new DateTimePicker ()
        };

        private static ComboBox Combo (ComboBoxStyle style)
        {
            var combo = new ComboBox { DropDownStyle = style };
            combo.Items.Add ("H");
            combo.SelectedIndex = 0;
            return combo;
        }

        // The control at (40, 40) on a form, with a button to hold the focus.
        private static (Form Form, Button Other) Show (Control control)
        {
            var form = new Form { ClientSize = new Size (300, 200), FormBorderStyle = FormBorderStyle.None };
            var other = new Button { Location = new Point (40, 120) };
            control.SetBounds (40, 40, 160, control.Height);
            form.Controls.Add (control);
            form.Controls.Add (other);
            form.Show ();
            other.Focus ();
            return (form, other);
        }

        private static SKBitmap Capture (Form form) => SKBitmap.Decode (HeadlessRenderer.CapturePng (form, 300, 200));

        private static int Count (SKBitmap bitmap, SKColor color) => bitmap.Pixels.Count (p => p == color);

        private static string ErrorsOf (string css)
            => string.Join ("\n", ThemeStyleSheet.Parse (css).Diagnostics.Where (d => d.Severity == ThemeCssSeverity.Error).Select (d => d.Message));

        // ---- :focus -------------------------------------------------------------------------------

        [Theory]
        [InlineData ("TextBox")]
        [InlineData ("ComboBox")]
        [InlineData ("ComboBoxList")]
        [InlineData ("NumericUpDown")]
        [InlineData ("DateTimePicker")]
        public void A_focus_rule_rings_the_field_only_while_it_has_the_focus (string type)
        {
            Theme.LoadFromCss ("TextBox:focus, ComboBox:focus, NumericUpDown:focus, DateTimePicker:focus { outline: 2px solid #fe017f; }");
            var control = Create (type);
            var (form, other) = Show (control);
            using var _ = form;

            using (var rest = Capture (form))
                Assert.Equal (0, Count (rest, Ring));

            control.Focus ();
            using (var focused = Capture (form))
                Assert.True (Count (focused, Ring) > 0, "no ring");

            other.Focus ();
            using (var left = Capture (form))
                Assert.Equal (0, Count (left, Ring));
        }

        [Fact]
        public void An_editable_combo_keeps_its_ring_when_the_focus_is_in_its_edit_region_and_draws_one_ring ()
        {
            Theme.LoadFromCss ("ComboBox:focus { outline: 2px solid #fe017f; } TextBox:focus { outline: 2px solid #01fe7f; }");
            var combo = Combo (ComboBoxStyle.DropDown);
            var (form, _) = Show (combo);
            using var __ = form;

            combo.EditRegion.Focus ();
            Assert.False (combo.Focused);

            using var bitmap = Capture (form);
            Assert.True (Count (bitmap, Ring) > 0, "the combo lost its ring");
            Assert.Equal (0, Count (bitmap, new SKColor (0x01, 0xfe, 0x7f)));   // no text box ring inside it
        }

        [Fact]
        public void A_list_combo_is_focus_visible_only_for_the_keyboard ()
        {
            Theme.LoadFromCss ("ComboBox:focus-visible { outline: 2px solid #fe017f; }");
            var combo = Combo (ComboBoxStyle.DropDownList);
            var (form, _) = Show (combo);
            using var __ = form;

            form.ShowFocusCues = false;
            combo.Focus ();
            Assert.Equal (ControlOutlineStyle.None, combo.CurrentStyle.GetOutlineStyle ());

            form.ShowFocusCues = true;
            Assert.Equal (ControlOutlineStyle.Solid, combo.CurrentStyle.GetOutlineStyle ());

            form.ShowFocusCues = false;
            combo.DropDownStyle = ComboBoxStyle.DropDown;
            Assert.Equal (ControlOutlineStyle.Solid, combo.CurrentStyle.GetOutlineStyle ());
        }

        [Theory]
        [InlineData ("TextBox")]
        [InlineData ("ComboBox")]
        [InlineData ("NumericUpDown")]
        [InlineData ("DateTimePicker")]
        public void A_border_set_on_the_control_outlasts_focus (string type)
        {
            var control = Create (type);
            var (form, other) = Show (control);
            using var _ = form;

            control.Style.Border.Width = 0;
            control.Style.Border.Color = Color.Red;
            control.Focus ();

            Assert.Equal (0, control.CurrentStyle.Border.Left.GetWidth ());
            Assert.Equal (Color.Red.ToArgb (), control.CurrentStyle.Border.GetColor ().ToArgb ());
            Assert.Equal (Color.Red.ToArgb (), control.CurrentStyle.Border.Top.GetColor ().ToArgb ());

            // And it is followed, not copied: clearing it gives the theme's border back.
            control.Style.Border.Width = null;
            Assert.Equal (1, control.CurrentStyle.Border.Left.GetWidth ());
        }

        [Theory]
        [InlineData ("TextBox")]
        [InlineData ("ComboBox")]
        [InlineData ("NumericUpDown")]
        [InlineData ("DateTimePicker")]
        public void Focus_does_not_change_the_font_the_control_is_measured_with (string type)
        {
            var control = Create (type);
            control.Font = new Majorsilence.Forms.Drawing.Font (TestFonts.SansSerif, 30f);
            var (form, _) = Show (control);
            using var __ = form;
            var before = TextMeasurer.LogicalLineHeight (control);

            control.Focus ();

            Assert.Equal (before, TextMeasurer.LogicalLineHeight (control));
        }

        // ---- padding-inline -----------------------------------------------------------------------

        // The first column with ink right of the frame, in logical pixels from the control's left edge.
        private static int TextLeft (string type, int width)
        {
            var control = Create (type);
            var (form, _) = Show (control);
            using var __ = form;
            control.Width = width;

            using var bitmap = Capture (form);
            var scale = bitmap.Width / 300.0;
            var y0 = (int) ((control.Top + 4) * scale);
            var y1 = (int) ((control.Bottom - 4) * scale);

            for (var x = (int) (42 * scale); x < bitmap.Width; x++)
                for (var y = y0; y < y1; y++) {
                    var p = bitmap.GetPixel (x, y);
                    if (p.Red < 0x80 && p.Green < 0x80 && p.Blue < 0x80)
                        return (int) Math.Round (x / scale) - 40;
                }

            return -1;
        }

        [Theory]
        [InlineData ("TextBox")]
        [InlineData ("ComboBox")]
        [InlineData ("ComboBoxList")]
        [InlineData ("NumericUpDown")]
        [InlineData ("DateTimePicker")]
        public void Padding_inline_moves_the_text_and_keeps_the_size (string type)
        {
            var before = TextLeft (type, 160);
            var size = Create (type).Size;

            Theme.LoadFromCss ("TextBox, ComboBox, NumericUpDown, DateTimePicker { padding-inline: 14px; }");

            Assert.InRange (TextLeft (type, 160) - before, 8, 14);
            Assert.Equal (size, Create (type).Size);
            Assert.True (TextLeft (type, 60) < TextLeft (type, 160), "the inset is not limited on a narrow control");
        }

        [Fact]
        public void A_controls_own_padding_wins_over_padding_inline ()
        {
            Theme.LoadFromCss ("TextBox { padding-inline: 14px; }");
            using var themed = new TextBox { Width = 160 };
            using var own = new TextBox { Width = 160, Padding = new Padding (3, 0, 0, 0) };
            using var multiline = new TextBox { Width = 160, Multiline = true };

            Assert.Equal (14, themed.ThemedInset);
            Assert.Null (own.ThemedInset);
            Assert.Equal (14, multiline.ThemedInset);   // the padding Multiline sets is not the application's choice
        }

        [Fact]
        public void A_theme_applied_later_moves_the_edit_region_of_a_combo_on_screen ()
        {
            var combo = Combo (ComboBoxStyle.DropDown);
            var (form, _) = Show (combo);
            using var __ = form;
            var before = combo.EditRegion.Left;

            int Shift ()
            {
                Capture (form).Dispose ();
                return combo.EditRegion.Left - before;
            }

            Theme.LoadFromCss ("ComboBox { padding-inline: 14px; }");
            Assert.Equal (10, Shift ());   // from the combo's own 4

            Theme.SetBuiltInTheme (BuiltInTheme.Light);
            Assert.Equal (0, Shift ());

            Theme.LoadFromCss ("ComboBox.wide { padding-inline: 14px; }");
            combo.StyleClasses.Add ("wide");
            Assert.Equal (10, Shift ());
        }

        [Fact]
        public void A_theme_applied_before_the_form_is_shown_insets_the_combo_too ()
        {
            using var form = new Form { ClientSize = new Size (300, 200), FormBorderStyle = FormBorderStyle.None };
            var combo = Combo (ComboBoxStyle.DropDown);
            combo.SetBounds (40, 40, 160, combo.Height);
            form.Controls.Add (combo);
            form.PerformLayout ();
            var before = combo.EditRegion.Left;

            Theme.LoadFromCss ("ComboBox { padding-inline: 14px; }");
            Capture (form).Dispose ();

            Assert.Equal (10, combo.EditRegion.Left - before);
        }

        [Theory]
        [InlineData ("Button { padding-inline: 8px; }", "does not apply to Button")]
        [InlineData (".wide { padding-inline: 8px; }", "does not apply to a selector without a type")]
        [InlineData ("TextBox:focus { padding-inline: 8px; }", "does not apply to ':focus'")]
        [InlineData ("TextBox { padding-inline: -2px; }", "padding-inline")]
        [InlineData ("TextBox { padding: 8px; }", "'padding-inline' insets")]
        public void Padding_mistakes_are_errors (string css, string expected) => Assert.Contains (expected, ErrorsOf (css));

        [Fact]
        public void A_rejected_padding_inline_is_one_error_and_is_not_applied ()
        {
            const string css = "Button { padding-inline: 8px; color: red; }";
            Assert.Single (ThemeStyleSheet.Parse (css).Diagnostics);

            Theme.ApplyStyleSheet (ThemeStyleSheet.Parse (css));
            Assert.Null (Button.DefaultStyle.PaddingInline);
            Assert.Equal (Color.Red.ToArgb (), Button.DefaultStyle.ForegroundColor?.ToArgb ());   // the rest of the rule holds
        }

        [Fact]
        public void The_edit_region_of_a_rounded_combo_leaves_its_bottom_border_visible ()
        {
            Theme.LoadFromCss ("ComboBox { border: 1px solid #fe017f; border-radius: 4px; }");
            var combo = Combo (ComboBoxStyle.DropDown);
            var (form, _) = Show (combo);
            using var __ = form;

            using var bitmap = Capture (form);
            var scale = bitmap.Width / 300.0;
            var x = (int) ((combo.Left + 60) * scale);

            // The column through the middle of the text crosses the top line and the bottom line.
            static bool Pink (SKColor c) => c.Red > c.Green + 40;
            var rows = Enumerable.Range ((int) ((combo.Top - 2) * scale), (int) ((combo.Height + 4) * scale)).Where (y => Pink (bitmap.GetPixel (x, y))).ToList ();
            Assert.Contains (rows, y => y < (combo.Top + 4) * scale);
            Assert.Contains (rows, y => y > (combo.Bottom - 4) * scale);
        }

        // ---- DataGridView::background -------------------------------------------------------------

        [Fact]
        public void The_background_part_fills_the_grids_empty_area_until_the_application_sets_a_colour ()
        {
            using var grid = new DataGridView ();
            grid.Columns.Add ("a", "A");
            grid.Rows.Add ("x");
            Assert.Equal (Majorsilence.Forms.SystemColors.ControlDark, grid.BackgroundColor);   // the system colour itself, as upstream

            Theme.LoadFromCss ("DataGridView::background { background-color: #fe017f; }");
            grid.SetBounds (0, 0, 280, 160);
            using var form = new Form { ClientSize = new Size (300, 200), FormBorderStyle = FormBorderStyle.None };
            form.Controls.Add (grid);
            form.Show ();

            using (var themed = Capture (form))
                Assert.True (Count (themed, Ring) > 1000);

            grid.BackgroundColor = Color.Lime;
            using (var own = Capture (form))
                Assert.Equal (0, Count (own, Ring));
        }

        [Theory]
        [InlineData (BuiltInTheme.SoftLight)]
        [InlineData (BuiltInTheme.SoftDark)]
        [InlineData (BuiltInTheme.NeutralLight)]
        [InlineData (BuiltInTheme.NeutralDark)]
        public void The_stylesheet_themes_colour_the_grids_empty_area_as_its_cells (BuiltInTheme theme)
        {
            Theme.SetBuiltInTheme (theme);
            using var grid = new DataGridView ();
            Assert.Equal (Theme.ControlLowColor.ToArgb (), grid.BackgroundColor.ToArgb ());
        }
    }
}
