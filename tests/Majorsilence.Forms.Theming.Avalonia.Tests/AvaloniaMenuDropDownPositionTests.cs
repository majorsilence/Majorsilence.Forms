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
    }
}
