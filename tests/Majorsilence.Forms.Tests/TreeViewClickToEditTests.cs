using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Renderers;
using Xunit;

namespace Majorsilence.Forms.Tests;

/// <summary>
/// Issue #894: with LabelEdit on, clicking a node that is already selected did nothing; only F2 and
/// TreeNode.BeginEdit began an edit. comctl32's tree (TV_ButtonDown) arms a timer of the double-click time
/// when the label of the selected node is pressed in a tree that already has the focus, and edits when it
/// fires -- the wait is what tells that click from a double-click.
/// </summary>
[Collection ("Headless")]
public class TreeViewClickToEditTests
{
    private static void Shown (Action<Form, TreeView, Button> body, bool label_edit = true)
    {
        HeadlessRenderer.Use ();

        using var form = new Form { Size = new Size (400, 300) };
        var tree = new TreeView { Bounds = new Rectangle (10, 10, 300, 200), LabelEdit = label_edit };
        var other = new Button { Bounds = new Rectangle (10, 220, 80, 24), Text = "other" };
        var parent = tree.Nodes.Add ("alpha");
        parent.Nodes.Add ("child");
        tree.Nodes.Add ("beta");
        form.Controls.Add (tree);
        form.Controls.Add (other);
        form.Show ();
        PaintSurface.Render (tree).Dispose ();   // nodes lay out on paint
        tree.Focus ();

        body (form, tree, other);
    }

    private static Point OnLabel (TreeView tree, TreeNode node)
    {
        var label = RenderManager.GetRenderer<TreeViewRenderer> ()!.TextBoundsFor (tree, node);
        return new Point (tree.DeviceToLogicalUnits (label.Left + System.Math.Min (label.Width / 2, 6)), tree.DeviceToLogicalUnits (label.Top + label.Height / 2));
    }

    private static void Press (TreeView tree, Point p, int clicks = 1)
        => tree.RaiseMouseDown (new MouseEventArgs (MouseButtons.Left, clicks, p.X, p.Y, 0));

    private static void Release (TreeView tree, Point p, int clicks = 1)
        => tree.RaiseMouseUp (new MouseEventArgs (MouseButtons.Left, clicks, p.X, p.Y, 0));

    private static void Click (TreeView tree, Point p)
    {
        Press (tree, p);
        Release (tree, p);
        tree.RaiseClick (new MouseEventArgs (MouseButtons.Left, 1, p.X, p.Y, 0));
    }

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
    public void Clicking_the_selected_nodes_label_begins_an_edit_once_the_double_click_time_has_passed ()
    {
        Shown ((_, tree, _) => {
            var node = tree.Nodes[1];
            tree.SelectedNode = node;

            Click (tree, OnLabel (tree, node));

            // Not at once: a second click may still be coming.
            Assert.Null (tree.EditingNode);
            Assert.True (tree.IsLabelEditPending);

            tree.RaiseLabelEditTimerElapsed ();

            Assert.Same (node, tree.EditingNode);
            Assert.Equal ("beta", tree.LabelEditor!.Text);
            Assert.False (tree.IsLabelEditPending);
        });
    }

    [Fact]
    public void The_reporters_two_clicks_select_and_then_edit_on_the_real_timer ()
    {
        Shown ((_, tree, _) => {
            var node = tree.Nodes[1];
            var at = OnLabel (tree, node);
            var asked = 0;
            tree.BeforeLabelEdit += (_, e) => { if (ReferenceEquals (e.Node, node)) asked++; };

            Click (tree, at);                       // selects
            Assert.Same (node, tree.SelectedNode);
            Assert.False (tree.IsLabelEditPending);

            Click (tree, at);                       // edits, after the wait
            Assert.True (PumpUntil (() => tree.EditingNode is not null, SystemInformation.DoubleClickTime * 6));
            Assert.Same (node, tree.EditingNode);
            Assert.Equal (1, asked);
        });
    }

