using System;
using System.Drawing;

namespace Majorsilence.Forms.Charting
{
    /// <summary>A note on the chart, with a line to what it is about: a data point, or a place on the axes.</summary>
    public sealed class ChartAnnotation : ChartElement
    {
        private string text;
        private ChartPoint? point;
        private double x;
        private double y;
        private bool use_secondary_axis;
        private ChartValueAxis? value_axis;
        private Color color;
        private Size offset;

        /// <summary>Initializes a note about a data point, which it follows. This works on every type of chart.</summary>
        public ChartAnnotation (ChartPoint point, string text)
        {
            ArgumentNullException.ThrowIfNull (point);
            this.point = point;
            this.text = text ?? string.Empty;
        }

        /// <summary>Initializes a note about a place on the axes. A chart without axes, such as a pie, does not show it.</summary>
        /// <param name="x">The place along the category axis, as for <see cref="ChartReferenceLine.Value"/>: 0.5 is the middle of the first category.</param>
        /// <param name="y">The place on the value axis.</param>
        /// <param name="text">What it says.</param>
        public ChartAnnotation (double x, double y, string text)
        {
            this.x = ChartReference.Check (x);
            this.y = ChartReference.Check (y);
            this.text = text ?? string.Empty;
        }

        /// <summary>Gets or sets what it says. It can have several lines.</summary>
        public string Text { get => text; set => Set (ref text, value ?? string.Empty); }

        /// <summary>Gets or sets the data point it is about, or null to use <see cref="X"/> and <see cref="Y"/>.</summary>
        /// <remarks>It is not shown while the point is not, because its series is hidden or it is out of view. When a bound chart reads its source
        /// again, it moves to the new point of the same item.</remarks>
        public ChartPoint? Point { get => point; set => Set (ref point, value); }

        /// <summary>Gets or sets the place along the category axis. The axis is made long enough to show it, unless it has categories or fixed limits.</summary>
        public double X { get => x; set => Set (ref x, ChartReference.Check (value)); }

        /// <summary>Gets or sets the place on the value axis, which is made long enough to show it unless its limits are fixed.</summary>
        public double Y { get => y; set => Set (ref y, ChartReference.Check (value)); }

        /// <summary>Gets or sets whether <see cref="Y"/> is on <see cref="Chart.SecondaryValueAxis"/>.</summary>
        public bool UseSecondaryAxis { get => use_secondary_axis; set => Set (ref use_secondary_axis, value); }

        /// <summary>Gets or sets which axis of the chart <see cref="Y"/> is on, such as one from <see cref="Chart.MoreValueAxes"/>. Null, the default, leaves it to <see cref="UseSecondaryAxis"/>.</summary>
        /// <remarks>As on any axis, the note is shown while a series is on it.</remarks>
        public ChartValueAxis? ValueAxis { get => value_axis; set => Set (ref value_axis, value); }

        /// <summary>Gets or sets the colour of the border and the line. <see cref="Color.Empty"/> uses the theme's <c>Chart::annotation</c>, or a shade of the text.</summary>
        public Color Color { get => color; set => Set (ref color, value); }

        /// <summary>Gets or sets how far the middle of the text is from what it is about. <see cref="Size.Empty"/>, the default, puts it where it
        /// covers the least.</summary>
        public Size Offset { get => offset; set => Set (ref offset, value); }
    }

    /// <summary>The notes on a chart.</summary>
    public sealed class ChartAnnotationCollection : ChartElementCollection<ChartAnnotation>
    {
        internal ChartAnnotationCollection (Action changed) : base (changed)
        {
        }

        /// <summary>Adds a note about a data point.</summary>
        public ChartAnnotation Add (ChartPoint point, string text) => Added (new ChartAnnotation (point, text));

        /// <summary>Adds a note about a place on the axes.</summary>
        public ChartAnnotation Add (double x, double y, string text) => Added (new ChartAnnotation (x, y, text));

        /// <summary>Adds a note about a date and value, on a date axis.</summary>
        public ChartAnnotation Add (DateTime x, double y, string text) => Add (x.ToOADate (), y, text);

        private ChartAnnotation Added (ChartAnnotation annotation)
        {
            Add (annotation);
            return annotation;
        }
    }
}
