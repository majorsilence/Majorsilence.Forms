using System;
using System.Collections.Generic;
using System.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests;

/// <summary>
/// Issue #736: ToolTip.Show (text, control) from a TreeView's NodeMouseHover. Upstream shows such a tip
/// at the cursor when the cursor is over the control, pops it after AutoPopDelay and when the pointer
/// leaves (ToolTip.cs, ShowTooltip / WmWindowPosChanging / WmPop), and raises NodeMouseHover once for
/// each node rested on (TreeView.cs, OnMouseHover). Here the tip sat in the middle of the tree, never
/// went away, and NodeMouseHover fired only for the first node of a visit.
/// </summary>
[Collection ("Headless")]
public class ToolTipShowAtCursorTests
{
    private static MouseEventArgs At (Point p) => new (MouseButtons.None, 0, p.X, p.Y, 0);

    private static (Form form, TreeView tree) ShownTree ()
    {
        HeadlessRenderer.Use ();
        var form = new Form { Size = new Size (400, 300) };
        var tree = new TreeView { Bounds = new Rectangle (10, 10, 300, 240) };
        tree.Nodes.Add ("alpha");
        tree.Nodes.Add ("beta");
        tree.Nodes.Add ("gamma");
        form.Controls.Add (tree);
        form.Show ();
        PaintSurface.Render (tree).Dispose ();   // nodes lay out on paint
        return (form, tree);
    }

    // A point inside the node's row, in the tree's (logical) client coordinates.
    private static Point On (TreeView tree, int index, int dx = 4)
    {
        var row = tree.Nodes[index].DeviceBounds;
        return new Point (tree.DeviceToLogicalUnits (row.Left + dx), tree.DeviceToLogicalUnits (row.Top + row.Height / 2));
    }

    [Fact]
    public void Show_with_the_pointer_over_the_control_puts_the_tip_at_the_cursor_not_the_middle ()
    {
        var (form, tree) = ShownTree ();
        using var tip = new ToolTip { ShowAlways = true, UseAnimation = false };

        try {
            var cursor = On (tree, 0);
            tree.RaiseMouseMove (At (cursor));
            tip.Show ("Hovering over alpha", tree);

            Assert.True (tip.IsTipShown);
            var location = tip.PopupLocation!.Value;
            var cursor_on_screen = tree.PointToScreen (cursor);
            var middle_on_screen = tree.PointToScreen (new Point (tree.Width / 2, tree.Height / 2));

            // The tip's corner is the cursor itself, as upstream's is (#838: it sat a cursor image's height
            // lower, against the next node or the one after) -- never the middle of the control.
            Assert.Equal (cursor_on_screen, location);
            Assert.NotEqual (middle_on_screen, location);
        } finally {
            form.Close ();
        }
    }

    [Fact]
    public void A_tip_lets_the_pointer_through_so_it_can_sit_under_the_cursor ()
    {
        var (form, tree) = ShownTree ();
        using var tip = new ToolTip { ShowAlways = true, UseAnimation = false };

        try {
            tree.RaiseMouseMove (At (On (tree, 0)));
            tip.Show ("alpha", tree);

            // Otherwise the tip takes the pointer from the tree, which sees MouseLeave and hides it.
            var popup = Assert.Single (PopupWindow.ShownPopups, p => p.IsToolTip && ReferenceEquals (p.OwnerWindow, form));
            Assert.True (((HeadlessWindowHost) popup.Backend).IsPointerTransparent);
        } finally {
            form.Close ();
        }
    }

    [Fact]
    public void A_host_that_cannot_let_the_pointer_through_keeps_the_tip_below_the_cursor ()
    {
        var (form, tree) = ShownTree ();
        using var tip = new ToolTip { ShowAlways = true, UseAnimation = false };
        var backend = (HeadlessPlatformBackend) Majorsilence.Forms.Backends.Platform.Backend;

        try {
            backend.ConfigureWindow = host => host.SupportsPointerTransparency = false;

            var cursor = On (tree, 0);
            tree.RaiseMouseMove (At (cursor));
            tip.Show ("alpha", tree);

            var expected = tree.PointToScreen (ToolTip.BelowCursor (cursor));
            Assert.Equal (expected, tip.PopupLocation);
            Assert.True (expected.Y > tree.PointToScreen (cursor).Y);
        } finally {
            backend.ConfigureWindow = null;
            form.Close ();
        }
    }

