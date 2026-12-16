using System;
using System.Globalization;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class AxisScaleTests
    {
        private static double Day (string date) => DateTime.Parse (date, CultureInfo.InvariantCulture).ToOADate ();

        [Fact]
        public void Equal_ratios_are_equal_distances_on_a_log_scale ()
        {
            var scale = LogScale.Create (3, 4000, 8);

            Assert.Equal (1, scale.Minimum, 9);
            Assert.Equal (10000, scale.Maximum, 6);
            Assert.Equal (scale.Fraction (20) - scale.Fraction (2), scale.Fraction (5000) - scale.Fraction (500), 9);
            Assert.Equal (0.25, scale.Fraction (10), 9);
        }

        [Theory]
        [InlineData (1, 10, 8, "1 2 5 10")]
        [InlineData (3, 4000, 4, "1 10 100 1000 10000")]
        [InlineData (1, 1e12, 4, "1 1000 1000000 1000000000 1000000000000")]
        [InlineData (0.002, 0.5, 3, "0.001 0.01 0.1 1")]
        public void Log_ticks (double low, double high, int target, string expected)
            => Assert.Equal (expected.Split (' ').Select (t => double.Parse (t, CultureInfo.InvariantCulture)), LogScale.Create (low, high, target).Ticks, (a, b) => Math.Abs (a / b - 1) < 1e-9);

        [Theory]
        [InlineData (0.0, null)]
        [InlineData (-5.0, -1.0)]
        public void A_log_scale_ignores_a_limit_that_is_not_above_zero (double? minimum, double? maximum)
        {
            var scale = LogScale.Create (3, 400, 5, minimum, maximum);
            Assert.Equal (1, scale.Minimum, 9);
            Assert.Equal (1000, scale.Maximum, 6);
        }

        [Fact]
        public void A_log_scale_with_one_value_still_has_a_range ()
        {
            var scale = LogScale.Create (10, 10, 5);
            Assert.True (scale.Maximum > scale.Minimum);
            Assert.True (double.IsFinite (scale.Fraction (10)));
        }

        // Ticks are on the calendar, whatever the length of the months between them.
        [Theory]
        [InlineData ("2026-01-20", "2026-07-05", 6, "2026-02-01 2026-03-01 2026-04-01 2026-05-01 2026-06-01 2026-07-01")]
        [InlineData ("2023-11-10", "2025-02-01", 5, "2024-01-01 2024-04-01 2024-07-01 2024-10-01 2025-01-01")]
        [InlineData ("2019-06-01", "2025-06-01", 7, "2020-01-01 2021-01-01 2022-01-01 2023-01-01 2024-01-01 2025-01-01")]
        [InlineData ("1905-01-01", "2005-01-01", 5, "1920-01-01 1940-01-01 1960-01-01 1980-01-01 2000-01-01")]
        [InlineData ("2026-06-03", "2026-06-25", 4, "2026-06-08 2026-06-15 2026-06-22")]   // Mondays
        [InlineData ("2026-06-03T05:00", "2026-06-03T23:00", 4, "2026-06-03T06:00 2026-06-03T12:00 2026-06-03T18:00")]
        [InlineData ("2026-06-03T05:01", "2026-06-03T05:29", 6, "2026-06-03T05:05 2026-06-03T05:10 2026-06-03T05:15 2026-06-03T05:20 2026-06-03T05:25")]
        public void Date_ticks (string low, string high, int target, string expected)
        {
            var scale = DateScale.Create (Day (low), Day (high), target);

            Assert.Equal (expected.Split (' ').Select (d => DateTime.Parse (d, CultureInfo.InvariantCulture)),
                scale.Ticks.Select (t => DateTime.FromOADate (t)), (a, b) => Math.Abs ((a - b).TotalMilliseconds) < 5);
            Assert.Equal (Day (low), scale.Minimum, 9);   // the data's own range, not rounded out
            Assert.Equal (Day (high), scale.Maximum, 9);
        }

        [Theory]
        [InlineData (0, 0)]
        [InlineData (DateScale.Earliest, DateScale.Latest)]
        [InlineData (-1e9, 1e9)]
        public void Any_range_of_dates_gives_ticks_inside_it (double low, double high)
        {
            var scale = DateScale.Create (low, high, 5);
            Assert.NotEmpty (scale.Ticks);
            Assert.InRange (scale.Ticks.Count, 1, 20);
            Assert.All (scale.Ticks, t => Assert.InRange (t, scale.Minimum - 1e-6, scale.Maximum + 1e-6));
        }
    }
}
