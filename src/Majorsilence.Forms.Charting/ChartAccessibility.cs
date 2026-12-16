using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;

namespace Majorsilence.Forms.Charting
{
    // What a screen reader sees: the chart, its series, and their points. The slices of a pie, and the like, are directly under the chart. After
    // the series are the named reference lines and bands, the trends, the annotations, and then the switches of the legend, if it has them.
    internal sealed class ChartAccessibleObject : Control.ControlAccessibleObject
    {
        private readonly Chart chart;
        private ChartLayout? built_for;
        private List<AccessibleObject> children = [];

        public ChartAccessibleObject (Chart chart) : base (chart) => this.chart = chart;

        public override AccessibleRole Role => chart.AccessibleRole == AccessibleRole.Default ? AccessibleRole.Chart : chart.AccessibleRole;

        public override string? Value => chart.FocusedMark is { } mark ? Chart.Describe (mark) : chart.CurrentLayout ().Message;

        public override int GetChildCount () => Children ().Count;

        public override AccessibleObject? GetChild (int index) => index >= 0 && index < Children ().Count ? children[index] : null;

        public override AccessibleObject? GetFocused ()
            => chart.Focused && chart.FocusedMark is { } mark
                ? Children ().SelectMany (c => c is ChartSeriesAccessibleObject s ? s.Points : new[] { c }).OfType<ChartPointAccessibleObject> ().FirstOrDefault (p => ReferenceEquals (p.Mark, mark))
                : null;

        private List<AccessibleObject> Children ()
        {
            var layout = chart.CurrentLayout ();

            if (ReferenceEquals (layout, built_for))
                return children;

            built_for = layout;
            children = layout.NoAxes
                ? layout.Marks.Select (m => (AccessibleObject) new ChartPointAccessibleObject (chart, this, m)).ToList ()
                : layout.Marks.GroupBy (m => m.Series).Select (g => (AccessibleObject) new ChartSeriesAccessibleObject (chart, this, g.Key, g)).ToList ();
            children.AddRange (layout.References.Where (r => r.Reference.Text.Length > 0).Select (r => new ChartReferenceAccessibleObject (chart, this, r)));
            children.AddRange (layout.Trends.Select (t => new ChartTrendAccessibleObject (chart, this, t)));
            children.AddRange (layout.Annotations.Select (a => new ChartAnnotationAccessibleObject (chart, this, a)));
            children.AddRange (layout.Toggles.Select (s => new ChartLegendAccessibleObject (chart, this, s)));

            return children;
        }
    }

    internal sealed class ChartSeriesAccessibleObject : AccessibleObject
    {
        private readonly Chart chart;
        private readonly ChartSeries series;

        public ChartSeriesAccessibleObject (Chart chart, AccessibleObject parent, ChartSeries series, IEnumerable<ChartMark> marks)
        {
            this.chart = chart;
            this.series = series;
            Parent = parent;
            Points = marks.Select (m => new ChartPointAccessibleObject (chart, this, m)).ToArray ();
        }

        public ChartPointAccessibleObject[] Points { get; }

        public override AccessibleObject Parent { get; }

        // An unnamed group is skipped by screen readers, so a series without a name is told apart by its number.
        public override string? Name {
            get => series.Name.Length > 0 ? series.Name : (chart.Series.IndexOf (series) + 1).ToString (System.Globalization.CultureInfo.CurrentCulture);
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.Grouping;

        public override Rectangle Bounds => Points.Select (p => p.Bounds).Aggregate (Rectangle.Union);

        public override int GetChildCount () => Points.Length;

        public override AccessibleObject? GetChild (int index) => index >= 0 && index < Points.Length ? Points[index] : null;
    }

    internal sealed class ChartPointAccessibleObject : AccessibleObject
    {
        private readonly Chart chart;

        public ChartPointAccessibleObject (Chart chart, AccessibleObject parent, ChartMark mark)
        {
            this.chart = chart;
            Parent = parent;
            Mark = mark;
        }

        public ChartMark Mark { get; }

        public override AccessibleObject Parent { get; }

        public override string? Name { get => Chart.Describe (Mark); set { } }

        public override string? Value { get => ChartLayout.FormatValue (Mark); set { } }

        public override AccessibleRole Role => AccessibleRole.Graphic;

