using System;
using System.Drawing;
using Majorsilence.Forms.Drawing.Rendering;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // How a ribbon item's label is measured, and whether the label drawn into that measured box is
    // the whole label. A large item's label goes under its picture in at most two lines, broken only
    // between words; a small item's label goes beside its picture on one line.
    //
    // Each test runs at a true 1x and 2x effective scale, and both with the theme's text layout and
    // with an app default font (Application.SetDefaultFont), which lays text out on GDI's whole-pixel
    // grid: that is the mode a ported app such as a report designer runs in, and the one where a box
    // exactly as wide as the measured text wrapped its last word or clipped its last pixel.
    [Collection ("Headless")]
    public sealed class RibbonItemLabelTests : IDisposable
    {
        private readonly double original = Application.UiScale;
        private readonly Majorsilence.Forms.Drawing.Font? original_font = SystemFonts.DefaultFontOverride;

        public RibbonItemLabelTests () => HeadlessRenderer.Use ();

        public void Dispose ()
        {
            Application.UiScale = original;
            Application.SetDefaultFont (original_font!);
        }

        public static TheoryData<int, bool> Modes => new () {
            { 1, false }, { 2, false }, { 1, true }, { 2, true },
        };

        private static Ribbon Build (int scale, bool appFont, out Form form, params MenuItem[] large)
        {
            Application.SetDefaultFont (appFont ? SystemFonts.MessageBoxFont : null!);
            Application.UiScale = 1;

            using (var probe = new Form ())
                Application.UiScale = probe.DesktopScaling > 0 ? scale / probe.DesktopScaling : scale;

            var ribbon = new Ribbon { Width = 900, Height = 140 };
            var group = ribbon.TabPages.Add ("Home").Groups.Add ("Group");

            foreach (var item in large)
                group.Items.Add (item);

            form = new Form { Width = 1000, Height = 300 };
            form.Controls.Add (ribbon);
            form.Show ();

            PaintSurface.Render (ribbon).Dispose ();

            return ribbon;
        }

        private static Ribbon BuildSmall (int scale, bool appFont, out Form form, MenuItem small)
        {
            var stack = new RibbonItemStack ();
            stack.AddRow (small);

            return Build (scale, appFont, out form, stack);
        }

        private static ToolStripButton WithPicture (ToolStripButton item)
        {
            var picture = new SKBitmap (16, 16);
            picture.Erase (SKColors.Red);
            item.SetImageSK (Majorsilence.Forms.Drawing.Bitmap.Own (picture));

            return item;
        }

        private static int FontSize (Ribbon ribbon) => ribbon.LogicalToDeviceUnits (Theme.ItemFontSize);

        private static float TextWidth (Ribbon ribbon, string text) => TextMeasurer.MeasureText (text, Theme.UIFont, FontSize (ribbon)).Width;

        private static int LineHeight (Ribbon ribbon) => (int)Math.Ceiling (TextMeasurer.MeasureText ("X", Theme.UIFont, FontSize (ribbon)).Height);

        [Theory]
        [MemberData (nameof (Modes))]
        public void A_two_word_large_label_wraps_between_its_words_and_not_inside_one (int scale, bool appFont)
        {
            var item = new MenuItem ("Properties Panel");
            var ribbon = Build (scale, appFont, out var form, item);

            try {
                var box = item.DeviceBounds;

                // Wide enough for its longer word, and narrower than the label on one line.
                Assert.True (box.Width >= TextWidth (ribbon, "Properties"),
                    $"the item is {box.Width} wide, narrower than the word 'Properties' ({TextWidth (ribbon, "Properties")}), so the word is split");
                Assert.True (box.Width < TextWidth (ribbon, "Properties Panel"), "a two-word label is meant to wrap between its words");

                using var frame = PaintSurface.Render (ribbon);
                var ink = Ink (frame, box);
                var word = ReferenceInk ("Properties", FontSize (ribbon));
                var one_line = ReferenceInk ("Properties Panel", FontSize (ribbon));

                // "Properties" drawn whole on its line: nothing narrower than the word on its own. A
                // centred line starts at a fraction of a pixel, which can cost its antialiased ink a
                // pixel; a broken word loses at least a letter.
                Assert.True (ink.Width >= word.Width - 1, $"the label's ink is {ink.Width} wide, narrower than 'Properties' alone ({word.Width}): the word was broken");

                // Two lines: taller than one, no taller than two.
                Assert.True (ink.Height > one_line.Height + LineHeight (ribbon) / 2, $"the label's ink is {ink.Height} tall, one line ({one_line.Height}): it did not wrap");
                Assert.True (ink.Height <= one_line.Height + LineHeight (ribbon) + 1, $"the label's ink is {ink.Height} tall, more than two lines");
                Assert.True (box.Contains (ink), $"the label's ink {ink} is outside the item {box}");
            } finally {
                form.Close ();
            }
        }

        [Theory]
        [MemberData (nameof (Modes))]
        public void A_single_long_word_widens_the_large_item_instead_of_being_split (int scale, bool appFont)
        {
            var item = new MenuItem ("Configuration");
            var ribbon = Build (scale, appFont, out var form, item);

            try {
                var box = item.DeviceBounds;

                Assert.True (box.Width >= TextWidth (ribbon, item.Text),
                    $"the item is {box.Width} wide, narrower than its one-word label ({TextWidth (ribbon, item.Text)})");

                using var frame = PaintSurface.Render (ribbon);
                var ink = Ink (frame, box);
                var reference = ReferenceInk (item.Text, FontSize (ribbon));

                Assert.True (ink.Height <= reference.Height + 1, $"the label's ink is {ink.Height} tall, one line is {reference.Height}: the word was split");
                Assert.True (ink.Width >= reference.Width - 1, $"the label's ink is {ink.Width} wide, the word is {reference.Width}");
            } finally {
                form.Close ();
            }
        }

        [Theory]
        [MemberData (nameof (Modes))]
        public void A_large_drop_down_makes_room_for_its_arrow_beside_the_longer_word (int scale, bool appFont)
        {
            var item = new ToolStripDropDownButton ("Properties Panel");
            item.DropDownItems.Add (new ToolStripMenuItem ("First"));
            var ribbon = Build (scale, appFont, out var form, item);

            try {
                var arrow = ribbon.LogicalToDeviceUnits (10);

                Assert.True (item.DeviceBounds.Width >= TextWidth (ribbon, "Properties") + arrow,
                    $"the item is {item.DeviceBounds.Width} wide: no room for 'Properties' ({TextWidth (ribbon, "Properties")}) and the arrow ({arrow})");
            } finally {
                form.Close ();
            }
        }

        [Theory]
        [MemberData (nameof (Modes))]
        public void A_small_items_label_is_drawn_whole_on_one_line (int scale, bool appFont)
        {
            foreach (var label in new[] { "Text Box", "Format", "Staff", "Copy to clipboard" }) {
                var item = WithPicture (new ToolStripButton (label));
                var ribbon = BuildSmall (scale, appFont, out var form, item);

                try {
                    var box = item.DeviceBounds;
                    var padding = ribbon.LogicalToDeviceUnits (4);
                    var image = ribbon.LogicalToDeviceUnits (16);

                    // Room for the picture, the label and the padding around them.
                    Assert.True (box.Width >= padding + image + padding + TextWidth (ribbon, label) + padding,
                        $"'{label}': the item is {box.Width} wide, too narrow for its label ({TextWidth (ribbon, label)})");

                    using var frame = PaintSurface.Render (ribbon);
                    var text_area = Rectangle.FromLTRB (box.Left + padding + image + 1, box.Top, box.Right, box.Bottom);
                    var ink = Ink (frame, text_area);
                    var reference = ReferenceInk (label, FontSize (ribbon));

                    // One line -- no ink under it -- and nothing lost off its end.
                    Assert.True (ink.Height <= reference.Height + 1, $"'{label}' (scale {scale}, app font {appFont}): the label's ink is {ink.Height} tall, one line is {reference.Height}: it wrapped");
                    Assert.True (ink.Width >= reference.Width, $"'{label}' (scale {scale}, app font {appFont}): the label's ink is {ink.Width} wide, the whole label is {reference.Width}: its end was lost");
                    Assert.True (ink.Right <= box.Right, $"'{label}': the last glyph's ink ends at {ink.Right}, outside the item, which ends at {box.Right}");
                } finally {
                    form.Close ();
                }
            }
        }

        [Theory]
        [MemberData (nameof (Modes))]
        public void A_small_drop_downs_label_is_drawn_whole_before_its_arrow (int scale, bool appFont)
        {
            foreach (var label in new[] { "Text Box", "Format", "Staff" }) {
                var item = new ToolStripDropDownButton (label);
                item.DropDownItems.Add (new ToolStripMenuItem ("First"));
                var ribbon = BuildSmall (scale, appFont, out var form, item);

                try {
                    var box = item.DeviceBounds;
                    var padding = ribbon.LogicalToDeviceUnits (4);
                    var arrow_area = ribbon.LogicalToDeviceUnits (Ribbon.SmallArrowAreaWidth);

                    Assert.True (box.Width >= padding + TextWidth (ribbon, label) + arrow_area,
                        $"'{label}': the item is {box.Width} wide, no room for its label ({TextWidth (ribbon, label)}) and its arrow ({arrow_area})");

                    using var frame = PaintSurface.Render (ribbon);
                    var ink = Ink (frame, Rectangle.FromLTRB (box.Left, box.Top, box.Right - arrow_area, box.Bottom));
                    var reference = ReferenceInk (label, FontSize (ribbon));

                    Assert.True (ink.Height <= reference.Height + 1, $"'{label}' (scale {scale}, app font {appFont}): the label's ink is {ink.Height} tall, one line is {reference.Height}: it wrapped");
                    Assert.True (ink.Width >= reference.Width, $"'{label}' (scale {scale}, app font {appFont}): the label's ink is {ink.Width} wide, the whole label is {reference.Width}: its end was lost");
                } finally {
                    form.Close ();
                }
            }
        }

        // The bounding box of every pixel in the box that is not the item's background, read from
        // just inside its top-left corner.
        private static Rectangle Ink (SKBitmap frame, Rectangle box)
        {
            var back = frame.GetPixel (box.Left + 1, box.Top + 1);
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;

            for (var y = Math.Max (box.Top, 0); y < Math.Min (box.Bottom, frame.Height); y++)
                for (var x = Math.Max (box.Left, 0); x < Math.Min (box.Right, frame.Width); x++)
                    if (frame.GetPixel (x, y) != back) {
                        x0 = Math.Min (x0, x);
                        y0 = Math.Min (y0, y);
                        x1 = Math.Max (x1, x);
                        y1 = Math.Max (y1, y);
                    }

            Assert.True (x1 >= 0, $"nothing is drawn in {box}");

            return Rectangle.FromLTRB (x0, y0, x1 + 1, y1 + 1);
        }

        // The ink of the text drawn on one line with all the room it wants, in the ribbon's font.
        private static Rectangle ReferenceInk (string text, int fontSize)
        {
            using var bitmap = new SKBitmap (fontSize * text.Length * 2 + 100, fontSize * 4);
            bitmap.Erase (SKColors.White);

            using (var canvas = new RenderCanvas (new SKCanvas (bitmap), ownsCanvas: true))
                canvas.DrawText (text, Theme.UIFont, fontSize, new Rectangle (10, 10, bitmap.Width - 20, bitmap.Height - 20), Color.Black, ContentAlignment.TopLeft);

            return Ink (bitmap, new Rectangle (0, 0, bitmap.Width, bitmap.Height));
        }
    }
}
