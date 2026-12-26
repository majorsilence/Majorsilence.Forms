using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // Colours and widths an application chose that the control drew without. The colours are ones nothing else paints.
    [Collection ("Headless")]
    public class ThemedControlColourTests : IDisposable
    {
        public ThemedControlColourTests ()
        {
            HeadlessRenderer.Use ();
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        public void Dispose ()
        {
            GC.SuppressFinalize (this);
            Application.SetDefaultFont (null!);
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        [Fact]
        public void TreeNode_WithNoColourOfItsOwn_TakesTheTreesForeColor ()
        {
            var tree = new TreeView { ForeColor = Color.Red };
            tree.Items.Add ("A long enough label MMMM");

            Assert.True (Reddish (tree) > 0);
        }

        [Fact]
        public void ListViewItem_WithNoColourOfItsOwn_TakesTheListsForeColor ()
        {
            var list = new ListView { ForeColor = Color.Red, View = View.Details };
            list.Columns.Add ("", 180);
            list.HeaderStyle = ColumnHeaderStyle.None;
            list.Items.Add ("A long enough label MMMM");

            Assert.True (Reddish (list) > 0);
        }

        [Theory]
        [InlineData ("ScrollBar {{ background-color: {0}; }}")]
        [InlineData ("ScrollBar::thumb {{ background-color: {0}; }}")]
        public void ScrollBar_WithTheUpstreamLook_DrawsAChosenColour (string css)
        {
            // Choosing a font is what turns the upstream look on.
            Application.SetDefaultFont (new Majorsilence.Forms.Drawing.Font (Control.DefaultFont.Name, 9f));
            Theme.LoadFromCss (string.Format (System.Globalization.CultureInfo.InvariantCulture, css, "#ff0000"));

            var bar = new VerticalScrollBar { Maximum = 30, LargeChange = 20 };

            Assert.True (Reddish (bar, width: 17) > 0);
        }

        [Fact]
        public void StatusStrip_WithASpring_GivesOtherLabelsOnlyTheirCaption ()
        {
            using var form = new Form { ClientSize = new Size (600, 300) };
            var spring = new ToolStripStatusLabel ("Title") { Spring = true };
            var short_one = new ToolStripStatusLabel ("3%");
            var longer = new ToolStripStatusLabel ("Page 33 of 91");
            var strip = new StatusStrip { SizingGrip = false };
            strip.Items.AddRange (new ToolStripItem[] { spring, short_one, longer });
            form.Controls.Add (strip);
            form.Show ();
            HeadlessRenderer.CapturePng (form);

            Assert.True (short_one.Width < longer.Width, $"{short_one.Width} / {longer.Width}");
            Assert.True (longer.Width < StatusStrip.DefaultItemWidth, $"{longer.Width}");
            Assert.True (spring.Width > 600 - 2 * StatusStrip.DefaultItemWidth, $"{spring.Width}");
        }

        [Fact]
        public void DropDownButton_WithoutAnArrow_ReservesNoRoomForOne ()
        {
            static int WidthOf (bool arrow)
            {
                using var form = new Form { ClientSize = new Size (600, 300) };
                var button = new ToolStripDropDownButton ("Sort") { ShowDropDownArrow = arrow };
                button.DropDownItems.Add ("Title");
                var strip = new ToolStrip ();
                strip.Items.Add (button);
                form.Controls.Add (strip);
                form.Show ();
                HeadlessRenderer.CapturePng (form);
                return button.Width;
            }

            Assert.True (WidthOf (false) < WidthOf (true));
        }

        // Pixels that are more red than anything else, so antialiased text counts.
        private static int Reddish (Control control, int width = 200)
        {
            using var form = new Form { ClientSize = new Size (300, 300) };
            control.SetBounds (0, 0, width, 200);
            form.Controls.Add (control);
            form.Show ();

            using var bitmap = SKBitmap.Decode (HeadlessRenderer.CapturePng (form));
            return bitmap.Pixels.Count (p => p.Red > 180 && p.Green < 110 && p.Blue < 110);
        }
    }
}
