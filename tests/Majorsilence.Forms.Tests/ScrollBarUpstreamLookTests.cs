using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // A ported WinForms app (one that chose its font with Application.SetDefaultFont) gets the scroll bar
    // Windows 11 draws for WinForms: a plain #F0F0F0 track, no arrow boxes, and a 2px #858585 thumb while
    // the pointer is elsewhere. Apps that have not chosen a font keep the theme's scroll bar.
    [Collection ("Headless")]
    public class ScrollBarUpstreamLookTests
    {
        private static readonly SKColor Thumb = new SKColor (0x85, 0x85, 0x85);

        // The columns of the bar that hold the thumb's colour, in logical pixels.
        private static int ThumbColumns (bool chooseFont)
        {
            try {
                if (chooseFont)
                    Application.SetDefaultFont (new Majorsilence.Forms.Drawing.Font ("Segoe UI", 9f));

                HeadlessRenderer.Use ();
                using var form = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size (100, 200) };
                var bar = new VScrollBar { Location = new Point (10, 10), Size = new Size (17, 150), Maximum = 100, LargeChange = 10 };
                form.Controls.Add (bar);
                form.Show ();

                using var bitmap = SKBitmap.Decode (HeadlessRenderer.CapturePng (form, 100, 200));
                var scale = bitmap.Width / 100f;

                var columns = Enumerable.Range ((int) (bar.Left * scale), (int) (bar.Width * scale))
                    .Count (x => Enumerable.Range ((int) ((bar.Top + 20) * scale), (int) (40 * scale)).Any (y => bitmap.GetPixel (x, y) == Thumb));

                return (int) System.Math.Round (columns / scale);
            } finally {
                Application.SetDefaultFont (null!);
            }
        }

        [Fact]
        public void The_thumb_is_a_thin_bar_while_the_pointer_is_elsewhere ()
            => Assert.Equal (2, ThumbColumns (true));

        [Fact]
        public void A_disabled_bar_shows_its_arrows ()
        {
            // As Windows 11 draws a disabled bar -- a multiline text box's, with nothing to scroll: greyed
            // arrows at both ends and no thumb. It showed an empty track.
            try {
                Application.SetDefaultFont (new Majorsilence.Forms.Drawing.Font ("Segoe UI", 9f));
                HeadlessRenderer.Use ();
                using var form = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size (100, 200) };
                var bar = new VScrollBar { Location = new Point (10, 10), Size = new Size (17, 150), Maximum = 100, LargeChange = 10, Enabled = false };
                form.Controls.Add (bar);
                form.Show ();

                using var bitmap = SKBitmap.Decode (HeadlessRenderer.CapturePng (form, 100, 200));
                var scale = bitmap.Width / 100f;

                int Ink (int top) => Enumerable.Range ((int) (bar.Left * scale), (int) (bar.Width * scale))
                    .Sum (x => Enumerable.Range ((int) (top * scale), (int) (14 * scale)).Count (y => bitmap.GetPixel (x, y) is var c && c != ScrollBar.UpstreamTrack.ToSKColor () && c != SKColors.White));

                Assert.True (Ink (bar.Top + 1) > 0, "the up arrow");
                Assert.True (Ink (bar.Bottom - 15) > 0, "the down arrow");
                Assert.Equal (0, Ink (bar.Top + 60));   // and no thumb between them
            } finally {
                Application.SetDefaultFont (null!);
            }
        }

        // A scrolled TreeView's bar, rendered at rest, with the pointer over it, and after it has left: the
        // columns holding the thumb's colour and the ink in the arrow area. Under the pointer upstream widens
        // the thumb and shows the arrows; the bar never tracked the pointer, so it stayed a 2px line (#740).
        private static (int Columns, int ArrowInk) TreeBar (bool hover, bool leave = false)
        {
            try {
                Application.SetDefaultFont (new Majorsilence.Forms.Drawing.Font ("Segoe UI", 9f));
                HeadlessRenderer.Use ();
                using var form = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size (200, 150) };
                var tree = new TreeView { Dock = DockStyle.Fill };
                for (var i = 0; i < 40; i++)
                    tree.Nodes.Add ("Node " + i);
                form.Controls.Add (tree);
                form.Show ();

                var bar = tree.Controls.GetAllControls ().OfType<VerticalScrollBar> ().Single ();
                Assert.True (bar.Visible);

                if (hover)
                    tree.RaiseMouseMove (new MouseEventArgs (MouseButtons.None, 0, bar.Left + bar.Width / 2, bar.Top + bar.Height / 2, 0));
                if (leave)
                    tree.RaiseMouseMove (new MouseEventArgs (MouseButtons.None, 0, 20, 20, 0));

                using var bitmap = SKBitmap.Decode (HeadlessRenderer.CapturePng (form, 200, 150));
                var scale = bitmap.Width / 200f;
                var origin = form.PointToClient (bar.PointToScreen (Point.Empty));
                var left = (int) (origin.X * scale);
                var width = (int) (bar.Width * scale);

                var columns = Enumerable.Range (left, width)
                    .Count (x => Enumerable.Range ((int) (origin.Y * scale), (int) (bar.Height * scale)).Any (y => bitmap.GetPixel (x, y) == Thumb));

                // The bottom arrow's area: no thumb reaches it with the list scrolled to the top.
                var arrow_top = (int) ((origin.Y + bar.Height - 14) * scale);
                var ink = Enumerable.Range (left, width)
                    .Sum (x => Enumerable.Range (arrow_top, (int) (12 * scale)).Count (y => bitmap.GetPixel (x, y) is var c && c != ScrollBar.UpstreamTrack.ToSKColor () && c != SKColors.White));

                return ((int) System.Math.Round (columns / scale), ink);
            } finally {
                Application.SetDefaultFont (null!);
            }
        }

        [Fact]
        public void A_tree_views_thumb_widens_and_its_arrows_show_under_the_pointer ()
        {
            var rest = TreeBar (hover: false);
            var hovered = TreeBar (hover: true);
            var left = TreeBar (hover: true, leave: true);

            Assert.Equal (2, rest.Columns);
            Assert.True (hovered.Columns > rest.Columns, $"hovered thumb {hovered.Columns}px, at rest {rest.Columns}px");
            Assert.Equal (0, rest.ArrowInk);
            Assert.True (hovered.ArrowInk > 0, "the arrow under the pointer");

            // And back to the thin bar once the pointer leaves.
            Assert.Equal (rest, left);
        }

        [Fact]
        public void Without_a_chosen_font_the_theme_scroll_bar_is_kept ()
            => Assert.NotEqual (2, ThumbColumns (false));
    }
}
