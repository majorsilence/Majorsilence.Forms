using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Printing;
using Majorsilence.Forms.Telerik;
using Xunit;

namespace Majorsilence.Forms.Tests;

// Controls that own their scroll bars and moved only by the wheel or the thumb: a finger drag over them did
// nothing. GestureTests has ListBox's and TreeView's vertical drags, which already worked.
[Collection ("Headless")]
public class TouchScrollTests
{
    private static readonly string LongText = string.Join ("\n", Enumerable.Range (0, 80).Select (i => $"Line {i} " + new string ('x', 80)));

    private static void With<T> (T control, Action<Form, T, Point> body) where T : Control
    {
        var form = new Form { Size = new Size (400, 320) };
        try {
            form.Controls.Add (control);
            form.Show ();
            Paint (form);
            body (form, control, WindowPoint.DeviceIn (control, 60, 60));
        } finally {
            form.Close ();
        }
    }

    private static void Paint (Form form) => HeadlessRenderer.CapturePng (form, 400, 320);

    // As a backend delivers it: small steps in device pixels.
    private static void Drag (Form form, Point at, int dx, int dy)
    {
        for (var i = 0; i < 10; i++)
            form.HandleScrollGesture (at.X, at.Y, form.LogicalToDeviceUnits (dx) / 10, form.LogicalToDeviceUnits (dy) / 10);
        Paint (form);
    }

    private static TextBox MultilineBox () => new TextBox {
        Bounds = new Rectangle (0, 0, 200, 120), Multiline = true, WordWrap = false, ScrollBars = ScrollBars.Both, Text = LongText
    };

    [Fact]
    public void A_multiline_text_box_follows_the_finger_both_ways_and_stops_at_the_start ()
        => With (MultilineBox (), (form, box, at) => {
            Drag (form, at, -50, -100);
            Assert.Equal (box.LogicalToDeviceUnits (100), box.VerticalScrollBar.Value);
            Assert.Equal (box.LogicalToDeviceUnits (50), box.HorizontalScrollBar.Value);

            Drag (form, at, 500, 500);
            Assert.Equal (0, box.VerticalScrollBar.Value);
            Assert.Equal (0, box.HorizontalScrollBar.Value);
        });

    [Fact]
    public void A_text_box_with_no_scroll_bars_pans_to_its_last_line ()
    {
        var box = MultilineBox ();
        box.ScrollBars = ScrollBars.None;

        With (box, (form, b, at) => {
            var first = b.GetPositionFromCharIndex (0).Y;
            Drag (form, at, 0, -100);
            Assert.InRange (b.GetPositionFromCharIndex (0).Y, first - 101, first - 99);

            Drag (form, at, 0, -20000);
            Assert.InRange (b.GetPositionFromCharIndex (b.TextLength - 1).Y, 0, b.Height);
        });
    }

    [Fact]
    public void A_drag_that_scrolls_a_text_box_does_not_select_or_jump_to_the_start ()
        => With (MultilineBox (), (form, box, at) => {
            Drag (form, at, 0, -200);

            // The finger lands, moves a little as a mouse move before the drag is known to be one, then scrolls.
            // The contact's later moves and its release still arrive.
            form.HandlePointerPressed (MouseButtons.Left, at.X, at.Y, Keys.None);
            form.HandlePointerMoved (MouseButtons.Left, at.X + 25, at.Y, Keys.None);
            var before = box.VerticalScrollBar.Value;
            Drag (form, at, 0, -100);
            form.HandlePointerMoved (MouseButtons.Left, at.X + 60, at.Y + 30, Keys.None);
            form.HandlePointerReleased (MouseButtons.Left, at.X + 60, at.Y + 30, Keys.None);
            Paint (form);

            Assert.Equal (before + box.LogicalToDeviceUnits (100), box.VerticalScrollBar.Value);
            Assert.Equal (0, box.SelectionLength);

            // The next press is an ordinary one.
            form.HandlePointerPressed (MouseButtons.Left, at.X, at.Y, Keys.None);
            form.HandlePointerMoved (MouseButtons.Left, at.X + 60, at.Y, Keys.None);
            form.HandlePointerReleased (MouseButtons.Left, at.X + 60, at.Y, Keys.None);
            Assert.True (box.SelectionLength > 0, "a drag after the pan should select again");
        });

