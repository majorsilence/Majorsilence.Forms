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
        private readonly List<object> watched = [];

        public ChartDataBinder (Action sourceChanged) => source_changed = sourceChanged;

        public void Bind (Chart chart)
        {
            Unwatch ();

            foreach (var series in chart.Series) {
                if (string.IsNullOrEmpty (series.ValueMember) || ListBindingHelper.GetList (series.DataSource ?? chart.DataSource) is not { } list)
                    continue;

                if (list is not IEnumerable items)
                    throw new InvalidOperationException ("The chart's data source is not a list.");

                Watch (list);
                series.Points.ReplaceWith (Read (items, series, chart.CategoryAxis.LabelFormat));
            }
        }

        public void Dispose () => Unwatch ();

        private static List<ChartPoint> Read (IEnumerable items, ChartSeries series, string? categoryFormat)
        {
            // A typed list (a DataView or BindingSource) describes its columns itself, even with no rows.
            var properties = (items as ITypedList)?.GetItemProperties (null);
            var typed = properties is { Count: > 0 };
            Type? item_type = null;
            PropertyDescriptor? category = null, value = null, size = null, low = null, target = null, total = null, open = null, high = null, error = null;
            var points = new List<ChartPoint> ();

            foreach (var item in items) {
                if (item is null)
                    continue;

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
                var point = new ChartPoint (Category (name, categoryFormat), Number (value.GetValue (item), series.ValueMember!)) { Tag = item };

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

                points.Add (point);
            }

            return points;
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

        private void OnListChanged (object? sender, ListChangedEventArgs e) => source_changed ();

        private void OnCollectionChanged (object? sender, NotifyCollectionChangedEventArgs e) => source_changed ();
    }
}
