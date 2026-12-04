using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // #760: a theme with a TextBox:focus rule (a blue border or ring) painted it on the tree's in-place label
    // editor, which is focused for its whole life, so every edit showed a coloured line along the editor's
    // edge. The native edit control upstream shows has no focus decoration.
    [Collection ("Headless")]
    public class LabelEditBoxFocusStyleTests : IDisposable
    {
        public LabelEditBoxFocusStyleTests () => Theme.SetBuiltInTheme (BuiltInTheme.Light);

        public void Dispose ()
        {
            GC.SuppressFinalize (this);
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        private static readonly SKColor Focus = new (0x00, 0x78, 0xD4);

        private const string Css = "TextBox { background-color: #ffffff; border: 1px solid #888888; } "
            + "TextBox:focus { border-color: #0078d4; outline-color: #0078d4; }";

        // The colour of the editor's left border, one logical pixel in from its edge.
        private static SKColor EditorBorder (Control host, Func<Control, TextBox> open)
        {
            HeadlessRenderer.Use ();
            Theme.LoadFromCss (Css);

            using var form = new Form { ClientSize = new Size (300, 200), FormBorderStyle = FormBorderStyle.None };
            host.Dock = DockStyle.Fill;
            form.Controls.Add (host);
            form.Show ();

            var editor = open (host);
            Assert.True (editor.Focused);

            using var bitmap = SKBitmap.Decode (HeadlessRenderer.CapturePng (form, 300, 200));
            var scale = bitmap.Width / 300f;
            var x = editor.Left;
            var y = editor.Top + editor.Height / 2;
            return bitmap.GetPixel ((int) (x * scale), (int) (y * scale));
        }

        [Fact]
        public void The_tree_label_editor_does_not_take_the_themes_focus_style ()
        {
            var border = EditorBorder (new TreeView { LabelEdit = true }, host => {
                var tree = (TreeView) host;
                var node = new TreeNode ("node");
                tree.Nodes.Add (node);
                tree.SelectedNode = node;
                node.BeginEdit ();
                return tree.LabelEditor!;
            });

            Assert.NotEqual (Focus, border);
        }

        [Fact]
        public void An_ordinary_focused_TextBox_still_takes_it ()
        {
            var border = EditorBorder (new Panel (), host => {
                var box = new TextBox { Location = new Point (20, 20), Size = new Size (150, 30) };
                host.Controls.Add (box);
                box.Focus ();
                return box;
            });

            Assert.Equal (Focus, border);
        }
    }
}
