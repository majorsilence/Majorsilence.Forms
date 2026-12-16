using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using Majorsilence.Forms.Headless;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Media.Tests
{
    // The shared contract, on LibVLC.
    public class LibVlcContractTests : MediaEngineContract
    {
        protected override IMediaEngine CreateEngine () => new LibVlcEngine (
            Environment.GetEnvironmentVariable ("MAJORSILENCE_LIBVLC_DIR"), "--aout=dummy", "--quiet");
    }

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

        private static string WritePng (Color color)
        {
            using var bitmap = new SKBitmap (64, 64);
            bitmap.Erase (new SKColor (color.R, color.G, color.B));
            using var data = bitmap.Encode (SKEncodedImageFormat.Png, 100);
            var path = Path.Combine (Path.GetTempPath (), $"mf-media-{Guid.NewGuid ():N}.png");
            File.WriteAllBytes (path, data.ToArray ());
            return path;
        }
    }
}
