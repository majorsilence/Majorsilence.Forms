using System;
using System.Linq;
using Majorsilence.Forms.Drawing;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    public class GraphicsAssemblyMoveTests
    {
        [Fact]
        public void Code_compiled_against_the_forms_assembly_still_finds_Graphics ()
        {
            Assert.Equal ("Majorsilence.Forms.Drawing.Common", typeof (Graphics).Assembly.GetName ().Name);
            Assert.Contains (typeof (Graphics), typeof (Control).Assembly.GetForwardedTypes ());
        }

        [Fact]
        public void A_font_too_small_to_round_is_measured_at_the_theme_font_size ()
        {
            var original = Theme.FontSize;

            try {
                using var control = new Control ();
                using var g = control.CreateGraphics ();
                using var font = new Majorsilence.Forms.Drawing.Font ("Arial", 0.1f);

                Theme.FontSize = 10;
                var small = g.MeasureString ("mmmm", font);
                Theme.FontSize = 40;
                var large = g.MeasureString ("mmmm", font);

                Assert.True (large.Width > small.Width * 2, $"{small.Width} then {large.Width}");
            } finally {
                Theme.FontSize = original;
            }
        }

        [Fact]
        public void MeasureString_still_takes_a_control ()
        {
            using var control = new Control ();
            using var g = control.CreateGraphics ();

            Assert.True (g.MeasureString ("mmmm", control).Width > g.MeasureString ("m", control).Width);
        }
    }
}
