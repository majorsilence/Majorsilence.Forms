using System.Runtime.CompilerServices;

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
            return Majorsilence.Forms.Drawing.Bitmap.ColorKeyed (source, key);
        }
    }
}