        public override AccessibleStates State
            => AccessibleStates.Focusable
                | (chart.Focused && ReferenceEquals (chart.FocusedMark, Mark) ? AccessibleStates.Focused : AccessibleStates.None)
                | (chart.SelectionMode != ChartSelectionMode.None ? AccessibleStates.Selectable : AccessibleStates.None)
                | (chart.IsSelected (Mark.Point) ? AccessibleStates.Selected : AccessibleStates.None)
                | (chart.CurrentLayout () is { IsZoomed: true } layout && !layout.Clip.IntersectsWith (Mark.Bounds) ? AccessibleStates.Offscreen : AccessibleStates.None);

        public override Rectangle Bounds => chart.RectangleToScreen (Rectangle.Round (Mark.Bounds));

        public override void DoDefaultAction () => chart.ActivatePoint (Mark);
    }

    internal sealed class ChartReferenceAccessibleObject : AccessibleObject
    {
        private readonly Chart chart;
        private readonly ReferenceShape shape;

        public ChartReferenceAccessibleObject (Chart chart, AccessibleObject parent, ReferenceShape shape)
        {
            this.chart = chart;
            this.shape = shape;
            Parent = parent;
        }

        public override AccessibleObject Parent { get; }

        // What it is called and where, which its place in the picture says to everyone else.
        public override string? Name {
            get => $"{shape.Reference.Text}: " + (shape.Reference is ChartReferenceBand band ? $"{Place (band.From)} – {Place (band.To)}" : Place (((ChartReferenceLine) shape.Reference).Value));
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.StaticText;

        public override Rectangle Bounds => chart.RectangleToScreen (Rectangle.Round (RectangleF.Inflate (shape.Bounds, 1, 1)));

        private string Place (double value) => chart.CurrentLayout ().DescribePlace (shape, value);
    }

    internal sealed class ChartTrendAccessibleObject : AccessibleObject
    {
        private readonly Chart chart;
        private readonly TrendShape shape;

        public ChartTrendAccessibleObject (Chart chart, AccessibleObject parent, TrendShape shape)
        {
            this.chart = chart;
            this.shape = shape;
            Parent = parent;
        }

        public override AccessibleObject Parent { get; }

        // Where it starts and ends says which way it goes, and how far.
        public override string? Name {
            get {
                var name = shape.Series.Trend is { Name.Length: > 0 } trend ? trend.Name : $"{shape.Series.Name} trend".TrimStart ();
                return $"{name}: from {ChartLayout.FormatNumber (shape.Series, shape.First)} to {ChartLayout.FormatNumber (shape.Series, shape.Last)}";
            }
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.StaticText;

        public override Rectangle Bounds => chart.RectangleToScreen (Rectangle.Round (new RectangleF (
            shape.Points.Min (p => p.X), shape.Points.Min (p => p.Y), shape.Points.Max (p => p.X) - shape.Points.Min (p => p.X), shape.Points.Max (p => p.Y) - shape.Points.Min (p => p.Y))));
    }

    internal sealed class ChartAnnotationAccessibleObject : AccessibleObject
    {
        private readonly Chart chart;
        private readonly AnnotationShape shape;

        public ChartAnnotationAccessibleObject (Chart chart, AccessibleObject parent, AnnotationShape shape)
        {
            this.chart = chart;
            this.shape = shape;
            Parent = parent;
        }

        public override AccessibleObject Parent { get; }

        // What it says and what about, which its line says to everyone else.
        public override string? Name {
            get => $"{string.Join (' ', shape.Annotation.Text.Split (['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))}: "
                + (shape.Mark is { } mark ? Chart.Describe (mark) : chart.CurrentLayout ().DescribePlace (shape.Annotation));
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.StaticText;

        public override Rectangle Bounds => chart.RectangleToScreen (Rectangle.Round (shape.Box));
    }

    internal sealed class ChartLegendAccessibleObject : AccessibleObject
    {
        private readonly Chart chart;
        private readonly ChartSeries series;

        public ChartLegendAccessibleObject (Chart chart, AccessibleObject parent, ChartSeries series)
        {
            this.chart = chart;
            this.series = series;
            Parent = parent;
        }

        public override AccessibleObject Parent { get; }

        public override string? Name { get => series.Name; set { } }

        public override AccessibleRole Role => AccessibleRole.CheckButton;

        public override AccessibleStates State => series.Visible ? AccessibleStates.Checked : AccessibleStates.None;

        // Empty when the legend had no room for it.
        public override Rectangle Bounds
            => chart.CurrentLayout ().Legend.FirstOrDefault (e => ReferenceEquals (e.Series, series)) is { } entry ? chart.RectangleToScreen (Rectangle.Round (entry.Bounds)) : Rectangle.Empty;

        public override void DoDefaultAction () => chart.Toggle (series);
    }
}
