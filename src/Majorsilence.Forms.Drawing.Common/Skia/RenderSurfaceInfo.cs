using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// The size and pixel format of a surface being painted: what an <c>SKImageInfo</c> told a paint handler, without
    /// SkiaSharp. Every surface this library paints is premultiplied, so that is not recorded.
    /// </summary>
    internal readonly record struct RenderSurfaceInfo (int Width, int Height, RenderPixelFormat Format)
    {
        /// <summary>A surface in the platform's own byte order, the one a <see cref="RenderBuffer"/> is made in.</summary>
        public RenderSurfaceInfo (int width, int height)
            : this (width, height, SKImageInfo.PlatformColorType.ToRender ())
        {
        }

        /// <summary>The surface as SkiaSharp describes it, for the <c>Majorsilence.Forms.Skia</c> escape hatch.</summary>
        internal SKImageInfo ToSkia () => new (Width, Height, Format.ToSkia (), SKAlphaType.Premul);

        /// <summary>The surface an <c>SKImageInfo</c> describes.</summary>
        internal static RenderSurfaceInfo FromSkia (SKImageInfo info) => new (info.Width, info.Height, info.ColorType.ToRender ());
    }
}
