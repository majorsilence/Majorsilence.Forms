using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // The built-in themes: token-only palettes, and FlatLight / FlatDark, which carry control rules as well.
    [Collection ("Headless")]
    public class BuiltInThemeTests : IDisposable
    {
        public BuiltInThemeTests () => Theme.SetBuiltInTheme (BuiltInTheme.Light);

        public void Dispose ()
        {
            GC.SuppressFinalize (this);
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        [Theory]
        [InlineData (BuiltInTheme.FlatLight)]
        [InlineData (BuiltInTheme.FlatDark)]
        public void Sets_control_rules_and_the_next_built_in_clears_them (BuiltInTheme theme)
        {
            var plain = Button.DefaultStyle.Border.GetRadius ();

            Theme.SetBuiltInTheme (theme);
            Assert.True (Button.DefaultStyle.Border.GetRadius () > plain);
            Assert.Equal (theme.ToString (), Assert.Single (Theme.CurrentStyleSheets).Name);
            Assert.Empty (Theme.CurrentStyleSheets[0].Diagnostics);

            Theme.SetBuiltInTheme (BuiltInTheme.Light);
            Assert.Equal (plain, Button.DefaultStyle.Border.GetRadius ());
            Assert.Empty (Theme.CurrentStyleSheets);
        }

        [Theory]
        [InlineData (BuiltInTheme.Dark)]
        [InlineData (BuiltInTheme.Classic)]
        [InlineData (BuiltInTheme.Aero)]
        [InlineData (BuiltInTheme.PointOfSale)]
        [InlineData (BuiltInTheme.HotDog)]
        public void A_palette_sets_every_colour_and_is_not_a_current_stylesheet (BuiltInTheme theme)
        {
            // A colour the palette forgot would keep whatever the previous theme left there.
            var colours = ThemeCssReference.Tokens.Where (t => t.Kind == ThemeCssValueKind.Color).ToArray ();
            Theme.LoadFromCss (":root {" + string.Concat (colours.Select (t => $"{t.Name}: #ff01fe;")) + "}");

            Theme.SetBuiltInTheme (theme);

            Assert.All (colours, t => Assert.NotEqual ("#ff01fe", Theme.FormatTokenValue (t)));
            Assert.Empty (Theme.CurrentStyleSheets);

            var scope = new ThemeScope ();
            scope.SetBuiltInTheme (theme);
            Assert.All (colours, t => Assert.True (scope.IsSet (t.PropertyName)));
            Assert.Empty (scope.CurrentStyleSheets);
        }

        [Fact]
        public void The_default_theme_is_unchanged ()
        {
            Theme.SetBuiltInTheme (BuiltInTheme.Default);
            Assert.Empty (Theme.CurrentStyleSheets);
        }

        [Fact]
        public void The_two_share_every_rule_and_differ_in_colour ()
        {
            Theme.SetBuiltInTheme (BuiltInTheme.FlatLight);
            var light = Theme.CurrentStyleSheets[0].Rules.Select (r => r.Selector.ToString ()).ToArray ();
            var lightBackground = Theme.BackgroundColor;
            var lightText = Theme.ForegroundColor;

            Theme.SetBuiltInTheme (BuiltInTheme.FlatDark);
            Assert.Equal (light, Theme.CurrentStyleSheets[0].Rules.Select (r => r.Selector.ToString ()));
            Assert.True (Luminance (lightBackground) > Luminance (lightText));
            Assert.True (Luminance (Theme.BackgroundColor) < Luminance (Theme.ForegroundColor));
        }

        [Theory]
        [InlineData (BuiltInTheme.FlatLight)]
        [InlineData (BuiltInTheme.FlatDark)]
        public void Text_meets_WCAG_AA_contrast (BuiltInTheme theme)
        {
            Theme.SetBuiltInTheme (theme);

            foreach (var surface in new[] { Theme.BackgroundColor, Theme.ControlLowColor, Theme.ControlMidColor, Theme.ControlHighlightLowColor, Theme.ControlHighlightMidColor })
                Assert.True (Contrast (Theme.ForegroundColor, surface) >= 4.5, $"text on {surface}");

            Assert.True (Contrast (Theme.ForegroundColorOnAccent, Theme.AccentColor) >= 4.5, "text on the accent");
            Assert.True (Contrast (Theme.AccentColor, Theme.BackgroundColor) >= 4.5, "a link on the window");
        }

        [Fact]
        public void A_token_set_afterwards_reaches_the_rules ()
        {
            Theme.SetBuiltInTheme (BuiltInTheme.FlatLight);
            Theme.AccentColor = Color.FromArgb (1, 2, 3);
            Assert.Equal (Color.FromArgb (1, 2, 3).ToArgb (), LinkLabel.DefaultStyle.GetForegroundColor ().ToArgb ());
        }

        [Fact]
        public void A_stylesheet_extending_one_keeps_its_rules_and_overrides_them ()
        {
            Theme.SetBuiltInTheme (BuiltInTheme.FlatDark);
            var background = Theme.BackgroundColor;
            Theme.SetBuiltInTheme (BuiltInTheme.Light);

            Theme.LoadFromCss ("@theme Mine extends FlatDark; Button { border-radius: 11px; }");

            Assert.Equal (background, Theme.BackgroundColor);
            Assert.Equal (11, Button.DefaultStyle.Border.GetRadius ());
            Assert.Equal (4, TextBox.DefaultStyle.Border.GetRadius ());
            Assert.Equal (new[] { "FlatDark", "Mine" }, Theme.CurrentStyleSheets.Select (s => s.Name));
        }

        [Fact]
        public void An_XML_theme_can_be_based_on_one ()
        {
            Theme.LoadFromXml ("<Theme base='FlatLight'><AccentColor>4,4,4</AccentColor></Theme>");
            Assert.Equal (4, TextBox.DefaultStyle.Border.GetRadius ());
            Assert.Equal (Color.FromArgb (4, 4, 4).ToArgb (), Theme.AccentColor.ToArgb ());
        }

        [Fact]
        public void A_scope_can_use_one_alone_or_as_a_base ()
        {
            var scope = new ThemeScope ();
            var application = Theme.BackgroundColor;

            scope.SetBuiltInTheme (BuiltInTheme.FlatDark);
            Assert.Equal ("FlatDark", Assert.Single (scope.CurrentStyleSheets).Name);
            Assert.NotEqual (application, scope.BackgroundColor);
            Assert.Equal (application, Theme.BackgroundColor);
            var background = scope.BackgroundColor;

            scope.LoadFromCss ("@theme Mine extends FlatDark; Button { border-radius: 11px; }");
            Assert.Equal (new[] { "FlatDark", "Mine" }, scope.CurrentStyleSheets.Select (s => s.Name));
            Assert.Equal (background, scope.BackgroundColor);

            scope.SetBuiltInTheme (BuiltInTheme.Dark);
            Assert.Empty (scope.CurrentStyleSheets);
        }

        [Fact]
        public void The_title_bar_buttons_take_the_bars_text_colour ()
        {
            HeadlessRenderer.Use ();
            Theme.LoadFromCss ("FormTitleBar { background-color: #ffffff; color: #ff00ff; }");
            Assert.True (CountPixels (new Control (), Color.Magenta) > 0);
        }

        [Theory]
        [InlineData (BuiltInTheme.Classic, true)]       // the heading is white, as text on the accent is
        [InlineData (BuiltInTheme.FlatLight, true)]
        [InlineData (BuiltInTheme.FlatDark, true)]
        [InlineData (BuiltInTheme.PointOfSale, false)]  // amber: text on the accent (black) is the readable one
        public void The_month_calendar_heading_takes_the_readable_text_colour (BuiltInTheme theme, bool usesForeground)
        {
            HeadlessRenderer.Use ();
            Theme.SetBuiltInTheme (theme);

            // Nothing else in the calendar paints in the on-accent colour, once it is made unmistakable by a hair.
            var onAccent = Nudge (Theme.ForegroundColorOnAccent);
            Theme.ForegroundColorOnAccent = onAccent;
            var painted = CountPixels (new MonthCalendar (), onAccent) > 0;

            Assert.Equal (!usesForeground, painted);
        }

        private static Color Nudge (Color c) => Color.FromArgb (c.R, c.G < 128 ? c.G + 1 : c.G - 1, c.B);

        // The colour's pixels in the title-bar-less rows for a calendar, or in the caption for a bare control.
        private static int CountPixels (Control control, Color color)
        {
            using var form = new Form { Size = new Size (400, 320) };
            control.SetBounds (20, 40, 260, 220);
            form.Controls.Add (control);

            HeadlessRenderer.CapturePng (form, 400, 320);
            using var bitmap = SkiaSharp.SKBitmap.Decode (HeadlessRenderer.CapturePng (form, 400, 320));
            var wanted = new SkiaSharp.SKColor (color.R, color.G, color.B);
            var (top, bottom) = control is MonthCalendar ? (60, bitmap.Height) : (0, 40);
            var count = 0;

            for (var y = top; y < bottom; y++)
                for (var x = 0; x < bitmap.Width; x++)
                    if (bitmap.GetPixel (x, y) == wanted)
                        count++;

            return count;
        }

        private static double Contrast (Color a, Color b)
        {
            var (x, y) = (Luminance (a), Luminance (b));
            return (Math.Max (x, y) + 0.05) / (Math.Min (x, y) + 0.05);
        }

        private static double Luminance (Color c)
        {
            static double Channel (byte v)
            {
                var s = v / 255.0;
                return s <= 0.04045 ? s / 12.92 : Math.Pow ((s + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Channel (c.R) + 0.7152 * Channel (c.G) + 0.0722 * Channel (c.B);
        }
    }
}
