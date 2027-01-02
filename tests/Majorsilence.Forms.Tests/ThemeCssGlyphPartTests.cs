using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // CheckBox::indicator, RadioButton::indicator and ProgressBar::fill. Unlike the other parts these are empty by
    // default, because a rule changes the shape drawn and not only its colours: without one, every existing theme
    // keeps its square mark, its ring and its blocks.
    [Collection ("Headless")]
    public class ThemeCssGlyphPartTests : IDisposable
    {
        private static readonly SKColor Fill = new (0xfe, 0x01, 0x7f);
        private static readonly SKColor Mark = new (0x01, 0xfe, 0x7f);
        private static readonly SKColor Outline = new (0x01, 0x7f, 0xfe);

        public ThemeCssGlyphPartTests ()
        {
            HeadlessRenderer.Use ();
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        public void Dispose ()
        {
            GC.SuppressFinalize (this);
            Application.SetDefaultFont (null!);
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        private const int Left = 20, Top = 60;

        private static SKBitmap Render (Control control, ThemeScope? scope = null)
        {
            using var form = new Form { Size = new Size (300, 200) };
            control.Location = new Point (Left, Top);
            control.ThemeScope = scope;
            form.Controls.Add (control);
            HeadlessRenderer.CapturePng (form, 300, 200);
            return SKBitmap.Decode (HeadlessRenderer.CapturePng (form, 300, 200));
        }

        private static int Count (SKBitmap bitmap, SKColor color)
        {
            var hits = 0;
            for (var y = Top; y < bitmap.Height; y++)
                for (var x = 0; x < bitmap.Width; x++)
                    if (bitmap.GetPixel (x, y) == color)
                        hits++;
            return hits;
        }

        private static CheckBox Check (bool on = true, bool enabled = true) => new () { Size = new Size (100, 24), Checked = on, Enabled = enabled };
        private static RadioButton Radio (bool on = true) => new () { Size = new Size (100, 24), Checked = on };
        private static ProgressBar Bar (int value = 50) => new () { Size = new Size (200, 24), Value = value };

        private static bool Same (SKBitmap a, SKBitmap b) => a.Bytes.AsSpan ().SequenceEqual (b.Bytes);

        // ---- check boxes and radio buttons ---------------------------------------------------------------

        [Fact]
        public void A_checked_box_is_filled_and_ticked ()
        {
            Theme.LoadFromCss ("CheckBox::indicator { background-color: #fe017f; color: #01fe7f; border-color: #017ffe; border-radius: 3px; }");

            using var on = Render (Check ());
            using var off = Render (Check (on: false));

            Assert.True (Count (on, Fill) > Count (on, Outline));
            Assert.Equal (0, Count (on, Outline));
            Assert.Equal (0, Count (off, Fill));
            Assert.True (Count (off, Outline) > 0);
        }

        [Theory]
        [InlineData ("background-color: #fe017f")]
        [InlineData ("color: #01fe7f")]
        [InlineData ("border-color: #017ffe")]
        [InlineData ("border-radius: 5px")]
        public void Any_one_declaration_switches_the_box (string declaration)
        {
            using var before = Render (Check ());
            using var clear_before = Render (Check (on: false));

            Theme.LoadFromCss ("CheckBox::indicator { " + declaration + "; }");
            using var after = Render (Check ());
            using var clear_after = Render (Check (on: false));

            Assert.False (Same (before, after));
            Assert.False (Same (clear_before, clear_after));

            Theme.SetBuiltInTheme (BuiltInTheme.Light);
            using var reset = Render (Check ());
            Assert.True (Same (before, reset));
        }

        [Fact]
        public void The_radius_rounds_the_box ()
        {
            Theme.LoadFromCss ("CheckBox::indicator { background-color: #fe017f; border-radius: 0; }");
            using var square = Render (Check ());
            Theme.LoadFromCss ("CheckBox::indicator { background-color: #fe017f; border-radius: 5px; }");
            using var round = Render (Check ());

            Assert.True (Count (square, Fill) > Count (round, Fill));
        }

        [Fact]
        public void A_disabled_box_does_not_take_the_fill ()
        {
            Theme.LoadFromCss ("CheckBox::indicator { background-color: #fe017f; }");
            using var bitmap = Render (Check (enabled: false));
            Assert.Equal (0, Count (bitmap, Fill));
        }

        [Fact]
        public void A_radio_button_is_filled_with_a_dot_and_does_not_follow_the_check_box ()
        {
            Theme.LoadFromCss ("CheckBox::indicator { background-color: #fe017f; }");
            using var plain = Render (Radio ());
            Assert.Equal (0, Count (plain, Fill));

            Theme.LoadFromCss ("RadioButton::indicator { background-color: #fe017f; color: #01fe7f; border-color: #017ffe; }");
            using var on = Render (Radio ());
            using var off = Render (Radio (on: false));

            Assert.True (Count (on, Fill) > 0);
            Assert.True (Count (on, Mark) > 0);
            Assert.Equal (0, Count (off, Fill));
        }

        [Fact]
        public void A_rule_wins_over_the_look_of_an_app_that_chose_its_font ()
        {
            Application.SetDefaultFont (new Majorsilence.Forms.Drawing.Font ("Arial", 9f));
            Theme.LoadFromCss ("CheckBox::indicator { background-color: #fe017f; }");
            using var bitmap = Render (Check ());
            Assert.True (Count (bitmap, Fill) > 0);
        }

        [Fact]
        public void A_grid_cell_shows_the_same_box ()
        {
            static DataGridView Grid ()
            {
                var grid = new DataGridView { Size = new Size (240, 100), AllowUserToAddRows = false };
                grid.Columns.Add (new DataGridViewCheckBoxColumn { Width = 80 });
                grid.Rows.Add (true);
                grid.Rows.Add (false);
                return grid;
            }

            using var plain = Render (Grid ());
            Assert.Equal (0, Count (plain, Fill));

            Theme.LoadFromCss ("CheckBox::indicator { background-color: #fe017f; color: #01fe7f; border-color: #017ffe; }");
            using var themed = Render (Grid ());
            using var box = Render (Check ());

            // Exactly the fill a CheckBox has, so the same shape and size and not only the colour.
            Assert.Equal (Count (box, Fill), Count (themed, Fill));
            Assert.True (Count (themed, Outline) > 0);
        }

        [Fact]
        public void A_scope_draws_its_own ()
        {
            var scope = new ThemeScope ();
            scope.LoadFromCss ("CheckBox::indicator { background-color: #fe017f; } ProgressBar::fill { background-color: #fe017f; }");

            using var check_inside = Render (Check (), scope);
            using var check_outside = Render (Check ());
            using var bar_inside = Render (Bar (), scope);
            using var bar_outside = Render (Bar ());

            Assert.True (Count (check_inside, Fill) > 0);
            Assert.Equal (0, Count (check_outside, Fill));
            Assert.True (Count (bar_inside, Fill) > 0);
            Assert.Equal (0, Count (bar_outside, Fill));
        }

        // ---- progress bars -------------------------------------------------------------------------------

        // The runs of the fill colour along the middle of the bar: one per block, or one for a solid fill.
        private static int Runs (SKBitmap bitmap)
        {
            var y = Enumerable.Range (Top, bitmap.Height - Top).First (row => Row (bitmap, row).Contains (Fill)) + 8;
            var row = Row (bitmap, y).ToArray ();
            return Enumerable.Range (1, row.Length - 1).Count (x => row[x] == Fill && row[x - 1] != Fill);
        }

        private static IEnumerable<SKColor> Row (SKBitmap bitmap, int y) => Enumerable.Range (0, bitmap.Width).Select (x => bitmap.GetPixel (x, y));

        [Theory]
        [InlineData ("background-color: #fe017f", false)]
        [InlineData ("background-color: #fe017f; border-radius: 0", true)]
        [InlineData ("background-color: #fe017f; border-radius: 4px", true)]
        public void A_radius_draws_one_solid_bar (string declarations, bool solid)
        {
            Theme.LoadFromCss ("ProgressBar::fill { " + declarations + "; }");
            using var bitmap = Render (Bar ());
            Assert.Equal (solid, Runs (bitmap) == 1);
        }

        [Fact]
        public void The_solid_fill_is_rounded_and_grows_with_the_value ()
        {
            Theme.LoadFromCss ("ProgressBar::fill { background-color: #fe017f; border-radius: 0; }");
            using var square = Render (Bar ());
            Theme.LoadFromCss ("ProgressBar::fill { background-color: #fe017f; border-radius: 6px; }");
            using var round = Render (Bar ());
            using var more = Render (Bar (90));
            using var none = Render (Bar (0));

            Assert.True (Count (square, Fill) > Count (round, Fill));
            Assert.True (Count (more, Fill) > Count (round, Fill));
            Assert.Equal (0, Count (none, Fill));
        }

        [Fact]
        public void The_bars_own_fore_color_wins ()
        {
            Theme.LoadFromCss ("ProgressBar::fill { background-color: #fe017f; border-radius: 4px; }");
            var bar = Bar ();
            bar.ForeColor = Color.FromArgb (1, 254, 127);
            using var bitmap = Render (bar);
            Assert.Equal (0, Count (bitmap, Fill));
            Assert.True (Count (bitmap, Mark) > 0);
        }

        // ---- the built-in themes that use them -----------------------------------------------------------

        [Theory]
        [InlineData (BuiltInTheme.Light, false)]
        [InlineData (BuiltInTheme.Dark, false)]
        [InlineData (BuiltInTheme.Classic, false)]
        [InlineData (BuiltInTheme.SoftLight, true)]
        [InlineData (BuiltInTheme.SoftDark, true)]
        [InlineData (BuiltInTheme.NeutralLight, true)]
        [InlineData (BuiltInTheme.NeutralDark, true)]
        public void Only_the_soft_and_neutral_themes_change_the_shapes (BuiltInTheme theme, bool changes)
        {
            Theme.SetBuiltInTheme (theme);
            Assert.Equal (changes, CheckBox.DefaultIndicatorStyle.BackgroundColor is not null);
            Assert.Equal (changes, RadioButton.DefaultIndicatorStyle.BackgroundColor is not null);
            Assert.Equal (changes, ProgressBar.DefaultFillStyle.Border.Radius is not null);
        }

        [Theory]
        [InlineData (BuiltInTheme.SoftLight)]
        [InlineData (BuiltInTheme.SoftDark)]
        [InlineData (BuiltInTheme.NeutralLight)]
        [InlineData (BuiltInTheme.NeutralDark)]
        public void Hovering_a_soft_or_neutral_button_does_not_use_the_accent (BuiltInTheme theme)
        {
            Theme.SetBuiltInTheme (theme);
            var hover = Button.DefaultStyleHover;
            Assert.NotEqual (Button.DefaultStyle.GetBackgroundColor (), hover.GetBackgroundColor ());
            Assert.NotEqual (Theme.AccentColor.ToArgb (), hover.GetBackgroundColor ().ToArgb ());
            Assert.NotEqual (Theme.AccentColor.ToArgb (), hover.Border.GetColor ().ToArgb ());
        }
    }
}
