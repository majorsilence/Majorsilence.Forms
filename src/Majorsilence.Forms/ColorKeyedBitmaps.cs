using System.Runtime.CompilerServices;
using SkiaSharp;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Colour-key transparency (W6 mechanisms): <see cref="ImageList.TransparentColor"/> and
    /// <see cref="ToolStripItem.ImageTransparentColor"/> name a colour that reads as transparent. The
    /// keyed copy is built once per source bitmap and colour and kept beside the source.
    /// </summary>
    internal static class ColorKeyedBitmaps
    {
        private static readonly ConditionalWeakTable<Majorsilence.Forms.Drawing.Bitmap, Entry> cache = new ();

        private sealed class Entry
        {
            internal System.Drawing.Color Key;
            internal Majorsilence.Forms.Drawing.Bitmap? Keyed;
        }

        /// <summary>The bitmap with every pixel of <paramref name="key"/> made transparent; the source itself when the key is transparent.</summary>
        internal static Majorsilence.Forms.Drawing.Bitmap Apply (Majorsilence.Forms.Drawing.Bitmap source, System.Drawing.Color key)
        {
            if (key.A == 0)
                return source;

            var entry = cache.GetValue (source, _ => new Entry ());

            if (entry.Keyed is { } keyed && entry.Key == key)
                return keyed;

            entry.Keyed?.Dispose ();
            entry.Key = key;
            entry.Keyed = Build (source, key);
            return entry.Keyed;
        }

        private static Majorsilence.Forms.Drawing.Bitmap Build (Majorsilence.Forms.Drawing.Bitmap source, System.Drawing.Color key)
        {
            // Read once: each read is a call into Skia, and in a 32-bit process an inlined one costs stack
            // until this method returns (see SkiaCalls).
            int width = source.Width, height = source.Height;
            var result = new SKBitmap (width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);

            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++) {
                    var pixel = SkiaCalls.GetPixel (source.GetSKBitmap ()!, x, y);
                    SkiaCalls.SetPixel (result, x, y, pixel.Red == key.R && pixel.Green == key.G && pixel.Blue == key.B ? SKColors.Transparent : pixel);
                }

            return Majorsilence.Forms.Drawing.Bitmap.Own (result);
        }
    }
}
