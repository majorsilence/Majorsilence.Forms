using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// A typeface at a pixel size, for code that measures and draws text glyph by glyph without laying it out: the
    /// link label's per-character runs (#686 stage 4).
    /// </summary>
    internal sealed class RenderFont : System.IDisposable
    {
        private readonly SKFont font;

        public RenderFont (RenderTypeface face, float pixelSize)
        {
            font = new SKFont (face.SkiaTypeface, pixelSize);

            var metrics = font.Metrics;
            Ascent = metrics.Ascent;
            Descent = metrics.Descent;
            Leading = metrics.Leading;
        }

        internal SKFont SkiaFont => font;

        /// <summary>The distance above the baseline, negative (up).</summary>
        public float Ascent { get; }

        /// <summary>The distance below the baseline.</summary>
        public float Descent { get; }

        /// <summary>The recommended gap between lines.</summary>
        public float Leading { get; }

        /// <summary>The advance width of <paramref name="text"/>, unshaped.</summary>
        public float MeasureText (string text) => font.MeasureText (text);

        /// <inheritdoc/>
        public void Dispose () => font.Dispose ();
    }
}
