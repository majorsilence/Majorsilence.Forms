using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;

namespace Majorsilence.Forms.Charting
{
    /// <summary>A named set of points and how to draw them.</summary>
    public sealed class ChartSeries : ChartElement
    {
        private string name = string.Empty;
        private ChartSeriesType chart_type;
        private Color color;
        private bool visible = true;
        private bool show_labels;
        private string? label_format;
        private ChartLabelContent label_content;
        private float line_width = 2f;
        private bool show_markers = true;
        private float inner_radius = 0.55f;
        private float start_angle;
        private object? data_source;
        private string? category_member;
        private string? value_member;
        private string? size_member;
        private bool use_secondary_axis;
        private ChartValueAxis? value_axis;
        private string? low_member;
        private string? target_member;
        private string? total_member;
        private string target_name = "Target";
        private Color decrease_color;
        private Color total_color;
        private IReadOnlyList<double>? bullet_ranges;
        private string? open_member;
        private string? high_member;
        private string? error_member;
        private ChartTrend? trend;

        /// <summary>Initializes an unnamed column series.</summary>
        public ChartSeries () => Points = new ChartPointCollection (RaiseChanged);

        /// <summary>Initializes a series with a name and type.</summary>
        public ChartSeries (string? name, ChartSeriesType chartType = ChartSeriesType.Column) : this ()
        {
            this.name = name ?? string.Empty;
            chart_type = chartType;
        }

        /// <summary>Gets the points. For a bound series they are replaced each time the source is read.</summary>
        public ChartPointCollection Points { get; }

        /// <summary>Gets or sets the name shown in the legend and tooltips. An unnamed series has no legend entry.</summary>
        public string Name { get => name; set => Set (ref name, value ?? string.Empty); }

        /// <summary>Gets or sets how the series is drawn.</summary>
        public ChartSeriesType ChartType { get => chart_type; set => Set (ref chart_type, value); }

        /// <summary>Gets or sets the colour. <see cref="Color.Empty"/> takes the next palette colour.</summary>
        public Color Color { get => color; set => Set (ref color, value); }

        /// <summary>Gets or sets whether the series is drawn. A hidden series keeps its palette colour.</summary>
        public bool Visible { get => visible; set => Set (ref visible, value); }

        /// <summary>Gets or sets whether points have data labels. A label that would cover another one is left out. A treemap always has its categories, and this adds the values.</summary>
        public bool ShowLabels { get => show_labels; set => Set (ref show_labels, value); }

        /// <summary>Gets or sets what data labels say.</summary>
        public ChartLabelContent LabelContent { get => label_content; set => Set (ref label_content, value); }

        /// <summary>Gets or sets the number format for labels and tooltips, such as <c>C0</c>. Null chooses one.</summary>
        public string? LabelFormat { get => label_format; set => Set (ref label_format, value); }

        /// <summary>Gets or sets the width of a line, or of the edge of an area.</summary>
        public float LineWidth {
            get => line_width;
            set {
                if (!(value > 0) || float.IsInfinity (value))
                    throw new ArgumentOutOfRangeException (nameof (value), value, "The line width must be greater than zero.");

                Set (ref line_width, value);
            }
        }

        /// <summary>Gets or sets whether a line or area series has a marker at each point. A point with no neighbours always has one.</summary>
        /// <remarks>They are hidden while the points are so close that they would run into each other, and come back when the chart is zoomed in.</remarks>
        public bool ShowMarkers { get => show_markers; set => Set (ref show_markers, value); }

        /// <summary>Gets or sets the size of a doughnut's hole, from 0 to 0.95 of the radius.</summary>
        public float InnerRadius {
            get => inner_radius;
            set {
                if (!(value >= 0 && value <= 0.95f))
                    throw new ArgumentOutOfRangeException (nameof (value), value, "The inner radius must be from 0 to 0.95.");

                Set (ref inner_radius, value);
            }
        }

        /// <summary>Gets or sets where the first slice of a pie starts, in degrees clockwise from the top.</summary>
        public float StartAngle {
            get => start_angle;
            set {
                if (float.IsNaN (value) || float.IsInfinity (value))
                    throw new ArgumentOutOfRangeException (nameof (value), value, "The start angle must be a number.");

                Set (ref start_angle, value);
            }
        }

        /// <summary>Gets or sets the list to read points from. Null uses <see cref="Chart.DataSource"/>.</summary>
        public object? DataSource {
            get => data_source;
            set {
                if (!ReferenceEquals (data_source, value))
                    Set (ref data_source, value, rebind: true);
            }
        }