    [Fact]
    public void A_drag_over_a_text_box_with_nothing_to_scroll_pans_the_panel_round_it ()
    {
        var panel = new Panel { Bounds = new Rectangle (0, 0, 200, 150), AutoScroll = true };
        panel.Controls.Add (new TextBox { Bounds = new Rectangle (0, 0, 150, 120), Multiline = true, ScrollBars = ScrollBars.Vertical, Text = "short" });
        panel.Controls.Add (new Label { Bounds = new Rectangle (0, 600, 100, 20) });

        With (panel, (form, p, at) => {
            Drag (form, at, 0, -50);
            Assert.Equal (-50, p.AutoScrollPosition.Y);
        });
    }

    private static DataGridView Grid ()
    {
        var grid = new DataGridView { Bounds = new Rectangle (0, 0, 220, 160) };
        for (var c = 0; c < 6; c++)
            grid.Columns.Add ("c" + c, "Column " + c);
        for (var r = 0; r < 60; r++)
            grid.Rows.Add ("a" + r, "b", "c", "d", "e", "f");
        return grid;
    }

    [Fact]
    public void A_grid_scrolls_a_row_for_each_row_height_dragged_and_stores_nothing_past_the_end ()
        => With (Grid (), (form, grid, at) => {
            var row = grid.GetCellBounds (0, 0).Height;

            // Three rows and a half, in steps smaller than a row.
            var steps = row * 7 / 2;
            for (var i = 0; i < steps; i++)
                form.HandleScrollGesture (at.X, at.Y, 0, -1);
            Paint (form);
            Assert.InRange (grid.FirstDisplayedScrollingRowIndex, 3, 3);

            Drag (form, at, 0, 5000);
            Assert.Equal (0, grid.FirstDisplayedScrollingRowIndex);

            // Turning back moves it at once.
            form.HandleScrollGesture (at.X, at.Y, 0, -(row + grid.LogicalToDeviceUnits (2)));
            Assert.Equal (1, grid.FirstDisplayedScrollingRowIndex);
        });

    [Fact]
    public void A_grid_scrolls_sideways_by_the_fingers_distance ()
        => With (Grid (), (form, grid, at) => {
            Drag (form, at, -40, 0);
            Assert.Equal (40, grid.HorizontalScrollingOffset);
        });

    [Fact]
    public void Resizing_a_grids_column_with_a_finger_does_not_scroll_it ()
        => With (Grid (), (form, grid, _) => {
            var header = grid.GetCellBounds (-1, 0);
            var origin = WindowPoint.DeviceIn (grid, 0, 0);
            var edge = new Point (origin.X + header.Right - 1, origin.Y + header.Top + header.Height / 2);
            var width = grid.Columns[0].Width;

            form.HandlePointerPressed (MouseButtons.Left, edge.X, edge.Y, Keys.None);
            Drag (form, edge, -40, 0);
            form.HandlePointerMoved (MouseButtons.Left, edge.X + grid.LogicalToDeviceUnits (30), edge.Y, Keys.None);
            form.HandlePointerReleased (MouseButtons.Left, edge.X + grid.LogicalToDeviceUnits (30), edge.Y, Keys.None);

            Assert.Equal (0, grid.HorizontalScrollingOffset);
            Assert.Equal (width + 30, grid.Columns[0].Width);
        });

    [Fact]
    public void A_list_box_scrolls_sideways ()
    {
        var list = new ListBox { Bounds = new Rectangle (0, 0, 120, 120), HorizontalScrollbar = true, HorizontalExtent = 500 };
        for (var i = 0; i < 40; i++)
            list.Items.Add ($"Item {i}");

        With (list, (form, l, at) => {
            Drag (form, at, -70, 0);
            Assert.Equal (l.LogicalToDeviceUnits (70), l.HorizontalOffset);
            Assert.Equal (0, l.FirstVisibleIndex);
        });
    }

