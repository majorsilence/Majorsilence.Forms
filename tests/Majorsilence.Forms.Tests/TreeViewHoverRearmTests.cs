using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests;

/// <summary>
/// Issue #755: the reporter's NodeMouseHover handler (<c>toolTip.Show (text, tree)</c>) ran once on
/// entering the tree, then neither NodeMouseHover nor the tip came back until the pointer left the tree
/// and re-entered. Upstream raises NodeMouseHover for each node rested on (TreeView.cs, OnMouseHover)
/// and re-arms hover per message, and its hover only restarts when the pointer leaves the
/// SystemInformation.MouseHoverSize rectangle (TrackMouseEvent, TME_HOVER).
/// </summary>
[Collection ("Headless")]
public class TreeViewHoverRearmTests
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

    private static Point On (TreeView tree, int index, int dx = 4)
    {
        var row = tree.Nodes[index].DeviceBounds;
        return new Point (tree.DeviceToLogicalUnits (row.Left + dx), tree.DeviceToLogicalUnits (row.Top + row.Height / 2));
    }

    // Runs the backend's posted work -- the hover timer's ticks among it -- until the condition holds or
    // the time is up.
    private static bool PumpUntil (Func<bool> done, int milliseconds)
    {
        var clock = Stopwatch.StartNew ();

        while (clock.ElapsedMilliseconds < milliseconds) {
            Platform.Backend.DoEvents ();

            if (done ())
                return true;

            Thread.Sleep (10);
        }

        Platform.Backend.DoEvents ();
        return done ();
    }

    [Fact]
    public void A_NodeMouseHover_handler_that_throws_does_not_end_hover_for_the_rest_of_the_visit ()
    {
        var (form, tree) = ShownTree ();

        try {
            var hovered = new List<string> ();
            tree.NodeMouseHover += (_, e) => {
                hovered.Add (e.Node.Text);
                if (e.Node.Text == "alpha")
                    throw new InvalidOperationException ("handler failed");
            };

            tree.RaiseMouseMove (At (On (tree, 0)));
            Assert.Throws<InvalidOperationException> (tree.RaiseHoverAfterRest);

            // Moving on to the next node arms the rest period again, as it does after a handler that
            // returned normally. It stayed disarmed until the pointer left the tree.
            tree.RaiseMouseMove (At (On (tree, 1)));
            Assert.True (tree.IsHoverPending);

            tree.RaiseHoverAfterRest ();
            Assert.Equal (new[] { "alpha", "beta" }, hovered);
        } finally {
            form.Close ();
            form.Dispose ();
        }
    }

    [Fact]
    public void The_issue_755_handler_shows_a_tip_for_each_node_through_the_real_rest_timer ()
    {
        var (form, tree) = ShownTree ();
        // The reporter's tip: every property at its default, ShowAlways off included.
        using var tip = new ToolTip ();

        try {
            var hovered = new List<string> ();
            tree.NodeMouseHover += (_, e) => {
                hovered.Add (e.Node.Text);
                tip.Show ("Hovering over node " + e.Node.Text, tree);
            };

            var names = new[] { "alpha", "beta", "gamma" };

            for (var i = 0; i < names.Length; i++) {
                tree.RaiseMouseMove (At (On (tree, i)));

                Assert.True (PumpUntil (() => hovered.Count == i + 1, 3000), $"no NodeMouseHover for {names[i]}");
                Assert.True (tip.IsTipShown);
                Assert.Equal ("Hovering over node " + names[i], tip.PopupText);
            }

            Assert.Equal (names, hovered);
        } finally {
            form.Close ();
            form.Dispose ();
        }
    }

    [Fact]
    public void Motion_that_stays_inside_the_hover_rectangle_does_not_put_hover_off ()
    {
        var (form, tree) = ShownTree ();

        try {
            var hovered = new List<string> ();
            tree.NodeMouseHover += (_, e) => hovered.Add (e.Node.Text);

            var rest = On (tree, 1);
            tree.RaiseMouseMove (At (rest));

            // A motion event every 100 ms that moves the pointer by at most a pixel, as X11 sends for a
            // sub-pixel or valuator change: well within MouseHoverSize, and each one sooner than
            // MouseHoverTime after the last. Each restarted the rest period, so hover never came.
            var clock = Stopwatch.StartNew ();

            for (var i = 0; clock.ElapsedMilliseconds < SystemInformation.MouseHoverTime * 3; i++) {
                tree.RaiseMouseMove (At (new Point (rest.X + (i % 2), rest.Y)));
                PumpUntil (() => false, 100);
            }

            Assert.Equal (new[] { "beta" }, hovered);
        } finally {
            form.Close ();
            form.Dispose ();
        }
    }

    [Fact]
    public void Motion_that_leaves_the_hover_rectangle_restarts_the_rest ()
    {
        var (form, tree) = ShownTree ();

        try {
            var hovers = 0;
            tree.MouseHover += (_, _) => hovers++;

            var start = On (tree, 1);
            tree.RaiseMouseMove (At (start));

            // Moving further than MouseHoverSize every 100 ms is not resting: no hover yet.
            var clock = Stopwatch.StartNew ();

            for (var i = 1; clock.ElapsedMilliseconds < SystemInformation.MouseHoverTime * 2; i++) {
                tree.RaiseMouseMove (At (new Point (start.X + i * SystemInformation.MouseHoverSize.Width, start.Y)));
                PumpUntil (() => false, 100);
            }

            Assert.Equal (0, hovers);
            Assert.True (PumpUntil (() => hovers == 1, 3000));
        } finally {
            form.Close ();
            form.Dispose ();
        }
    }
}
