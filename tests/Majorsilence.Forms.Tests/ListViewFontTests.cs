using Majorsilence.Forms.Drawing.Rendering;
using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // #805: a ListView sized its rows and columns for its Font and drew every text in the theme's.
    [Collection ("Headless")]
    public class ListViewFontTests
    {
        private static Majorsilence.Forms.Drawing.Font Pixels (int size)
            => new Majorsilence.Forms.Drawing.Font ("Sans", size, Majorsilence.Forms.Drawing.GraphicsUnit.Pixel);

        private static ListView Details ()
        {
            HeadlessRenderer.Use ();

            var view = new ListView { View = View.Details, Width = 400, Height = 250 };
            view.Columns.Add ("HHH", 200, HorizontalAlignment.Left);
            view.Items.Add ("HHH");

            return view;
        }

        // The heights of the ink in the first column's header and in the first row, and of the row itself. Read while the
        // form is alive: disposing it detaches the list from the font it inherits.
        private static (int Header, int Row, int RowHeight) InkHeights (ListView view, Form? form = null)
        {
            using var host = form ?? new Form { Size = new Size (500, 320), UseSystemDecorations = true };
            host.Controls.Add (view);
            host.Show ();
            HeadlessRenderer.CapturePng (host);
            HeadlessRenderer.CapturePng (host);

            var buffer = typeof (Control).GetMethod ("GetBackBuffer",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var bitmap = (SKBitmap) buffer.Invoke (view, null)!;

            // Inside each band, clear of the border, the header's rule and its divider.
            var header = view.ItemArea.Top - view.ScaledHeaderHeight;
            var row = view.Items[0].DeviceBounds;
            var right = view.ScaledColumnWidth (view.Columns[0]) - 6;

            return (InkHeight (bitmap, right, header + 1, view.ItemArea.Top - 2), InkHeight (bitmap, right, row.Top + 1, row.Bottom - 1), row.Height);
        }

        private static int InkHeight (SKBitmap bitmap, int right, int top, int bottom)
        {
            var background = bitmap.GetPixel (right, top + 1);
            int first = -1, last = -1;

            for (var y = top; y < bottom; y++)
                for (var x = 6; x < right; x++)
                    if (bitmap.GetPixel (x, y) != background) {
                        first = first < 0 ? y : first;
                        last = y;
                    }

            return first < 0 ? 0 : last - first + 1;
        }

        [Fact]
        public void Headers_and_rows_are_drawn_at_the_lists_font_size ()
        {
            var small = Details ();
            small.Font = Pixels (12);
            var large = Details ();
            large.Font = Pixels (36);

            var (small_header, small_row, _) = InkHeights (small);
            var (large_header, large_row, _) = InkHeights (large);

            Assert.True (small_header > 0 && small_row > 0, "the small list drew no text");
            Assert.True (large_header >= small_header * 2, $"header ink {small_header} at 12px, {large_header} at 36px");
            Assert.True (large_row >= small_row * 2, $"row ink {small_row} at 12px, {large_row} at 36px");
        }

        [Fact]
        public void A_font_set_on_the_form_reaches_the_list_and_its_row_height ()
        {
            var (_, plain_row, plain_height) = InkHeights (Details ());
            var (_, inherited_row, inherited_height) = InkHeights (Details (),
                new Form { Size = new Size (500, 320), UseSystemDecorations = true, Font = Pixels (36) });

            Assert.True (inherited_row >= plain_row * 2, $"row ink {plain_row} by default, {inherited_row} under a 36px form");
            Assert.True (inherited_height >= plain_height * 2,
                $"row height {plain_height} by default, {inherited_height} under a 36px form");
        }

        [Fact]
        public void An_autosized_column_is_measured_in_an_inherited_font ()
        {
            using var form = new Form ();
            var view = Details ();
            view.Columns[0].Text = "A long enough caption";
            view.Columns[0].Width = -2;
            form.Controls.Add (view);
            var plain = view.ScaledColumnWidth (view.Columns[0]);

            form.Font = Pixels (36);

            Assert.True (view.ScaledColumnWidth (view.Columns[0]) >= plain * 3 / 2,
                $"{plain} by default, {view.ScaledColumnWidth (view.Columns[0])} under a 36px form");
        }

        [Fact]
        public void The_typeface_is_the_lists_own_and_group_headers_take_its_bold ()
        {
            using var view = Details ();
            view.Font = new Majorsilence.Forms.Drawing.Font ("Courier New", 12);

            Assert.Same (view.Font.GetTypeface (), view.ItemTypeface);
            Assert.True (view.GroupHeaderTypeface.SkiaTypeface.FontWeight >= (int) SKFontStyleWeight.SemiBold);
            Assert.Equal (view.ItemTypeface.FamilyName, view.GroupHeaderTypeface.FamilyName);
        }

        [Fact]
        public void A_list_nobody_gave_a_font_keeps_the_themes ()
        {
            using var form = new Form ();
            var view = Details ();
            form.Controls.Add (view);

            Assert.Same (Theme.UIFont, view.ItemTypeface);
            Assert.Same (Theme.UIFontBold, view.GroupHeaderTypeface);
            Assert.Equal (Theme.ItemFontSize, view.ItemFontSize);
        }
    }
}
