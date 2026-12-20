using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// The shader constructors behind CSS gradients (<c>ControlGradient</c>), moved here so the core only works
    /// out the geometry and never calls Skia's shader factory itself (#686 stage 2).
    /// </summary>
    internal static class SkiaShaders
    {
        private static SKShaderTileMode Tile (bool repeat) => repeat ? SKShaderTileMode.Repeat : SKShaderTileMode.Clamp;

        public static SKShader Solid (SKColor color) => SKShader.CreateColor (color);

        public static SKShader Linear (SKPoint from, SKPoint to, SKColor[] colors, float[] positions, bool repeat)
            => SKShader.CreateLinearGradient (from, to, colors, positions, Tile (repeat));

        /// <summary>
        /// An elliptical gradient centred on (<paramref name="cx"/>, <paramref name="cy"/>): a circle of radius
        /// <paramref name="outer"/> squashed vertically by <paramref name="scaleY"/>, starting at <paramref name="inner"/>.
        /// </summary>
        public static SKShader Radial (float cx, float cy, float inner, float outer, float scaleY, SKColor[] colors, float[] positions, bool repeat)
        {
            var centre = new SKPoint (cx, cy);
            var matrix = SKMatrix.CreateScale (1, scaleY, cx, cy);

            return inner > 0
                ? SKShader.CreateTwoPointConicalGradient (centre, inner, centre, outer, colors, positions, Tile (repeat), matrix)
                : SKShader.CreateRadialGradient (centre, outer, colors, positions, Tile (repeat), matrix);
        }

        /// <summary>A sweep of <paramref name="sweep"/> degrees about (<paramref name="cx"/>, <paramref name="cy"/>), turned by <paramref name="rotation"/> degrees.</summary>
        public static SKShader Sweep (float cx, float cy, SKColor[] colors, float[] positions, bool repeat, float sweep, float rotation)
            => SKShader.CreateSweepGradient (new SKPoint (cx, cy), colors, positions, Tile (repeat), 0, sweep, SKMatrix.CreateRotationDegrees (rotation, cx, cy));
    }
}
