using System.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // The default metrics made an item its caption plus a fixed 70, whatever the shortcut: "Clear Image"
    // with Ctrl+Shift+N drew the shortcut over the caption.
    [Collection ("Headless")]
    public sealed class MenuShortcutWidthTests
    {
        public MenuShortcutWidthTests () => HeadlessRenderer.Use ();

        private static int Width (Keys shortcut, bool show = true)
        {
            var menu = new ContextMenuStrip ();
            var item = new ToolStripMenuItem ("Clear Image") { ShortcutKeys = shortcut, ShowShortcutKeys = show };
            menu.Items.Add (item);
            return item.GetPreferredSize (Size.Empty).Width;
        }

        [Fact]
        public void ALongShortcut_WidensTheItem ()
        {
            Assert.True (Width (Keys.Control | Keys.Shift | Keys.N) > Width (Keys.None));
        }

        [Fact]
        public void AHiddenShortcut_TakesNoRoom ()
        {
            Assert.Equal (Width (Keys.None), Width (Keys.Control | Keys.Shift | Keys.N, show: false));
        }
    }
}
