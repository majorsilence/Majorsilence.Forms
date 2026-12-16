using System;
using System.Collections.Generic;
using System.Globalization;

namespace Majorsilence.Forms.Charting.Layout
{
    // Dates as OLE Automation numbers (days), with ticks on the calendar: the first of a month, not every 30.4 days.
    internal sealed class DateScale : AxisScale
    {
        private enum Unit { Second, Minute, Hour, Day, Month, Year }

        // Each interval and roughly how many days it is.
        private static readonly (Unit Unit, int Count, double Days)[] intervals = [
            (Unit.Second, 1, 1 / 86400.0), (Unit.Second, 5, 5 / 86400.0), (Unit.Second, 15, 15 / 86400.0), (Unit.Second, 30, 30 / 86400.0),
            (Unit.Minute, 1, 1 / 1440.0), (Unit.Minute, 5, 5 / 1440.0), (Unit.Minute, 15, 15 / 1440.0), (Unit.Minute, 30, 30 / 1440.0),
            (Unit.Hour, 1, 1 / 24.0), (Unit.Hour, 3, 3 / 24.0), (Unit.Hour, 6, 6 / 24.0), (Unit.Hour, 12, 12 / 24.0),
            (Unit.Day, 1, 1), (Unit.Day, 2, 2), (Unit.Day, 7, 7), (Unit.Day, 14, 14),
            (Unit.Month, 1, 30.4), (Unit.Month, 3, 91.3), (Unit.Month, 6, 182.6), (Unit.Year, 1, 365.25),
        ];

        // What DateTime.FromOADate accepts, less a margin so that stepping past the end cannot overflow.
        public const double Earliest = -657000;
        public const double Latest = 2957000;

        private readonly Unit unit;

        private DateScale (double minimum, double maximum, IReadOnlyList<double> ticks, Unit unit) : base (minimum, maximum, ticks) => this.unit = unit;

        public static DateScale Create (double dataMinimum, double dataMaximum, int targetTicks, double? fixedMinimum = null, double? fixedMaximum = null)
        {
            var minimum = Math.Clamp (fixedMinimum ?? dataMinimum, Earliest, Latest);
            var maximum = Math.Clamp (fixedMaximum ?? dataMaximum, Earliest, Latest);

            if (!(maximum > minimum)) {
                minimum -= 0.5;
                maximum = minimum + 1;
            }

            var rough = (maximum - minimum) / Math.Max (1, targetTicks);
            var (unit, count, _) = Array.Find (intervals, i => i.Days >= rough * 0.999);

            if (count == 0) {
                unit = Unit.Year;
                count = (int) Math.Max (1, LinearScale.NiceStep (rough / 365.25));
            }

            var ticks = new List<double> ();
            var end = maximum + 1e-9;

            for (var tick = Floor (DateTime.FromOADate (minimum), unit, count); ticks.Count < 1000 && tick.ToOADate () <= end; tick = Next (tick, unit, count)) {
                if (tick.ToOADate () >= minimum - 1e-9)
                    ticks.Add (tick.ToOADate ());

                // A step of centuries can go past the last date there is.
                if (unit == Unit.Year && tick.Year + count > DateTime.MaxValue.Year)
                    break;
            }

            return new DateScale (minimum, maximum, ticks, unit);
        }

        private static DateTime Floor (DateTime date, Unit unit, int count) => unit switch {
            Unit.Year => new DateTime (Math.Max (1, date.Year - date.Year % count), 1, 1),
            Unit.Month => new DateTime (date.Year, (date.Month - 1) / count * count + 1, 1),
            // Counted from a Monday, so weekly ticks are on Mondays and do not restart at each month.
            Unit.Day => date.Date.AddDays (-(int) ((date.Date - new DateTime (1, 1, 1)).TotalDays % count)),
            Unit.Hour => date.Date.AddHours (date.Hour / count * count),
            Unit.Minute => date.Date.AddHours (date.Hour).AddMinutes (date.Minute / count * count),
            _ => date.Date.AddHours (date.Hour).AddMinutes (date.Minute).AddSeconds (date.Second / count * count),
        };

        private static DateTime Next (DateTime date, Unit unit, int count) => unit switch {
            Unit.Year => date.AddYears (count - (date.Year == 1 && count > 1 ? 1 : 0)),
            Unit.Month => date.AddMonths (count),
            Unit.Day => date.AddDays (count),
            Unit.Hour => date.AddHours (count),
            Unit.Minute => date.AddMinutes (count),
            _ => date.AddSeconds (count),
        };

        public override string Format (double tick, string? format, bool percent)
            => DateTime.FromOADate (tick).ToString (format ?? unit switch {
                Unit.Year => "yyyy",
                Unit.Month => "MMM yyyy",
                Unit.Day => "d MMM",
                Unit.Second => "T",
                _ => "t",
            }, CultureInfo.CurrentCulture);
    }
}
