using System.Runtime.CompilerServices;

namespace Majorsilence.Forms.Gtk4
{
    /// <summary>
    /// Builds the GDK cursor for a cursor loaded from .cur/.ico data (SVC-38): a texture cursor with the
    /// file's hotspot, falling back to the default cursor where the display cannot show textures. The core
    /// hands the same <see cref="Majorsilence.Forms.Drawing.Bitmap"/> back each time that cursor is shown, so the cursor is cached
    /// against it.
    /// </summary>
    internal static class Gtk4CustomCursor
    {
        private static readonly ConditionalWeakTable<Majorsilence.Forms.Drawing.Bitmap, Gdk.Cursor> cursors = new ();

        internal static Gdk.Cursor From (Majorsilence.Forms.Drawing.Bitmap image, System.Drawing.Point hotSpot)
        {
            if (cursors.TryGetValue (image, out var cached))
                return cached;

            using var png = new System.IO.MemoryStream ();
            image.WritePng (png);
            using var bytes = GLib.Bytes.New (png.ToArray ());
            var texture = Gdk.Texture.NewFromBytes (bytes);
            var cursor = Gdk.Cursor.NewFromTexture (texture, hotSpot.X, hotSpot.Y, Gdk.Cursor.NewFromName ("default", null));

            cursors.AddOrUpdate (image, cursor);
            return cursor;
        }
    }
}
