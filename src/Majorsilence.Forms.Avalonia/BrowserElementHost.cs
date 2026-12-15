#if BROWSER
using System;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Media;
using Avalonia.Platform;

namespace Majorsilence.Forms.Backends
{
    // Shows a DOM element over the canvas, positioned by Avalonia like any native control.
    internal sealed class BrowserElementHost : Avalonia.Controls.NativeControlHost   // not Majorsilence.Forms.NativeControlHost
    {
        private readonly JSObject element;

        public BrowserElementHost (JSObject element) => this.element = element;

        protected override IPlatformHandle CreateNativeControlCore (IPlatformHandle parent) => new JSObjectControlHandle (element);

        // The element belongs to whoever made it, and may be shown again.
        protected override void DestroyNativeControlCore (IPlatformHandle control) { }

        protected override void OnPropertyChanged (AvaloniaPropertyChangedEventArgs change)
        {
            ArgumentNullException.ThrowIfNull (change);
            base.OnPropertyChanged (change);

            if (change.Property == ClipProperty)
                ApplyClip ();
        }

        // Avalonia sets only the element's position and size, so what a scrolled container hides has to be cut off here.
        private void ApplyClip ()
        {
            using var style = element.GetPropertyAsJSObject ("style");

            if (style is null)
                return;

            var clip = Clip is RectangleGeometry { Rect: var visible }
                ? string.Create (CultureInfo.InvariantCulture,
                    $"inset({Math.Max (0, visible.Y)}px {Math.Max (0, Width - visible.Right)}px {Math.Max (0, Height - visible.Bottom)}px {Math.Max (0, visible.X)}px)")
                : "none";

            style.SetProperty ("clipPath", clip);
        }
    }
}
#endif
