using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public sealed class ChartThemeTests : IDisposable
    {
        public void Dispose () => Theme.SetBuiltInTheme (BuiltInTheme.Light);

        private static void Apply (string css)
        {
            var sheet = ThemeStyleSheet.Parse (css);
            Assert.Empty (sheet.Diagnostics);
            Theme.ApplyStyleSheet (sheet);
        }

        private static Chart Two (ChartSeriesType type = ChartSeriesType.Column)
        {
            var chart = Charts.With (type, 10, 20);
            chart.AddSeries ("Second", type, 20, 10);
            chart.Size = new Size (400, 300);
            return chart;
        }

        // A tolerance counts the antialiased pixels of thin text, which in some fonts has none of the exact colour.
        private static int Count (Chart chart, Color color, int tolerance = 0)
        {
            using var bitmap = chart.ToBitmap (chart.Size);
            var count = 0;

            for (var y = 0; y < bitmap.Height; y++)
                for (var x = 0; x < bitmap.Width; x++)
                    if (Near (bitmap.GetPixel (x, y), color, tolerance))
                        count++;

            return count;
        }

        private static bool Near (Color a, Color b, int tolerance)
            => Math.Abs (a.R - b.R) <= tolerance && Math.Abs (a.G - b.G) <= tolerance && Math.Abs (a.B - b.B) <= tolerance;

        [Fact]
        public void The_selector_finds_the_chart_and_its_style ()
        {
            var selector = ThemeCssReference.FindSelector ("Chart")!;

            // The core finds the type by name; a rename here would leave the rule pointing at nothing.
            var type = typeof (ThemeCssSelector).GetProperty ("ControlType", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            Assert.Equal (typeof (Chart), type.GetValue (selector));
            Assert.Same (selector.Style, Chart.DefaultStyle);
        }

        [Fact]
        public void A_chart_rule_sets_the_background_and_text ()
        {
            using var chart = Two ();
            Apply ("Chart { background-color: #102030; color: #fafbfc; }");

            Assert.Equal (Color.FromArgb (0x10, 0x20, 0x30), chart.BackColor);
            Assert.Equal (Color.FromArgb (0xfa, 0xfb, 0xfc), chart.ForeColor);
        }

        [Fact]
        public void A_series_part_colours_that_series_only ()
        {
            using var chart = Two ();
            var before = chart.CurrentLayout ().Bars ().Select (b => b.Color).Distinct ().ToArray ();
            Apply ("Chart::series-2 { color: #123456; }");
            var after = chart.CurrentLayout ().Bars ().Select (b => b.Color).Distinct ().ToArray ();

            Assert.Equal ([before[0], Color.FromArgb (0x12, 0x34, 0x56)], after);
        }

        [Fact]
        public void A_picture_has_the_colours_for_the_background_it_is_drawn_on ()
        {
            using var changed = Two ();
            using var fresh = Two ();
            changed.BackColor = Color.White;
            changed.ToBitmap (changed.Size).Dispose ();
            changed.BackColor = fresh.BackColor = Color.Black;
            var color = fresh.CurrentLayout ().Bars ()[0].Color;

            Assert.NotEqual (0, Count (fresh, color));
            Assert.NotEqual (0, Count (changed, color));
        }

        [Fact]
        public void A_palette_set_in_code_beats_the_theme ()
        {
            using var chart = Two ();
            chart.Palette = [Color.Red, Color.Lime];
            Apply ("Chart::series-1 { color: #123456; }");

            Assert.Equal ([Color.Red, Color.Lime], chart.CurrentLayout ().Bars ().Select (b => b.Color).Distinct ());
        }

        [Theory]
        [InlineData ("plot", "background-color")]
        [InlineData ("axis-line", "color")]
        [InlineData ("grid", "color")]
        [InlineData ("grid", "background-color")]
        [InlineData ("title", "color")]
        [InlineData ("axis", "color")]
        [InlineData ("legend", "color")]
        [InlineData ("legend", "background-color")]
        [InlineData ("reference", "color")]
        [InlineData ("annotation", "color")]
        [InlineData ("annotation", "background-color")]
        public void Each_part_property_is_painted (string part, string property)
        {
            var color = Color.FromArgb (0xff, 0x00, 0xfe);
            using var chart = Two ();
            chart.Title = "Heading";
            chart.ValueAxis.ShowStripes = true;
            chart.ValueAxis.References.AddLine (15).LineWidth = 3;
            chart.Annotations.Add (0.5, 15, "Note");

            Assert.Equal (0, Count (chart, color, 64));
            Apply ($"Chart::{part} {{ {property}: #ff00fe; }}");
            Assert.NotEqual (0, Count (chart, color, 64));
        }

        [Fact]
        public void A_sparkline_has_no_gridlines_or_axis_line ()
        {
            var color = Color.FromArgb (0xff, 0x00, 0xfe);
            using var chart = Two ();
            Apply ("Chart::grid { color: #ff00fe; background-color: #ff00fe; } Chart::axis-line { color: #ff00fe; }");
            chart.ValueAxis.ShowStripes = true;
            Assert.NotEqual (0, Count (chart, color));
            chart.Sparkline = true;
            Assert.Equal (0, Count (chart, color));
        }

        [Fact]
        public void Every_part_is_one_the_chart_reads ()
        {
            // The theory above covers all but the focus outline (ChartKeyboardTests), the crosshair (ChartCrosshairTests) and the series colours.
            var names = ThemeCssReference.FindSelector ("Chart")!.Parts.Select (p => p.Name).Where (n => !n.StartsWith ("series-", StringComparison.Ordinal));
            Assert.Equal (["title", "plot", "axis", "axis-line", "grid", "legend", "focus", "crosshair", "reference", "annotation"], names);
            Assert.Equal (8, ThemeCssReference.FindSelector ("Chart")!.Parts.Count (p => p.Name.StartsWith ("series-", StringComparison.Ordinal)));
        }

        [Fact]
        public void On_paper_a_dark_theme_is_left_out_and_a_light_one_is_not ()
        {
            var color = Color.FromArgb (0xff, 0x00, 0xfe);
            const string parts = " Chart::title { color: #ff00fe; } Chart::series-1 { color: #ff00fe; }";
            using var chart = Two ();
            chart.Title = "Heading";

            int OnPaper ()
            {
                using var bitmap = new Drawing.Bitmap (chart.Width, chart.Height);
                using (var g = Drawing.Graphics.FromImage (bitmap))
                    chart.DrawForPrint (g, chart.ClientRectangle);

                return Enumerable.Range (0, bitmap.Width * bitmap.Height).Count (i => bitmap.GetPixel (i % bitmap.Width, i / bitmap.Width).ToArgb () == color.ToArgb ());
            }

            Apply ("Chart { background-color: #ffffff; color: #000000; }" + parts);
            Assert.NotEqual (0, OnPaper ());
            Apply ("Chart { background-color: #101010; color: #ffffff; }" + parts);
            Assert.Equal (0, OnPaper ());
            Assert.NotEqual (0, Count (chart, color));   // still there on the form
        }

        [Fact]
        public void The_default_colours_follow_the_background ()
        {
            using var chart = Two ();
            chart.BackColor = Color.White;
            var light = chart.CurrentLayout ().Bars ()[0].Color;
            chart.BackColor = Color.FromArgb (0x28, 0x28, 0x28);
            var dark = chart.CurrentLayout ().Bars ()[0].Color;

            Assert.NotEqual (light, dark);
        }

        // WCAG's relative luminance, worked out here so that the chart's own arithmetic is not checking itself.
        private static double Luminance (Color color)
        {
            static double Linear (int channel)
            {
                var v = channel / 255.0;
                return v <= 0.04045 ? v / 12.92 : Math.Pow ((v + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Linear (color.R) + 0.7152 * Linear (color.G) + 0.0722 * Linear (color.B);
        }

        [Theory]
        [InlineData (0xF0)]
        [InlineData (0xFF)]
        [InlineData (0x28)]
        [InlineData (0x00)]
        public void Every_default_colour_has_three_to_one_contrast (int grey)
        {
            var background = Color.FromArgb (grey, grey, grey);

            foreach (var color in ChartColors.Palette (background)) {
                double a = Luminance (color), b = Luminance (background);
                var ratio = (Math.Max (a, b) + 0.05) / (Math.Min (a, b) + 0.05);
                Assert.True (ratio >= 3, $"{color} on {background}: {ratio:0.00}");
            }
        }

        [Fact]
        public void Changing_the_theme_repaints_a_chart_and_a_disposed_one_is_let_go ()
        {
            static WeakReference Make ()
            {
                var chart = new Chart ();
                chart.Dispose ();
                return new WeakReference (chart);
            }

            using var alive = Two ();
            var first = alive.CurrentLayout ();
            Apply ("Chart::series-1 { color: #123456; }");
            Assert.NotSame (first, alive.CurrentLayout ());

            var gone = Make ();

            for (var i = 0; i < 5 && gone.IsAlive; i++) {
                GC.Collect ();
                GC.WaitForPendingFinalizers ();
            }

            Assert.False (gone.IsAlive);
        }

        [Fact]
        public void Touching_segments_have_background_between_them ()
        {
            using var chart = Two ();
            chart.Stacking = ChartStacking.Stacked;
            chart.BackColor = Color.White;
            chart.ValueAxis.ShowGridLines = false;
            var bars = chart.CurrentLayout ().Bars ();
            var lower = bars.Single (b => b.Series == chart.Series[0] && b.Point == chart.Series[0].Points[0]);
            using var bitmap = chart.ToBitmap (chart.Size, 4);
            var x = (int) (4 * (lower.Bounds.X + lower.Bounds.Width / 2));

            Assert.Equal (Color.White.ToArgb (), bitmap.GetPixel (x, (int) (4 * (lower.Bounds.Top - 0.75f))).ToArgb ());
            Assert.Equal (lower.Color.ToArgb (), bitmap.GetPixel (x, (int) (4 * (lower.Bounds.Top + 3))).ToArgb ());
        }
    }
}
