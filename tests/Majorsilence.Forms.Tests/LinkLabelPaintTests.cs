using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // A link label draws glyph by glyph, each in its own colour: the link's characters in the link colour, the rest in
    // the text colour. Nothing else checked the colours, so every glyph could be drawn in one colour unnoticed.
    [Collection ("Headless")]
    public class LinkLabelPaintTests
    {
        [Fact]
        public void The_link_is_drawn_in_the_link_colour_and_the_rest_is_not ()
        {
            HeadlessRenderer.Use ();

            using var form = new Form { Size = new System.Drawing.Size (300, 120) };
            var label = new LinkLabel {
                Left = 10, Top = 10, Width = 260, Height = 40,
                Text = "LINK plain words",
                LinkArea = new LinkArea (0, 4),
                LinkColor = System.Drawing.Color.FromArgb (255, 0, 0),
                BackColor = System.Drawing.Color.White,
                // No underline, which is drawn in the link colour too: the glyphs are then the only red ink.
                LinkBehavior = LinkBehavior.NeverUnderline,
            };
            form.Controls.Add (label);

            form.Show ();
            HeadlessRenderer.CapturePng (form);
            HeadlessRenderer.CapturePng (form);

            var buffer = typeof (Control).GetMethod ("GetBackBuffer",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var bitmap = (SkiaSharp.SKBitmap) buffer.Invoke (label, null)!;

            int red = 0, dark = 0;
            for (var x = 0; x < bitmap.Width; x++)
                for (var y = 0; y < bitmap.Height; y++) {
                    var c = bitmap.GetPixel (x, y);
                    if (c.Red > c.Green + 100 && c.Red > c.Blue + 100)
                        red++;
                    else if (c.Red < 100 && c.Green < 100 && c.Blue < 100)
                        dark++;
                }

            Assert.True (red > 0, "the link's characters should be painted in its red LinkColor");
            Assert.True (dark > 0, "the characters outside the link should be painted in the dark text colour, not the link colour");
        }
    }
}
