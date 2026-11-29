namespace Majorsilence.Forms
{
    /// <summary>
    /// Drops the recognizers' scroll and swipe for a contact that began on a control which keeps its drag
    /// (<see cref="Control.CapturesTouchDrag"/>). Avalonia's recognizer reports such a drag all the same, and a handler
    /// that scrolls on it would move the content under the finger that is drawing.
    /// </summary>
    /// <remarks>The answer holds until the next first-finger press, so the inertia after a lift is dropped too.
    /// Pinch is not a drag and is not affected.</remarks>
    internal sealed class TouchDragGate
    {
        internal bool AllowsDragGestures { get; private set; } = true;

        /// <summary>A pointer went down.</summary>
        internal void Pressed (bool isPrimary, bool capturesDrag)
        {
            if (isPrimary)
                AllowsDragGestures = !capturesDrag;
        }
    }
}
