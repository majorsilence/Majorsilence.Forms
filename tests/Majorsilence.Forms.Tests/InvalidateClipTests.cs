using System.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // EVT-17: Invalidate (rect) narrows the next paint.
    [Collection ("Headless")]
    public class InvalidateClipTests
    {
        private sealed class Probe : Control
        {
            public Rectangle Clip;
            public Color Fill = Color.Red;

            protected override void OnPaint (PaintEventArgs e)
            {
                Clip = e.ClipRectangle;
                e.Graphics.FillRectangle (new Majorsilence.Forms.Drawing.SolidBrush (Fill), new Rectangle (0, 0, Width, Height));
            }
        }

        private static (Form, Probe) Create ()
        {
            HeadlessRenderer.Use ();
            var form = new Form { Size = new Size (300, 200) };
            var probe = new Probe { Bounds = new Rectangle (10, 10, 100, 80) };
            form.Controls.Add (probe);
            form.Show ();
            probe.Invalidate ();
            probe.Update ();
            return (form, probe);
        }

        [Fact]
        public void The_clip_is_the_union_of_what_was_invalidated ()
        {
            var (form, probe) = Create ();
            using var owned = form;
            Assert.Equal (new Rectangle (0, 0, 100, 80), probe.Clip);

            probe.Invalidate (new Rectangle (10, 10, 5, 5));
            probe.Invalidate (new Rectangle (30, 20, 10, 10));
            probe.Update ();

            Assert.Equal (new Rectangle (10, 10, 30, 20), probe.Clip);
        }

        [Fact]
        public void Pixels_outside_the_rectangle_are_kept ()
        {
            var (form, probe) = Create ();
            using var owned = form;

            probe.Fill = Color.Blue;
            probe.Invalidate (new Rectangle (0, 0, 10, 10));
            probe.Update ();

            var scale = probe.ScaledSize.Width / (float)probe.Width;
            var pixels = probe.GetBackBuffer ();
            Assert.Equal (0xFF0000FFu, (uint)pixels.GetPixel ((int)(5 * scale), (int)(5 * scale)));
            Assert.Equal (0xFFFF0000u, (uint)pixels.GetPixel ((int)(50 * scale), (int)(50 * scale)));
        }

        [Fact]
        public void A_full_invalidate_wins_over_a_partial_one ()
        {
            var (form, probe) = Create ();
            using var owned = form;

            probe.Invalidate (new Rectangle (10, 10, 5, 5));
            probe.Invalidate ();
            probe.Invalidate (new Rectangle (10, 10, 5, 5));
            probe.Update ();

            Assert.Equal (new Rectangle (0, 0, 100, 80), probe.Clip);
        }
    }
}