        /// <summary>Gets or sets the property or column that holds the category. A number or a date is also the point's X value.</summary>
        public string? CategoryMember { get => category_member; set => Set (ref category_member, value, rebind: true); }

        /// <summary>Gets or sets the property or column that holds the value. The series is bound once this and a source are set.</summary>
        public string? ValueMember { get => value_member; set => Set (ref value_member, value, rebind: true); }

        /// <summary>Gets or sets the property or column that holds the size of a bubble.</summary>
        public string? SizeMember { get => size_member; set => Set (ref size_member, value, rebind: true); }

        /// <summary>Gets or sets the property or column that holds <see cref="ChartPoint.Low"/>, for a range, dumbbell, candlestick or OHLC.</summary>
        public string? LowMember { get => low_member; set => Set (ref low_member, value, rebind: true); }

        /// <summary>Gets or sets the property or column that holds <see cref="ChartPoint.Open"/>, for a candlestick or OHLC. <see cref="ValueMember"/> is the close.</summary>
        public string? OpenMember { get => open_member; set => Set (ref open_member, value, rebind: true); }

        /// <summary>Gets or sets the property or column that holds <see cref="ChartPoint.High"/>, for a candlestick or OHLC.</summary>
        public string? HighMember { get => high_member; set => Set (ref high_member, value, rebind: true); }

        /// <summary>Gets or sets the property or column that holds how far an error bar goes each way from the value.</summary>
        public string? ErrorMember { get => error_member; set => Set (ref error_member, value, rebind: true); }

        /// <summary>Gets or sets a line that shows where the series is heading. Null is none.</summary>
        /// <remarks>Column, bar, line, spline, step, area, scatter, bubble, candlestick and OHLC series have one, unless they are stacked.</remarks>
        public ChartTrend? Trend {
            get => trend;
            set {
                if (ReferenceEquals (trend, value))
                    return;

                if (trend is not null)
                    trend.Changed -= RaiseChanged;

                if (value is not null)
                    value.Changed += RaiseChanged;

                Set (ref trend, value);
            }
        }

        /// <summary>Gets or sets the property or column that holds <see cref="ChartPoint.Target"/>, for a bullet or linear gauge.</summary>
        public string? TargetMember { get => target_member; set => Set (ref target_member, value, rebind: true); }

        /// <summary>Gets or sets the property or column, true or false, that holds <see cref="ChartPoint.IsTotal"/>, for a waterfall.</summary>
        public string? TotalMember { get => total_member; set => Set (ref total_member, value, rebind: true); }

        /// <summary>Gets or sets what tooltips and screen readers call the target of a bullet or linear gauge.</summary>
        public string TargetName { get => target_name; set => Set (ref target_name, value ?? string.Empty); }

        /// <summary>Gets or sets where each shaded range behind a bullet ends, for points that do not set their own.</summary>
        public IReadOnlyList<double>? BulletRanges { get => bullet_ranges; set => Set (ref bullet_ranges, value); }

        /// <summary>Gets or sets the colour of a waterfall's decreases, or of prices that fell. <see cref="Color.Empty"/> takes the palette colour after the series' own, which is for increases.</summary>
        public Color DecreaseColor { get => decrease_color; set => Set (ref decrease_color, value); }

        /// <summary>Gets or sets the colour of a waterfall's totals. <see cref="Color.Empty"/> is a shade between the text and the background.</summary>
        public Color TotalColor { get => total_color; set => Set (ref total_color, value); }

        /// <summary>Gets or sets whether the values are on <see cref="Chart.SecondaryValueAxis"/>, for a series in another unit.</summary>
        public bool UseSecondaryAxis { get => use_secondary_axis; set => Set (ref use_secondary_axis, value); }

        /// <summary>Gets or sets which axis of the chart the values are on, such as one from <see cref="Chart.MoreValueAxes"/>. Null, the default, leaves it to <see cref="UseSecondaryAxis"/>.</summary>
        /// <remarks>A radar, polar chart or radial gauge has only <see cref="Chart.ValueAxis"/>, and a pie or another type without axes has none.</remarks>
        public ChartValueAxis? ValueAxis { get => value_axis; set => Set (ref value_axis, value); }

        internal bool IsPie => chart_type is ChartSeriesType.Pie or ChartSeriesType.Doughnut;

        // It fills the chart, so there is no room for another, nor for axes.
        internal bool IsAlone => IsPie || chart_type is ChartSeriesType.Funnel or ChartSeriesType.Pyramid or ChartSeriesType.Treemap or ChartSeriesType.RadialGauge;

