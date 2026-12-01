using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // An image's pixels are logical units, the same as the control holding it: a 16x16 icon on a button
    // is 16 logical pixels, so on a 2x (Retina) display it covers 32 device pixels, as the button does.
    // The button and picture box scaled while their images were drawn at their raw pixel size, so every
    // image came out half size on a Retina display (#735).
    [Collection ("Headless")]
    public class ImageScalingTests
    {
        public ImageScalingTests () => HeadlessRenderer.Use ();

        // The headless backend reads its display factor from MF_HEADLESS_SCALE on every query. Restores the
        // previous value so the CI leg that runs the whole suite at 2x keeps its setting.
        private sealed class DisplayScale : IDisposable
        {
            private readonly string? previous = Environment.GetEnvironmentVariable ("MF_HEADLESS_SCALE");

            public DisplayScale (double scale)
                => Environment.SetEnvironmentVariable ("MF_HEADLESS_SCALE", scale.ToString (System.Globalization.CultureInfo.InvariantCulture));

            public void Dispose () => Environment.SetEnvironmentVariable ("MF_HEADLESS_SCALE", previous);
        }

        private static Majorsilence.Forms.Drawing.Bitmap Solid (int width, int height)
        {
            var bitmap = new Majorsilence.Forms.Drawing.Bitmap (width, height);
            using (var g = Majorsilence.Forms.Drawing.Graphics.FromImage (bitmap))
                g.Clear (Color.Red);
            return bitmap;
        }

        private static bool IsRed (SKColor c) => c.Red > 200 && c.Green < 60 && c.Blue < 60;

        // The width of the red run through row y, in device pixels.
        private static int RedRun (SKBitmap surface, int y)
        {
            var run = 0;
            for (var x = 0; x < surface.Width; x++)
                if (IsRed (surface.GetPixel (x, y)))
                    run++;
            return run;
        }

        [Theory]
        [InlineData (1.0)]
        [InlineData (2.0)]
        public void A_button_lays_its_image_out_at_the_image_size_times_the_display_scale (double scale)
        {
            using var _ = new DisplayScale (scale);
            using var form = new Form { Width = 300, Height = 200 };
            using var image = Solid (16, 16);
            var button = new Button { Size = new Size (120, 40), Image = image };
            form.Controls.Add (button);

            var layout = Majorsilence.Forms.Layout.TextImageLayoutEngine.Layout (button);

            Assert.Equal (scale, button.Scaling);
            Assert.Equal (new Size ((int) (16 * scale), (int) (16 * scale)), layout.ImageBounds.Size);
        }

        [Fact]
        public void A_button_image_covers_the_same_share_of_the_button_at_2x_as_at_1x ()
        {
            using var image = Solid (16, 16);

            int RunAt (double scale)
            {
                using var _ = new DisplayScale (scale);
                using var form = new Form { Width = 300, Height = 200 };
                var button = new Button { Size = new Size (120, 40), Image = image };
                form.Controls.Add (button);

                using var surface = PaintSurface.Render (button);
                return RedRun (surface, surface.Height / 2);
            }

            Assert.Equal (16, RunAt (1.0));
            Assert.Equal (32, RunAt (2.0));
        }

        [Theory]
        [InlineData (PictureBoxSizeMode.Normal)]
        [InlineData (PictureBoxSizeMode.CenterImage)]
        [InlineData (PictureBoxSizeMode.AutoSize)]
        public void A_picture_box_draws_its_image_at_the_image_size_times_the_display_scale (PictureBoxSizeMode mode)
        {
            using var _ = new DisplayScale (2.0);
            using var form = new Form { Width = 300, Height = 200 };
            using var image = Solid (20, 10);
            var box = new PictureBox { Size = new Size (100, 60), SizeMode = mode, Image = image };
            form.Controls.Add (box);

            using var surface = PaintSurface.Render (box);

            // Through the middle of the image, wherever the mode put it.
            var row = mode == PictureBoxSizeMode.CenterImage ? surface.Height / 2 : 10;
            Assert.Equal (40, RedRun (surface, row));
        }

        [Fact]
        public void An_AutoSize_picture_box_is_filled_by_its_image_at_2x ()
        {
            // AutoSize sizes the box from the image's pixels in logical units; the image has to fill it.
            using var _ = new DisplayScale (2.0);
            using var form = new Form { Width = 300, Height = 200 };
            using var image = Solid (20, 10);
            var box = new PictureBox { SizeMode = PictureBoxSizeMode.AutoSize, Image = image };
            form.Controls.Add (box);

            using var surface = PaintSurface.Render (box);

            Assert.Equal (new Size (20, 10), box.Size);
            Assert.True (IsRed (surface.GetPixel (surface.Width - 2, surface.Height - 2)),
                "the bottom-right corner of the AutoSize box is not covered by its image");
        }
    }
}
