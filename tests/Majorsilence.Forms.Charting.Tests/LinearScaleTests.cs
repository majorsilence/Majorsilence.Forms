using System;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class LinearScaleTests
    {
        [Theory]
        [InlineData (0, 97, 5)]
        [InlineData (-13, 42, 6)]
        [InlineData (0, 0.0007, 5)]
        [InlineData (1e12, 3e12, 4)]
        [InlineData (-5, -1, 5)]
        [InlineData (-1e300, 1e300, 5)]
        public void The_range_covers_the_data_with_evenly_spaced_ticks (double low, double high, int target)
        {
            var scale = LinearScale.Create (low, high, target);

            Assert.True (scale.Minimum <= low && scale.Maximum >= high);
            Assert.InRange (scale.Ticks.Count, 2, target + 2);
            Assert.All (scale.Ticks.Zip (scale.Ticks.Skip (1)), pair => Assert.Equal (1, (pair.Second - pair.First) / scale.Step, 6));
        }

        [Theory]
        [InlineData (7, 10)]
        [InlineData (1.1, 2)]
        [InlineData (2.3, 2.5)]
        [InlineData (0.03, 0.05)]
        [InlineData (100, 100)]
        public void Steps_are_round_numbers (double rough, double expected)
            => Assert.Equal (expected, LinearScale.NiceStep (rough), 10);

        [Theory]
        [InlineData (0)]
        [InlineData (5)]
        [InlineData (-5)]
        public void One_distinct_value_still_has_a_range (double value)
        {
            var scale = LinearScale.Create (value, value, 5);

            Assert.True (scale.Maximum > scale.Minimum);
            Assert.InRange (value, scale.Minimum, scale.Maximum);
        }

        [Fact]
        public void Fixed_limits_are_used_exactly ()
        {
            var scale = LinearScale.Create (0, 100, 5, fixedMinimum: 3, fixedMaximum: 47);

            Assert.Equal (3, scale.Minimum);
            Assert.Equal (47, scale.Maximum);
            Assert.All (scale.Ticks, t => Assert.InRange (t, 3, 47));
        }

        [Theory]
        [InlineData (50.0, null)]
        [InlineData (null, -50.0)]
        [InlineData (10.0, 10.0)]
        [InlineData (10.0, 5.0)]
        public void A_limit_that_excludes_the_data_still_gives_a_range (double? minimum, double? maximum)
        {
            var scale = LinearScale.Create (0, 20, 5, minimum, maximum);

            Assert.True (scale.Maximum > scale.Minimum);
            Assert.True (double.IsFinite (scale.Fraction (0)));
        }

        [Theory]
        [InlineData (0, 1, 4)]
        [InlineData (0, 10, 4)]
        [InlineData (0, 0.05, 5)]
        [InlineData (990, 1000, 5)]
        public void No_two_tick_labels_read_the_same (double low, double high, int target)
        {
            var scale = LinearScale.Create (low, high, target);
            var labels = scale.Ticks.Select (t => scale.Format (t, null, percent: false)).ToList ();

            Assert.Equal (labels.Count, labels.Distinct ().Count ());
        }

        [Fact]
        public void Zero_has_no_minus_sign ()
            => Assert.Contains (LinearScale.Create (-1, 1, 4).Ticks, t => t == 0 && !double.IsNegative (t));
    }
}
