using Xunit;

namespace Majorsilence.Forms.Tests
{
    public class TouchDragGateTests
    {
        [Fact]
        public void ACapturedContact_DropsItsGestures_UntilTheNextPress ()
        {
            var gate = new TouchDragGate ();

            gate.Pressed (isPrimary: true, capturesDrag: true);
            Assert.False (gate.AllowsDragGestures);          // while down, and for the inertia after the lift

            gate.Pressed (isPrimary: true, capturesDrag: false);
            Assert.True (gate.AllowsDragGestures);
        }

        [Fact]
        public void ASecondFinger_DoesNotChangeTheAnswer ()
        {
            var gate = new TouchDragGate ();

            gate.Pressed (isPrimary: true, capturesDrag: true);
            gate.Pressed (isPrimary: false, capturesDrag: false);

            Assert.False (gate.AllowsDragGestures);
        }
    }
}
