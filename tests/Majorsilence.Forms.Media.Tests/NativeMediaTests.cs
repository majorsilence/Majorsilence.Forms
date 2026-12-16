using System;
using System.IO;
using System.Runtime.InteropServices;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Media.Tests
{
    // The shared contract, on whatever the platform running the tests has.
    public class NativeContractTests : MediaEngineContract
    {
        protected override IMediaEngine CreateEngine () => new NativeMediaEngine { GStreamerAudioSink = "fakesink sync=true" };

        // GStreamer is given a sink that needs no device. Media Foundation plays through the machine's, and a CI runner
        // has none: sound alone never ends there, and the position of a video with sound does not keep time.
        protected override void RequireSoundOutput ()
        {
            if (OperatingSystem.IsWindows () && waveOutGetNumDevs () == 0)
                Assert.Skip ("No sound output device, which Media Foundation needs for this.");
        }

        [System.Runtime.InteropServices.DllImport ("winmm.dll")]
        private static extern uint waveOutGetNumDevs ();
    }

    // What Volume does to the signal, measured in what GStreamer would have sent to the sound card. The scale is
    // the one LibVLC has: the signal is multiplied by the cube of the volume.
    public class GStreamerVolumeTests
    {
        private static int Peak (float volume, bool muted = false)
        {
            var output = Path.Combine (Path.GetTempPath (), $"mf-volume-{Guid.NewGuid ():N}.wav");

            try {
                using (var engine = new NativeMediaEngine { GStreamerAudioSink = $"audioconvert ! audio/x-raw,format=S16LE ! wavenc ! filesink location={output}" }) {
                    if (!OperatingSystem.IsLinux () || !engine.IsAvailable)
                        Assert.Skip ("GStreamer is not the engine here.");

                    using var playback = engine.Open (new Uri (Path.Combine (AppContext.BaseDirectory, "Media", "tone.mp3")));
                    playback.Volume = volume;
                    playback.Muted = muted;
                    playback.Play ();
                    HeadlessRenderer.PumpUntil (() => playback.State == MediaState.Ended, TimeSpan.FromSeconds (20));
                }

                var bytes = File.ReadAllBytes (output);
                var peak = 0;

                // Only the data chunk: the encoder writes the file's tags after it.
                var end = Math.Min (bytes.Length, 44 + BitConverter.ToInt32 (bytes, 40));

                for (var i = 44; i + 1 < end; i += 2)
                    peak = Math.Max (peak, Math.Abs ((int) BitConverter.ToInt16 (bytes, i)));

                return peak;
            } finally {
                File.Delete (output);
            }
        }

        [Fact]
        public void Half_volume_is_an_eighth_of_the_signal_and_mute_is_none_of_it ()
        {
            var full = Peak (1f);

            Assert.InRange (full, 2000, 32767);
            Assert.InRange (Peak (0.5f) / (double) full, 0.11, 0.14);
            Assert.InRange (Peak (1f, muted: true), 0, 8);
        }
    }

    public class FrameCopyTests
    {
        // A 3x2 picture with every pixel different, padded at the end of each row.
        //   1 2 3
        //   4 5 6
        [Theory]
        [InlineData (0, 3, new[] { 1, 2, 3, 4, 5, 6 })]
        [InlineData (1, 2, new[] { 4, 1, 5, 2, 6, 3 })]
        [InlineData (2, 3, new[] { 6, 5, 4, 3, 2, 1 })]
        [InlineData (3, 2, new[] { 3, 6, 2, 5, 1, 4 })]
        public unsafe void A_frame_is_turned_clockwise (int turns, int outputWidth, int[] expected)
        {
            var source = new int[] { 1, 2, 3, -1, 4, 5, 6, -1 };
            var destination = new int[6];

            fixed (int* from = source)
            fixed (int* to = destination)
                FrameCopy.Rotate ((nint) from, 16, 3, 2, (nint) to, outputWidth * 4, turns);

            Assert.Equal (expected, destination);
        }
    }

    public class VideoFrameFitTests
    {
        [Theory]
        [InlineData (640, 360, 1920, 1080, 640, 360)]
        [InlineData (640, 360, 320, 320, 320, 180)]
        [InlineData (360, 640, 320, 320, 180, 320)]
        [InlineData (3840, 2160, 1920, 1080, 1920, 1080)]
        public void A_picture_is_fitted_within_the_cap_without_changing_shape (int width, int height, int maxWidth, int maxHeight, int expectedWidth, int expectedHeight) =>
            Assert.Equal (new System.Drawing.Size (expectedWidth, expectedHeight),
                VideoFrameLayout.Fit (new System.Drawing.Size (width, height), new System.Drawing.Size (maxWidth, maxHeight)));
    }
}