    [Fact]
    public void A_click_that_selects_the_node_does_not_edit_it ()
    {
        Shown ((_, tree, _) => {
            tree.SelectedNode = tree.Nodes[0];

            Click (tree, OnLabel (tree, tree.Nodes[1]));

            Assert.Same (tree.Nodes[1], tree.SelectedNode);
            Assert.False (tree.IsLabelEditPending);
        });
    }

    [Fact]
    public void A_click_that_brings_the_focus_to_the_tree_does_not_edit ()
    {
        Shown ((_, tree, other) => {
            var node = tree.Nodes[1];
            tree.SelectedNode = node;
            other.Focus ();
            Assert.False (tree.Focused);

            Click (tree, OnLabel (tree, node));
            Assert.True (tree.Focused);
            Assert.False (tree.IsLabelEditPending);

            // The next one, with the focus already here, does.
            Click (tree, OnLabel (tree, node));
            Assert.True (tree.IsLabelEditPending);
        });
    }

    [Fact]
    public void A_double_click_expands_and_does_not_edit ()
    {
        Shown ((_, tree, _) => {
            var node = tree.Nodes[0];
            var at = OnLabel (tree, node);
            tree.SelectedNode = node;

            Click (tree, at);
            Assert.True (tree.IsLabelEditPending);

            Press (tree, at, clicks: 2);
            Release (tree, at, clicks: 2);
            tree.RaiseDoubleClick (new MouseEventArgs (MouseButtons.Left, 2, at.X, at.Y, 0));

            Assert.False (tree.IsLabelEditPending);
            Assert.True (node.IsExpanded);
            Assert.False (PumpUntil (() => tree.EditingNode is not null, SystemInformation.DoubleClickTime + 300));
        });
    }

    [Fact]
    public void Nothing_is_armed_when_LabelEdit_is_off ()
    {
        Shown ((_, tree, _) => {
            var node = tree.Nodes[1];
            tree.SelectedNode = node;

            Click (tree, OnLabel (tree, node));

            Assert.False (tree.IsLabelEditPending);
        }, label_edit: false);
    }

    [Fact]
    public void A_press_off_the_label_does_not_edit ()
    {
        Shown ((_, tree, _) => {
            var node = tree.Nodes[1];
            tree.SelectedNode = node;
            var label = OnLabel (tree, node);

            // Below the last row: no node at all.
            Click (tree, new Point (label.X, tree.ClientSize.Height - 4));

            Assert.False (tree.IsLabelEditPending);
        });
    }

    [Fact]
    public void A_key_or_a_selection_change_drops_the_pending_edit ()
    {
        Shown ((_, tree, _) => {
            var node = tree.Nodes[1];
            tree.SelectedNode = node;

            Click (tree, OnLabel (tree, node));
            Assert.True (tree.IsLabelEditPending);
            tree.RaiseKeyDown (new KeyEventArgs (Keys.Up));
            Assert.False (tree.IsLabelEditPending);
            Assert.Null (tree.EditingNode);

            tree.SelectedNode = node;
            Click (tree, OnLabel (tree, node));
            Assert.True (tree.IsLabelEditPending);
            tree.SelectedNode = tree.Nodes[0];
            Assert.False (tree.IsLabelEditPending);
        });
    }

    [Fact]
    public void Losing_the_focus_drops_the_pending_edit ()
    {
        Shown ((_, tree, other) => {
            var node = tree.Nodes[1];
            tree.SelectedNode = node;

            Click (tree, OnLabel (tree, node));
            Assert.True (tree.IsLabelEditPending);

            other.Focus ();

            Assert.False (tree.IsLabelEditPending);
        });
    }

    // A MouseDown handler that selects the pressed node -- the right-click pattern, written for any button
    // -- must not make the node look as if it had been selected before the press.
    [Fact]
    public void A_MouseDown_handler_that_selects_the_pressed_node_does_not_make_the_click_an_edit ()
    {
        Shown ((_, tree, _) => {
            tree.SelectedNode = tree.Nodes[0];
            tree.MouseDown += (_, e) => tree.SelectedNode = tree.GetNodeAt (e.Location);

            Click (tree, OnLabel (tree, tree.Nodes[1]));

            Assert.Same (tree.Nodes[1], tree.SelectedNode);
            Assert.False (tree.IsLabelEditPending);
        });
    }

