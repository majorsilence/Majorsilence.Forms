using System.Collections.Generic;
using System.Drawing;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>The colour stops of a gradient, in the order and at the 0..1 positions the shader takes them (#686 stage 4).</summary>
    /// <remarks>
    /// The core resolves CSS's stop fix-up rules into this. It holds the engine's colours as they are added, so building
    /// a shader converts nothing and allocates what the core's own colour and position lists did.
    /// </remarks>
    internal sealed class RenderGradientStops
    {
        private readonly List<SKColor> colors;
        private readonly List<float> positions;

        public RenderGradientStops (int capacity)
        {
            colors = new List<SKColor> (capacity);
            positions = new List<float> (capacity);
        }

        /// <summary>The number of stops added.</summary>
        public int Count => colors.Count;

        /// <summary>The colour of the last stop added, which a gradient with no length paints solid.</summary>
        public Color Last { get; private set; }

        /// <summary>Adds a stop. A system colour resolves to the palette's current value, as every paint colour does.</summary>
        public void Add (Color color, float position)
        {
            colors.Add (SystemColorPalette.ToSKColor (color));
            positions.Add (position);
            Last = color;
        }

        internal SKColor[] SkiaColors () => colors.ToArray ();

        internal float[] Positions () => positions.ToArray ();
    }

    /// <summary>A gradient or solid fill, made once and painted through <see cref="RenderCanvas.FillRectangle(RectangleF, RenderShader)"/> (#686 stage 4).</summary>
    internal sealed class RenderShader : IDisposable
    {
        private RenderShader (SKShader shader) => SkiaShader = shader;

        internal SKShader SkiaShader { get; }

        /// <summary>A solid fill.</summary>
        public static RenderShader Solid (Color color) => new (SkiaShaders.Solid (SystemColorPalette.ToSKColor (color)));

        /// <summary>A linear gradient from <paramref name="from"/> to <paramref name="to"/>.</summary>
        public static RenderShader Linear (PointF from, PointF to, RenderGradientStops stops, bool repeat)
            => new (SkiaShaders.Linear (new SKPoint (from.X, from.Y), new SKPoint (to.X, to.Y), stops.SkiaColors (), stops.Positions (), repeat));

        /// <summary>
        /// An elliptical gradient centred on (<paramref name="cx"/>, <paramref name="cy"/>): a circle of radius
        /// <paramref name="outer"/> squashed vertically by <paramref name="scaleY"/>, starting at <paramref name="inner"/>.
        /// </summary>
        public static RenderShader Radial (float cx, float cy, float inner, float outer, float scaleY, RenderGradientStops stops, bool repeat)
            => new (SkiaShaders.Radial (cx, cy, inner, outer, scaleY, stops.SkiaColors (), stops.Positions (), repeat));

        /// <summary>A sweep of <paramref name="sweep"/> degrees about (<paramref name="cx"/>, <paramref name="cy"/>), turned by <paramref name="rotation"/> degrees.</summary>
        public static RenderShader Sweep (float cx, float cy, RenderGradientStops stops, bool repeat, float sweep, float rotation)
            => new (SkiaShaders.Sweep (cx, cy, stops.SkiaColors (), stops.Positions (), repeat, sweep, rotation));

        /// <summary>Paints the shader into a new transparent bitmap of the given size, which the caller owns.</summary>
        public Bitmap ToBitmap (int width, int height) => new (SkiaPrimitives.ShaderBitmap (width, height, SkiaShader));

        /// <inheritdoc/>
        public void Dispose () => SkiaShader.Dispose ();
    }
}
