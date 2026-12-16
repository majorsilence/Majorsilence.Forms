using System;
using System.Drawing;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // A drop-down opened from a button near the screen's right edge stayed where it was put and ran off it (a phone's
    // toolbar: Recital's Sync menu). It is now pulled back inside the working area, as WinForms' drop-downs are.
    [Collection ("Headless")]
    public sealed class DropDownOnScreenTests : IDisposable
    {
        public DropDownOnScreenTests () => HeadlessRenderer.Use ();

        public void Dispose () => Headless.Screens = null;

        private static HeadlessPlatformBackend Headless => (HeadlessPlatformBackend) Platform.Backend;

        [Fact]
        public void A_drop_down_at_the_right_edge_stays_on_the_screen ()
        {
            using var form = new Form { Location = Point.Empty, Size = new Size (411, 880), StartPosition = FormStartPosition.Manual };

            // The screen the window fills, in the desktop's units as a real one reports it: 822 pixels across
            // on a 2x phone (the MF_HEADLESS_SCALE=2 leg). Left 411 wide there, the window was twice the width
            // of its screen and the drop-down opened beyond it, on no screen at all, where nothing pulls it back.
            var scale = form.DesktopScaling;
            var phone = new Rectangle (0, 0, (int) Math.Round (411 * scale), (int) Math.Round (880 * scale));
            Headless.Screens = [new ScreenInfo ("Phone", phone, phone, isPrimary: true)];
            var strip = new ToolStrip ();
            var sync = new ToolStripDropDownButton ("Sync") { Alignment = ToolStripItemAlignment.Right };
            foreach (var text in new[] { "WebDAV…", "Google Drive…", "Dropbox…", "OneDrive…", "Sync now", "Stop syncing" })
                sync.DropDownItems.Add (new ToolStripMenuItem (text));
            strip.Items.Add (sync);
            form.Controls.Add (strip);
            form.Show ();
            using var painted = PaintSurface.Render (strip);   // lays the strip out: Sync at the right edge

            sync.ShowDropDown ();
            try {
                var shown = sync.OpenDropDown!;
                var at = shown.LastShowLocation;
                var right = at.X + (int) Math.Ceiling (shown.Width * scale);
                Assert.True (at.X >= 0 && right <= phone.Right, $"the drop-down spans {at.X}..{right} on a {phone.Width}-wide screen");

                // It was pulled back, not merely narrow enough to fit where it was asked to open.
                var asked = strip.PointToScreen (new Point (sync.Bounds.Left + 1, sync.Bounds.Bottom));
                Assert.True (at.X < asked.X, $"asked to open at {asked.X}, shown at {at.X}");
            } finally {
                sync.HideDropDown ();
            }
        }
    }
}