    // With no glyph and no image the themed label rectangle starts where the check column does.
    [Fact]
    public void A_click_on_the_selected_nodes_check_box_toggles_it_and_does_not_edit ()
    {
        Shown ((_, tree, _) => {
            tree.CheckBoxes = true;
            tree.ShowDropdownGlyph = false;
            tree.ShowItemImages = false;
            PaintSurface.Render (tree).Dispose ();

            var node = tree.Nodes[1];
            tree.SelectedNode = node;
            var box = tree.CheckBounds (node);

            Click (tree, new Point (tree.DeviceToLogicalUnits (box.Left + box.Width / 2), tree.DeviceToLogicalUnits (box.Top + box.Height / 2)));

            Assert.True (node.Checked);
            Assert.False (tree.IsLabelEditPending);

            // The label beside it still edits.
            var label = RenderManager.GetRenderer<TreeViewRenderer> ()!.TextBoundsFor (tree, node);
            Click (tree, new Point (tree.DeviceToLogicalUnits (box.Right + (label.Right - box.Right) / 2), tree.DeviceToLogicalUnits (label.Top + label.Height / 2)));
            Assert.True (tree.IsLabelEditPending);
        });
    }

    // Enter goes to the form's accept button in dialog processing, so no KeyDown is raised on the tree.
    [Fact]
    public void Enter_taken_by_the_accept_button_drops_the_pending_edit ()
    {
        Shown ((form, tree, other) => {
            var accepted = 0;
            other.Click += (_, _) => accepted++;
            form.AcceptButton = other;

            var node = tree.Nodes[1];
            tree.SelectedNode = node;
            Click (tree, OnLabel (tree, node));
            Assert.True (tree.IsLabelEditPending);

            form.HandleKeyDown (Keys.Enter);

            Assert.Equal (1, accepted);
            Assert.False (tree.IsLabelEditPending);
        });
    }

    // The scroll bar is its own control: a wheel or drag over it never reaches the tree's OnMouseWheel.
    [Fact]
    public void Scrolling_by_the_bar_drops_the_pending_edit ()
    {
        Shown ((_, tree, _) => {
            for (var i = 0; i < 60; i++)
                tree.Nodes.Add ("row " + i);

            PaintSurface.Render (tree).Dispose ();
            Assert.True (tree.VerticalScrollBarVisible);

            var node = tree.Nodes[1];
            tree.SelectedNode = node;
            Click (tree, OnLabel (tree, node));
            Assert.True (tree.IsLabelEditPending);

            var top = tree.TopNode;
            tree.RaiseMouseWheel (new MouseEventArgs (MouseButtons.None, 0, tree.ClientSize.Width - 4, tree.ClientSize.Height / 2, -120));
            Assert.NotSame (top, tree.TopNode);

            Assert.False (tree.IsLabelEditPending);
        });
    }

    // Another control's Validating can refuse to give the focus up; the press still reaches the tree.
    [Fact]
    public void A_press_on_a_tree_that_was_refused_the_focus_does_not_edit ()
    {
        Shown ((_, tree, other) => {
            var node = tree.Nodes[1];
            tree.SelectedNode = node;
            other.Focus ();
            other.Validating += (_, e) => e.Cancel = true;

            Click (tree, OnLabel (tree, node));
            Assert.False (tree.Focused);
            Click (tree, OnLabel (tree, node));

            Assert.False (tree.IsLabelEditPending);
        });
    }

    [Fact]
    public void BeforeLabelEdit_can_refuse_the_click ()
    {
        Shown ((_, tree, _) => {
            var node = tree.Nodes[1];
            tree.SelectedNode = node;
            tree.BeforeLabelEdit += (_, e) => e.CancelEdit = true;

            Click (tree, OnLabel (tree, node));
            tree.RaiseLabelEditTimerElapsed ();

            Assert.Null (tree.EditingNode);
        });
    }
}
