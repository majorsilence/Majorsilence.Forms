using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Automation;
using Xunit;

namespace Majorsilence.Forms.Tests;

// A control that paints its own content describes it with accessible children, and automation shows them.
public class AutomationAccessibleChildrenTests
{
    private sealed class Dial : Control
    {
        protected override AccessibleObject CreateAccessibilityInstance () => new DialObject (this);

        private sealed class DialObject (Dial owner) : ControlAccessibleObject (owner)
        {
            public override int GetChildCount () => 3;
            public override AccessibleObject? GetChild (int index) => index switch {
                0 => new Part (owner, "Needle", AccessibleStates.None),
                1 => new Part (owner, "Hidden", AccessibleStates.Invisible),
                _ => owner.Controls[0].AccessibilityObject,   // already in the tree as a control
            };
        }

        private sealed class Part (Dial owner, string name, AccessibleStates state) : AccessibleObject
        {
            public override string? Name { get => name; set { } }
            public override string? Value { get => "42"; set { } }
            public override AccessibleRole Role => AccessibleRole.Indicator;
            public override AccessibleStates State => state;
            public override Rectangle Bounds => owner.RectangleToScreen (new Rectangle (5, 6, 7, 8));
        }
    }

    [Fact]
    public void Painted_parts_are_in_the_tree_once_and_in_window_coordinates ()
    {
        using var form = new Form { ClientSize = new Size (300, 200), Location = new Point (70, 90) };
        var dial = new Dial { Name = "dial", Location = new Point (30, 40), Size = new Size (100, 100) };
        dial.Controls.Add (new Button { Name = "reset", Text = "Reset" });
        form.Controls.Add (dial);
        form.Show ();

        var element = AutomationProvider.BuildTree (form).Self ().Single (e => e.AutomationId == "dial");
        var needle = Assert.Single (element.Children, c => c.Role == "indicator");

        Assert.Equal (("Needle", "42"), (needle.Name, needle.Value));
        Assert.Equal (new Rectangle (element.Bounds.X + 5, element.Bounds.Y + 6, 7, 8), needle.Bounds);
        Assert.Single (element.Children, c => c.AutomationId == "reset");
        Assert.Equal (2, element.Children.Count);
    }
}
