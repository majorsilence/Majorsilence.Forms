using System;
using System.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // WinForms raises MouseWheel with HandledMouseEventArgs (Control.cs, WmMouseWheel), and one that is marked handled goes no
    // further. Code relies on both: ((HandledMouseEventArgs) e).Handled = true is how a control is stopped from scrolling its panel.
    [Collection ("Headless")]
    public sealed class HandledMouseWheelTests : IDisposable
    {
        private readonly Form form = new () { ClientSize = new Size (300, 200) };
        private readonly Panel panel = new () { Dock = DockStyle.Fill, AutoScroll = true };
        private readonly Panel inner = new () { Location = new Point (10, 10), Size = new Size (100, 100) };

        public HandledMouseWheelTests ()
        {
            HeadlessRenderer.Use ();
            panel.Controls.Add (inner);
            panel.Controls.Add (new Label { Location = new Point (0, 1500), Text = "below" });
            form.Controls.Add (panel);
            form.Show ();
        }

        public void Dispose () => form.Dispose ();

        private Point Target => form.PointToClient (inner.PointToScreen (new Point (40, 50)));

        private void Wheel () => HeadlessRenderer.MouseWheel (form, Target.X, Target.Y, -120);

        [Theory]
        [InlineData (false)]
        [InlineData (true)]
        public void A_handled_wheel_does_not_reach_the_panel_or_the_form (bool handled)
        {
            var on_form = 0;
            form.MouseWheel += (_, _) => on_form++;
            inner.MouseWheel += (_, e) => ((HandledMouseEventArgs) e).Handled = handled;
            Wheel ();

            Assert.Equal (handled, panel.AutoScrollPosition.Y == 0);
            Assert.Equal (handled ? 0 : 1, on_form);
        }

        [Fact]
        public void The_arguments_keep_the_location_and_both_wheels ()
        {
            MouseEventArgs? seen = null;
            inner.MouseWheel += (_, e) => seen = e;
            form.HandlePointerWheel (MouseButtons.None, form.LogicalToDevice (Target.X), form.LogicalToDevice (Target.Y), new Point (30, -120), Keys.Control);

            Assert.NotNull (seen);
            Assert.Equal ((new Point (30, -120), -120, Keys.Control), (seen.DeltaPoint, seen.Delta, seen.Modifiers));
            Assert.Equal (new Point (40, 50), seen.Location);
        }
    }
}
