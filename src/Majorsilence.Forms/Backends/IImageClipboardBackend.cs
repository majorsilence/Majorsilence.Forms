using System.Threading.Tasks;
using SkiaSharp;

namespace Majorsilence.Forms.Backends
{
    /// <summary>
    /// Implemented by a backend that can put pictures on the operating system's clipboard and read them
    /// back. With a backend that does not, <see cref="Clipboard"/> keeps pictures within the application.
    /// </summary>
    /// <remarks>
    /// The members that return bool say whether the system clipboard could be used at all. A browser, for
    /// one, cannot be read synchronously; <see cref="Clipboard"/> then falls back to the picture the
    /// application itself last copied.
    /// </remarks>
    public interface IImageClipboardBackend
    {
        /// <summary>Replaces the clipboard's contents with a picture. The bitmap stays the caller's.</summary>
        bool TrySetImage (Majorsilence.Forms.Drawing.Bitmap image);

        /// <summary>Says whether the clipboard holds a picture, without reading it.</summary>
        bool TryContainsImage (out bool contains);

        /// <summary>Reads the clipboard's picture; null when it holds none. The caller owns the bitmap.</summary>
        bool TryGetImage (out Majorsilence.Forms.Drawing.Bitmap? image);

        /// <summary>Reads the clipboard's picture without blocking.</summary>
        Task<(bool Read, Majorsilence.Forms.Drawing.Bitmap? Image)> GetImageAsync ();
    }
}
