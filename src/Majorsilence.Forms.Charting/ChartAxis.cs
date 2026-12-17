using System;
using System.Collections;
using System.Collections.Generic;

namespace Majorsilence.Forms.Charting
{
    /// <summary>Settings every axis has.</summary>
    public abstract class ChartAxis : ChartElement
    {
        private string title = string.Empty;
        private string? label_format;
        private bool visible = true;
        private bool show_grid_lines;

        private protected ChartAxis (bool showGridLines)
        {
            show_grid_lines = showGridLines;
            References = new ChartReferenceCollection (RaiseChanged);
        }

        /// <summary>Gets the lines and bands that mark values on the axis, such as a target or a normal range.</summary>
        public ChartReferenceCollection References { get; }

        /// <summary>Gets or sets the text beside the axis.</summary>
        public string Title { get => title; set => Set (ref title, value ?? string.Empty); }

        /// <summary>Gets or sets the format of the labels. On a category axis it applies to bound categories, such as dates.</summary>
        public string? LabelFormat { get => label_format; set => Set (ref label_format, value, rebind: true); }

        /// <summary>Gets or sets whether the labels and title are drawn.</summary>
        public bool Visible { get => visible; set => Set (ref visible, value); }

        /// <summary>Gets or sets whether lines cross the plot at each label.</summary>
        public bool ShowGridLines { get => show_grid_lines; set => Set (ref show_grid_lines, value); }

        /// <summary>Gets the start of the part that is zoomed in on, or null when all of the axis is shown.</summary>
        public double? ViewMinimum => View?.From;

        /// <summary>Gets the end of the part that is zoomed in on, or null when all of the axis is shown.</summary>
        public double? ViewMaximum => View?.To;

        /// <summary>Shows only a part of the axis. A part that is not all within the axis is moved or shortened to fit when it is drawn.</summary>
        /// <param name="from">Where it starts. On a category axis the first category is from 0 to 1, the second from 1 to 2 and so on;
        /// for dates use <see cref="DateTime.ToOADate"/>; for percentages 1 is 100%.</param>
        /// <param name="to">Where it ends.</param>
        public void Zoom (double from, double to)
        {
            CheckLimit (from);
            CheckLimit (to);

            if (!(to > from))
                throw new ArgumentOutOfRangeException (nameof (to), to, "The end must be after the start.");

            SetView ((from, to));
        }

        /// <summary>Shows all of the axis again.</summary>
        public void ResetZoom () => SetView (null);

        internal (double From, double To)? View { get; private set; }

        // Apart from Changed: moving the view is not a change to the chart, so it is not animated.
        internal event Action? ViewChanged;

        internal void SetView ((double From, double To)? view)
        {
            if (View == view)
                return;

            View = view;
            ViewChanged?.Invoke ();
        }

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
        public ChartAxisKind Kind {
            get => kind;
            set {
                // A view of categories 2 to 5 means something else in dates.
                if (kind != value)
                    ResetZoom ();

                Set (ref kind, value);
            }
        }

        /// <summary>Gets or sets the lowest X value shown on a number or date axis. Null chooses it from the data.
        /// For a date use <see cref="DateTime.ToOADate"/>.</summary>
        /// <remarks>In a polar chart it is the angle at the top, and null is 0.</remarks>
        public double? Minimum { get => minimum; set => Set (ref minimum, CheckLimit (value)); }

        /// <summary>Gets or sets the highest X value shown on a number or date axis. Null chooses it from the data,
        /// as does one that is not above <see cref="Minimum"/>. For a date use <see cref="DateTime.ToOADate"/>.</summary>
        /// <remarks>In a polar chart it is where one time round ends, and null is 360 above <see cref="Minimum"/>. 24 makes a clock.</remarks>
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

        internal ChartValueAxis (ChartAxisSide side, bool showGridLines = false) : base (showGridLines) => Side = side;

        /// <summary>Gets which side of the plot it is on.</summary>
        public ChartAxisSide Side { get; }

        /// <summary>Gets or sets the lowest value shown. Null chooses it from the data.</summary>
        public double? Minimum { get => minimum; set => Set (ref minimum, CheckLimit (value)); }

        /// <summary>Gets or sets the highest value shown. Null chooses it from the data, as does one that is not above <see cref="Minimum"/>.</summary>
        public double? Maximum { get => maximum; set => Set (ref maximum, CheckLimit (value)); }

        /// <summary>Gets or sets whether equal distances are equal ratios, for values that differ by many times.</summary>
        /// <remarks>Such an axis has no zero: values of zero and below are left out, as missing values are, and a
        /// <see cref="Minimum"/> or <see cref="Maximum"/> of zero or below is ignored.</remarks>
        public bool Logarithmic { get => logarithmic; set => Set (ref logarithmic, value); }

        /// <summary>Gets or sets whether a chart of only lines, points and ranges includes zero. The other types always do, because their size is the value.</summary>
        public bool IncludeZero { get => include_zero; set => Set (ref include_zero, value); }

        /// <summary>Gets or sets whether every other interval has a tinted background.</summary>
        public bool ShowStripes { get => show_stripes; set => Set (ref show_stripes, value); }
    }

    /// <summary>The value axes of a chart beyond the first two.</summary>
    public sealed class ChartValueAxisCollection : IReadOnlyList<ChartValueAxis>
    {
        private readonly List<ChartValueAxis> axes = [];
        private readonly Action changed;
        private readonly Action view_changed;

        internal ChartValueAxisCollection (Action changed, Action viewChanged)
        {
            this.changed = changed;
            view_changed = viewChanged;
        }

        /// <inheritdoc/>
        public int Count => axes.Count;

        /// <inheritdoc/>
        public ChartValueAxis this[int index] => axes[index];

        /// <summary>Adds an axis, outside those that are already on that side. It is shown once a series has it as its <see cref="ChartSeries.ValueAxis"/>.</summary>
        public ChartValueAxis Add (string title, ChartAxisSide side = ChartAxisSide.Far)
        {
            var axis = new ChartValueAxis (side) { Title = title };
            axis.Changed += changed;
            axis.ViewChanged += view_changed;
            axes.Add (axis);
            changed ();
            return axis;
        }

        /// <summary>Takes an axis off the chart, and returns whether it was on it. Series that are still on the axis have to be moved to another.</summary>
        public bool Remove (ChartValueAxis axis)
        {
            if (!axes.Remove (axis))
                return false;

            axis.Changed -= changed;
            axis.ViewChanged -= view_changed;
            changed ();
            return true;
        }

        /// <inheritdoc/>
        public IEnumerator<ChartValueAxis> GetEnumerator () => axes.GetEnumerator ();

        IEnumerator IEnumerable.GetEnumerator () => GetEnumerator ();
    }

    /// <summary>The key to the colours.</summary>
    public sealed class ChartLegend : ChartElement
    {
        private bool visible = true;
        private bool allow_toggle;
        private ChartLegendPosition position;

        internal ChartLegend ()
        {
        }

        /// <summary>Gets or sets whether the legend is shown.</summary>
        public bool Visible { get => visible; set => Set (ref visible, value); }

        /// <summary>Gets or sets whether clicking a name hides or shows its series. Hidden series stay in the legend. Pies ignore it.</summary>
        /// <remarks>From the keyboard, 1 to 9 do the same for the first nine.</remarks>
        public bool AllowToggle { get => allow_toggle; set => Set (ref allow_toggle, value); }

        /// <summary>Gets or sets which side it is on.</summary>
        public ChartLegendPosition Position { get => position; set => Set (ref position, value); }
    }
}
