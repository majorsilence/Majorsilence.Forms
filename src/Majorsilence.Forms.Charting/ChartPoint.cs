using System;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Globalization;

namespace Majorsilence.Forms.Charting
{
    /// <summary>One value in a series.</summary>
    public sealed class ChartPoint : ChartElement
    {
        private string category = string.Empty;
        private double? value;
        private Color color;
        private double? x;
        private double? size;
        private bool x_is_date;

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

        /// <summary>Initializes a point with an X value, for a scatter or bubble series or a number axis.</summary>
        public ChartPoint (double x, double? value, double? size = null)
        {
            this.x = x;
            this.value = value;
            this.size = size;
        }

        /// <summary>Initializes a point with a date, for a date axis.</summary>
        public ChartPoint (DateTime x, double? value, double? size = null) : this (x.ToOADate (), value, size) => x_is_date = true;

        /// <summary>Gets or sets the position along a number axis.</summary>
        public double? X {
            get => x;
            set {
                x_is_date = false;
                Set (ref x, value);
            }
        }

        /// <summary>Gets or sets the position along a date axis. It is <see cref="X"/> as a date, and null when that is not one.</summary>
        public DateTime? XDate {
            get => x_is_date && x is { } date ? DateTime.FromOADate (date) : null;
            set {
                x_is_date = value is not null;
                Set (ref x, value?.ToOADate ());
            }
        }

        /// <summary>Gets or sets the size of a bubble. A bubble without one greater than zero is left out.</summary>
        public double? Size {
            get => size;
            set => Set (ref size, value);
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

        internal bool XIsDate => x_is_date;

        internal double? UsableX => x is { } v && Math.Abs (v) <= Largest ? v : null;

        internal double? UsableSize => size is { } v && v > 0 && v <= Largest ? v : null;

        // What the point is called: its category, or its X value where it has none.
        internal string NameOf (string? format)
            => category.Length > 0 || x is not { } v ? category
                : x_is_date ? DateText (DateTime.FromOADate (v), format)
                : v.ToString (format ?? "#,0.####", CultureInfo.CurrentCulture);

        internal static string DateText (DateTime date, string? format)
            => date.ToString (format ?? (date.TimeOfDay.Ticks == 0 ? "d" : "g"), CultureInfo.CurrentCulture);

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

        /// <summary>Adds a point with an X value and, for a bubble, a size.</summary>
        public ChartPoint Add (double x, double? value, double? size = null)
        {
            var point = new ChartPoint (x, value, size);
            Add (point);
            return point;
        }

        /// <summary>Adds a point with a date and, for a bubble, a size.</summary>
        public ChartPoint Add (DateTime x, double? value, double? size = null)
        {
            var point = new ChartPoint (x, value, size);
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
