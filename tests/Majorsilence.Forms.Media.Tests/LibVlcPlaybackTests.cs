using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Media.Tests
{
    // Real LibVLC. It runs where a libvlc matching the process can be loaded: an installed one on Linux, or the
    // folder named by MAJORSILENCE_LIBVLC_DIR. For a 32-bit VLC on Windows, use "dotnet test --arch x86".
    // The media is generated here, so no binary assets are checked in.
    public class LibVlcPlaybackTests
    {
        private static LibVlcEngine Engine ()
        {
            var engine = new LibVlcEngine (Environment.GetEnvironmentVariable ("MAJORSILENCE_LIBVLC_DIR"),
                "--aout=dummy", "--image-duration=3", "--quiet");

            if (!engine.IsAvailable) {
                var reason = engine.UnavailableReason;
                engine.Dispose ();
                Assert.Skip ($"No LibVLC to test against. {reason}");
            }

            return engine;
        }

        // Without the LibVLCSharp assembly the engine has to report it, not throw. A field of one of its types breaks
        // that: the methods reading the field cannot be compiled, so their catch never runs.
        [Fact]
        public void The_engine_has_no_field_that_needs_LibVLCSharp_to_load ()
        {
            var fields = typeof (LibVlcEngine).GetFields (BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            Assert.NotEmpty (fields);
            Assert.DoesNotContain (fields, field => field.FieldType.Assembly.GetName ().Name == "LibVLCSharp");
        }

        [Fact]
        public void A_picture_is_decoded_into_the_view_with_its_colours_the_right_way_round ()
        {
            using var engine = Engine ();
            var path = WritePng (Color.FromArgb (220, 40, 10));

            try {
                using var view = new VideoView { Engine = engine, AutoPlay = true, Width = 200, Height = 200 };
                using var form = new Form ();
                form.Controls.Add (view);
                form.Show ();

                view.Load (path);

                // Red and blue far apart, so a swapped channel order cannot pass.
                HeadlessRenderer.PumpUntil (() => {
                    using var bitmap = Pixels.Capture (form);
                    return !Pixels.Bounds (bitmap, Color.FromArgb (220, 40, 10)).IsEmpty;
                }, TimeSpan.FromSeconds (20));

                form.Close ();
            } finally {
                File.Delete (path);
            }
        }

        [Fact]
        public void Sound_plays_through_to_the_end_and_can_be_played_again ()
        {
            using var engine = Engine ();
            var path = WriteSilentWav (seconds: 1.5);

            try {
                using var playback = engine.Open (new Uri (path));

                for (var run = 0; run < 2; run++) {
                    playback.Play ();
                    HeadlessRenderer.PumpUntil (() => playback.State == MediaState.Playing, TimeSpan.FromSeconds (20));
                    HeadlessRenderer.PumpUntil (() => playback.State == MediaState.Ended, TimeSpan.FromSeconds (20));
                }

                Assert.InRange (playback.Duration!.Value.TotalSeconds, 1.3, 1.7);

                playback.Stop ();
                Assert.Equal (MediaState.Stopped, playback.State);
            } finally {
                File.Delete (path);
            }
        }

        [Fact]
        public void A_missing_file_ends_in_error_without_throwing ()
        {
            using var engine = Engine ();
            using var playback = engine.Open (new Uri (Path.Combine (Path.GetTempPath (), $"{Guid.NewGuid ():N}.mp4")));

            playback.Play ();

            HeadlessRenderer.PumpUntil (() => playback.State == MediaState.Error, TimeSpan.FromSeconds (20));
            Assert.NotNull (playback.ErrorMessage);
        }

        private static string WritePng (Color color)
        {
            using var bitmap = new SKBitmap (64, 64);
            bitmap.Erase (new SKColor (color.R, color.G, color.B));
            using var data = bitmap.Encode (SKEncodedImageFormat.Png, 100);
            var path = Path.Combine (Path.GetTempPath (), $"mf-media-{Guid.NewGuid ():N}.png");
            File.WriteAllBytes (path, data.ToArray ());
            return path;
        }

        // 16-bit mono PCM.
        private static string WriteSilentWav (double seconds)
        {
            const int rate = 8000;
            var bytes = (int) (rate * seconds) * 2;
            var path = Path.Combine (Path.GetTempPath (), $"mf-media-{Guid.NewGuid ():N}.wav");

            using var writer = new BinaryWriter (File.Create (path));
            writer.Write ("RIFF"u8);
            writer.Write (36 + bytes);
            writer.Write ("WAVEfmt "u8);
            writer.Write (16);
            writer.Write ((short) 1);
            writer.Write ((short) 1);
            writer.Write (rate);
            writer.Write (rate * 2);
            writer.Write ((short) 2);
            writer.Write ((short) 16);
            writer.Write ("data"u8);
            writer.Write (bytes);
            writer.Write (new byte[bytes]);

            return path;
        }
    }
}
