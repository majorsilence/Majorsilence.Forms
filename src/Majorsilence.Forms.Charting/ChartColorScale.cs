using System.Drawing;

namespace Majorsilence.Forms.Charting
{
    /// <summary>Which colour a value has in a heatmap.</summary>
    /// <remarks>By default low values are close to the background and high ones have the first palette colour. Set <see cref="Middle"/> for values that go both ways from something,
    /// such as zero: each side then has a colour of its own.</remarks>
    public sealed class ChartColorScale : ChartElement
    {
        private double? minimum;
        private double? maximum;
        private double? middle;
        private Color low_color;
        private Color middle_color;
        private Color high_color;

        internal ChartColorScale ()
        {
        }

        /// <summary>Gets or sets the value that has <see cref="LowColor"/>. Null is a round number at or below the data.</summary>
        public double? Minimum { get => minimum; set => Set (ref minimum, value); }

        /// <summary>Gets or sets the value that has <see cref="HighColor"/>. Null is a round number at or above the data.</summary>
        public double? Maximum { get => maximum; set => Set (ref maximum, value); }

        /// <summary>Gets or sets the value that has <see cref="MiddleColor"/>. The same distance above and below it is the same strength of colour.</summary>
        public double? Middle { get => middle; set => Set (ref middle, value); }

        /// <summary>Gets or sets the colour of low values. <see cref="Color.Empty"/> is close to the background, or with a <see cref="Middle"/> the second palette colour.</summary>
        public Color LowColor { get => low_color; set => Set (ref low_color, value); }

        /// <summary>Gets or sets the colour at <see cref="Middle"/>. <see cref="Color.Empty"/> is close to the background.</summary>
        public Color MiddleColor { get => middle_color; set => Set (ref middle_color, value); }

        /// <summary>Gets or sets the colour of high values. <see cref="Color.Empty"/> is the first palette colour.</summary>
        public Color HighColor { get => high_color; set => Set (ref high_color, value); }
    }
}
