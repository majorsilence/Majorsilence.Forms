using System;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// A canvas over pixel memory a host owns (a framebuffer, a locked bitmap, a cairo image surface): BGRA,
    /// premultiplied, <c>rowBytes</c> apart. How a backend hands its frame to this library without SkiaSharp (#686
    /// stage 5). Dispose it before the host releases the memory.
    /// </summary>
    internal sealed class RenderTarget : IDisposable
    {
        private readonly SKSurface surface;

        private RenderTarget (SKSurface surface)
        {
            this.surface = surface;
            Canvas = new RenderCanvas (surface.Canvas);
        }

        /// <summary>A canvas over <paramref name="pixels"/>; null when the engine cannot draw into that memory.</summary>
        public static RenderTarget? OverBgra (IntPtr pixels, int width, int height, int rowBytes)
            => SKSurface.Create (new SKImageInfo (width, height, SKColorType.Bgra8888, SKAlphaType.Premul), pixels, rowBytes) is { } surface
                ? new RenderTarget (surface)
                : null;

        /// <summary>The canvas that draws into the memory.</summary>
        public RenderCanvas Canvas { get; }

        /// <inheritdoc/>
        public void Dispose () => surface.Dispose ();
    }
}
