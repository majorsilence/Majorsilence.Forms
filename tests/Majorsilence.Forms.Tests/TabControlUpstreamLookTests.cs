using System.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // A ported WinForms app (one that chose its font with Application.SetDefaultFont) gets WinForms'
    // themed tab control: tabs sized to caption and TabControl.Padding (6, 3 by default) starting 2px in,
    // and the page at upstream's DisplayRectangle (4, row + 4, width - 8, height - row - 8). The theme's
    // edge-to-edge page put every control on a tab page 4px left of where the designer placed it.
    [Collection ("Headless")]
    public class TabControlUpstreamLookTests
    {
        private static void WithChosenFont (bool choose, System.Action<TabControl> check, System.Action<TabControl>? configure = null)
        {
            try {
                if (choose)
                    Application.SetDefaultFont (new Majorsilence.Forms.Drawing.Font (Control.DefaultFont.Name, 9f));

                HeadlessRenderer.Use ();
                using var form = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size (400, 300) };
                var tabs = new TabControl { Location = new Point (10, 10), Size = new Size (300, 200) };
                tabs.TabPages.Add (new TabPage ("General"));
                tabs.TabPages.Add (new TabPage ("Maps"));
                configure?.Invoke (tabs);
                form.Controls.Add (tabs);
                form.Show ();
                HeadlessRenderer.CapturePng (form, 400, 300);

                check (tabs);
            } finally {
                Application.SetDefaultFont (null!);
            }
        }

        [Fact]
        public void The_page_sits_at_upstream_s_display_rectangle ()
            => WithChosenFont (true, tabs => {
                var row = tabs.GetTabRect (0);
                Assert.Equal (new Point (2, 2), row.Location);
                Assert.Equal (tabs.Font.Height + 4, row.Height);   // 20px for Segoe UI 9pt

                var top = row.Bottom + 2;
                Assert.Equal (new Rectangle (4, top, 300 - 8, 200 - top - 4), tabs.TabPages[0].Bounds);
            });

        [Fact]
        public void With_the_tabs_below_the_page_sits_at_upstream_s_display_rectangle ()
            => WithChosenFont (true, tabs => {
                // Mirrored: the page is inset 4px from the frame's top and sides and ends above the strip.
                // Bottom tabs kept the theme's edge-to-edge page, so every control on one sat 4px left.
                var row = tabs.GetTabRect (0);
                Assert.Equal (tabs.Font.Height + 4, row.Height);

                var strip = row.Height + 4;
                Assert.Equal (new Rectangle (4, 4, 300 - 8, 200 - strip - 4), tabs.TabPages[0].Bounds);
                Assert.Equal (200 - strip, tabs.TabStrip.Top);
            }, tabs => tabs.Alignment = TabAlignment.Bottom);

        [Fact]
        public void With_the_tabs_below_the_selected_tab_opens_up_into_the_page ()
        {
            // As upstream draws it: the frame's bottom edge runs along the top of the strip, and the
            // selected tab covers it so the tab and the page read as one.
            try {
                Application.SetDefaultFont (new Majorsilence.Forms.Drawing.Font (Control.DefaultFont.Name, 9f));
                HeadlessRenderer.Use ();
                using var form = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size (400, 300) };
                var tabs = new TabControl { Location = new Point (0, 0), Size = new Size (300, 200), Alignment = TabAlignment.Bottom };
                tabs.TabPages.Add (new TabPage ("General"));
                tabs.TabPages.Add (new TabPage ("Maps"));
                form.Controls.Add (tabs);
                form.Show ();

                using var bitmap = SkiaSharp.SKBitmap.Decode (HeadlessRenderer.CapturePng (form, 400, 300));
                var scale = bitmap.Width / 400f;
                var strip_top = tabs.TabStrip.Top;
                var selected = tabs.GetTabRect (0);
                var other = tabs.GetTabRect (1);
                var edge_y = (int) ((strip_top + 1.5f) * scale);

                // The frame edge shows above the unselected tab, and not above the selected one.
                Assert.Equal (TabControl.UpstreamTabBorder.ToSKColor (), bitmap.GetPixel ((int) ((other.Left + other.Width / 2) * scale), edge_y));
                Assert.Equal (TabControl.UpstreamSelectedTabFill.ToSKColor (), bitmap.GetPixel ((int) ((selected.Left + selected.Width / 2) * scale), edge_y));
            } finally {
                Application.SetDefaultFont (null!);
            }
        }

        [Fact]
        public void A_tab_is_as_wide_as_its_caption_and_the_default_padding ()
            => WithChosenFont (true, tabs => {
                Assert.Equal (TabWidth (tabs, "General", 6), tabs.GetTabRect (0).Width);
                Assert.Equal (new Point (0, 0), tabs.Padding);   // the property keeps what was set
            });

        [Fact]
        public void A_padding_set_by_the_designer_is_used ()
            => WithChosenFont (true, tabs => {
                Assert.Equal (TabWidth (tabs, "General", 10), tabs.GetTabRect (0).Width);
            }, tabs => tabs.Padding = new Point (10, 3));

        // The caption as the strip measures it, at the device font size (a ported app's text is on GDI's pixel grid,
        // where 18px text is not one and a half times 12px text), with the padding either side, back in logical units.
        private static int TabWidth (TabControl tabs, string caption, int padding)
        {
            var strip = tabs.TabStrip;
            var width = TextMeasurer.MeasureText (caption, strip.GetEffectiveFont (), strip.LogicalToDeviceUnits (strip.GetEffectiveFontSize ())).Width;
            return strip.DeviceToLogicalUnits ((int) System.Math.Ceiling (width) + (2 * strip.LogicalToDeviceUnits (padding)));
        }

        [Theory]
        [InlineData (false)]
        [InlineData (true)]
        public void A_tab_is_as_wide_at_every_display_scale (bool choose)
        {
            // The strip lays its tabs out in logical units, but measured them at the device font size,
            // so at scale 2 every tab was twice as wide -- drawn, hit-tested and reported by GetTabRect.
            // UiScale multiplies into the gate's own scale, so this fails in every CI shape, not only the
            // MF_HEADLESS_SCALE=2 one.
            int WidthAt (double scale)
            {
                var original = Application.UiScale;
                try {
                    Application.UiScale = scale;
                    var width = 0;
                    WithChosenFont (choose, tabs => width = tabs.GetTabRect (0).Width);
                    return width;
                } finally {
                    Application.UiScale = original;
                }
            }

            // A ported app's text is on GDI's pixel grid, where each glyph's advance is rounded to a whole device pixel
            // at each size: up to half a logical pixel per glyph at scale 1 and a quarter at scale 2. Without a font the
            // advances are linear, so only the tab's own rounding remains.
            var single = WidthAt (1);
            var slack = choose ? (int) System.Math.Ceiling (0.75 * "General".Length) + 1 : 1;
            Assert.InRange (WidthAt (2), single - slack, single + slack);
        }

        [Fact]
        public void Without_a_chosen_font_the_page_fills_the_control_under_the_strip ()
            => WithChosenFont (false, tabs => {
                Assert.Equal (0, tabs.TabPages[0].Left);
                Assert.Equal (300, tabs.TabPages[0].Width);
            });
    }
}
