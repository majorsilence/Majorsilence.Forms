using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // FRM-38: Form.TransparencyKey.
    [Collection ("Headless")]
    public class TransparencyKeyTests
    {
        private static SKBitmap Capture (Form form) => SKBitmap.Decode (form.CapturePng ());

        [Fact]
        public void The_key_colour_is_see_through_and_other_colours_are_not ()
        {
            HeadlessRenderer.Use ();
            using var form = new Form { Size = new Size (200, 150), BackColor = Color.Magenta };
            var panel = new Panel { Bounds = new Rectangle (20, 20, 60, 40), BackColor = Color.Blue };
            form.Controls.Add (panel);
            form.Show ();

            var scale = (float)form.Scaling;

            using (var before = Capture (form))
                Assert.Equal (255, before.GetPixel (before.Width - (int)(10 * scale), before.Height - (int)(10 * scale)).Alpha);

            form.TransparencyKey = Color.Magenta;

            using var after = Capture (form);
            Assert.Equal (0, after.GetPixel (after.Width - (int)(10 * scale), after.Height - (int)(10 * scale)).Alpha);
            Assert.Equal ((int)(60 * scale) * (int)(40 * scale), Array.FindAll (after.Pixels, p => p == SKColors.Blue).Length);
        }
    }
}
