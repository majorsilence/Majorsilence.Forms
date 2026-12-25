using Xunit;

namespace Majorsilence.Forms.Tests
{
    // SMP-35: hold-to-repeat and Accelerations.
    public class NumericUpDownRepeatTests
    {
        private static (NumericUpDown, Control) Create ()
        {
            var box = new NumericUpDown { Width = 100, Height = 24, Maximum = 10000 };
            box.PerformLayout ();
            return (box, box.Controls[0]);
        }

        private static MouseEventArgs Press () => new (MouseButtons.Left, 1, 2, 2, 0);   // the up arrow

        private static void Tick (NumericUpDown box) => box.RepeatTick ();

        [Fact]
        public void A_press_steps_once_and_holding_repeats_faster_until_released ()
        {
            var (box, buttons) = Create ();

            buttons.RaiseMouseDown (Press ());
            Assert.Equal (1, box.Value);
            Assert.Equal (NumericUpDown.RepeatDelay, box.RepeatTimer!.Interval);

            Tick (box);
            Assert.Equal (2, box.Value);
            Assert.Equal (350, box.RepeatTimer!.Interval);

            buttons.RaiseMouseUp (Press ());
            Assert.Null (box.RepeatTimer);
            Assert.Equal (2, box.Value);
        }

        [Fact]
        public void A_long_hold_takes_the_accelerated_step ()
        {
            var (box, buttons) = Create ();
            long now = 0;
            box.Clock = () => now;
            box.Accelerations.Add (new NumericUpDownAcceleration (2, 100));

            buttons.RaiseMouseDown (Press ());
            now = 1000;
            Tick (box);
            Assert.Equal (2, box.Value);

            now = 2001;
            Tick (box);
            Assert.Equal (102, box.Value);
            Assert.Equal (100, box.Increment);

            buttons.RaiseMouseUp (Press ());
            Assert.Equal (1, box.Increment);
        }
    }
}