    [Fact]
    public void A_multi_column_list_box_scrolls_by_whole_columns ()
    {
        var list = new ListBox { Bounds = new Rectangle (0, 0, 130, 120), MultiColumn = true, ColumnWidth = 50 };
        for (var i = 0; i < 80; i++)
            list.Items.Add ($"Item {i}");

        With (list, (form, l, at) => {
            Drag (form, at, -40, 0);
            Assert.Equal (0, l.TopIndex);

            Drag (form, at, -80, 0);    // 120 in all: two columns and part of a third
            Assert.Equal (2 * l.RowsPerColumn, l.TopIndex);
        });
    }

    [Fact]
    public void A_tree_view_scrolls_sideways ()
    {
        var tree = new TreeView { Bounds = new Rectangle (0, 0, 120, 120) };
        tree.Nodes.Add (new string ('w', 80));

        With (tree, (form, t, at) => {
            Assert.True (t.HorizontalScrollBarVisible);
            Drag (form, at, -70, 0);
            Assert.Equal (t.LogicalToDeviceUnits (70), t.HorizontalScrollOffset);
        });
    }

    [Fact]
    public void A_swipe_over_a_list_box_does_not_select_the_row_it_ends_on ()
    {
        var list = new ListBox { Bounds = new Rectangle (0, 0, 160, 120) };
        for (var i = 0; i < 40; i++)
            list.Items.Add ($"Item {i}");

        With (list, (form, l, at) => {
            var clicks = 0;
            l.Click += (_, _) => clicks++;

            form.HandlePointerPressed (MouseButtons.Left, at.X, at.Y, Keys.None);
            var selected = l.SelectedIndex;
            Drag (form, at, 0, -100);
            form.HandlePointerReleased (MouseButtons.Left, at.X, at.Y, Keys.None);

            Assert.True (l.FirstVisibleIndex > 0);
            Assert.Equal (selected, l.SelectedIndex);
            Assert.Equal (0, clicks);
        });
    }

    [Fact]
    public void A_zoomed_preview_page_moves_with_the_finger_and_does_not_turn ()
    {
        using var document = new PrintDocument ();
        var page = 0;
        document.BeginPrint += (_, _) => page = 0;
        document.PrintPage += (_, e) => e.HasMorePages = ++page < 2;

        With (new PrintPreviewControl { Bounds = new Rectangle (0, 0, 300, 200), AutoZoom = false, Zoom = 1 }, (form, preview, at) => {
            preview.Document = document;
            var before = preview.PageBoundsAt (0).Location;

            Drag (form, at, -30, -60);
            var after = preview.PageBoundsAt (0).Location;
            Assert.Equal (preview.LogicalToDeviceUnits (30), before.X - after.X);
            Assert.Equal (preview.LogicalToDeviceUnits (60), before.Y - after.Y);

            Drag (form, at, 0, -20000);
            Assert.Equal (0, preview.StartPage);
        });
    }

    [Fact]
    public void An_explorer_bar_pans_from_a_drag_over_its_items_or_an_open_page ()
    {
        var view = new RadPageView { Bounds = new Rectangle (0, 0, 250, 250) };
        var pages = Enumerable.Range (0, 6).Select (i => new RadPageViewPage { Text = "Page " + i }).ToArray ();
        foreach (var page in pages)
            view.Controls.Add (page);
        view.ViewMode = PageViewMode.ExplorerBar;
        pages[5].IsContentVisible = true;

        With (view, (form, v, _) => {
            // The last page added heads the stack: its item, then its page.
            var item = v.ExplorerItemBounds (pages[5]);
            var over_item = WindowPoint.DeviceIn (v, 60, item.Top + 10);
            Drag (form, over_item, 0, -40);
            Assert.Equal (40, v.ExplorerScrollOffset);

            var over_page = WindowPoint.DeviceIn (pages[5], 40, 100);
            Drag (form, over_page, 0, -30);
            Assert.Equal (70, v.ExplorerScrollOffset);
        });
    }
}
