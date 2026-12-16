using System;
using System.Collections.ObjectModel;
using System.Drawing;

namespace Majorsilence.Forms.Charting
{
    /// <summary>Something that marks a value on an axis: a <see cref="ChartReferenceLine"/> or a <see cref="ChartReferenceBand"/>.</summary>
    public abstract class ChartReference : ChartElement
    {
        private string text = string.Empty;
        private Color color;

        private protected ChartReference ()
        {
        }

        /// <summary>Gets or sets what is written beside it. A label that would cover another one is left out, but screen readers still have it.</summary>
        public string Text { get => text; set => Set (ref text, value ?? string.Empty); }

        /// <summary>Gets or sets the colour. <see cref="Color.Empty"/> uses the theme's <c>Chart::reference</c>, or a shade of the text.</summary>
        public Color Color { get => color; set => Set (ref color, value); }

        private protected static double Check (double value)
            => Math.Abs (value) <= 1e300 ? value : throw new ArgumentOutOfRangeException (nameof (value), value, "A reference must be at a number.");
    }

    /// <summary>A line across the plot at one value, such as a target. The axis is made long enough to show it, unless its limits are fixed.</summary>
    public sealed class ChartReferenceLine : ChartReference
    {
        private double value;
        private float line_width = 1.5f;
        private bool dashed = true;

        /// <summary>Initializes a line at a value.</summary>
        /// <param name="value">Where it is, in the terms of <see cref="ChartAxis.Zoom"/>.</param>
        /// <param name="text">What is written beside it.</param>
        public ChartReferenceLine (double value, string? text = null)
        {
            this.value = Check (value);
            Text = text ?? string.Empty;
        }

        /// <summary>Gets or sets where it is. On a category axis 0 is before the first category, 0.5 its middle and 1 after it; for a date use
        /// <see cref="DateTime.ToOADate"/>; for a percentage 1 is 100%.</summary>
        public double Value { get => value; set => Set (ref this.value, Check (value)); }

        /// <summary>Gets or sets how thick it is.</summary>
        public float LineWidth {
            get => line_width;
            set {
                if (!(value > 0) || float.IsInfinity (value))
                    throw new ArgumentOutOfRangeException (nameof (value), value, "The line width must be greater than zero.");

                Set (ref line_width, value);
            }
        }

        /// <summary>Gets or sets whether it is dashed, which tells it apart from a line of data.</summary>
        public bool Dashed { get => dashed; set => Set (ref dashed, value); }
    }

    /// <summary>A tinted band across the plot between two values, such as a normal range. It is behind the data, and does not make the axis longer.</summary>
    public sealed class ChartReferenceBand : ChartReference
    {
        private double from;
        private double to;

        /// <summary>Initializes a band between two values.</summary>
        /// <param name="from">Where it starts, in the terms of <see cref="ChartAxis.Zoom"/>.</param>
        /// <param name="to">Where it ends.</param>
        /// <param name="text">What is written in it.</param>
        public ChartReferenceBand (double from, double to, string? text = null)
        {
            this.from = Check (from);
            this.to = Check (to);
            Text = text ?? string.Empty;
        }

        /// <summary>Gets or sets where it starts, as for <see cref="ChartReferenceLine.Value"/>.</summary>
        public double From { get => from; set => Set (ref from, Check (value)); }

        /// <summary>Gets or sets where it ends.</summary>
        public double To { get => to; set => Set (ref to, Check (value)); }
    }

    /// <summary>The reference lines and bands of an axis.</summary>
    public sealed class ChartReferenceCollection : Collection<ChartReference>
    {
        private readonly Action changed;

        internal ChartReferenceCollection (Action changed) => this.changed = changed;

        /// <summary>Adds a line at a value.</summary>
        public ChartReferenceLine AddLine (double value, string? text = null)
        {
            var line = new ChartReferenceLine (value, text);
            Add (line);
            return line;
        }

        /// <summary>Adds a line at a date, on a date axis.</summary>
        public ChartReferenceLine AddLine (DateTime value, string? text = null) => AddLine (value.ToOADate (), text);

        /// <summary>Adds a band between two values.</summary>
        public ChartReferenceBand AddBand (double from, double to, string? text = null)
        {
            var band = new ChartReferenceBand (from, to, text);
            Add (band);
            return band;
        }

        /// <summary>Adds a band between two dates, on a date axis.</summary>
        public ChartReferenceBand AddBand (DateTime from, DateTime to, string? text = null) => AddBand (from.ToOADate (), to.ToOADate (), text);

        /// <inheritdoc/>
        protected override void InsertItem (int index, ChartReference item)
        {
            ArgumentNullException.ThrowIfNull (item);
            base.InsertItem (index, item);
            item.Changed += changed;
            changed ();
        }

        /// <inheritdoc/>
        protected override void SetItem (int index, ChartReference item)
        {
            ArgumentNullException.ThrowIfNull (item);
            this[index].Changed -= changed;
            base.SetItem (index, item);
            item.Changed += changed;
            changed ();
        }

        /// <inheritdoc/>
        protected override void RemoveItem (int index)
        {
            this[index].Changed -= changed;
            base.RemoveItem (index);
            changed ();
        }

        /// <inheritdoc/>
        protected override void ClearItems ()
        {
            foreach (var reference in this)
                reference.Changed -= changed;

            base.ClearItems ();
            changed ();
        }
    }
}
