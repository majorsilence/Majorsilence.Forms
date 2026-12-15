using System;
using System.Threading.Tasks;
using Xunit;
using MF = Majorsilence.Forms;

namespace Majorsilence.Forms.Theming.Avalonia.Tests
{
    using global::Avalonia;
    using global::Avalonia.Headless;

    // #775: a menu's drop-down is its own Avalonia window, placed at a screen point the core works out from the
    // item's logical bottom-left. That point has to be in the units Avalonia places windows in -- its
    // DesktopScaling per DIP, which is 1 on macOS (points) whatever the panel's RenderScaling, and RenderScaling
    // on Windows and X11 -- so it must agree with Avalonia's own PointToScreen of the same DIP point. The headless
    // platform behaves as Windows does (its DesktopScaling is its RenderScaling), so this cannot stand in for a
    // Mac; MenuDropDownDesktopScalingTests in the core suite does that. What it pins is the real Avalonia path:
    // the host reports Avalonia's own DesktopScaling, read live, and the drop-down window lands on Avalonia's
    // PointToScreen of the item, before and after the display's scale changes under a shown form.
    public class AvaloniaMenuDropDownPositionTests
    {
        [Fact]
        public Task A_menu_drops_down_where_Avalonia_puts_the_items_bottom_left_at_any_display_scale () => Headless.Run (() => {
            var form = new MF.Form { ClientSize = new System.Drawing.Size (400, 300) };
            var strip = new MF.MenuStrip ();
            var file = new MF.ToolStripMenuItem ("File");
            file.DropDownItems.Add (new MF.ToolStripMenuItem ("Open"));
            var edit = new MF.ToolStripMenuItem ("Edit");
            edit.DropDownItems.Add (new MF.ToolStripMenuItem ("Cut"));
            strip.Items.Add (file);
            strip.Items.Add (edit);
            form.Controls.Add (strip);

            try {
                form.Show ();
                var host = Assert.IsType<MF.MajorsilenceFormsWindowHost> (form.Backend);

                // Opens on a 2x display, then the window moves to a 1x one and back, as it does when a laptop's
                // lid closes onto an external monitor.
                foreach (var scaling in new[] { 2.0, 1.0, 2.0 }) {
                    host.SetRenderScaling (scaling);
                    host.UpdateLayout ();
                    host.IsDirty = true;
                    host.PaintFrame ();

                    Assert.Equal (host.DesktopScaling, form.DesktopScaling);

                    // The item's bottom-left (upstream opens it one pixel in) in the form's client, in logical
                    // units, which are the window's DIPs at UiScale 1; Avalonia converts that to where a window goes.
                    var logical = new System.Drawing.Point (edit.Bounds.Left + 1, edit.Bounds.Bottom);
                    for (MF.Control? c = strip; c is not null && c is not MF.ControlAdapter; c = c.Parent)
                        logical.Offset (c.Bounds.Location);
                    var expected = host.PointToScreen (new Point (logical.X, logical.Y));

                    edit.ShowDropDown ();
                    try {
                        var popup = MF.PopupWindow.ShownPopups[^1];
                        var popupHost = Assert.IsAssignableFrom<MF.MajorsilenceFormsWindowHost> (popup.Backend);
                        Assert.Equal (expected, popupHost.Position);
                    } finally {
                        edit.HideDropDown ();
                    }
                }
            } finally {
                form.Close ();
                form.Dispose ();
            }
        });

        // The reporter's third round: a menu left OPEN while the laptop's lid closed stayed where it was, as
        // the window went to the other display. A drop-down is its own Avalonia window and nothing ties it to
        // the one it was opened for, so the core puts it back on its item when the host reports the window
        // moved or its display's scale changed. What this pins is that Avalonia's PositionChanged and
        // ScalingChanged reach the core, and that the drop-down window lands on Avalonia's own PointToScreen
        // of the item each time.
        [Fact]
        public Task An_open_drop_down_stays_on_its_item_when_Avalonia_moves_or_rescales_the_window () => Headless.Run (() => {
            var form = new MF.Form { ClientSize = new System.Drawing.Size (400, 300) };
            var strip = new MF.MenuStrip ();
            var file = new MF.ToolStripMenuItem ("File");
            file.DropDownItems.Add (new MF.ToolStripMenuItem ("Open"));
            var edit = new MF.ToolStripMenuItem ("Edit");
            edit.DropDownItems.Add (new MF.ToolStripMenuItem ("Cut"));
            strip.Items.Add (file);
            strip.Items.Add (edit);
            form.Controls.Add (strip);

            try {
                form.Show ();
                var host = Assert.IsType<MF.MajorsilenceFormsWindowHost> (form.Backend);
                host.SetRenderScaling (2.0);
                host.UpdateLayout ();
                host.IsDirty = true;
                host.PaintFrame ();

                var logical = new System.Drawing.Point (edit.Bounds.Left + 1, edit.Bounds.Bottom);
                for (MF.Control? c = strip; c is not null && c is not MF.ControlAdapter; c = c.Parent)
                    logical.Offset (c.Bounds.Location);
                PixelPoint OnItem () => host.PointToScreen (new Point (logical.X, logical.Y));

                edit.ShowDropDown ();
                var popup = MF.PopupWindow.ShownPopups[^1];
                var popupHost = Assert.IsAssignableFrom<MF.MajorsilenceFormsWindowHost> (popup.Backend);
                Assert.Equal (OnItem (), popupHost.Position);

                // Avalonia's headless PointToScreen does not take the window's position into account, so a
                // move alone leaves the item's screen point where it was. The drop-down is put somewhere
                // else first, as the platform leaves it when it moves the two windows separately; the
                // window's move is then what brings it back.
                var left_at = new PixelPoint (popupHost.Position.X + 500, popupHost.Position.Y + 200);
                popupHost.Position = left_at;
                Assert.Equal (left_at, popupHost.Position);

                host.Position = new PixelPoint (host.Position.X + 700, host.Position.Y + 300);

                Assert.True (popup.Visible);
                Assert.Equal (OnItem (), popupHost.Position);

                // The headless desktop is in device pixels, as on Windows: at 1x the item is half as far
                // from the window's origin.
                var at_2x = popupHost.Position;
                host.SetRenderScaling (1.0);

                Assert.True (popup.Visible);
                Assert.NotEqual (at_2x, popupHost.Position);
                Assert.Equal (OnItem (), popupHost.Position);
            } finally {
                edit.HideDropDown ();
                form.Close ();
                form.Dispose ();
            }
        });
    }
}
