using System.ComponentModel;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    public class SplitContainerTests
    {
        [Fact]
        public void ImplementsISupportInitialize ()
        {
            // WinForms designer-generated InitializeComponent code always brackets a
            // SplitContainer's property assignments with
            // ((ISupportInitialize)(this.splitContainer1)).BeginInit()/EndInit() -- found via a
            // real migrated designer app (ReportDesigner.Forms) crashing with
            // InvalidCastException on that cast for every dialog containing a SplitContainer
            // (DialogDatabase, DataSetsCtl, DialogExprEditor, RdlUserControl, SQLCtl -- reachable
            // just from File > New, which constructs DialogDatabase).
            using var control = new SplitContainer ();
            var isi = Assert.IsAssignableFrom<ISupportInitialize> (control);

            isi.BeginInit ();
            isi.EndInit ();
        }

        // Panel1 is docked with a fixed extent, so hiding Panel2 left it at the splitter distance with the rest of the container
        // empty: a window with a collapsible lower pane showed its main pane 50 pixels tall.
        [Theory]
        [InlineData (Orientation.Horizontal)]
        [InlineData (Orientation.Vertical)]
        public void CollapsingPanel2LetsPanel1FillTheContainer (Orientation orientation)
        {
            using var form = new Form { Width = 800, Height = 600 };
            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = orientation };
            form.Controls.Add (split);
            form.Show ();
            split.SplitterDistance = 120;

            split.Panel2Collapsed = true;
            form.PerformLayout ();

            Assert.Equal (split.ClientSize.Width, split.Panel1.Width);
            Assert.Equal (split.ClientSize.Height, split.Panel1.Height);
            Assert.False (split.Panel2.Visible);
        }

        [Theory]
        [InlineData (Orientation.Horizontal)]
        [InlineData (Orientation.Vertical)]
        public void ExpandingPanel2AgainRestoresTheSplitterDistance (Orientation orientation)
        {
            using var form = new Form { Width = 800, Height = 600 };
            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = orientation };
            form.Controls.Add (split);
            form.Show ();
            split.SplitterDistance = 150;

            split.Panel2Collapsed = true;
            split.Panel2Collapsed = false;
            form.PerformLayout ();

            Assert.Equal (150, split.SplitterDistance);
            Assert.True (split.Panel2.Visible);
            Assert.True (split.Panel2.Width > 0 && split.Panel2.Height > 0);
        }

        [Fact]
        public void CollapsingPanel1LetsPanel2FillTheContainer ()
        {
            using var form = new Form { Width = 800, Height = 600 };
            var split = new SplitContainer { Dock = DockStyle.Fill };
            form.Controls.Add (split);
            form.Show ();

            split.Panel1Collapsed = true;
            form.PerformLayout ();

            Assert.Equal (split.ClientSize.Width, split.Panel2.Width);
        }
    }
}