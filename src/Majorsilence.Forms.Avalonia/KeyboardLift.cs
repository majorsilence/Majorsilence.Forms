using System;

namespace Majorsilence.Forms
{
    /// <summary>Works out how far to raise a dialog so the on-screen keyboard does not cover the field being typed in.</summary>
    internal static class KeyboardLift
    {
        private const int Margin = 8;   // kept between the field and the keyboard

        /// <summary>
        /// Returns the distance to raise a dialog by, given where it is, where the caret is within it (null for none), and the
        /// part of the screen that can be seen: below the status bar and above the keyboard.
        /// </summary>
        internal static int For (int top, int height, int? caretTop, int? caretBottom, int visibleTop, int visibleBottom)
        {
            // Clear of the keyboard altogether if there is room, and otherwise as high as keeps the title bar in view.
            var lift = Math.Clamp (top + height - visibleBottom, 0, Math.Max (0, top - visibleTop));

            // Still covered: the field matters more than the title bar, but not so much as to push its own top off the screen.
            if (caretTop is { } fieldTop && caretBottom is { } fieldBottom) {
                var covered = Math.Min (fieldBottom + Margin, height) + top - lift - visibleBottom;
                var room = top + fieldTop - lift - visibleTop;
                lift += Math.Max (0, Math.Min (covered, room));
            }

            return lift;
        }
    }
}
