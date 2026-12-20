using System.Drawing;
using Majorsilence.Forms;

namespace ControlGallery.Panels;

public class FlowLayoutPanelPanel : Panel
{
    private readonly System.Drawing.Color[] colors = [
        System.Drawing.Color.CornflowerBlue,
        System.Drawing.Color.LightPink,
        System.Drawing.Color.LightSeaGreen,
        System.Drawing.Color.LightYellow,
        System.Drawing.Color.LightCoral,
        System.Drawing.Color.LightGray,
        System.Drawing.Color.LightGreen,
        System.Drawing.Color.LightGoldenrodYellow
    ];

    public FlowLayoutPanelPanel ()
    {
        // Dock is explicit because SplitContainer's constructor no longer forces DockStyle.Fill
        // (LAY-08): WinForms' inherits DockStyle.None, and the forced Fill silently overrode the
        // Anchor + Location + Size a designer emits. This was the only place in the tree relying on
        // it; the sibling SplitContainer samples already set Dock themselves.
        var container = Controls.Add (new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterColor = Color.DarkGray });

        var ltr = container.Panel1.Controls.Add (new FlowLayoutPanel { Dock = DockStyle.Fill });
        var ttb = container.Panel2.Controls.Add (new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown });

        foreach (var color in colors)
            ltr.Controls.Add (CreatePanel (color));

        foreach (var color in colors)
            ttb.Controls.Add (CreatePanel (color));
    }

    private static Panel CreatePanel (System.Drawing.Color color)
    {
        var panel = new Panel { Height = 100, Width = 100 };
        panel.Style.BackgroundColor = color;

        return panel;
    }
}
