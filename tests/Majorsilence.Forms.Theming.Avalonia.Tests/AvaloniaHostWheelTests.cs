using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using MF = Majorsilence.Forms;

namespace Majorsilence.Forms.Theming.Avalonia.Tests
{
    using global::Avalonia;
    using global::Avalonia.Controls;
    using global::Avalonia.Headless;

    // Avalonia reports the wheel in lines (fractions of one on a trackpad or a high-resolution wheel), WinForms code
    // expects multiples of 120. A host that cast Avalonia's value to an int delivered 0 or 1 per notch, which scrolls
    // nothing. These send real wheel input through each desktop host and check what a control receives, so a host
    // that accumulated the delta but forwarded something else would fail here. The single-view host (browser,
    // Android, iOS) is not compiled for this target; Majorsilence.Forms.Tests checks its source instead.
    public class AvaloniaHostWheelTests
    {
        [Fact]
        public Task Window_host_turns_two_half_lines_into_one_notch () => Headless.Run (() => {
            WithShownForm ((top, received) => {
                top.MouseWheel (new Point (50, 50), new Vector (0, 0.5));
                Assert.Empty (received);

                top.MouseWheel (new Point (50, 50), new Vector (0, 0.5));
                Assert.Equal (new[] { new System.Drawing.Point (0, 120) }, received);
            });
        });

        [Fact]
        public Task Window_host_forwards_a_horizontal_only_wheel () => Headless.Run (() => {
            WithShownForm ((top, received) => {
                top.MouseWheel (new Point (50, 50), new Vector (-1, 0));
                Assert.Equal (new[] { new System.Drawing.Point (-120, 0) }, received);
            });
        });

        [Fact]
        public Task Presenter_turns_two_half_lines_into_one_notch () => Headless.Run (() => {
            WithPresenter ((top, received) => {
                top.MouseWheel (new Point (50, 50), new Vector (0, 0.5));
                Assert.Empty (received);

                top.MouseWheel (new Point (50, 50), new Vector (0, 0.5));
                Assert.Equal (new[] { new System.Drawing.Point (0, 120) }, received);
            });
        });

        [Fact]
        public Task Presenter_forwards_a_horizontal_only_wheel () => Headless.Run (() => {
            WithPresenter ((top, received) => {
                top.MouseWheel (new Point (50, 50), new Vector (-1, 0));
                Assert.Equal (new[] { new System.Drawing.Point (-120, 0) }, received);
            });
        });

        // A panel covering the form, recording the DeltaPoint of every wheel event that reaches it.
        private static MF.Panel RecordingPanel (List<System.Drawing.Point> received)
        {
            var panel = new MF.Panel { Dock = MF.DockStyle.Fill };
            panel.MouseWheel += (_, e) => received.Add (e.DeltaPoint);
            return panel;
        }

        private static void WithShownForm (Action<TopLevel, List<System.Drawing.Point>> body)
        {
            var received = new List<System.Drawing.Point> ();
            var form = new MF.Form { ClientSize = new System.Drawing.Size (200, 150) };
            form.Controls.Add (RecordingPanel (received));

            try {
                form.Show ();
                var host = Assert.IsType<MF.MajorsilenceFormsWindowHost> (form.Backend);
                host.UpdateLayout ();
                body (host, received);
            } finally {
                form.Close ();
                form.Dispose ();
            }
        }

        private static void WithPresenter (Action<TopLevel, List<System.Drawing.Point>> body)
        {
            var received = new List<System.Drawing.Point> ();
            var presenter = new MF.MajorsilenceFormsPresenter ();
            var window = new Window { Width = 200, Height = 150, Content = presenter };

            try {
                window.Show ();
                presenter.Content = RecordingPanel (received);
                window.UpdateLayout ();
                body (window, received);
            } finally {
                window.Close ();
                presenter.Dispose ();
            }
        }
    }
}
