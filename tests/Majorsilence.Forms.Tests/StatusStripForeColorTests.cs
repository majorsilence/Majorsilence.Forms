using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // StatusStripRenderer drew every text in the theme's colour, so ForeColor on a status label or on the
    // strip did nothing: the same gap ToolStripItemForeColorTests closed for the other strips.
    [Collection ("Headless")]
    public class StatusStripForeColorTests
    {
        private static int RedTextPixels (bool ported, Action<StatusStrip, ToolStripStatusLabel> colour)
            => TextPixels (ported, colour, p => p.Red > 180 && p.Green < 90 && p.Blue < 90);

        private static int TextPixels (bool ported, Action<StatusStrip, ToolStripStatusLabel> colour, Func<SKColor, bool> counts)
        {
            HeadlessRenderer.Use ();

            try {
                // A default font is what makes a strip lay itself out as upstream's does, which draws
                // through a path of its own.
                if (ported)
                    Application.SetDefaultFont (new Majorsilence.Forms.Drawing.Font ("Arial", 9f));

                var label = new ToolStripStatusLabel ("Ready and waiting");
                var strip = new StatusStrip { BackColor = Color.White };
                strip.Items.Add (label);
                colour (strip, label);

                using var form = new Form { Width = 400, Height = 200 };
                form.Controls.Add (strip);
                form.Show ();

                using var bitmap = PaintSurface.Render (strip);
                var count = 0;

                for (var y = 0; y < bitmap.Height; y++)
                    for (var x = 0; x < bitmap.Width; x++) {
                        if (counts (bitmap.GetPixel (x, y)))
                            count++;
                    }

                return count;
            } finally {
                Application.SetDefaultFont (null!);
            }
        }

        [Theory]
        [InlineData (false)]
        [InlineData (true)]
        public void Setting_the_strips_ForeColor_back_to_Empty_shows_the_text_again (bool ported)
            => Assert.True (TextPixels (ported, (strip, _) => {
                strip.ForeColor = Color.Red;
                strip.ForeColor = Color.Empty;
            }, p => p.Red < 100 && p.Green < 100 && p.Blue < 100) > 20);

        [Theory]
        [InlineData (false)]
        [InlineData (true)]
        public void The_labels_ForeColor_colours_its_text (bool ported)
            => Assert.True (RedTextPixels (ported, (_, label) => label.ForeColor = Color.Red) > 20);

        [Theory]
        [InlineData (false)]
        [InlineData (true)]
        public void The_strips_ForeColor_colours_label_text (bool ported)
            => Assert.True (RedTextPixels (ported, (strip, _) => strip.ForeColor = Color.Red) > 20);
    }
}
