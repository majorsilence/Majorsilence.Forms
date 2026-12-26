using System.Drawing;

namespace Majorsilence.Forms.Backends
{
    /// <summary>
    /// Implemented by a window backend that can show a window with holes in it, for
    /// <c>Form.TransparencyKey</c>.
    /// </summary>
    /// <remarks>
    /// Upstream makes the window layered with a colour key (<c>SetLayeredWindowAttributes</c>,
    /// Form.cs UpdateLayered). The WinForms host does exactly that through the native form. Avalonia,
    /// GTK 4 and WPF instead make the window see-through, and the frame's key-coloured pixels are
    /// cleared by this library; whether a click on a hole reaches what is behind it is then the
    /// platform's decision. A backend that cannot make a window see-through does not implement this,
    /// and the key colour is painted as it is. Kept off <see cref="IWindowBackend"/> so those need
    /// nothing.
    /// </remarks>
    internal interface ITransparencyKeyBackend
    {
        /// <summary>
        /// Gets whether this library should clear the key-coloured pixels from the frame: false where
        /// the platform applies the key itself, or where this window could not be made see-through.
        /// </summary>
        bool ClearsKeyedPixels { get; }

        /// <summary>Sets the colour that is see-through; empty turns it off.</summary>
        void SetTransparencyKey (Color key);
    }
}
