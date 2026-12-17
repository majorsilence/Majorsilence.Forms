using System;
using System.Collections.Generic;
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
        private double? low;
        private double? target;
        private bool is_total;
        private IReadOnlyList<double>? bullet_ranges;
        private double? x_end;
        private ChartBox? box;
        private double? open;
        private double? high;
        private double? error_below;
        private double? error_above;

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

        /// <summary>Gets or sets the other end of a range or dumbbell, whose <see cref="Value"/> is the high end, or the lowest price of a candlestick. A point without one is left out.</summary>
        public double? Low {
            get => low;
            set => Set (ref low, value);
        }

        /// <summary>Gets or sets what the value of a bullet or linear gauge is compared with.</summary>
        public double? Target {
            get => target;
            set => Set (ref target, value);
        }

        /// <summary>Gets or sets whether a waterfall shows its running total here and not a change.</summary>
        /// <remarks>With no <see cref="Value"/> it is the sum so far. With one, the running total becomes that, as for an opening balance.</remarks>
        public bool IsTotal {
            get => is_total;
            set => Set (ref is_total, value);
        }

        /// <summary>Gets or sets where each shaded range behind a bullet ends, such as 50, 75 and 100. The first starts at zero.
        /// Null uses <see cref="ChartSeries.BulletRanges"/>.</summary>
        public IReadOnlyList<double>? BulletRanges {
            get => bullet_ranges;
            set => Set (ref bullet_ranges, value);
        }

        /// <summary>Gets or sets where a bar of a histogram ends, on the same axis as <see cref="X"/>, where it starts.</summary>
        public double? XEnd {
            get => x_end;
            set => Set (ref x_end, value);
        }

        /// <summary>Gets or sets the numbers of a box plot. Setting it makes <see cref="Value"/> the median.</summary>
        public ChartBox? Box {
            get => box;
            set {
                this.value = value?.Median;
                Set (ref box, value);
            }
        }

        /// <summary>Gets or sets the price at the start, for a candlestick or OHLC series. <see cref="Value"/> is the price at the end.</summary>
        public double? Open {
            get => open;
            set => Set (ref open, value);
        }

        /// <summary>Gets or sets the highest price, for a candlestick or OHLC series. <see cref="Low"/> is the lowest.</summary>
        public double? High {
            get => high;
            set => Set (ref high, value);
        }

        /// <summary>Gets or sets how far an error bar goes down from the value. Column, bar, line, area and scatter series show them, unless they are stacked.</summary>
        public double? ErrorBelow {
            get => error_below;
            set => Set (ref error_below, value);
        }

        /// <summary>Gets or sets how far an error bar goes up from the value.</summary>
        public double? ErrorAbove {
            get => error_above;
            set => Set (ref error_above, value);
        }

        /// <summary>Gives the value an error bar that goes as far down as up. Null takes it away.</summary>
        public void SetError (double? distance) => (ErrorBelow, ErrorAbove) = (distance, distance);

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
        {
            if (category.Length > 0 || x is not { } v)
                return category;

            return UsableXEnd is { } end ? $"{Text (v)} – {Text (end)}" : Text (v);

            string Text (double at) => x_is_date ? DateText (DateTime.FromOADate (at), format) : at.ToString (format ?? "#,0.####", CultureInfo.CurrentCulture);
        }

        internal static string DateText (DateTime date, string? format)
            => date.ToString (format ?? (date.TimeOfDay.Ticks == 0 ? "d" : "g"), CultureInfo.CurrentCulture);

        internal double? UsableValue => Usable (value);

        internal double? UsableXEnd => Usable (x_end) is { } end && end > x ? end : null;

        // The four prices, when all of them are there.
        internal (double Open, double High, double Low, double Close)? Prices
            => Usable (open) is { } o && Usable (high) is { } h && Usable (low) is { } l && UsableValue is { } c ? (o, h, l, c) : null;

        // What an error bar adds. Less than nothing is nothing.
        internal (double Below, double Above)? Error => (Distance (error_below), Distance (error_above)) is var (below, above) && (below > 0 || above > 0) ? (below, above) : null;

        private static double Distance (double? error) => Usable (error) is { } e && e > 0 ? e : 0;

        internal double? UsableLow => Usable (low);

        internal double? UsableTarget => Usable (target);

        internal static double? Usable (double? number) => number is { } v && Math.Abs (v) <= Largest ? v : null;
    }

    /// <summary>The points of a series.</summary>
    public sealed class ChartPointCollection : Collection<ChartPoint>
    {
        private readonly Action changed;
        private bool suspended;
        private int? limit;

        internal ChartPointCollection (Action changed) => this.changed = changed;

        /// <summary>Adds a point with a category and value.</summary>
        public ChartPoint Add (string? category, double? value)
        {
            var point = new ChartPoint (category, value);
            Add (point);
            return point;
        }

        /// <summary>Adds a point with a category and both ends of a range.</summary>
        public ChartPoint Add (string? category, double? low, double? high)
        {
            var point = new ChartPoint (category, high) { Low = low };
            Add (point);
            return point;
        }

        /// <summary>Counts values into bins of equal width and adds a point for each, for a histogram.</summary>
        /// <param name="values">What to count. Those that are not numbers are left out.</param>
        /// <param name="about">How many bins to have, near enough: their edges are round numbers. Null chooses, from how spread out the values are.</param>
        /// <remarks>Two histograms can get bins of different widths, whose heights then do not compare. Use <see cref="AddBinsOfWidth"/> for those.</remarks>
        public void AddBins (IEnumerable<double> values, int? about = null)
        {
            ArgumentNullException.ThrowIfNull (values);

            AddCounted (ChartBins.Count (values, about));
        }

        /// <summary>Counts values into bins of a width of your own and adds a point for each, for a histogram.</summary>
        /// <param name="values">What to count. Those that are not numbers are left out.</param>
        /// <param name="width">The width of each bin. The edges are multiples of it, so the bins of two series with the same width line up.</param>
        public void AddBinsOfWidth (IEnumerable<double> values, double width)
        {
            ArgumentNullException.ThrowIfNull (values);
            AddCounted (ChartBins.CountOfWidth (values, width));
        }

        private void AddCounted (List<(double From, double To, int Count)> bins)
        {
            foreach (var (from, to, count) in bins)
                Add (new ChartPoint (from, count) { XEnd = to });
        }

        /// <summary>Works out a box from values, as <see cref="ChartBox.FromValues"/> does, and adds it to a box plot.</summary>
        public ChartPoint AddBox (string? category, IEnumerable<double> values)
        {
            var point = new ChartPoint (category, null) { Box = ChartBox.FromValues (values) };
            Add (point);
            return point;
        }

        /// <summary>Adds the prices of a period to a candlestick or OHLC series.</summary>
        public ChartPoint AddPrices (string? category, double? open, double? high, double? low, double? close)
        {
            var point = new ChartPoint (category, close) { Open = open, High = high, Low = low };
            Add (point);
            return point;
        }

        /// <summary>Adds the prices of a date to a candlestick or OHLC series.</summary>
        /// <remarks>The dates are side by side, without gaps for days that have no prices, unless <see cref="ChartCategoryAxis.Kind"/> is set to a date axis.</remarks>
        public ChartPoint AddPrices (DateTime date, double? open, double? high, double? low, double? close)
        {
            var point = new ChartPoint (date, close) { Open = open, High = high, Low = low };
            Add (point);
            return point;
        }

        /// <summary>Adds the running total to a waterfall.</summary>
        /// <param name="category">What it is called.</param>
        /// <param name="value">What the running total becomes, such as an opening balance. Null is the sum so far.</param>
        public ChartPoint AddTotal (string? category, double? value = null)
        {
            var point = new ChartPoint (category, value) { IsTotal = true };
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

        /// <summary>Gets or sets how many points are kept, for data that keeps coming. Adding one more takes out the first. Null, the default, keeps all.</summary>
        public int? Limit {
            get => limit;
            set {
                if (value < 1)
                    throw new ArgumentOutOfRangeException (nameof (value), value, "The limit must be at least 1.");

                limit = value;

                if (Trim ())
                    Notify ();
            }
        }

        /// <summary>Adds several points with one change to the chart, where adding each would make one for every point.</summary>
        public void AddRange (IEnumerable<ChartPoint> points)
        {
            ArgumentNullException.ThrowIfNull (points);
            Together (() => {
                foreach (var point in points)
                    Add (point);
            });
        }

        internal void InsertRange (int index, List<ChartPoint> points) => Together (() => {
            for (var i = 0; i < points.Count; i++)
                Insert (index + i, points[i]);
        });

        internal void RemoveRange (int index, int count) => Together (() => {
            for (var i = 0; i < count; i++)
                RemoveAt (index);
        });

        // Binding a long list does not notify once per row.
        internal void ReplaceWith (IEnumerable<ChartPoint> points) => Together (() => {
            Clear ();

            foreach (var point in points)
                Add (point);
        });

        // Also when it fails halfway, as what was added before that is there.
        private void Together (Action change)
        {
            suspended = true;

            try {
                change ();
            } finally {
                suspended = false;
                Trim ();
                changed ();
            }
        }

        private bool Trim ()
        {
            if (Count - limit is not { } over || over <= 0)
                return false;

            for (var i = 0; i < over; i++)
                this[i].Changed -= changed;

            ((List<ChartPoint>) Items).RemoveRange (0, over);
            return true;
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
            if (suspended)
                return;

            Trim ();
            changed ();
        }
    }
}
