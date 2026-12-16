using System;

namespace Majorsilence.Forms.Charting
{
    /// <summary>Settings every axis has.</summary>
    public abstract class ChartAxis : ChartElement
    {
        private string title = string.Empty;
        private string? label_format;
        private bool visible = true;
        private bool show_grid_lines;

        private protected ChartAxis (bool showGridLines) => show_grid_lines = showGridLines;

        /// <summary>Gets or sets the text beside the axis.</summary>
        public string Title { get => title; set => Set (ref title, value ?? string.Empty); }

        /// <summary>Gets or sets the format of the labels. On a category axis it applies to bound categories, such as dates.</summary>
        public string? LabelFormat { get => label_format; set => Set (ref label_format, value, rebind: true); }

        /// <summary>Gets or sets whether the labels and title are drawn.</summary>
        public bool Visible { get => visible; set => Set (ref visible, value); }

        /// <summary>Gets or sets whether lines cross the plot at each label.</summary>
        public bool ShowGridLines { get => show_grid_lines; set => Set (ref show_grid_lines, value); }

        private protected static double? CheckLimit (double? value)
            => value is { } v && !(Math.Abs (v) <= 1e300)
                ? throw new ArgumentOutOfRangeException (nameof (value), value, "An axis limit must be a number.")
                : value;
    }

    /// <summary>The axis the categories, X values or dates are on: along the bottom, or down the side for bar series.</summary>
    public sealed class ChartCategoryAxis : ChartAxis
    {
        private float? label_angle;
        private ChartAxisKind kind;
        private double? minimum;
        private double? maximum;

        internal ChartCategoryAxis () : base (showGridLines: false)
        {
        }

        /// <summary>Gets or sets whether the axis holds names, numbers or dates.</summary>
        public ChartAxisKind Kind { get => kind; set => Set (ref kind, value); }

        /// <summary>Gets or sets the lowest X value shown on a number or date axis. Null chooses it from the data.
        /// For a date use <see cref="DateTime.ToOADate"/>.</summary>
        public double? Minimum { get => minimum; set => Set (ref minimum, CheckLimit (value)); }

        /// <summary>Gets or sets the highest X value shown on a number or date axis. Null chooses it from the data,
        /// as does one that is not above <see cref="Minimum"/>. For a date use <see cref="DateTime.ToOADate"/>.</summary>
        public double? Maximum { get => maximum; set => Set (ref maximum, CheckLimit (value)); }

        /// <summary>Gets or sets the slope of the labels, from 0 (level) to 90 degrees. Null slopes them only when they do not fit. Bar charts ignore it.</summary>
        public float? LabelAngle {
            get => label_angle;
            set {
                if (value is { } angle && !(angle >= 0 && angle <= 90))
                    throw new ArgumentOutOfRangeException (nameof (value), value, "The label angle must be from 0 to 90.");

                Set (ref label_angle, value);
            }
        }
    }

    /// <summary>The axis the values are on.</summary>
    public sealed class ChartValueAxis : ChartAxis
    {
        private double? minimum;
        private double? maximum;
        private bool include_zero = true;
        private bool show_stripes;
        private bool logarithmic;

        internal ChartValueAxis (bool showGridLines) : base (showGridLines)
        {
        }

        /// <summary>Gets or sets the lowest value shown. Null chooses it from the data.</summary>
        public double? Minimum { get => minimum; set => Set (ref minimum, CheckLimit (value)); }

        /// <summary>Gets or sets the highest value shown. Null chooses it from the data, as does one that is not above <see cref="Minimum"/>.</summary>
        public double? Maximum { get => maximum; set => Set (ref maximum, CheckLimit (value)); }

        /// <summary>Gets or sets whether equal distances are equal ratios, for values that differ by many times.</summary>
        /// <remarks>Such an axis has no zero: values of zero and below are left out, as missing values are, and a
        /// <see cref="Minimum"/> or <see cref="Maximum"/> of zero or below is ignored.</remarks>
        public bool Logarithmic { get => logarithmic; set => Set (ref logarithmic, value); }

        /// <summary>Gets or sets whether a chart of lines alone includes zero. Columns, bars and areas always do, because their size is the value.</summary>
        public bool IncludeZero { get => include_zero; set => Set (ref include_zero, value); }

        /// <summary>Gets or sets whether every other interval has a tinted background.</summary>
        public bool ShowStripes { get => show_stripes; set => Set (ref show_stripes, value); }
    }

    /// <summary>The key to the colours.</summary>
    public sealed class ChartLegend : ChartElement
    {
        private bool visible = true;
        private ChartLegendPosition position;

        internal ChartLegend ()
        {
        }

        /// <summary>Gets or sets whether the legend is shown.</summary>
        public bool Visible { get => visible; set => Set (ref visible, value); }

        /// <summary>Gets or sets which side it is on.</summary>
        public ChartLegendPosition Position { get => position; set => Set (ref position, value); }
    }
}
