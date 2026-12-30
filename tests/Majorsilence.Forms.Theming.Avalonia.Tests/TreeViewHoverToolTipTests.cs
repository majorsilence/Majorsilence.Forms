using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using MF = Majorsilence.Forms;

namespace Majorsilence.Forms.Theming.Avalonia.Tests
{
    using global::Avalonia;
    using global::Avalonia.Headless;
    using global::Avalonia.Input;

    /// <summary>
    /// Issue #755, through the Avalonia window host with real pointer input and the real dispatcher
    /// timers: a TreeView's NodeMouseHover handler calling <c>ToolTip.Show (text, tree)</c> must name
    /// each node rested on and show the tip each time, and hover must survive the window manager
    /// reporting the pointer gone when the tip's window maps.
    /// </summary>
    public class TreeViewHoverToolTipTests
    {
        // The core assembly's internals are not visible here.
        private static bool Shown (MF.ToolTip tip)
            => (bool) typeof (MF.ToolTip).GetProperty ("IsTipShown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue (tip)!;

        private static void RaisePointerExited (MF.Form form)
            => typeof (MF.WindowBase).GetMethod ("HandlePointerExited", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke (form, new object[] { MF.MouseButtons.None, 0, 0, MF.Keys.None });

        // Counted in polls, not on a clock: when a busy CI runner stalls the process for longer than the
        // wait, this continuation resumes ahead of the hover timer, which has a lower dispatcher priority,
        // and a clock would give up on a hover that is due. Each poll lets the dispatcher run the timers.
        private static async Task<bool> WaitFor (System.Func<bool> done, int milliseconds)
        {
            const int Poll = 20;

            for (var polls = milliseconds / Poll; polls > 0 && !done (); polls--)
                await Task.Delay (Poll);

            return done ();
        }

        // Tells a hover that is late (still pending) from one that was lost (nothing pending, or a leave).
        private static string HoverState (MF.TreeView tree, List<string> hovered, int leaves)
        {
            var pending = typeof (MF.Control).GetProperty ("IsHoverPending", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue (tree);

            return $"hovered: [{string.Join (", ", hovered)}], leaves: {leaves}, hover pending: {pending}";
        }

        private static (MF.Form form, MF.TreeView tree) TreeForm ()
        {
            var form = new MF.Form { ClientSize = new System.Drawing.Size (300, 300) };
            var tree = new MF.TreeView { Dock = MF.DockStyle.Fill };

            for (var i = 0; i < 6; i++)
                tree.Nodes.Add ("Node " + i);

            form.Controls.Add (tree);
            return (form, tree);
        }

        // The first paint lays the nodes out; until then every Bounds is empty and NodeInForm names a point
        // above the first row, where no node is hovered. Waited for rather than given a fixed time, which a
        // busy CI runner can overrun.
        private static async Task NodesLaidOut (MF.TreeView tree)
            => Assert.True (await WaitFor (() => tree.Nodes.All (node => !node.Bounds.IsEmpty), 10000), "the tree was never laid out");

        // The middle of a node's row, in the form's client coordinates, which is what the host's
        // pointer input takes.
        private static Point NodeInForm (MF.Form form, MF.TreeView tree, int index)
        {
            var bounds = tree.Nodes[index].Bounds;
            var client = form.PointToClient (tree.PointToScreen (new System.Drawing.Point (bounds.X + 5, bounds.Y + bounds.Height / 2)));

            return new Point (client.X, client.Y);
        }

        [Fact]
        public Task NodeMouseHover_and_the_tip_come_for_each_node_without_leaving_the_tree () => Headless.RunAsync (async () => {
            var (form, tree) = TreeForm ();
            // The reporter's tip: every property at its default, ShowAlways off included.
            var tip = new MF.ToolTip ();
            var hovered = new List<string> ();
            var shown_from_handler = new List<bool> ();
            var leaves = 0;

            tree.NodeMouseHover += (_, e) => {
                hovered.Add (e.Node.Text);
                tip.Show ("Hovering over node " + e.Node.Text, tree);
                shown_from_handler.Add (Shown (tip));
            };
            tree.MouseLeave += (_, _) => leaves++;

            try {
                form.Show ();
                var host = Assert.IsType<MF.MajorsilenceFormsWindowHost> (form.Backend);
                await NodesLaidOut (tree);

                for (var i = 0; i < 4; i++) {
                    host.MouseMove (NodeInForm (form, tree, i), RawInputModifiers.None);
                    Assert.True (await WaitFor (() => hovered.Count == i + 1, 3000), $"no NodeMouseHover for node {i}; {HoverState (tree, hovered, leaves)}");
                }

                Assert.Equal (new[] { "Node 0", "Node 1", "Node 2", "Node 3" }, hovered);
                Assert.Equal (new[] { true, true, true, true }, shown_from_handler);
                Assert.Equal (0, leaves);
            } finally {
                tip.Dispose ();
                form.Close ();
                form.Dispose ();
            }
        });

        [Fact]
        public Task Hover_recovers_when_the_tip_window_mapping_reports_the_pointer_gone () => Headless.RunAsync (async () => {
            var (form, tree) = TreeForm ();
            var tip = new MF.ToolTip ();
            var hovered = new List<string> ();
            var leaves = 0;

            tree.NodeMouseHover += (_, e) => {
                hovered.Add (e.Node.Text);
                tip.Show ("Hovering over node " + e.Node.Text, tree);

                // What a window manager may do as the tip's window maps: tell the form the pointer left,
                // though it has not moved.
                global::Avalonia.Threading.Dispatcher.UIThread.Post (() => RaisePointerExited (form));
            };
            tree.MouseLeave += (_, _) => leaves++;

            try {
                form.Show ();
                var host = Assert.IsType<MF.MajorsilenceFormsWindowHost> (form.Backend);
                await NodesLaidOut (tree);

                for (var i = 0; i < 3; i++) {
                    host.MouseMove (NodeInForm (form, tree, i), RawInputModifiers.None);
                    Assert.True (await WaitFor (() => hovered.Count == i + 1 && leaves == i + 1, 3000), $"no hover/leave for node {i}; {HoverState (tree, hovered, leaves)}");
                }

                // Each spurious exit is a MouseLeave and pops the tip, as a real one does; the next motion
                // enters again and hover names the node under the pointer.
                Assert.Equal (new[] { "Node 0", "Node 1", "Node 2" }, hovered);
                Assert.False (Shown (tip));
            } finally {
                tip.Dispose ();
                form.Close ();
                form.Dispose ();
            }
        });

        // #817: the tip's window has to be owned by the form, or the window manager may stack it below the
        // form (Muffin/Mutter put a window that maps without focus just under the focused one unless it is
        // transient for it), and kept off the taskbar, where every tip added an entry. The tip's window is
        // reused, and Avalonia drops the owner on Hide, so it has to come back on each show.
        [Fact]
        public Task The_tip_window_is_owned_by_its_form_and_off_the_taskbar_on_every_show () => Headless.RunAsync (async () => {
            var (form, tree) = TreeForm ();
            var tip = new MF.ToolTip ();

            try {
                form.Show ();
                var host = Assert.IsType<MF.MajorsilenceFormsWindowHost> (form.Backend);
                await NodesLaidOut (tree);

                for (var i = 0; i < 3; i++) {
                    tip.Show ("Tip " + i, tree, 10, 10);
                    Assert.True (Shown (tip));

                    var popup = Assert.Single (MF.PopupWindow.ShownPopups);
                    var popupHost = Assert.IsAssignableFrom<MF.MajorsilenceFormsWindowHost> (popup.Backend);
                    Assert.Same (host, popupHost.Owner);
                    Assert.False (popupHost.ShowInTaskbar);

                    tip.Hide (tree);
                    Assert.False (Shown (tip));
                }
            } finally {
                tip.Dispose ();
                form.Close ();
                form.Dispose ();
            }
        });
    }
}
