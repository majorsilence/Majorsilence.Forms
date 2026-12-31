using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using MF = Majorsilence.Forms;

namespace Majorsilence.Forms.Theming.Avalonia.Tests
{
    using global::Avalonia.Automation.Peers;
    using global::Avalonia.Automation.Provider;
    using global::Avalonia.Controls;
    using global::Avalonia.Headless;
    using global::Avalonia.Input;

    // A screen reader reaches the painted controls through Avalonia's automation peers.
    public class AvaloniaAccessibilityTests
    {
        private sealed class Sample : IDisposable
        {
            public readonly MF.Form Form = new () { Text = "Sample", ClientSize = new System.Drawing.Size (300, 250) };
            public readonly MF.Button Save = new () { Text = "&Save", Name = "save", Left = 10, Top = 10, Width = 80, Height = 30 };
            public readonly MF.CheckBox Wrap = new () { Text = "Wrap", Left = 10, Top = 50, Width = 80, Height = 30 };
            public readonly MF.TextBox Title = new () { AccessibleName = "Title", Left = 10, Top = 90, Width = 200, Height = 30 };
            public readonly MF.TextBox Secret = new () { AccessibleName = "Password", PasswordChar = '*', Text = "abc", Left = 10, Top = 130, Width = 200, Height = 30 };
            public readonly MF.Label Status = new () { LiveSetting = MF.AutomationLiveSetting.Polite, Left = 10, Top = 170, Width = 200, Height = 30 };
            public readonly MF.MajorsilenceFormsWindowHost Host;
            public readonly AutomationPeer Peer;

            public Sample ()
            {
                Form.Controls.AddRange (new MF.Control[] { Save, Wrap, Title, Secret, Status });
                Form.Show ();
                Host = Assert.IsType<MF.MajorsilenceFormsWindowHost> (Form.Backend);
                Host.UpdateLayout ();
                Peer = ControlAutomationPeer.CreatePeerForElement (Host);
            }

            public AutomationPeer Named (string name) => Peer.GetChildren ().Single (p => p.GetName () == name);

            public void Dispose ()
            {
                Form.Close ();
                Form.Dispose ();
            }
        }

        // The tree is read again a moment after the window paints.
        private static Task Settle () => Task.Delay (400);

        [Fact]
        public Task The_painted_controls_are_in_the_windows_peer () => Headless.Run (() => {
            using var sample = new Sample ();

            Assert.Equal (AutomationControlType.Button, sample.Named ("Save").GetAutomationControlType ());
            Assert.Equal ("save", sample.Named ("Save").GetAutomationId ());
            Assert.Equal (AutomationControlType.CheckBox, sample.Named ("Wrap").GetAutomationControlType ());
            Assert.Equal (AutomationControlType.Edit, sample.Named ("Title").GetAutomationControlType ());
            Assert.Equal (80, sample.Named ("Save").GetBoundingRectangle ().Width);
            Assert.Same (sample.Peer, sample.Named ("Save").GetParent ());
        });

        [Fact]
        public Task A_screen_reader_can_press_tick_and_fill_in () => Headless.Run (() => {
            using var sample = new Sample ();
            var clicks = 0;
            sample.Save.Click += (_, _) => clicks++;

            sample.Named ("Save").GetProvider<IInvokeProvider> ()!.Invoke ();
            Assert.Equal (1, clicks);

            var toggle = sample.Named ("Wrap").GetProvider<IToggleProvider> ()!;
            Assert.Equal (ToggleState.Off, toggle.ToggleState);
            toggle.Toggle ();
            Assert.True (sample.Wrap.Checked);

            sample.Named ("Title").GetProvider<IValueProvider> ()!.SetValue ("Report");
            Assert.Equal ("Report", sample.Title.Text);

            var password = sample.Named ("Password");
            Assert.True (password.IsPassword ());
            Assert.Equal ("\u2022\u2022\u2022", password.GetProvider<IValueProvider> ()!.Value);
        });

        [Fact]
        public Task The_focus_is_reported_and_keys_still_reach_the_control () => Headless.RunAsync (async () => {
            using var sample = new Sample ();
            var title = sample.Named ("Title");

            sample.Title.Focus ();
            await Settle ();

            var window = (WindowAutomationPeer) sample.Peer;
            Assert.Same (title, window.GetFocus ());
            Assert.True (title.HasKeyboardFocus ());

            sample.Host.KeyTextInput ("hi");
            Assert.Equal ("hi", sample.Title.Text);

            sample.Host.KeyPressQwerty (PhysicalKey.Tab, RawInputModifiers.None);
            await Settle ();
            Assert.True (sample.Secret.Focused);
            Assert.Same (sample.Named ("Password"), window.GetFocus ());
        });

        [Fact]
        public Task A_control_keeps_its_peer_and_a_change_is_raised () => Headless.RunAsync (async () => {
            using var sample = new Sample ();
            var save = sample.Named ("Save");
            var names = new List<object?> ();
            save.PropertyChanged += (_, e) => names.Add (e.NewValue);

            sample.Save.Text = "Save as";
            sample.Wrap.Visible = false;
            await Settle ();

            Assert.Same (save, sample.Named ("Save as"));
            Assert.Contains ("Save as", names);
            Assert.DoesNotContain (sample.Peer.GetChildren (), p => p.GetName () == "Wrap");
        });

        [Fact]
        public Task A_live_label_is_announced () => Headless.Run (() => {
            using var sample = new Sample ();
            var announcer = sample.Peer.GetChildren ().Single (p => p.GetAutomationId () == "announcements");

            sample.Status.Text = "Saved";

            Assert.Equal ("Saved", announcer.GetName ());
        });

        [Fact]
        public Task A_presenter_put_back_on_screen_still_follows_its_controls () => Headless.RunAsync (async () => {
            var presenter = new MF.MajorsilenceFormsPresenter ();
            var window = new Window { Width = 200, Height = 150, Content = presenter };

            try {
                window.Show ();
                var button = new MF.Button { Text = "Go", Width = 60, Height = 30 };
                var panel = new MF.Panel { Dock = MF.DockStyle.Fill };
                panel.Controls.Add (button);
                presenter.Content = panel;
                window.UpdateLayout ();
                var go = ControlAutomationPeer.CreatePeerForElement (presenter).GetChildren ().First ()
                    .GetChildren ().Single (p => p.GetName () == "Go");

                window.Content = null;
                window.Content = presenter;
                button.Text = "Stop";
                await Settle ();

                Assert.Equal ("Stop", go.GetName ());
            } finally {
                window.Close ();
                presenter.Dispose ();
            }
        });

        [Fact]
        public Task A_presenter_in_an_Avalonia_window_shows_its_controls () => Headless.Run (() => {
            var presenter = new MF.MajorsilenceFormsPresenter ();
            var window = new Window { Width = 200, Height = 150, Content = presenter };

            try {
                window.Show ();
                var panel = new MF.Panel { Dock = MF.DockStyle.Fill };
                panel.Controls.Add (new MF.Button { Text = "Go", Width = 60, Height = 30 });
                presenter.Content = panel;
                window.UpdateLayout ();

                var peer = ControlAutomationPeer.CreatePeerForElement (presenter);
                var group = peer.GetChildren ().First ();
                Assert.Contains (group.GetChildren (), p => p.GetName () == "Go");
            } finally {
                window.Close ();
                presenter.Dispose ();
            }
        });
    }
}
