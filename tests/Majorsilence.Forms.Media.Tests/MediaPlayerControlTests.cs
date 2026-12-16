using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using AxWMPLib;
using WMPLib;
using Xunit;

namespace Majorsilence.Forms.Media.Tests
{
    public class MediaPlayerControlTests
    {
        private static Uri Anything => new ("file:///nowhere.mp4");

        private static IEnumerable<Control> All (Control root) => root.Controls.Cast<Control> ().SelectMany (c => All (c).Prepend (c));

        private static Button Button (Control player, string text) => All (player).OfType<Button> ().Single (b => b.Text == text);

        private static TrackBar Slider (Control player, string name) => All (player).OfType<TrackBar> ().Single (t => t.AccessibleName == name);

        private static string Time (Control player) => All (player).OfType<Label> ().Single ().Text;

        [Fact]
        public void The_buttons_drive_the_playback_and_follow_its_state ()
        {
            var engine = new FakeEngine ();
            using var form = new Form ();
            var player = new MediaPlayerControl { Engine = engine };
            form.Controls.Add (player);
            form.Show ();
            player.Source = Anything;

            Button (player, "Play").PerformClick ();
            Assert.Equal (MediaState.Playing, player.State);

            Button (player, "Pause").PerformClick ();
            Assert.Equal (MediaState.Paused, player.State);

            Button (player, "Stop").PerformClick ();
            Assert.Equal (MediaState.Stopped, player.State);

            Button (player, "Mute").PerformClick ();
            Assert.True (engine.Last!.Muted);
            Button (player, "Unmute");
            form.Close ();
        }

        [Fact]
        public void The_time_and_seek_bar_show_the_position ()
        {
            var engine = new FakeEngine ();
            using var player = new MediaPlayerControl { Engine = engine };
            player.Source = Anything;
            engine.Last!.Duration = TimeSpan.FromSeconds (80);
            engine.Last.Position = TimeSpan.FromSeconds (20);

            player.Play ();

            Assert.Equal ("0:20 / 1:20", Time (player));
            Assert.Equal (250, Slider (player, "Position").Value);
            Assert.True (Slider (player, "Position").Enabled);
        }

        [Fact]
        public void A_volume_set_before_the_source_reaches_it ()
        {
            var engine = new FakeEngine ();
            using var player = new MediaPlayerControl { Engine = engine, Volume = 0.3f, Muted = true, Rate = 1.5f };

            player.Source = Anything;

            Assert.Equal (0.3f, engine.Last!.Volume);
            Assert.True (engine.Last.Muted);
            Assert.Equal (1.5f, engine.Last.Rate);
            Assert.Equal (30, Slider (player, "Volume").Value);
        }

        [Fact]
        public void The_transport_bar_can_be_hidden_to_give_the_picture_the_room ()
        {
            using var form = new Form ();
            var player = new MediaPlayerControl { Width = 400, Height = 300 };
            form.Controls.Add (player);
            form.Show ();
            var with_bar = player.View.Height;

            player.ShowTransport = false;

            Assert.Equal (player.Height, player.View.Height);
            Assert.True (with_bar < player.Height);
            form.Close ();
        }

        [Fact]
        public void A_looping_view_replays_at_the_end_and_others_do_not ()
        {
            var engine = new FakeEngine ();
            using var view = new VideoView { Engine = engine };
            view.Source = Anything;

            engine.Last!.Become (MediaState.Ended);
            Assert.Equal (MediaState.Ended, view.State);

            view.Loop = true;
            engine.Last.Become (MediaState.Playing);
            engine.Last.Become (MediaState.Ended);
            Assert.Equal (MediaState.Playing, view.State);
        }

        // What a designer file and the code around it did with the ActiveX control.
        [Fact]
        public void The_Windows_Media_Player_members_work_as_migrated_code_uses_them ()
        {
            var engine = new FakeEngine ();
            var states = new List<int> ();
            using var player = new AxWindowsMediaPlayer { Engine = engine };
            ((ISupportInitialize) player).BeginInit ();
            ((ISupportInitialize) player).EndInit ();
            player.PlayStateChange += (_, e) => states.Add (e.newState);
            player.settings.volume = 40;

            player.URL = "somewhere/clip.mp4";

            Assert.Equal (MediaState.Playing, player.State);   // autoStart is on by default
            Assert.Equal (WMPPlayState.wmppsPlaying, player.playState);
            Assert.Equal (0.4f, engine.Last!.Volume);
            Assert.Equal ("clip", player.currentMedia.name);

            player.Ctlcontrols.currentPosition = 12.5;
            Assert.Equal (12.5, player.Ctlcontrols.currentPosition);
            player.Ctlcontrols.pause ();
            player.Ctlcontrols.play ();
            engine.Last.Become (MediaState.Ended);

            Assert.Equal ([
                (int) WMPPlayState.wmppsPlaying, (int) WMPPlayState.wmppsPaused, (int) WMPPlayState.wmppsPlaying,
                (int) WMPPlayState.wmppsMediaEnded, (int) WMPPlayState.wmppsStopped,
            ], states);
        }

        [Fact]
        public void Without_autoStart_a_URL_waits_and_uiMode_hides_the_bar ()
        {
            using var player = new AxWindowsMediaPlayer { Engine = new FakeEngine () };
            player.settings.autoStart = false;
            player.uiMode = "none";

            player.URL = "http://example.invalid/a.mp4";

            Assert.Equal (MediaState.Stopped, player.State);
            Assert.False (player.ShowTransport);
            Assert.Throws<ArgumentException> (() => player.settings.setMode ("shuffle", true));
        }
    }
}
