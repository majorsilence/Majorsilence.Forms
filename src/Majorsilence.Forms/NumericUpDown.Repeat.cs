namespace Majorsilence.Forms
{
    // SMP-35: a held arrow repeats, and Accelerations change the step while it does. After upstream's
    // UpDownBase.UpDownButtons (press, wait, then an interval shrinking to 70% each tick) and
    // NumericUpDown.SetNextAcceleration (Controls/UpDown/UpDownBase.UpDownButtons.cs, NumericUpDown.cs).
    public partial class NumericUpDown
    {
        internal const int RepeatDelay = 500;

        private Timer? repeat_timer;
        private int repeat_interval;
        private bool repeat_up;
        private int acceleration_index = -1;
        private long acceleration_since;

        /// <summary>The clock a hold is timed by, in milliseconds; replaced in tests.</summary>
        internal Func<long> Clock { get; set; } = () => System.Diagnostics.Stopwatch.GetTimestamp () * 1000 / System.Diagnostics.Stopwatch.Frequency;

        /// <summary>The repeat timer while a button is held, else null.</summary>
        internal Timer? RepeatTimer => repeat_timer;

        /// <inheritdoc/>
        protected override void OnMouseDown (MouseEventArgs e)
        {
            base.OnMouseDown (e);

            // A MouseDown handler may have disposed, disabled or hidden the control.
            if (e.Button != MouseButtons.Left || IsDisposed || Disposing || !Enabled || !Visible)
                return;

            var up = GetIncrementArea ().Contains (e.Location);

            if (!up && !GetDecrementArea ().Contains (e.Location))
                return;

            EndButtonPress ();
            repeat_up = up;
            increment_area_hot = up;
            decrement_area_hot = !up;
            acceleration_since = Clock ();

            // Started before the first step, so a handler that releases or disposes finds it to stop.
            repeat_interval = RepeatDelay;
            repeat_timer = new Timer { Interval = RepeatDelay };
            repeat_timer.Tick += (_, _) => RepeatTick ();
            repeat_timer.Start ();

            Step ();
        }

        /// <inheritdoc/>
        protected override void OnMouseUp (MouseEventArgs e)
        {
            EndButtonPress ();
            base.OnMouseUp (e);
        }

        // A release a disabled control is never told of.
        /// <inheritdoc/>
        protected override void OnEnabledChanged (EventArgs e)
        {
            if (!Enabled)
                EndButtonPress ();

            base.OnEnabledChanged (e);
        }

        // Something else took the pointer, so the release will go there.
        /// <inheritdoc/>
        protected override void OnMouseCaptureChanged (EventArgs e)
        {
            if (!Capture)
                EndButtonPress ();

            base.OnMouseCaptureChanged (e);
        }

        internal void RepeatTick ()
        {
            if (IsDisposed || !Enabled || !Visible) {
                EndButtonPress ();
                return;
            }

            // Held, but dragged off the arrow: wait for it to come back.
            if (!(repeat_up ? increment_area_hot : decrement_area_hot))
                return;

            Step ();

            if (repeat_timer is null)
                return;

            repeat_interval = Math.Max (repeat_interval * 7 / 10, 1);
            repeat_timer.Interval = repeat_interval;
        }

        private void Step ()
        {
            SetNextAcceleration ();

            if (repeat_up)
                UpButton ();
            else
                DownButton ();
        }

        // One acceleration at a time, each timed from when the one before it took over.
        private void SetNextAcceleration ()
        {
            if (accelerations is null || acceleration_index >= accelerations.Count - 1)
                return;

            var now = Clock ();

            if (now - acceleration_since > accelerations[acceleration_index + 1].Seconds * 1000L) {
                acceleration_since = now;
                acceleration_index++;
            }
        }

        private void EndButtonPress ()
        {
            acceleration_index = -1;

            if (repeat_timer is null)
                return;

            repeat_timer.Stop ();
            repeat_timer.Dispose ();
            repeat_timer = null;
        }

        /// <inheritdoc/>
        protected override void Dispose (bool disposing)
        {
            if (disposing)
                EndButtonPress ();

            base.Dispose (disposing);
        }
    }
}
