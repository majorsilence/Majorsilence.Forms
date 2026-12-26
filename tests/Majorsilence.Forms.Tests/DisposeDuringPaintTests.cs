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
                e.Graphics.FillRectangle (Majorsilence.Forms.Drawing.Brushes.Red, 0, 0, 40, 30);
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
                    default: painter.Size = new Size (90, 70); painter.Update (); break;
                }
            };

            painter.Invalidate ();
            sibling.Invalidate ();
            form.CapturePng ();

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
