using System;
using System.Threading.Tasks;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Media;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    [Collection ("Headless")]
    public class AudioStreamTests
    {
        public AudioStreamTests () => HeadlessRenderer.Use ();

        // One second of mono 16-bit silence at 8000 frames a second.
        private static readonly byte[] second = new byte[16000];

        [Fact]
        public async Task WritesFollowOneAnotherAndPositionStopsAtWhatWasWritten ()
        {
            using var stream = new AudioStream (8000);
            await stream.WriteAsync (second, TestContext.Current.CancellationToken);
            await stream.WriteAsync (second, TestContext.Current.CancellationToken);
            var output = HeadlessRenderer.LastAudioStream!;

            Assert.Equal (32000, output.Written.Length);
            Assert.Equal (TimeSpan.FromSeconds (2), stream.Written);

            output.Advance (TimeSpan.FromSeconds (5));
            Assert.Equal (stream.Written, stream.Position);
        }

        [Fact]
        public async Task PauseHoldsThePositionAndStopStartsAgain ()
        {
            using var stream = new AudioStream (8000);
            await stream.WriteAsync (second, TestContext.Current.CancellationToken);
            var first = HeadlessRenderer.LastAudioStream!;

            stream.Pause ();
            first.Advance (TimeSpan.FromSeconds (1));
            Assert.Equal (TimeSpan.Zero, stream.Position);

            stream.Resume ();
            first.Advance (TimeSpan.FromSeconds (0.5));
            Assert.Equal (TimeSpan.FromSeconds (0.5), stream.Position);

            stream.Stop ();
            Assert.True (first.IsStopped);
            Assert.Equal (TimeSpan.Zero, stream.Position);
            Assert.Equal (TimeSpan.Zero, stream.Written);

            await stream.WriteAsync (second, TestContext.Current.CancellationToken);
            Assert.NotSame (first, HeadlessRenderer.LastAudioStream);
        }

        [Fact]
        public async Task RejectsPartOfAFrame ()
        {
            using var stream = new AudioStream (8000, 2);
            await Assert.ThrowsAsync<ArgumentException> (() => stream.WriteAsync (new byte[6], TestContext.Current.CancellationToken));
        }

        [Fact]
        public void ClockedPosition_AllowsForTheBuffer_Pauses_AndNeverPassesWhatWasWritten ()
        {
            var now = TimeSpan.Zero;
            var clock = new NativeAudioStreams.ClockedPosition (TimeSpan.FromMilliseconds (100), () => now);
            clock.Wrote (TimeSpan.FromSeconds (1));

            now = TimeSpan.FromMilliseconds (400);
            Assert.Equal (TimeSpan.FromMilliseconds (300), clock.Position);

            clock.Pause (true);
            now = TimeSpan.FromSeconds (10);
            Assert.Equal (TimeSpan.FromMilliseconds (300), clock.Position);

            clock.Pause (false);
            now = TimeSpan.FromSeconds (30);
            Assert.Equal (TimeSpan.FromSeconds (1), clock.Position);
        }

        [Fact]
        public void Wave_WritesAHeaderForThePcm ()
        {
            var file = NativeAudioStreams.Wave (22050, 2, new byte[8]);

            Assert.Equal (52, file.Length);
            Assert.Equal (22050, BitConverter.ToInt32 (file, 24));
            Assert.Equal (2, BitConverter.ToInt16 (file, 22));
            Assert.Equal (8, BitConverter.ToInt32 (file, 40));
        }
    }
}
