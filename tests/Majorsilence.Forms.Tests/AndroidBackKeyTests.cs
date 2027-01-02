using Avalonia.Input;
using Xunit;

namespace Majorsilence.Forms.Tests;

// Android's Back reaches Avalonia as an Escape key press and then as a Back request. Taken as both, one press closed the dialog and,
// with no dialog left for the request, left the app.
public class AndroidBackKeyTests
{
    [Theory]
    [InlineData (PhysicalKey.None)]          // the navigation bar's button
    [InlineData (PhysicalKey.BrowserBack)]   // a hardware one
    public void Back_is_not_Escape (PhysicalKey physical)
        => Assert.True (AvaloniaKeyInterop.IsAndroidBack (Key.Escape, physical, android: true));

    [Fact]
    public void A_keyboards_Escape_still_is ()
        => Assert.False (AvaloniaKeyInterop.IsAndroidBack (Key.Escape, PhysicalKey.Escape, android: true));

    [Fact]
    public void Elsewhere_and_for_other_keys_nothing_changes ()
    {
        Assert.False (AvaloniaKeyInterop.IsAndroidBack (Key.Escape, PhysicalKey.None, android: false));
        Assert.False (AvaloniaKeyInterop.IsAndroidBack (Key.Enter, PhysicalKey.None, android: true));
    }
}
