using System.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;
using MFD = Majorsilence.Forms.Drawing;

namespace Majorsilence.Forms.Tests
{
    // Differences from WinForms found by moving fourteen public WinForms applications onto the shim packages.
    // Each is a case an unmodified application hit.
    [Collection ("Headless")]
    public class ShimPortGapTests
    {
        private static readonly RectangleF box = new (10, 10, 200, 40);

        public ShimPortGapTests () => HeadlessRenderer.Use ();

        // ── Graphics ─────────────────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData (null)]
        [InlineData ("")]
        public void DrawString_with_a_format_draws_nothing_for_null_or_empty_text (string? text)
        {
            using var bitmap = new MFD.Bitmap (240, 60);
            using var g = MFD.Graphics.FromImage (bitmap);
            using var font = new MFD.Font ("Segoe UI", 12);
            using var plain = new MFD.StringFormat ();
            using var hotkeys = new MFD.StringFormat { HotkeyPrefix = MFD.Text.HotkeyPrefix.Show };
            using var vertical = new MFD.StringFormat (MFD.StringFormatFlags.DirectionVertical);

            foreach (var format in new[] { plain, hotkeys, vertical })
                g.DrawString (text!, font, MFD.Brushes.Black, box, format);

            Assert.False (HasInk (bitmap, 0, bitmap.Width));
        }

        [Fact]
        public void MeasureString_counts_the_padding_DrawString_lays_text_out_with ()
        {
            using var bitmap = new MFD.Bitmap (10, 10);
            using var g = MFD.Graphics.FromImage (bitmap);
            using var font = new MFD.Font ("Segoe UI", 24, MFD.GraphicsUnit.Pixel);

            var padded = g.MeasureString ("Form1", font);
            var bare = g.MeasureString ("Form1", font, PointF.Empty, MFD.StringFormat.GenericTypographic);

            // A sixth of the 24px em on each side; none for a typographic format.
            Assert.Equal (8, padded.Width - bare.Width, 0.01);
            Assert.Equal (bare.Height, padded.Height);
        }

        [Fact]
        public void Text_drawn_in_a_box_of_its_measured_size_stays_on_one_line ()
        {
            using var font = new MFD.Font ("Segoe UI", 24, MFD.GraphicsUnit.Pixel);
            using var bitmap = new MFD.Bitmap (300, 120);
            using var g = MFD.Graphics.FromImage (bitmap);
            using var format = new MFD.StringFormat ();

            const string text = "Office_2010 Form1";
            var size = g.MeasureString (text, font);
            Assert.Equal (size.Height, g.MeasureString (text, font, size, format).Height);
            Assert.True (g.MeasureString (text, font, new SizeF (size.Width - 4, 0), format).Height > size.Height);

            // A box one line taller, so that a second line would show.
            g.DrawString (text, font, MFD.Brushes.Black, new RectangleF (0, 0, size.Width, 2 * size.Height), format);
            Assert.False (HasInkBelow (bitmap, (int) size.Height + 2));
        }

        [Fact]
        public void A_wrapped_measurement_breaks_where_DrawString_does ()
        {
            using var font = new MFD.Font ("Segoe UI", 24, MFD.GraphicsUnit.Pixel);
            using var bitmap = new MFD.Bitmap (400, 300);
            using var g = MFD.Graphics.FromImage (bitmap);

            // Wide enough for the bare words, not for the words and their padding.
            var width = g.MeasureString ("aaaa bbbb", font, PointF.Empty, MFD.StringFormat.GenericTypographic).Width + 2;
            var height = g.MeasureString ("aaaa bbbb", font, new SizeF (width, 0)).Height;

            g.DrawString ("aaaa bbbb", font, MFD.Brushes.Black, new RectangleF (0, 0, width, 300));
            Assert.True (HasInkBelow (bitmap, (int) (height / 2) + 4), "DrawString wraps here");
            Assert.False (HasInkBelow (bitmap, (int) height + 2), "and fits the measured height");
        }

        // ── Form ─────────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void Hide_during_Load_leaves_the_form_to_be_shown ()
        {
            var shown = 0;
            var changes = 0;
            using var form = new Form ();
            form.Load += (_, _) => { form.VisibleChanged += (_, _) => changes++; form.Hide (); };
            form.Shown += (_, _) => shown++;

            form.Show ();
            Application.DoEvents ();

            Assert.True (form.Visible);
            Assert.Equal (1, shown);
            Assert.Equal (1, changes);      // the show itself; Hide () raised none

            form.Hide ();
            Assert.False (form.Visible);
        }

        // ── TabControl ───────────────────────────────────────────────────────────────────────────

