using System;
using System.IO;
using Xunit;

namespace Majorsilence.Forms.Media.Tests
{
    // Open (Stream) copies to a temporary file, and its name has to say what is in it: AVFoundation goes by that.
    public class StreamCopyTests
    {
        private sealed class NamingEngine : MediaEngine
        {
            public Uri? Opened;
            public override bool IsAvailable => true;
            public override string? UnavailableReason => null;

            public override IMediaPlayback Open (Uri source)
            {
                Opened = source;
                return Unplayable ("only the name is wanted");
            }
        }

        private static string ExtensionFor (byte[] content)
        {
            using var engine = new NamingEngine ();
            using var stream = new MemoryStream (content);
            using var playback = engine.Open (stream);
            var path = engine.Opened!.LocalPath;

            try {
                Assert.Equal (content, File.ReadAllBytes (path));
                return Path.GetExtension (path);
            } finally {
                File.Delete (path);
            }
        }

        [Theory]
        [InlineData ("quad.mp4", ".mp4")]
        [InlineData ("tone.m4a", ".m4a")]
        [InlineData ("tone.mp3", ".mp3")]
        public void A_clip_keeps_its_kind (string clip, string extension)
            => Assert.Equal (extension, ExtensionFor (File.ReadAllBytes (Path.Combine (AppContext.BaseDirectory, "Media", clip))));

        [Theory]
        [InlineData ("52494646000000005741564566", ".wav")]
        [InlineData ("4F6767530002000000000000", ".ogg")]
        [InlineData ("664C61430000002210001000", ".flac")]
        [InlineData ("1A45DFA39F4286810142F781", ".webm")]
        [InlineData ("FFF150802E7FFC0000000000", ".aac")]
        [InlineData ("FFFB90640000000000000000", ".mp3")]
        [InlineData ("000000146674797071742020", ".mov")]
        [InlineData ("746869732069732074657874", "")]
        [InlineData ("FF", "")]
        public void A_header_gives_the_extension (string hex, string extension)
            => Assert.Equal (extension, ExtensionFor (Convert.FromHexString (hex)));
    }
}
