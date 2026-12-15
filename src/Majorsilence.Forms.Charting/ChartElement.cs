using System;
using System.Collections.Generic;

namespace Majorsilence.Forms.Charting
{
    /// <summary>Base class for the parts of a chart. Changing a property repaints the charts that use it.</summary>
    public abstract class ChartElement
    {
        private protected ChartElement ()
        {
        }

        internal event Action? Changed;

        // Raised as well as Changed when the points have to be read from the data source again.
        internal event Action? BindingChanged;

        private protected void RaiseChanged () => Changed?.Invoke ();

        private protected void Set<T> (ref T field, T value, bool rebind = false)
        {
            if (EqualityComparer<T>.Default.Equals (field, value))
                return;

            field = value;

            if (rebind)
                BindingChanged?.Invoke ();

            Changed?.Invoke ();
        }
    }
}
