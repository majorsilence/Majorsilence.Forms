using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// How an image is resampled when drawn at another size: a filter and mipmap pair, or one of the two cubic
    /// resamplers this library uses (Mitchell for photographs, Catmull-Rom for sharper UI art).
    /// </summary>
    /// <remarks>
    /// The Skia-free twin of <c>SKSamplingOptions</c>. Only the cubic pairs the library uses are named, so the
    /// struct stays two enums and a tag rather than carrying arbitrary B and C coefficients.
    /// </remarks>
    internal readonly struct RenderSampling : System.IEquatable<RenderSampling>
    {
        private enum CubicKind : byte { None, Mitchell, CatmullRom }

        private readonly CubicKind _cubic;

        private RenderSampling (RenderFilterMode filter, RenderMipmapMode mipmap, CubicKind cubic)
        {
            Filter = filter;
            Mipmap = mipmap;
            _cubic = cubic;
        }

        /// <summary>Samples with a filter and mipmap mode.</summary>
        public RenderSampling (RenderFilterMode filter, RenderMipmapMode mipmap = RenderMipmapMode.None)
            : this (filter, mipmap, CubicKind.None)
        {
        }

        /// <summary>The filter; ignored when <see cref="IsCubic"/>.</summary>
        public RenderFilterMode Filter { get; }

        /// <summary>The mipmap mode; ignored when <see cref="IsCubic"/>.</summary>
        public RenderMipmapMode Mipmap { get; }

        /// <summary>Whether this is one of the cubic resamplers.</summary>
        public bool IsCubic => _cubic != CubicKind.None;

        /// <summary>Nearest neighbour, no mipmaps: hard pixels. Also <c>default</c>.</summary>
        public static RenderSampling Nearest => default;

        /// <summary>Bilinear, no mipmaps.</summary>
        public static RenderSampling Linear => new (RenderFilterMode.Linear);

        /// <summary>Bilinear between linearly blended mipmaps: smooth large reductions.</summary>
        public static RenderSampling LinearMipmapLinear => new (RenderFilterMode.Linear, RenderMipmapMode.Linear);

        /// <summary>The Mitchell cubic (B = C = 1/3).</summary>
        public static RenderSampling Mitchell => new (RenderFilterMode.Nearest, RenderMipmapMode.None, CubicKind.Mitchell);

        /// <summary>The Catmull-Rom cubic (B = 0, C = 1/2).</summary>
        public static RenderSampling CatmullRom => new (RenderFilterMode.Nearest, RenderMipmapMode.None, CubicKind.CatmullRom);

        internal SKSamplingOptions ToSkia () => _cubic switch {
            CubicKind.Mitchell => new SKSamplingOptions (SKCubicResampler.Mitchell),
            CubicKind.CatmullRom => new SKSamplingOptions (SKCubicResampler.CatmullRom),
            _ => new SKSamplingOptions ((SKFilterMode)Filter, (SKMipmapMode)Mipmap),
        };

        /// <inheritdoc/>
        public bool Equals (RenderSampling other) => Filter == other.Filter && Mipmap == other.Mipmap && _cubic == other._cubic;

        /// <inheritdoc/>
        public override bool Equals (object? obj) => obj is RenderSampling other && Equals (other);

        /// <inheritdoc/>
        public override int GetHashCode () => ((int)Filter << 16) | ((int)Mipmap << 8) | (int)_cubic;
    }
}