        private sealed class SelfPaintedTabs : TabControl
        {
            public int DrawItems;

            public SelfPaintedTabs (bool user_paint)
            {
                DrawMode = TabDrawMode.OwnerDrawFixed;
                SizeMode = TabSizeMode.Fixed;
                SetStyle (ControlStyles.UserPaint, user_paint);
            }

            protected override void OnDrawItem (DrawItemEventArgs e)
            {
                DrawItems++;
                base.OnDrawItem (e);
            }

            protected override void OnPaint (PaintEventArgs e)
            {
                using var brush = new MFD.SolidBrush (Color.Red);
                for (var i = 0; i < TabCount; i++)
                    e.Graphics.FillRectangle (brush, GetTabRect (i));
            }
        }

        [Fact]
        public void A_tab_control_with_UserPaint_shows_the_tabs_its_OnPaint_draws ()
        {
            using var tabs = NewTabs (new SelfPaintedTabs (user_paint: true), TabAlignment.Top);

            // Both tabs, whole: nothing else on the form is red.
            var red = RedPixels (tabs);
            var area = tabs.GetTabRect (0).Width * tabs.GetTabRect (0).Height * 2;
            Assert.True (area > 0);
            Assert.InRange (red, area * 0.95, area);
            Assert.Equal (0, tabs.DrawItems);
        }

        [Fact]
        public void A_tab_control_without_UserPaint_still_owner_draws_through_DrawItem ()
        {
            using var tabs = NewTabs (new SelfPaintedTabs (user_paint: false), TabAlignment.Top);

            RedPixels (tabs);
            Assert.True (tabs.DrawItems >= 2);
        }

        [Theory]
        [InlineData (TabAlignment.Left)]
        [InlineData (TabAlignment.Right)]
        public void ItemSize_turns_with_side_aligned_tabs (TabAlignment alignment)
        {
            // PKHeX's editor: 96px wide, 40px tall tabs down one side.
            using var tabs = NewTabs (new SelfPaintedTabs (user_paint: true), alignment);
            tabs.ItemSize = new Size (40, 96);
            tabs.PerformLayout ();

            var first = tabs.GetTabRect (0);
            var second = tabs.GetTabRect (1);

            Assert.Equal (new Size (96, 40), first.Size);
            Assert.Equal (new Size (96, 40), second.Size);
            Assert.Equal (first.Bottom, second.Top);
            Assert.Equal (alignment == TabAlignment.Left ? 0 : tabs.Width - 96, first.Left);
        }

        [Fact]
        public void A_side_aligned_tab_the_control_draws_is_never_narrower_than_its_caption ()
        {
            using var tabs = NewTabs (new TabControl (), TabAlignment.Left);
            var natural = tabs.GetTabRect (0).Width;

            tabs.ItemSize = new Size (0, 5);
            tabs.PerformLayout ();
            Assert.Equal (natural, tabs.GetTabRect (0).Width);

            tabs.ItemSize = new Size (0, natural + 30);
            tabs.PerformLayout ();
            Assert.Equal (natural + 30, tabs.GetTabRect (0).Width);
        }

        private static int RedPixels (Control control)
        {
            using var form = new Form { Size = new Size (400, 300) };
            form.Controls.Add (control);
            form.Show ();

            using var stream = new System.IO.MemoryStream (HeadlessRenderer.CapturePng (form, 400, 300));
            using var bitmap = new MFD.Bitmap (stream);
            var count = 0;
            for (var y = 0; y < bitmap.Height; y++)
                for (var x = 0; x < bitmap.Width; x++)
                    if (bitmap.GetPixel (x, y).ToArgb () == Color.Red.ToArgb ())
                        count++;

            // The capture is in device pixels, the control's size in logical ones.
            var scale = bitmap.Width / 400;
            return count / (scale * scale);
        }

        private static T NewTabs<T> (T tabs, TabAlignment alignment) where T : TabControl
        {
            tabs.Size = new Size (300, 200);
            tabs.Alignment = alignment;
            tabs.TabPages.Add (new TabPage ("One"));
            tabs.TabPages.Add (new TabPage ("Two"));
            tabs.TabStrip.PerformLayout ();
            tabs.PerformLayout ();
            return tabs;
        }

        private static bool HasInkBelow (MFD.Bitmap bitmap, int top) => HasInk (bitmap, top * bitmap.Width, bitmap.Width);

        private static bool HasInk (MFD.Bitmap bitmap, int from, int width)
        {
            for (var i = from; i < width * bitmap.Height; i++)
                if (bitmap.GetPixel (i % width, i / width).A != 0)
                    return true;

            return false;
        }
    }
}
