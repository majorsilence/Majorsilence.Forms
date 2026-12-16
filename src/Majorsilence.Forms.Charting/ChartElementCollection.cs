using System;
using System.Collections.ObjectModel;

namespace Majorsilence.Forms.Charting
{
    /// <summary>A list of parts of a chart, which is redrawn when the list or one of them changes.</summary>
    public abstract class ChartElementCollection<T> : Collection<T> where T : ChartElement
    {
        private readonly Action changed;

        private protected ChartElementCollection (Action changed) => this.changed = changed;

        /// <inheritdoc/>
        protected override void InsertItem (int index, T item)
        {
            ArgumentNullException.ThrowIfNull (item);
            base.InsertItem (index, item);
            item.Changed += changed;
            changed ();
        }

        /// <inheritdoc/>
        protected override void SetItem (int index, T item)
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
            foreach (var item in this)
                item.Changed -= changed;

            base.ClearItems ();
            changed ();
        }
    }
}
