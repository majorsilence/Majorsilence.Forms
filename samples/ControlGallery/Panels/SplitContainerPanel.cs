using System.Drawing;
using Majorsilence.Forms;
using SkiaSharp;

namespace ControlGallery.Panels
{
    public class SplitContainerPanel : Panel
    {
        public SplitContainerPanel ()
        {
            var sc1 = Controls.Add (new SplitContainer { Dock = DockStyle.Fill, SplitterColor = Color.Black, Panel1MinimumSize = 125, Panel2MinimumSize = 125 });
            var sc2 = sc1.Panel2.Controls.Add (new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 8, SplitterColor = Color.Green, Orientation = Orientation.Horizontal });

            sc1.Panel1.Style.BackgroundColor = System.Drawing.Color.CornflowerBlue;
            sc2.Panel1.Style.BackgroundColor = System.Drawing.Color.LightPink;

            sc1.Panel1.Controls.Add (new Button { Text = "Panel1", Left = 10, Top = 10 });
            sc2.Panel1.Controls.Add (new Button { Text = "Top Panel", Left = 10, Top = 10 });
            sc2.Panel2.Controls.Add (new Button { Text = "Bottom Panel", Left = 10, Top = 10 });
        }
    }
}