    [Fact]
    public void A_second_Show_after_the_pointer_moves_replaces_the_text_and_follows_the_cursor ()
    {
        var (form, tree) = ShownTree ();
        using var tip = new ToolTip { ShowAlways = true, UseAnimation = false };

        try {
            var first = On (tree, 0);
            tree.RaiseMouseMove (At (first));
            tip.Show ("one", tree);
            var first_location = tip.PopupLocation!.Value;

            var second = On (tree, 2, dx: 20);
            tree.RaiseMouseMove (At (second));
            tip.Show ("two", tree);

            Assert.True (tip.IsTipShown);
            Assert.Equal ("two", tip.PopupText);
            // The tip moves on screen exactly as far as the cursor does (both in device pixels).
            var first_on_screen = tree.PointToScreen (first);
            var second_on_screen = tree.PointToScreen (second);
            Assert.Equal (new Size (second_on_screen.X - first_on_screen.X, second_on_screen.Y - first_on_screen.Y),
                new Size (tip.PopupLocation!.Value.X - first_location.X, tip.PopupLocation!.Value.Y - first_location.Y));
        } finally {
            form.Close ();
        }
    }

    [Fact]
    public void A_tip_shown_at_the_cursor_pops_after_AutoPopDelay ()
    {
        var (form, tree) = ShownTree ();
        using var tip = new ToolTip { ShowAlways = true, UseAnimation = false, AutoPopDelay = 7000 };

        try {
            tree.RaiseMouseMove (At (On (tree, 1)));
            tip.Show ("beta", tree);

            Assert.True (tip.IsTipShown);
            Assert.True (tip.IsHidePending);

            tip.ElapseHideDelay ();
            Assert.False (tip.IsTipShown);
        } finally {
            form.Close ();
        }
    }

    [Fact]
    public void A_tip_shown_at_the_cursor_hides_when_the_pointer_leaves_the_control ()
    {
        var (form, tree) = ShownTree ();
        using var tip = new ToolTip { ShowAlways = true, UseAnimation = false };

        try {
            tree.RaiseMouseMove (At (On (tree, 1)));
            tip.Show ("beta", tree);
            Assert.True (tip.IsTipShown);

            tree.RaiseMouseLeave (EventArgs.Empty);
            Assert.False (tip.IsTipShown);
        } finally {
            form.Close ();
        }
    }

    [Fact]
    public void Show_with_the_pointer_elsewhere_still_centres_the_tip_and_keeps_it ()
    {
        var (form, tree) = ShownTree ();
        using var tip = new ToolTip { ShowAlways = true, UseAnimation = false };

        try {
            tip.Show ("centred", tree);

            Assert.True (tip.IsTipShown);
            Assert.False (tip.IsHidePending);   // upstream: no duration, no timer, off the control
            Assert.Equal (tree.PointToScreen (new Point (tree.Width / 2, tree.Height / 2)), tip.PopupLocation);
        } finally {
            form.Close ();
        }
    }

    [Fact]
    public void NodeMouseHover_fires_once_for_each_node_the_pointer_rests_on ()
    {
        var (form, tree) = ShownTree ();

        try {
            var hovered = new List<string> ();
            var mouse_hovers = 0;
            tree.NodeMouseHover += (_, e) => hovered.Add (e.Node.Text);
            tree.MouseHover += (_, _) => mouse_hovers++;

            tree.RaiseMouseMove (At (On (tree, 0)));
            tree.RaiseHoverAfterRest ();
            tree.RaiseMouseMove (At (On (tree, 1)));
            tree.RaiseHoverAfterRest ();
            tree.RaiseMouseMove (At (On (tree, 1, dx: 12)));   // rests again on the same node
            tree.RaiseHoverAfterRest ();

            Assert.Equal (new[] { "alpha", "beta" }, hovered);
            Assert.Equal (1, mouse_hovers);                    // MouseHover itself: once per visit

            // Leaving and coming back names the node again, as upstream's WM_MOUSELEAVE reset does.
            tree.RaiseMouseLeave (EventArgs.Empty);
            tree.RaiseMouseMove (At (On (tree, 1)));
            tree.RaiseHoverAfterRest ();

            Assert.Equal (new[] { "alpha", "beta", "beta" }, hovered);
            Assert.Equal (2, mouse_hovers);
        } finally {
            form.Close ();
        }
    }

    [Fact]
    public void The_issue_736_NodeMouseHover_tip_follows_the_nodes_and_goes_with_the_pointer ()
    {
        var (form, tree) = ShownTree ();
        using var tip = new ToolTip { ShowAlways = true, UseAnimation = false };

        try {
            tree.NodeMouseHover += (_, e) => tip.Show ("Hovering over node " + e.Node.Text, tree);

            var alpha = On (tree, 0);
            tree.RaiseMouseMove (At (alpha));
            tree.RaiseHoverAfterRest ();
            Assert.Equal ("Hovering over node alpha", tip.PopupText);

            var gamma = On (tree, 2);
            tree.RaiseMouseMove (At (gamma));
            tree.RaiseHoverAfterRest ();
            Assert.Equal ("Hovering over node gamma", tip.PopupText);
            Assert.Equal (tree.PointToScreen (gamma), tip.PopupLocation);

            tree.RaiseMouseLeave (EventArgs.Empty);
            Assert.False (tip.IsTipShown);
        } finally {
            form.Close ();
        }
    }
}
