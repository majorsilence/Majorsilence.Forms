using System;
using System.IO;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Media.Tests
{
    // The headless backend plays no audio unless told to, which is a desktop's situation.
    public class AudioPlayerFallbackTests
    {
        private static void With (IMediaEngine? engine, Action test)
        {
            var previous = MediaEngines.Default;
            MediaEngines.Default = engine;

            try {
                test ();
            } finally {
                MediaEngines.Default = previous;
            }
        }

        [Fact]
        public void Setting_the_default_engine_gives_AudioPlayer_something_to_play_through ()
        {
            var engine = new FakeEngine ();
            var path = Path.Combine (AppContext.BaseDirectory, "Media", "tone.mp3");

            With (engine, () => {
                using var player = new AudioPlayer (path) { Volume = 0.125f };
                var completed = 0;
                player.Completed += (_, _) => completed++;

                Assert.True (AudioPlayer.IsSupported);
                player.Play ();
                Pixels.Drain ();

                Assert.Equal (MediaState.Playing, engine.Last!.State);
                Assert.Equal (0.5f, engine.Last.Volume, 3);   // the cube of this is the 0.125 asked for

                engine.Last.Become (MediaState.Ended);
                Pixels.Drain ();

                Assert.Equal (1, completed);
                Assert.True (engine.Last.Disposed);
            });
        }

        [Fact]
        public void A_looping_track_starts_again_until_stopped ()
        {
            var engine = new FakeEngine ();

            With (engine, () => {
                using var player = new AudioPlayer (Path.Combine (AppContext.BaseDirectory, "Media", "tone.mp3")) { Loop = true };
                player.Play ();
                Pixels.Drain ();

                engine.Last!.Become (MediaState.Ended);
                Assert.Equal (MediaState.Playing, engine.Last.State);

                player.Stop ();
                Pixels.Drain ();
                Assert.True (engine.Last.Disposed);
            });
        }

        [Fact]
        public void Without_an_engine_or_with_an_unavailable_one_there_is_nothing_to_play_with ()
        {
            var was_supported = HeadlessRenderer.AudioIsSupported;
            Assert.False (was_supported);

            With (new FakeEngine { IsAvailable = false }, () => Assert.Null (AudioPlayer.FallbackTrackFactory!.PlayTrack ("x", false, 1f, AudioUsage.Effect)));
            With (null, () => Assert.Null (AudioPlayer.FallbackTrackFactory));
        }
    }
}
