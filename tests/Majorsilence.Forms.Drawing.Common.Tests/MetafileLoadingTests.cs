using System;
using System.IO;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Drawing.Imaging;
using Xunit;

namespace Majorsilence.Forms.Drawing.Common.Tests
{
    // Image.FromStream and FromFile hand back a Metafile for EMF and placeable WMF data, as System.Drawing does.
    public class MetafileLoadingTests
    {
        // A placeable WMF header for a 100 x 100 unit picture, then an empty metafile.
        private static byte[] PlaceableWmf ()
        {
            short[] words = [
                unchecked((short) 0xCDD7), unchecked((short) 0x9AC6), 0, 0, 0, 100, 100, 100, 0, 0, 0,
                1, 9, 0x300, 12, 0, 0, 3, 0, 0,
                3, 0, 0,
            ];
            var bytes = new byte[words.Length * 2];
            Buffer.BlockCopy (words, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        [Fact]
        public void FromStream_returns_a_metafile_for_wmf_data ()
        {
            using var image = Image.FromStream (new MemoryStream (PlaceableWmf ()));

            Assert.IsType<Metafile> (image);
            Assert.Equal (100, image.Width);
        }

        [Fact]
        public void FromFile_returns_a_metafile_for_a_wmf_file ()
        {
            var path = Path.GetTempFileName ();

            try {
                File.WriteAllBytes (path, PlaceableWmf ());
                using var image = Image.FromFile (path);

                Assert.IsType<Metafile> (image);
            } finally {
                File.Delete (path);
            }
        }

        [Fact]
        public void FromStream_still_returns_a_bitmap_for_other_data ()
        {
            using var source = new Bitmap (3, 2);
            using var encoded = new MemoryStream ();
            source.Save (encoded, ImageFormat.Png);
            encoded.Position = 0;

            using var image = Image.FromStream (encoded);

            Assert.IsType<Bitmap> (image);
            Assert.Equal (3, image.Width);
        }
    }
}
