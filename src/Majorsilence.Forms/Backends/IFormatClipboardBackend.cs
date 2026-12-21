using System.Collections.Generic;

namespace Majorsilence.Forms.Backends
{
    /// <summary>
    /// Implemented by a backend that can put text on the operating system's clipboard in more than one
    /// format at once (plain text with its Rich Text Format, HTML or comma-separated form), and read each
    /// format back. With a backend that does not, <see cref="Clipboard"/> keeps the formats other than plain
    /// text within the application.
    /// </summary>
    /// <remarks>
    /// The members that return bool say whether the system clipboard could be used at all, as
    /// <see cref="IImageClipboardBackend"/> does: false makes <see cref="Clipboard"/> fall back to what the
    /// application itself last put there.
    /// </remarks>
    public interface IFormatClipboardBackend
    {
        /// <summary>Replaces the clipboard's contents with text in every given format, together.</summary>
        bool TrySetTextFormats (IReadOnlyList<KeyValuePair<TextDataFormat, string>> formats);

        /// <summary>Reads the clipboard's text in one format; <paramref name="text"/> is null when it holds none in that format.</summary>
        bool TryGetTextFormat (TextDataFormat format, out string? text);
    }
}
