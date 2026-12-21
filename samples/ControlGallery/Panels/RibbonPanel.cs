using Majorsilence.Forms;

namespace ControlGallery.Panels
{
    public class RibbonPanel : Panel
    {
        public RibbonPanel ()
        {
            // Tall enough for three rows of small items above the group captions.
            var ribbon = Controls.Add (new Ribbon { Height = 124 });

            // The application button: the File menu at the left of the tabs.
            ribbon.ApplicationButton.Visible = true;
            ribbon.ApplicationButton.DropDownItems.Add (new ToolStripMenuItem ("New") { ShortcutKeys = Keys.Control | Keys.N });
            ribbon.ApplicationButton.DropDownItems.Add (new ToolStripMenuItem ("Open...") { ShortcutKeys = Keys.Control | Keys.O });
            ribbon.ApplicationButton.DropDownItems.Add (new ToolStripSeparator ());
            ribbon.ApplicationButton.DropDownItems.Add (new ToolStripMenuItem ("Exit"));

            var home_tab = ribbon.TabPages.Add ("Home");

            // A large split button beside a stack of small items.
            var clipboard = home_tab.Groups.Add ("Clipboard");
            var paste = new ToolStripSplitButton ("Paste", ImageLoader.Get ("paste.png"));
            paste.DropDownItems.Add (new ToolStripMenuItem ("Paste Special..."));
            clipboard.Items.Add (paste);

            var clipboard_stack = clipboard.Items.Add (new RibbonItemStack ());
            clipboard_stack.AddRow (new ToolStripButton ("Cut", ImageLoader.Get ("cut.png")));
            clipboard_stack.AddRow (new ToolStripButton ("Copy", ImageLoader.Get ("copy.png")));
            clipboard_stack.AddRow (new ToolStripButton ("Delete", ImageLoader.Get ("delete-red.png")) { Enabled = false });

            // A hosted control, latching buttons and a small drop-down.
            var view = home_tab.Groups.Add ("View");
            var view_stack = view.Items.Add (new RibbonItemStack ());

            var zoom = new ToolStripComboBox { Size = new System.Drawing.Size (90, 22), ToolTipText = "Zoom" };
            zoom.Items.AddRange (new object[] { "50%", "100%", "200%" });
            zoom.Text = "100%";
            view_stack.AddRow (zoom);

            view_stack.AddRow (
                new ToolStripButton ("Folders", ImageLoader.Get ("layout-folder-pane.png")) { CheckOnClick = true, Checked = true },
                new ToolStripButton ("Drives", ImageLoader.Get ("drive.png")) { CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Show drives" });

            var sort = new ToolStripDropDownButton ("Sort by");
            sort.DropDownItems.Add (new ToolStripMenuItem ("Name"));
            sort.DropDownItems.Add (new ToolStripMenuItem ("Date"));
            view_stack.AddRow (sort);

            var group1 = home_tab.Groups.Add ("Home");
            group1.Items.Add ("Parent Folder", ImageLoader.Get ("folder-up.png"));

            var group2 = home_tab.Groups.Add ("Actions");
            group2.Items.Add ("New Folder", ImageLoader.Get ("folder-add.png"));
            group2.Items.Add ("Search", ImageLoader.Get ("search.png"));
            group2.Items.Add ("Delete", ImageLoader.Get ("delete-red.png")).Enabled = false;

            var share_tab = ribbon.TabPages.Add ("Share");

            var share_group = share_tab.Groups.Add ("Send");
            share_group.Items.Add ("Email", ImageLoader.Get ("mail.png"));
            share_group.Items.Add ("Zip", ImageLoader.Get ("compress.png"));
            share_group.Items.Add ("Burn DVD", ImageLoader.Get ("cd-burn.png"));
            share_group.Items.Add (new MenuSeparatorItem ());
            share_group.Items.Add ("Print", ImageLoader.Get ("print.png"));

            var view_tab = ribbon.TabPages.Add ("View");

            var group3 = view_tab.Groups.Add ("Themes");
            group3.Items.Add ("Default", ImageLoader.Get ("swatches.png"));
            group3.Items.Add ("Green", ImageLoader.Get ("swatches.png"));
            group3.Items.Add ("Orange", ImageLoader.Get ("swatches.png"));
            group3.Items.Add ("Purple", ImageLoader.Get ("swatches.png"));
            group3.Items.Add ("Hotdog Stand", ImageLoader.Get ("swatches.png"));
        }
    }
}
