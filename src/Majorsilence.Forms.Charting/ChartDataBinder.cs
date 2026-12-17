using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Majorsilence.Forms.Charting
{
    // Reads bound series from their lists, and listens to those lists for changes.
    internal sealed class ChartDataBinder : IDisposable
    {
        private readonly Action source_changed;
        private readonly Func<bool> source_is_read;   // whether it is being read now, or never will be again
        private readonly List<object> watched = [];
        private readonly List<(ChartSeries Series, object List, Reader Reader)> bindings = [];

        public ChartDataBinder (Action sourceChanged, Func<bool> sourceIsRead)
        {
            source_changed = sourceChanged;
            source_is_read = sourceIsRead;
        }

        public void Bind (Chart chart)
        {
            Unwatch ();
            bindings.Clear ();

            foreach (var series in chart.Series) {
                if (string.IsNullOrEmpty (series.ValueMember) || ListBindingHelper.GetList (series.DataSource ?? chart.DataSource) is not { } list)
                    continue;

                if (list is not IEnumerable items)
                    throw new InvalidOperationException ("The chart's data source is not a list.");

                Watch (list);
                var reader = new Reader (items, series, chart.CategoryAxis.LabelFormat);
                series.Points.ReplaceWith (reader.ReadAll (items));
                bindings.Add ((series, list, reader));
            }
        }

        public void Dispose () => Unwatch ();

        // Makes points from the items of one list for one series. It finds the members once, for as long as the items are of one type.
        private sealed class Reader
        {
            private readonly ChartSeries series;
            private readonly string? category_format;
            private readonly PropertyDescriptorCollection? properties;
            private readonly bool typed;
            private Type? item_type;
            private PropertyDescriptor? category, value, size, low, target, total, open, high, error;

            public Reader (IEnumerable items, ChartSeries series, string? categoryFormat)
            {
                this.series = series;
                category_format = categoryFormat;

                // A typed list (a DataView or BindingSource) describes its columns itself, even with no rows.
                properties = (items as ITypedList)?.GetItemProperties (null);
                typed = properties is { Count: > 0 };
            }

            public List<ChartPoint> ReadAll (IEnumerable items)
            {
                var points = new List<ChartPoint> ();

                foreach (var item in items) {
                    if (item is not null)
                        points.Add (Read (item));
                }

                return points;
            }

            public ChartPoint Read (object item)
            {
                if (value is null || (!typed && item.GetType () != item_type)) {
                    item_type = item.GetType ();
                    var members = typed ? properties! : Properties (item);
                    value = Find (members, series.ValueMember!, item_type);
                    category = Optional (members, series.CategoryMember, item_type);
                    size = Optional (members, series.SizeMember, item_type);
                    low = Optional (members, series.LowMember, item_type);
                    target = Optional (members, series.TargetMember, item_type);
                    total = Optional (members, series.TotalMember, item_type);
                    open = Optional (members, series.OpenMember, item_type);
                    high = Optional (members, series.HighMember, item_type);
                    error = Optional (members, series.ErrorMember, item_type);
                }

                var name = category?.GetValue (item);
                var point = new ChartPoint (Category (name, category_format), Number (value.GetValue (item), series.ValueMember!)) { Tag = item };

                if (size is not null)
                    point.Size = Number (size.GetValue (item), series.SizeMember!);

                if (low is not null)
                    point.Low = Number (low.GetValue (item), series.LowMember!);

                if (target is not null)
                    point.Target = Number (target.GetValue (item), series.TargetMember!);

                if (total is not null)
                    point.IsTotal = Flag (total.GetValue (item), series.TotalMember!);

                if (open is not null)
                    point.Open = Number (open.GetValue (item), series.OpenMember!);

                if (high is not null)
                    point.High = Number (high.GetValue (item), series.HighMember!);

                if (error is not null)
                    point.SetError (Number (error.GetValue (item), series.ErrorMember!));

                // A number or date can also be placed on an axis of them.
                switch (name) {
                    case DateTime date:
                        point.XDate = date;
                        break;
                    case DateTimeOffset date:
                        point.XDate = date.DateTime;
                        break;
                    case DateOnly date:
                        point.XDate = date.ToDateTime (TimeOnly.MinValue);
                        break;
                    case byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal:
                        point.X = Convert.ToDouble (name, CultureInfo.InvariantCulture);
                        break;
                }

                return point;
            }
        }

        [UnconditionalSuppressMessage ("Trimming", "IL2026", Justification = "As for every bound control, a trimmed application must keep the public properties of the types it binds.")]
        private static PropertyDescriptorCollection Properties (object item) => TypeDescriptor.GetProperties (item);

        private static PropertyDescriptor? Optional (PropertyDescriptorCollection properties, string? member, Type type)
            => string.IsNullOrEmpty (member) ? null : Find (properties, member, type);

        private static PropertyDescriptor Find (PropertyDescriptorCollection properties, string member, Type type)
            => properties.Find (member, ignoreCase: true)
                ?? throw new InvalidOperationException ($"The chart is bound to '{member}', which {type.Name} does not have.");

        private static string Category (object? value, string? format) => value switch {
            null or DBNull => string.Empty,
            IFormattable formattable when format is not null => formattable.ToString (format, CultureInfo.CurrentCulture),
            DateTime { TimeOfDay.Ticks: 0 } date => date.ToString ("d", CultureInfo.CurrentCulture),
            _ => Convert.ToString (value, CultureInfo.CurrentCulture) ?? string.Empty,
        };

        private static double? Number (object? value, string member)
        {
            if (value is null or DBNull)
                return null;

            try {
                return Convert.ToDouble (value, CultureInfo.InvariantCulture);
            } catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException) {
                throw new InvalidOperationException ($"The chart is bound to '{member}', but '{value}' is not a number.", e);
            }
        }

        private static bool Flag (object? value, string member)
        {
            if (value is null or DBNull)
                return false;

            try {
                return Convert.ToBoolean (value, CultureInfo.InvariantCulture);
            } catch (Exception e) when (e is FormatException or InvalidCastException) {
                throw new InvalidOperationException ($"The chart is bound to '{member}', but '{value}' is not true or false.", e);
            }
        }

        private void Watch (object list)
        {
            // Several series usually share one list.
            if (watched.Contains (list))
                return;

            if (list is IBindingList binding)
                binding.ListChanged += OnListChanged;
            else if (list is INotifyCollectionChanged collection)
                collection.CollectionChanged += OnCollectionChanged;
            else
                return;

            watched.Add (list);
        }

        private void Unwatch ()
        {
            foreach (var list in watched) {
                if (list is IBindingList binding)
                    binding.ListChanged -= OnListChanged;
                else if (list is INotifyCollectionChanged collection)
                    collection.CollectionChanged -= OnCollectionChanged;
            }

            watched.Clear ();
        }

        private void OnListChanged (object? sender, ListChangedEventArgs e)
        {
            if (!(e.ListChangedType switch {
                ListChangedType.ItemAdded => Insert (sender, e.NewIndex, 1),
                ListChangedType.ItemDeleted => Remove (sender, e.NewIndex, 1),
                _ => false,
            }))
                source_changed ();
        }

        private void OnCollectionChanged (object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (!(e.Action switch {
                NotifyCollectionChangedAction.Add => Insert (sender, e.NewStartingIndex, e.NewItems!.Count),
                NotifyCollectionChangedAction.Remove => Remove (sender, e.OldStartingIndex, e.OldItems!.Count),
                _ => false,
            }))
                source_changed ();
        }

        // Reads only the new items. Returns false when the points are not one for each of the others, in order, and then everything has to be read again.
        private bool Insert (object? sender, int index, int count)
        {
            if (Bound (sender, index, -count) is not { } list)
                return false;

            var added = new List<(ChartSeries Series, List<ChartPoint> Points)> ();

            foreach (var (series, _, reader) in bindings.FindAll (b => ReferenceEquals (b.List, sender))) {
                var points = new List<ChartPoint> ();

                for (var i = index; i < index + count; i++) {
                    if (list[i] is not { } item)
                        return false;

                    points.Add (reader.Read (item));
                }

                added.Add ((series, points));
            }

            foreach (var (series, points) in added)
                series.Points.InsertRange (index, points);

            return true;
        }

        private bool Remove (object? sender, int index, int count)
        {
            if (Bound (sender, index, count) is null)
                return false;

            foreach (var (series, _, _) in bindings.FindAll (b => ReferenceEquals (b.List, sender)))
                series.Points.RemoveRange (index, count);

            return true;
        }

        // The list, if every series on it has a point for each item, less or more by what changed. A list can have changed again before it says so,
        // so the items beside the change have to be those that are expected.
        private IList? Bound (object? sender, int index, int difference)
        {
            if (sender is not IList list || index < 0 || source_is_read () || !bindings.Exists (b => ReferenceEquals (b.List, sender)))
                return null;

            foreach (var (series, source, _) in bindings) {
                if (!ReferenceEquals (source, sender))
                    continue;

                var points = series.Points;

                if (points.Count != list.Count + difference || index > Math.Min (points.Count, list.Count))
                    return null;

                var (after, after_now) = difference < 0 ? (index, index - difference) : (index + difference, index);

                if ((index > 0 && !Same (points[index - 1], list[index - 1])) || (after < points.Count && !Same (points[after], list[after_now])) || (after < points.Count && !Same (points[^1], list[^1])))
                    return null;
            }

            return list;

            static bool Same (ChartPoint point, object? item) => ReferenceEquals (point.Tag, item) || Equals (point.Tag, item);
        }
    }
}
