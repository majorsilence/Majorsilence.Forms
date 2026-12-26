using System.Drawing;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // LAY-24: a fixed-size container anchors its children even while it has no width, and the
    // collapse does not become permanent.
    public class AnchorZeroSizeContainerTests
    {
        private static (Panel, Button) Create (AnchorStyles anchor)
        {
            var panel = new Panel { Size = new Size (200, 100) };
            var child = new Button { Bounds = new Rectangle (100, 10, 80, 23), Anchor = anchor };
            panel.Controls.Add (child);
            panel.PerformLayout ();
            return (panel, child);
        }

        [Fact]
        public void A_right_anchored_child_follows_a_zero_width_container_and_comes_back ()
        {
            var (panel, child) = Create (AnchorStyles.Top | AnchorStyles.Right);

            panel.Width = 0;
            panel.PerformLayout ();
            Assert.Equal (-100, child.Left);

            panel.Width = 200;
            panel.PerformLayout ();
            Assert.Equal (new Rectangle (100, 10, 80, 23), child.Bounds);
        }

        [Fact]
        public void A_stretched_child_collapsed_to_nothing_recovers_after_a_resumed_layout ()
        {
            var (panel, child) = Create (AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);

            panel.Width = 0;
            panel.PerformLayout ();
            Assert.Equal (0, child.Width);

            // The blanket re-init a resumed layout does, which is what re-captured the collapse.
            panel.SuspendLayout ();
            panel.ResumeLayout (true);
            panel.Width = 200;
            panel.SuspendLayout ();
            panel.ResumeLayout (true);

            Assert.Equal (new Rectangle (100, 10, 80, 23), child.Bounds);
        }

        [Fact]
        public void Changing_the_anchor_of_a_child_held_at_its_minimum_keeps_it_in_place ()
        {
            var (panel, child) = Create (AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);
            child.MinimumSize = new Size (30, 0);
            panel.Width = 120;
            panel.PerformLayout ();

            child.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            panel.PerformLayout ();

            Assert.Equal (100, child.Left);
        }

        // A minimum size keeps the child wider than the anchor pass asked for, and a resume without
        // layout forgets the capture.
        [Theory]
        [InlineData (30, true)]
        [InlineData (30, false)]
        [InlineData (0, false)]
        public void A_collapse_survives_a_resume_without_layout (int minimum, bool layout)
        {
            var (panel, child) = Create (AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);
            child.MinimumSize = new Size (minimum, 0);

            panel.Width = 0;
            panel.PerformLayout ();
            panel.SuspendLayout ();
            panel.ResumeLayout (layout);
            panel.Width = 200;
            panel.SuspendLayout ();
            panel.ResumeLayout (layout);
            panel.PerformLayout ();

            Assert.Equal (new Rectangle (100, 10, 80, 23), child.Bounds);
        }
    }
}
