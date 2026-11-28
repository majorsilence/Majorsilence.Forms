using System.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // The button strip was placed with a width in DEVICE units (LogicalToDeviceUnits (18)) inside
    // logical bounds, so on a 2.75x phone it started 50 logical units in from the right and the arrows
    // were drawn over the number. Invisible at scale 1, so these force a scale.
    [Collection ("Headless")]
    public sealed class NumericUpDownScaleTests : System.IDisposable
    {
        private readonly double original = Application.UiScale;

        public NumericUpDownScaleTests () => HeadlessRenderer.Use ();

        public void Dispose () => Application.UiScale = original;

        [Theory]
        [InlineData (1)]
        [InlineData (2)]
        [InlineData (3)]
        public void TheButtonStrip_HasTheSameLogicalPlace_AtEveryScale (double scale)
        {
            Application.UiScale = 1;
            using var reference = new Form { Width = 300, Height = 200 };
            var unscaled = new NumericUpDown { Width = 90, Height = 26 };
            reference.Controls.Add (unscaled);
            reference.Show ();
            var expected = unscaled.Controls[0].Bounds;
            reference.Close ();

            Application.UiScale = scale;
            using var form = new Form { Width = 300, Height = 200 };
            var spinner = new NumericUpDown { Width = 90, Height = 26, Value = 5 };
            form.Controls.Add (spinner);
            form.Show ();

            try {
                Assert.Equal (expected, spinner.Controls[0].Bounds);
                Assert.Equal (spinner.Width, spinner.Controls[0].Right);

                // A click in the right-hand strip, in logical units as a mouse event is, steps the value.
                HeadlessRenderer.CapturePng (form);
                var origin = spinner.GetPositionInForm ();
                var x = origin.X + spinner.Width - expected.Width / 2;
                var inForm = form.PointToClient (spinner.PointToScreen (new Point (spinner.Width - expected.Width / 2, spinner.Height / 4)));
                HeadlessRenderer.Click (form, inForm.X, inForm.Y);

                Assert.Equal (6, spinner.Value);
            } finally {
                form.Close ();
            }
        }
    }
}
