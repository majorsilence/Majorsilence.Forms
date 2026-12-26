using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // A Paint handler that disposes or resizes what is being painted freed pixels Skia was still drawing
    // into, which ends the process (#873). A failure here is a crashed test run.
    [Collection ("Headless")]
    public class DisposeDuringPaintTests
    {
        private sealed class Painter : Control
        {
            public Action? During;

            protected override void OnPaint (PaintEventArgs e)
            {
                var during = During;
                During = null;
                during?.Invoke ();

                // Draw afterwards, as a handler that closes the form and carries on does.
                e.Graphics.FillRectangle (Majorsilence.Forms.Drawing.Brushes.Red, 0, 0, Width, Height);
            }
        }

        private static (Form Form, Panel Panel, Painter Painter, Painter Sibling) Shown ()
        {
            HeadlessRenderer.Use ();
            var form = new Form { Size = new Size (300, 200) };
            var panel = new Panel { Bounds = new Rectangle (10, 10, 200, 150) };
            var painter = new Painter { Bounds = new Rectangle (10, 10, 50, 40) };
            var sibling = new Painter { Bounds = new Rectangle (80, 10, 50, 40) };
            panel.Controls.Add (sibling);
            panel.Controls.Add (painter);
            form.Controls.Add (panel);
            form.Show ();
            form.CapturePng ();
            return (form, panel, painter, sibling);
        }

        [Theory]
        [InlineData ("form")]
        [InlineData ("parent")]
        [InlineData ("self")]
        [InlineData ("sibling")]
        [InlineData ("resize")]
        public void A_paint_handler_may_dispose_or_resize_what_is_being_painted (string what)
        {
            var (form, panel, painter, sibling) = Shown ();
            using var owned = form;
            painter.During = () => {
                switch (what) {
                    case "form": form.Dispose (); break;
                    case "parent": panel.Dispose (); break;
                    case "self": painter.Dispose (); break;
                    case "sibling": sibling.Dispose (); break;
                    default: painter.Size = new Size (90, 70); painter.Refresh (); break;
                }
            };

            painter.Invalidate ();
            sibling.Invalidate ();
            form.CapturePng ();

            Assert.Null (painter.During);
        }

        // The pixel the panel holds at a logical point of its own.
        private static uint PixelAt (Control panel, int x, int y)
        {
            var scale = panel.ScaledSize.Width / (float)panel.Width;
            return (uint)panel.GetBackBuffer ().GetPixel ((int)(x * scale), (int)(y * scale));
        }

        private const uint Red = 0xFFFF0000u;

        [Fact]
        public void A_resize_and_repaint_from_Paint_shows_the_new_size ()
        {
            var (form, panel, painter, _) = Shown ();
            using var owned = form;
            painter.During = () => { painter.Size = new Size (60, 90); painter.Refresh (); };
            painter.Invalidate ();

            form.CapturePng ();

            Assert.Equal (Red, PixelAt (panel, 40, 90));
        }

        [Fact]
        public void A_child_that_disposes_itself_is_left_out_of_that_capture ()
        {
            var (form, panel, painter, _) = Shown ();
            using var owned = form;
            painter.During = painter.Dispose;
            painter.Invalidate ();

            form.CapturePng ();

            Assert.NotEqual (Red, PixelAt (panel, 30, 30));
        }

        [Fact]
        public void Removing_siblings_from_Paint_draws_no_child_twice ()
        {
            HeadlessRenderer.Use ();

            // Half-transparent, so drawing it twice over shows.
            uint Capture (bool remove)
            {
                using var form = new Form { Size = new Size (300, 200) };
                var panel = new Panel { Bounds = new Rectangle (0, 0, 200, 150), BackColor = Color.White };
                var a = new Panel { Bounds = new Rectangle (100, 10, 10, 10) };
                var b = new Panel { Bounds = new Rectangle (120, 10, 10, 10) };
                var c = new Panel { Bounds = new Rectangle (140, 10, 10, 10) };
                var top = new Painter { Bounds = new Rectangle (10, 10, 50, 40), BackColor = Color.FromArgb (128, 0, 0, 0) };
                top.Style.Opacity = 0.5f;
                panel.Controls.AddRange (new Control[] { a, b, c, top });
                form.Controls.Add (panel);
                form.Show ();
                form.CapturePng ();

                if (remove)
                    top.During = () => { panel.Controls.Remove (a); panel.Controls.Remove (b); };

                top.Invalidate ();
                panel.Invalidate ();
                form.CapturePng ();
                return PixelAt (panel, 30, 30);
            }

            Assert.Equal (Capture (false), Capture (true));
        }

        [Theory]
        [InlineData ("panel")]
        [InlineData ("mdi")]
        [InlineData ("mdi maximized")]
        public void A_hosted_forms_paint_may_dispose_the_form_around_it (string host)
        {
            HeadlessRenderer.Use ();
            using var outer = new Form { Size = new Size (400, 300) };
            using var inner = new Form { Size = new Size (200, 150) };
            var painter = new Painter { Bounds = new Rectangle (10, 10, 50, 40) };
            inner.Controls.Add (painter);

            if (host == "panel") {
                inner.TopLevel = false;
                outer.Controls.Add (inner);
            } else {
                outer.IsMdiContainer = true;
                inner.MdiParent = outer;
            }

            outer.Show ();
            inner.Show ();

            if (host == "mdi maximized")
                inner.WindowState = FormWindowState.Maximized;

            outer.CapturePng ();
            painter.During = outer.Dispose;
            painter.Invalidate ();

            outer.CapturePng ();

            Assert.Null (painter.During);
        }

        [Theory]
        [InlineData (true)]
        [InlineData (false)]
        public void A_paint_run_by_Update_may_dispose (bool wholeForm)
        {
            var (form, _, painter, _) = Shown ();
            using var owned = form;
            painter.During = () => {
                if (wholeForm)
                    form.Dispose ();
                else
                    painter.Dispose ();
            };
            painter.Invalidate ();

            painter.Update ();

            Assert.True (painter.IsDisposed);
        }
    }
}
