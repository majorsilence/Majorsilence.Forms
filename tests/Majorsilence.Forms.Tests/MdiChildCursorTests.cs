using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // An MDI child is drawn into its parent's window, so every cursor it shows has to reach the PARENT's
    // backend: its own is constructed but never shown. Neither the frame's resize edges nor a cursor the
    // child form or its controls set ever got there (#748).
    [Collection ("Headless")]
    public sealed class MdiChildCursorTests : System.IDisposable
    {
        // Every form a test shows, closed afterwards: a shown form left in Application.OpenForms is picked
        // as the modal owner by tests that run later (HostedFormTests asserts there is none).
        private readonly System.Collections.Generic.List<Form> opened = new ();

        public MdiChildCursorTests () => HeadlessRenderer.Use ();

        public void Dispose ()
        {
            for (var i = opened.Count - 1; i >= 0; i--)
                opened[i].Dispose ();

            System.GC.SuppressFinalize (this);
        }

        private static HeadlessWindowHost Host (WindowBase window) => (HeadlessWindowHost) window.Backend;

        private (Form parent, Form child, MdiChildWindow frame) Open (Control? content = null)
        {
            var parent = new Form { IsMdiContainer = true, Width = 900, Height = 700 };
            opened.Add (parent);
            parent.Show ();

            // Centred: a child at the client's top-left corner has its left and top edges inside the
            // parent window's own resize border, where the parent's resize cursor rightly wins.
            var child = new Form { MdiParent = parent, ClientSize = new Size (300, 200), StartPosition = FormStartPosition.CenterParent };
            if (content is not null)
                child.Controls.Add (content);
            opened.Add (child);
            child.Show ();

            var frame = parent.MdiClientControl!.Controls.OfType<MdiChildWindow> ().Single ();
            return (parent, child, frame);
        }

        // Moves twice: the first move enters the frame, the second is the one a real pointer makes next.
        private static void MoveTo (Form parent, Point at)
        {
            HeadlessRenderer.MouseMove (parent, at.X, at.Y);
            HeadlessRenderer.MouseMove (parent, at.X, at.Y);
        }

        public static TheoryData<string, CursorType> Edges => new () {
            { "left", Cursors.SizeWE.CursorType },
            { "right", Cursors.SizeWE.CursorType },
            { "bottom", Cursors.SizeNS.CursorType },
            { "top-left", Cursors.SizeNWSE.CursorType },
            { "bottom-right", Cursors.SizeNWSE.CursorType },
            { "top-right", Cursors.SizeNESW.CursorType },
            { "bottom-left", Cursors.SizeNESW.CursorType },
        };

        [Theory]
        [MemberData (nameof (Edges))]
        public void The_frame_shows_the_resize_cursor_over_the_edge_a_press_would_drag (string edge, CursorType expected)
        {
            var (parent, _, frame) = Open ();
            var at = frame.GetPositionInForm ();
            int l = at.X + 1, r = at.X + frame.Width - 2, t = at.Y + 1, b = at.Y + frame.Height - 2;
            int mx = at.X + frame.Width / 2, my = at.Y + frame.Height / 2;

            var point = edge switch {
                "left" => new Point (l, my),
                "right" => new Point (r, my),
                "bottom" => new Point (mx, b),
                "top-left" => new Point (l, t),
                "bottom-right" => new Point (r, b),
                "top-right" => new Point (r, t),
                _ => new Point (l, b),
            };

            MoveTo (parent, point);

            Assert.Equal (expected, Host (parent).Cursor);
        }

        [Fact]
        public void The_resize_cursor_goes_back_to_the_arrow_over_the_caption ()
        {
            var (parent, _, frame) = Open ();
            var at = frame.GetPositionInForm ();

            MoveTo (parent, new Point (at.X + frame.Width - 2, at.Y + frame.Height / 2));
            Assert.Equal (CursorType.SizeWestEast, Host (parent).Cursor);

            MoveTo (parent, new Point (at.X + 60, at.Y + MdiChildWindow.FrameBorder + MdiChildWindow.CaptionHeight / 2));
            Assert.Equal (CursorType.Arrow, Host (parent).Cursor);
        }

        [Fact]
        public void A_maximized_child_shows_no_resize_cursor ()
        {
            var (parent, _, frame) = Open ();
            frame.Maximize ();
            var at = frame.GetPositionInForm ();

            MoveTo (parent, new Point (at.X + frame.Width - 2, at.Y + frame.Height / 2));

            Assert.NotEqual (CursorType.SizeWestEast, Host (parent).Cursor);
        }

        [Fact]
        public void A_control_cursor_in_the_child_shows_on_the_parent_window ()
        {
            var button = new Button { Left = 20, Top = 20, Width = 100, Height = 30, Cursor = Cursors.Hand };
            var (parent, _, frame) = Open (button);
            var origin = frame.GetPositionInForm ();
            var interior = frame.ContentOrigin;

            MoveTo (parent, new Point (origin.X + interior.X + 30, origin.Y + interior.Y + 30));
            Assert.Equal (CursorType.Hand, Host (parent).Cursor);

            // ...and stays on a further move rather than flipping back to the parent's arrow.
            HeadlessRenderer.MouseMove (parent, origin.X + interior.X + 31, origin.Y + interior.Y + 31);
            Assert.Equal (CursorType.Hand, Host (parent).Cursor);
        }

        [Fact]
        public void The_child_form_sets_its_own_cursor_from_a_MouseEnter_handler ()
        {
            // The reporter's case: the MDI child changes its own Cursor as the pointer enters a control.
            var panel = new Panel { Left = 20, Top = 20, Width = 100, Height = 60 };
            var (parent, child, frame) = Open (panel);
            panel.MouseEnter += (_, _) => child.Cursor = Cursors.Hand;
            panel.MouseLeave += (_, _) => child.Cursor = null;
            var origin = frame.GetPositionInForm ();
            var interior = frame.ContentOrigin;

            MoveTo (parent, new Point (origin.X + interior.X + 40, origin.Y + interior.Y + 40));
            Assert.Same (Cursors.Hand, child.Cursor);
            Assert.Equal (CursorType.Hand, Host (parent).Cursor);

            MoveTo (parent, new Point (origin.X + interior.X + 250, origin.Y + interior.Y + 150));
            Assert.Equal (CursorType.Arrow, Host (parent).Cursor);
        }

        [Fact]
        public void A_cursor_set_on_the_child_while_the_pointer_rests_shows_at_once ()
        {
            var (parent, child, frame) = Open ();
            var origin = frame.GetPositionInForm ();
            var interior = frame.ContentOrigin;
            MoveTo (parent, new Point (origin.X + interior.X + 40, origin.Y + interior.Y + 40));

            child.Cursor = Cursors.Cross;

            Assert.Equal (CursorType.Cross, Host (parent).Cursor);
        }
    }
}
