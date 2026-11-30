using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // On a single-view host every touch drag became a scroll and released the press, except over a
    // ScrollBar. A drawing surface, signature pad or map had no way to ask for the same.
    [Collection ("Headless")]
    public sealed class CapturesTouchDragTests
    {
        public CapturesTouchDragTests () => HeadlessRenderer.Use ();

        private static bool CapturesAt (Control control, int dx = 5, int dy = 5)
        {
            using var form = new Form { Width = 300, Height = 200 };
            form.Controls.Add (control);
            form.Show ();

            var origin = control.GetPositionInForm ();
            var captures = form.CapturesTouchDragAt (
                (int)((origin.X + dx) * form.Scaling), (int)((origin.Y + dy) * form.Scaling));

            form.Close ();
            return captures;
        }

        [Fact]
        public void AnOrdinaryControl_LeavesTheDragToScrolling ()
            => Assert.False (CapturesAt (new Panel { Left = 10, Top = 10, Width = 100, Height = 100 }));

        [Fact]
        public void AControlThatAsksForIt_KeepsTheDrag ()
            => Assert.True (CapturesAt (new Panel { Left = 10, Top = 10, Width = 100, Height = 100, CapturesTouchDrag = true }));

        [Fact]
        public void AScrollBar_StillKeepsTheDrag ()
            => Assert.True (CapturesAt (new HorizontalScrollBar { Left = 10, Top = 10, Width = 100, Height = 20 }));

        [Fact]
        public void AChildOfSuchAControl_KeepsItToo ()
        {
            var surface = new Panel { Left = 10, Top = 10, Width = 100, Height = 100, CapturesTouchDrag = true };
            surface.Controls.Add (new Label { Left = 0, Top = 0, Width = 50, Height = 50 });

            Assert.True (CapturesAt (surface));
        }
    }
}
