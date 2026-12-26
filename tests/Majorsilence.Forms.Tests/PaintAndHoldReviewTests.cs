using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // Review findings on the repeat, clipped-paint and keyed-frame work (#869).
    [Collection ("Headless")]
    public class PaintAndHoldReviewTests
    {
        private static MouseEventArgs Press () => new (MouseButtons.Left, 1, 2, 2, 0);

        private static (NumericUpDown, Control) Spinner ()
        {
            var box = new NumericUpDown { Width = 100, Height = 24 };
            box.PerformLayout ();
            return (box, box.Controls[0]);
        }

        [Fact]
        public void Disabling_ends_the_hold ()
        {
            var (box, buttons) = Spinner ();
            buttons.RaiseMouseDown (Press ());

            box.Enabled = false;

            Assert.Null (box.RepeatTimer);
        }

        [Fact]
        public void Losing_capture_ends_the_hold ()
        {
            var (box, buttons) = Spinner ();
            buttons.RaiseMouseDown (Press ());
            buttons.Capture = true;

            new Control ().Capture = true;

            Assert.Null (box.RepeatTimer);
        }

        [Fact]
        public void A_MouseDown_handler_that_disposes_starts_no_hold ()
        {
            var (box, buttons) = Spinner ();
            box.MouseDown += (_, _) => box.Dispose ();

            buttons.RaiseMouseDown (Press ());

            Assert.Null (box.RepeatTimer);
        }

        private sealed class Painter : Control
        {
            public Rectangle Clip;
            public Action? During;

            protected override void OnPaint (PaintEventArgs e)
            {
                Clip = e.ClipRectangle;
                During?.Invoke ();
            }
        }

        private static (Form, Painter) Shown ()
        {
            HeadlessRenderer.Use ();
            var form = new Form { Size = new Size (300, 200) };
            var painter = new Painter { Bounds = new Rectangle (10, 10, 100, 80) };
            form.Controls.Add (painter);
            form.Show ();
            painter.Invalidate ();
            painter.Update ();
            return (form, painter);
        }

        [Fact]
        public void A_paint_that_throws_is_followed_by_a_whole_one ()
        {
            var (form, painter) = Shown ();
            using var owned = form;
            painter.During = () => throw new InvalidOperationException ();
            painter.Invalidate ();
            Assert.Throws<InvalidOperationException> (painter.Update);

            painter.During = null;
            painter.Invalidate (new Rectangle (0, 0, 5, 5));
            painter.Update ();

            Assert.Equal (new Rectangle (0, 0, 100, 80), painter.Clip);
        }

        [Fact]
        public void A_child_changed_during_a_clipped_paint_reaches_the_parent ()
        {
            var (form, painter) = Shown ();
            using var owned = form;
            var child = new Panel { Bounds = new Rectangle (50, 40, 20, 20), BackColor = Color.Red };
            painter.Controls.Add (child);
            painter.Invalidate ();
            painter.Update ();

            painter.During = () => { painter.During = null; child.BackColor = Color.Blue; };
            painter.Invalidate (new Rectangle (0, 0, 5, 5));
            painter.Update ();
            painter.Update ();

            var scale = painter.ScaledSize.Width / (float)painter.Width;
            Assert.Equal (0xFF0000FFu, (uint)painter.GetBackBuffer ().GetPixel ((int)(60 * scale), (int)(50 * scale)));
        }

        [Fact]
        public void A_nested_paint_leaves_the_outer_one_its_frame ()
        {
            HeadlessRenderer.Use ();
            using var form = new Form { Size = new Size (200, 150), TransparencyKey = Color.Magenta };
            var painter = new Painter { Bounds = new Rectangle (10, 10, 50, 40) };
            form.Controls.Add (painter);
            form.Show ();
            form.CapturePng ();
            var heldUnderOuterPaint = false;

            // The nested paint finds no key, and used to free the buffer the outer one was drawing into.
            painter.During = () => {
                painter.During = null;
                form.TransparencyKey = Color.Empty;
                form.CapturePng ();
                heldUnderOuterPaint = form.HoldsKeyedFrame;
            };

            painter.Invalidate ();
            form.CapturePng ();

            Assert.True (heldUnderOuterPaint);
        }

        [Fact]
        public void Disposing_a_keyed_form_releases_its_frame ()
        {
            HeadlessRenderer.Use ();
            var form = new Form { Size = new Size (200, 150), TransparencyKey = Color.Magenta };
            form.Show ();
            form.CapturePng ();
            Assert.True (form.HoldsKeyedFrame);

            form.Dispose ();

            Assert.False (form.HoldsKeyedFrame);
        }
    }
}
