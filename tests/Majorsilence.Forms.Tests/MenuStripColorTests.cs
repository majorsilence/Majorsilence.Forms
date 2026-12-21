using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // #824: a MenuStrip's BackColor and ForeColor, and its items', show under the theme's look and under upstream's
    // (an app that chose its font). Upstream shades the bar only where it has no BackColor of its own, and an
    // explicit ForeColor holds while an item is hovered.
    [Collection ("Headless")]
    public class MenuStripColorTests
    {
        private static readonly SKColor Navy = new SKColor (0, 0, 128);

        // Renders a form 500 x 300 with a menu bar, the first item hovered on request, and counts the pixels of a
        // colour in the first item's box; also answers the pixel at the bar's far end, clear of any item.
        private static (int inItem, SKColor bar) Paint (bool chooseFont, SKColor count, Action<MenuStrip, ToolStripMenuItem> colour, bool hover = false)
        {
            if (chooseFont)
                Application.SetDefaultFont (new Majorsilence.Forms.Drawing.Font ("Segoe UI", 9f));

            HeadlessRenderer.Use ();
            var strip = new MenuStrip ();
            var item = new ToolStripMenuItem ("WWWWWW");
            strip.Items.Add (item);
            strip.Items.Add (new ToolStripMenuItem ("Edit"));
            colour (strip, item);

            var form = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size (500, 300) };
            form.Controls.Add (strip);

            try {
                form.Show ();
                HeadlessRenderer.CapturePng (form, 500, 300);   // a strip lays its items out when it paints

                if (hover)
                    HeadlessRenderer.MouseMove (form, item.Bounds.Left + item.Bounds.Width / 2, item.Bounds.Top + item.Bounds.Height / 2);

                Assert.Equal (hover, item.Hovered);

                using var bitmap = SKBitmap.Decode (HeadlessRenderer.CapturePng (form, 500, 300));
                var scale = bitmap.Width / 500f;
                var matches = 0;

                for (var y = (int) (item.Bounds.Top * scale); y < item.Bounds.Bottom * scale; y++)
                    for (var x = (int) (item.Bounds.Left * scale); x < item.Bounds.Right * scale; x++)
                        if (Near (count, bitmap.GetPixel (x, y)))
                            matches++;

                return (matches, bitmap.GetPixel (bitmap.Width - 3, (int) (strip.Height * scale / 2)));
            } finally {
                form.Close ();
                form.Dispose ();
                Application.SetDefaultFont (null!);
            }
        }

        private static bool Near (SKColor a, SKColor b)
            => Math.Abs (a.Red - b.Red) < 40 && Math.Abs (a.Green - b.Green) < 40 && Math.Abs (a.Blue - b.Blue) < 40;

        [Theory]
        [InlineData (false)]
        [InlineData (true)]
        public void The_strips_BackColor_fills_the_bar_and_shows_behind_its_items (bool chooseFont)
        {
            var (inItem, bar) = Paint (chooseFont, Navy, (strip, _) => strip.BackColor = Color.Navy);

            Assert.Equal (Navy, bar);
            Assert.True (inItem > 0, "the item covers the strip's BackColor");
        }

        [Theory]
        [InlineData (false, false)]
        [InlineData (false, true)]
        [InlineData (true, false)]
        [InlineData (true, true)]
        public void The_strips_ForeColor_colours_item_text (bool chooseFont, bool hover)
        {
            Assert.Equal (0, Paint (chooseFont, SKColors.Red, (_, _) => { }, hover).inItem);
            Assert.True (Paint (chooseFont, SKColors.Red, (strip, _) => strip.ForeColor = Color.Red, hover).inItem > 0);
        }

        [Theory]
        [InlineData (false)]
        [InlineData (true)]
        public void An_items_own_colours_win_over_the_strips (bool chooseFont)
        {
            void Colour (MenuStrip strip, ToolStripMenuItem item)
            {
                strip.BackColor = Color.Navy;
                strip.ForeColor = Color.Lime;
                item.BackColor = Color.Yellow;
                item.ForeColor = Color.Red;
            }

            Assert.True (Paint (chooseFont, SKColors.Yellow, Colour).inItem > 0);
            Assert.True (Paint (chooseFont, SKColors.Red, Colour).inItem > 0);
            Assert.Equal (0, Paint (chooseFont, Navy, Colour).inItem);
            Assert.Equal (0, Paint (chooseFont, SKColors.Lime, Colour).inItem);
        }

        [Theory]
        [InlineData (false)]
        [InlineData (true)]
        public void A_disabled_item_keeps_the_disabled_text_colour (bool chooseFont)
            => Assert.Equal (0, Paint (chooseFont, SKColors.Red, (strip, item) => { strip.ForeColor = Color.Red; item.Enabled = false; }).inItem);
    }
}
