namespace Majorsilence.Forms.Backends
{
    /// <summary>
    /// Implemented by a backend that runs in a browser page and can show a DOM element over its scene, through
    /// <see cref="NativeControlHost"/>.
    /// </summary>
    public interface IHtmlElementFactory
    {
        /// <summary>
        /// Wraps a DOM element, a <c>System.Runtime.InteropServices.JavaScript.JSObject</c>, as something
        /// <see cref="NativeControlHost.NativeControl"/> takes, or returns null when this backend cannot show it.
        /// The caller still owns the element.
        /// </summary>
        object? CreateNativeControl (object element);
    }
}
