using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // The upstream look (chosen by Application.SetDefaultFont) was measured from WinForms under Windows 11's light theme,
    // and drew those light colours whatever the theme: under Dark, combo boxes, numeric boxes, tab controls and a
    // property grid's toolbar stayed white or near-white under the dark theme's light text (seen in Majorsilence
    // Reporting's designer). Under a dark theme the look now takes the theme's tokens; under the default theme every
    // colour is the measured one, as before.
    [Collection ("Headless")]
    public class UpstreamLookDarkThemeTests
    {
        private const int Width = 400;
        private const int Height = 300;

        private static void With (string theme, System.Action<Form> build, System.Action<SKBitmap, System.Func<int, int, SKColor>> check)
        {
            try {
                Application.SetDefaultFont (new Majorsilence.Forms.Drawing.Font ("Segoe UI", 9f));

                if (theme == "css-dark")
                    Theme.LoadFromCss ("@theme \"Night\" extends Dark;\n:root { --accent-color: #3a6ea5; }");
                else
                    Theme.SetBuiltInTheme (theme == "dark" ? BuiltInTheme.Dark : BuiltInTheme.Default);

                HeadlessRenderer.Use ();
                using var form = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size (Width, Height) };
                build (form);
                form.Show ();

                // The capture is in device pixels, which CI also runs at scale 2 (MF_HEADLESS_SCALE); points are logical.
                using var bitmap = SKBitmap.Decode (HeadlessRenderer.CapturePng (form, Width, Height));
                var scale = bitmap.Width / (float) Width;
                check (bitmap, (x, y) => bitmap.GetPixel ((int) ((x + 0.5f) * scale), (int) ((y + 0.5f) * scale)));
            } finally {
                Application.SetDefaultFont (null!);
                Theme.SetBuiltInTheme (BuiltInTheme.Default);
            }
        }

        private static int Luma (SKColor c) => (c.Red * 299 + c.Green * 587 + c.Blue * 114) / 1000;

        // The brightest pixel in a logical rectangle: the text, on a dark face.
        private static int BrightestIn (SKBitmap bitmap, Rectangle logical)
        {
            var scale = bitmap.Width / (float) Width;
            var brightest = 0;

            for (var x = (int) (logical.Left * scale); x < (int) (logical.Right * scale); x++)
                for (var y = (int) (logical.Top * scale); y < (int) (logical.Bottom * scale); y++)
                    brightest = System.Math.Max (brightest, Luma (bitmap.GetPixel (x, y)));

            return brightest;
        }

        // Under a dark theme: a dark face, and text on it that is light.
        private static void AssertReadableOnDark (SKColor face, int text, string what)
        {
            Assert.True (Luma (face) < 110, $"{what}: the face is {face}, not dark");
            Assert.True (text > 170, $"{what}: the brightest text pixel has luma {text}, not light");
        }

        private static Point InForm (Control control, Point point)
        {
            for (Control? c = control; c is not null; c = c.Parent)
                point.Offset (c.Left, c.Top);

            return point;
        }

        [Theory]
        [InlineData ("default", ComboBoxStyle.DropDownList)]
        [InlineData ("default", ComboBoxStyle.DropDown)]
        [InlineData ("dark", ComboBoxStyle.DropDownList)]
        [InlineData ("dark", ComboBoxStyle.DropDown)]
        [InlineData ("css-dark", ComboBoxStyle.DropDownList)]
        [InlineData ("css-dark", ComboBoxStyle.DropDown)]
        public void A_combo_box_follows_the_theme (string theme, ComboBoxStyle style)
        {
            ComboBox combo = null!;

            With (theme, form => {
                combo = new ComboBox { Location = new Point (10, 10), Width = 160, DropDownStyle = style };
                combo.Items.Add ("WWWWWW");
                combo.SelectedIndex = 0;
                form.Controls.Add (combo);
            }, (bitmap, at) => {
                // Clear of the text, which starts at the left, and of the chevron, 13px in from the right.
                var face = at (combo.Right - 30, combo.Top + combo.Height / 2);

                if (theme == "default") {
                    // Upstream's measured faces: a drop-down list's near-white, an editable one's white edit region.
                    Assert.Equal (style == ComboBoxStyle.DropDownList ? new SKColor (0xFD, 0xFD, 0xFD) : SKColors.White, face);
                    return;
                }

                AssertReadableOnDark (face, BrightestIn (bitmap, new Rectangle (combo.Left + 3, combo.Top + 4, 60, combo.Height - 8)), $"{style} combo");
            });
        }

        // A designer's zoom box: an editable combo on a tool strip.
        [Theory]
        [InlineData ("default")]
        [InlineData ("dark")]
        public void A_zoom_box_on_a_tool_strip_follows_the_theme (string theme)
        {
            ToolStrip strip = null!;
            ToolStripComboBox zoom = null!;

            With (theme, form => {
                strip = new ToolStrip { Dock = DockStyle.None, Location = new Point (0, 0), Width = 300 };
                zoom = new ToolStripComboBox { Text = "100%" };
                zoom.Items.AddRange (new object[] { "50%", "100%", "200%" });
                strip.Items.Add (zoom);
                form.Controls.Add (strip);
            }, (bitmap, at) => {
                var box = zoom.ComboBox;
                var origin = InForm (box, Point.Empty);

                // Past the text, short of the chevron.
                var face = at (origin.X + box.Width - 30, origin.Y + box.Height / 2);

                if (theme == "default") {
                    Assert.Equal (SKColors.White, face);
                    return;
                }

                AssertReadableOnDark (face, BrightestIn (bitmap, new Rectangle (origin.X + 3, origin.Y + 4, 40, box.Height - 8)), "zoom box");
            });
        }

        [Theory]
        [InlineData ("default")]
        [InlineData ("dark")]
        [InlineData ("css-dark")]
        public void Tabs_below_the_page_follow_the_theme (string theme)
        {
            TabControl tabs = null!;

            With (theme, form => {
                tabs = new TabControl { Location = new Point (0, 0), Size = new Size (300, 200), Alignment = TabAlignment.Bottom };
                tabs.TabPages.Add (new TabPage ("General"));
                tabs.TabPages.Add (new TabPage ("Maps"));
                form.Controls.Add (tabs);
            }, (bitmap, at) => {
                // GetTabRect answers in the tab control's coordinates, and the tab control is at the form's origin.
                var selected = tabs.GetTabRect (0);
                var other = tabs.GetTabRect (1);

                // Inside each tab, left of its caption (the tab padding is 6px).
                var selected_face = at (selected.Left + 3, selected.Top + selected.Height / 2);
                var other_face = at (other.Left + 3, other.Top + other.Height / 2);

                if (theme == "default") {
                    Assert.Equal (new SKColor (0xF9, 0xF9, 0xF9), selected_face);
                    Assert.Equal (new SKColor (0xF3, 0xF3, 0xF3), other_face);
                    return;
                }

                AssertReadableOnDark (selected_face, BrightestIn (bitmap, selected), "selected tab");
                AssertReadableOnDark (other_face, BrightestIn (bitmap, other), "unselected tab");
            });
        }

        [Theory]
        [InlineData ("default")]
        [InlineData ("dark")]
        public void A_property_grid_s_sort_buttons_follow_the_theme (string theme)
        {
            PropertyGrid grid = null!;

            With (theme, form => {
                grid = new PropertyGrid { Location = new Point (0, 0), Size = new Size (300, 260), SelectedObject = new Label () };
                form.Controls.Add (grid);
            }, (bitmap, at) => {
                var toolbar = grid.Toolbar;
                var origin = InForm (toolbar, Point.Empty);

                // The strip past its last button, and the two sort buttons' captions.
                var strip = at (origin.X + toolbar.Width - 8, origin.Y + toolbar.Height / 2);
                var buttons = new Rectangle (origin.X + 2, origin.Y + 2, 160, toolbar.Height - 4);

                if (theme == "default") {
                    // ToolStripGradientBegin/Middle/End are #FCFCFC, #F8F8F8 and #F0F0F0.
                    Assert.True (Luma (strip) >= 0xF0, $"the strip is {strip}");
                    return;
                }

                AssertReadableOnDark (strip, BrightestIn (bitmap, buttons), "property grid toolbar");
            });
        }

        // Upstream's edit control is painted in the combo's BackColor and ForeColor (the combo answers WM_CTLCOLOREDIT);
        // here the edit region kept a text box's face -- white under the upstream look -- and a theme's text box colour.
        [Theory]
        [InlineData (true)]
        [InlineData (false)]
        public void A_combo_box_s_edit_region_takes_the_combo_s_colours (bool chooseFont)
        {
            var back = Color.FromArgb (0x20, 0x40, 0x80);
            var fore = Color.FromArgb (0xFF, 0xE0, 0x40);

            try {
                if (chooseFont)
                    Application.SetDefaultFont (new Majorsilence.Forms.Drawing.Font ("Segoe UI", 9f));

                // A theme that colours text boxes: the combo's own ForeColor still wins in its edit region.
                Theme.LoadFromCss ("TextBox { color: #00a000; }");

                HeadlessRenderer.Use ();
                using var form = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size (Width, Height) };
                // The focus elsewhere: a focused combo selects its edit's text, which then shows in the highlight colours.
                var other = new Button { Location = new Point (10, 100), Text = "Other", TabIndex = 0 };
                var combo = new ComboBox { Location = new Point (10, 10), Width = 160, DropDownStyle = ComboBoxStyle.DropDown, Text = "WWWWWW", TabIndex = 1 };
                form.Controls.Add (other);
                form.Controls.Add (combo);
                combo.BackColor = back;
                combo.ForeColor = fore;
                form.Show ();
                other.Select ();

                using var bitmap = SKBitmap.Decode (HeadlessRenderer.CapturePng (form, Width, Height));
                var scale = bitmap.Width / (float) Width;
                var edit = combo.EditRegion.Bounds;

                // The edit region's face, right of its text.
                var face = bitmap.GetPixel ((int) ((combo.Left + edit.Right - 6) * scale), (int) ((combo.Top + edit.Top + edit.Height / 2) * scale));
                Assert.Equal (back.ToSKColor (), face);

                var fore_pixels = 0;
                var theme_pixels = 0;

                for (var x = (int) ((combo.Left + edit.Left) * scale); x < (int) ((combo.Left + edit.Left + 70) * scale); x++)
                    for (var y = (int) ((combo.Top + edit.Top) * scale); y < (int) ((combo.Top + edit.Bottom) * scale); y++) {
                        var c = bitmap.GetPixel (x, y);
                        if (c.Red > 200 && c.Green > 170 && c.Blue < 140)
                            fore_pixels++;
                        if (c.Red < 80 && c.Green > 120 && c.Blue < 80)
                            theme_pixels++;
                    }

                Assert.True (fore_pixels > 5, $"{fore_pixels} pixels of the combo's ForeColor");
                Assert.Equal (0, theme_pixels);
            } finally {
                Application.SetDefaultFont (null!);
                Theme.SetBuiltInTheme (BuiltInTheme.Default);
            }
        }
    }
}
