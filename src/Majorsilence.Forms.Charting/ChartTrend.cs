using System;
using System.Drawing;

namespace Majorsilence.Forms.Charting
{
    /// <summary>A line through the plot that shows where a series is heading. Set it as <see cref="ChartSeries.Trend"/>.</summary>
    public sealed class ChartTrend : ChartElement
    {
        private ChartTrendType type;
        private int period = 5;
        private string name = string.Empty;
        private Color color;
        private float line_width = 1.5f;
        private bool dashed = true;

        /// <summary>Initializes a trend.</summary>
        public ChartTrend (ChartTrendType type = ChartTrendType.Linear, string? name = null)
        {
            this.type = type;
            this.name = name ?? string.Empty;
        }

        /// <summary>Gets or sets how it follows the series.</summary>
        public ChartTrendType Type { get => type; set => Set (ref type, value); }

        /// <summary>Gets or sets how many points a moving average takes in, at least 2.</summary>
        public int Period {
            get => period;
            set {
                if (value < 2)
                    throw new ArgumentOutOfRangeException (nameof (value), value, "A moving average needs at least two points.");

                Set (ref period, value);
            }
        }

        /// <summary>Gets or sets what the legend calls it. Without a name it is not in the legend.</summary>
        public string Name { get => name; set => Set (ref name, value ?? string.Empty); }

        /// <summary>Gets or sets the colour. <see cref="Color.Empty"/> is that of the series.</summary>
        public Color Color { get => color; set => Set (ref color, value); }

        /// <summary>Gets or sets the width of the line.</summary>
        public float LineWidth {
            get => line_width;
            set {
                if (!(value > 0) || float.IsInfinity (value))
                    throw new ArgumentOutOfRangeException (nameof (value), value, "The line width must be greater than zero.");

                Set (ref line_width, value);
            }
        }

        /// <summary>Gets or sets whether the line is dashed, which tells it apart from the data.</summary>
        public bool Dashed { get => dashed; set => Set (ref dashed, value); }
    }
}
