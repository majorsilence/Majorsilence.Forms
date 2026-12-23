using System.Threading.Tasks;

namespace Majorsilence.Forms.Backends
{
    /// <summary>
    /// Implemented by a backend that can read the clipboard's text without blocking. With one that does not,
    /// <see cref="Clipboard.GetTextAsync"/> reads it synchronously.
    /// </summary>
    public interface IAsyncClipboardBackend
    {
        /// <summary>
        /// Whether <see cref="IPlatformBackend.GetClipboardText"/> can answer for text another application copied. A browser
        /// only hands the clipboard over asynchronously, so there the synchronous read comes back empty; pasting then goes
        /// through <see cref="GetClipboardTextAsync"/>.
        /// </summary>
        bool CanReadClipboardSynchronously { get; }

        /// <summary>
        /// Reads the clipboard's text; an empty string when there is none, or when the user or the platform refuses the read.
        /// </summary>
        Task<string> GetClipboardTextAsync ();
    }
}
