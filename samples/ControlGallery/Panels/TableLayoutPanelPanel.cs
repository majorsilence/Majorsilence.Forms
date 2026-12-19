using Majorsilence.Forms;

namespace ControlGallery.Panels;

public class TableLayoutPanelPanel : TableLayoutPanel
{
    private readonly System.Drawing.Color[] colors = [
        System.Drawing.Color.CornflowerBlue,
        System.Drawing.Color.LightPink,
        System.Drawing.Color.LightSeaGreen,
        System.Drawing.Color.LightYellow,
        System.Drawing.Color.LightCoral,
        System.Drawing.Color.LightGray,
        System.Drawing.Color.LightGreen,
        System.Drawing.Color.LightGoldenrodYellow,
        System.Drawing.Color.Violet,
        System.Drawing.Color.Orange
    ];

    public TableLayoutPanelPanel ()
    {
        ColumnCount = 2;
        RowCount = 5;

        ColumnStyles.Add (new ColumnStyle (SizeType.Percent, 50));
        ColumnStyles.Add (new ColumnStyle (SizeType.Percent, 50));

        RowStyles.Add (new RowStyle (SizeType.Percent, 20));
        RowStyles.Add (new RowStyle (SizeType.Percent, 20));
        RowStyles.Add (new RowStyle (SizeType.Percent, 20));
        RowStyles.Add (new RowStyle (SizeType.Percent, 20));
        RowStyles.Add (new RowStyle (SizeType.Percent, 20));

        for (var row = 0; row < RowCount; row++)
            for (var col = 0; col < ColumnCount; col++)
                Controls.Add (CreatePanel (colors[(row * ColumnCount) + col], row, col));
    }

    private Panel CreatePanel (System.Drawing.Color color, int row, int col)
    {
        var panel = new Panel { Height = 100, Width = 100 };
        panel.Style.BackgroundColor = color;

        LayoutSettings.SetColumn (panel, col);
        LayoutSettings.SetRow (panel, row);

        return panel;
    }
}
