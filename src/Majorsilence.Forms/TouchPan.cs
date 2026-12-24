namespace Majorsilence.Forms
{
    /// <summary>
    /// Turns a touch drag's scaled deltas into whole device pixels, carrying the fraction to the next one:
    /// rounding each on its own drifts away from the finger at a fractional display scale.
    /// </summary>
    internal struct TouchPan
    {
        private double carry;

        /// <summary>Adds a movement and returns the whole pixels it completes.</summary>
        internal int Take (double delta)
        {
            carry += delta;
            var whole = (int) carry;
            carry -= whole;
            return whole;
        }
    }
}