        internal bool HasTarget => chart_type is ChartSeriesType.Bullet or ChartSeriesType.LinearGauge;

        // One shape for each point in a place of its own across the category.
        internal bool IsBar => chart_type is ChartSeriesType.Column or ChartSeriesType.Bar or ChartSeriesType.RangeColumn or ChartSeriesType.RangeBar
            or ChartSeriesType.Waterfall or ChartSeriesType.Dumbbell or ChartSeriesType.Bullet or ChartSeriesType.LinearGauge || IsPrice || chart_type == ChartSeriesType.BoxPlot;

        internal bool IsPrice => chart_type is ChartSeriesType.Candlestick or ChartSeriesType.Ohlc;

        // Its axis always has zero on it, as its length is the value.
        internal bool StandsOnZero => IsArea || chart_type == ChartSeriesType.Histogram || (IsBar && !IsRange && !IsPrice && chart_type != ChartSeriesType.BoxPlot);

        // One value at each point, which is drawn where it is.
        internal bool IsPlain => CanStack || IsScatter || chart_type is ChartSeriesType.Line or ChartSeriesType.Spline or ChartSeriesType.StepLine;

        internal bool IsHorizontal => chart_type is ChartSeriesType.Bar or ChartSeriesType.RangeBar or ChartSeriesType.Dumbbell or ChartSeriesType.Bullet or ChartSeriesType.LinearGauge;

        // From Low to Value, and not from zero.
        internal bool IsRange => chart_type is ChartSeriesType.RangeColumn or ChartSeriesType.RangeBar or ChartSeriesType.RangeArea or ChartSeriesType.Dumbbell;

        // Each shape has a start of its own.
        internal bool IsFloating => IsRange || IsPrice || chart_type is ChartSeriesType.Waterfall or ChartSeriesType.BoxPlot;

        internal bool CanStack => chart_type is ChartSeriesType.Column or ChartSeriesType.Bar || IsArea;

        internal bool IsArea => chart_type is ChartSeriesType.Area or ChartSeriesType.SplineArea;

        internal bool IsRadar => chart_type is ChartSeriesType.Radar or ChartSeriesType.RadarArea;

        internal bool IsPolar => chart_type is ChartSeriesType.PolarLine or ChartSeriesType.PolarArea or ChartSeriesType.PolarPoint;

        // Round a centre, whose value axis goes outwards.
        internal bool IsRound => IsRadar || IsPolar;

        internal bool IsScatter => chart_type is ChartSeriesType.Scatter or ChartSeriesType.Bubble;
    }

    /// <summary>The series of a chart.</summary>
    public sealed class ChartSeriesCollection : Collection<ChartSeries>
    {
        private readonly Action changed;
        private readonly Action binding_changed;

        internal ChartSeriesCollection (Action changed, Action bindingChanged)
        {
            this.changed = changed;
            binding_changed = bindingChanged;
        }

        /// <summary>Adds a series with a name and type.</summary>
        public ChartSeries Add (string? name, ChartSeriesType chartType = ChartSeriesType.Column)
        {
            var series = new ChartSeries (name, chartType);
            Add (series);
            return series;
        }

        /// <inheritdoc/>
        protected override void InsertItem (int index, ChartSeries item)
        {
            ArgumentNullException.ThrowIfNull (item);

            if (Contains (item))
                throw new ArgumentException ("The series is already in this chart.", nameof (item));

            base.InsertItem (index, item);
            Attach (item);
        }

        /// <inheritdoc/>
        protected override void SetItem (int index, ChartSeries item)
        {
            ArgumentNullException.ThrowIfNull (item);

            var existing = IndexOf (item);

            if (existing >= 0 && existing != index)
                throw new ArgumentException ("The series is already in this chart.", nameof (item));

            Detach (this[index]);
            base.SetItem (index, item);
            Attach (item);
        }

        /// <inheritdoc/>
        protected override void RemoveItem (int index)
        {
            Detach (this[index]);
            base.RemoveItem (index);
            binding_changed ();
            changed ();
        }

        /// <inheritdoc/>
        protected override void ClearItems ()
        {
            foreach (var series in this)
                Detach (series);

            base.ClearItems ();
            binding_changed ();
            changed ();
        }

        private void Attach (ChartSeries series)
        {
            series.Changed += changed;
            series.BindingChanged += binding_changed;
            binding_changed ();
            changed ();
        }

        private void Detach (ChartSeries series)
        {
            series.Changed -= changed;
            series.BindingChanged -= binding_changed;
        }
    }
}
