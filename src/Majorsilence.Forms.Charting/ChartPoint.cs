using System;
using System.Collections.ObjectModel;
using System.Drawing;

namespace Majorsilence.Forms.Charting
{
    /// <summary>One value in a series.</summary>
    public sealed class ChartPoint : ChartElement
    {
        private string category = string.Empty;
        private double? value;
        private Color color;

        /// <summary>Initializes an empty point.</summary>
        public ChartPoint ()
        {
        }

        /// <summary>Initializes a point with a category and value.</summary>
        public ChartPoint (string? category, double? value)
        {
            this.category = category ?? string.Empty;
            this.value = value;
        }

        /// <summary>Gets or sets the category. Points of different series with the same category line up.</summary>
        public string Category {
            get => category;
            set => Set (ref category, value ?? string.Empty);
        }

        /// <summary>Gets or sets the value. Null, NaN and infinity are missing values: a line breaks there and a column is left out.</summary>
        public double? Value {
            get => value;
            set => Set (ref this.value, value);
        }

        /// <summary>Gets or sets the colour. <see cref="Color.Empty"/> uses the series or palette colour.</summary>
        public Color Color {
            get => color;
            set => Set (ref color, value);
        }

        /// <summary>Gets or sets application data. For a bound series it is the data item, which is what a drill-down needs.</summary>
        public object? Tag { get; set; }

        // Beyond this a difference of two values could overflow to infinity and take the axis with it.
        private const double Largest = 1e300;

        internal double? UsableValue => value is { } v && !double.IsNaN (v) && Math.Abs (v) <= Largest ? v : null;
    }

    /// <summary>The points of a series.</summary>
    public sealed class ChartPointCollection : Collection<ChartPoint>
    {
        private readonly Action changed;
        private bool suspended;

        internal ChartPointCollection (Action changed) => this.changed = changed;

        /// <summary>Adds a point with a category and value.</summary>
        public ChartPoint Add (string? category, double? value)
        {
            var point = new ChartPoint (category, value);
            Add (point);
            return point;
        }

        // Replaces the contents with one notification, so binding a long list does not notify once per row.
        internal void ReplaceWith (System.Collections.Generic.IEnumerable<ChartPoint> points)
        {
            suspended = true;

            try {
                Clear ();

                foreach (var point in points)
                    Add (point);
            } finally {
                suspended = false;
            }

            changed ();
        }

        /// <inheritdoc/>
        protected override void InsertItem (int index, ChartPoint item)
        {
            ArgumentNullException.ThrowIfNull (item);
            base.InsertItem (index, item);
            item.Changed += changed;
            Notify ();
        }

        /// <inheritdoc/>
        protected override void SetItem (int index, ChartPoint item)
        {
            ArgumentNullException.ThrowIfNull (item);
            this[index].Changed -= changed;
            base.SetItem (index, item);
            item.Changed += changed;
            Notify ();
        }

        /// <inheritdoc/>
        protected override void RemoveItem (int index)
        {
            this[index].Changed -= changed;
            base.RemoveItem (index);
            Notify ();
        }

        /// <inheritdoc/>
        protected override void ClearItems ()
        {
            foreach (var point in this)
                point.Changed -= changed;

            base.ClearItems ();
            Notify ();
        }

        private void Notify ()
        {
            if (!suspended)
                changed ();
        }
    }
}
