using Xunit;

namespace Majorsilence.Forms.Tests;

// A dialog on a phone lies over the form at its own place, so the form making room for the keyboard did nothing for it.
public class KeyboardLiftTests
{
    [Fact]
    public void A_dialog_clear_of_the_keyboard_stays_where_it_is ()
        => Assert.Equal (0, KeyboardLift.For (top: 100, height: 200, caretTop: 40, caretBottom: 60, visibleTop: 24, visibleBottom: 500));

    [Fact]
    public void A_dialog_that_fits_above_the_keyboard_is_raised_until_it_clears_it ()
        => Assert.Equal (100, KeyboardLift.For (top: 300, height: 200, caretTop: 40, caretBottom: 60, visibleTop: 24, visibleBottom: 400));

    [Fact]
    public void A_dialog_too_tall_to_fit_keeps_its_title_bar_in_view_when_the_field_shows_anyway ()
        => Assert.Equal (50 - 24, KeyboardLift.For (top: 50, height: 300, caretTop: 40, caretBottom: 60, visibleTop: 24, visibleBottom: 160));

    [Fact]
    public void A_field_low_in_a_tall_dialog_is_brought_just_above_the_keyboard ()
    {
        var lift = KeyboardLift.For (top: 50, height: 300, caretTop: 200, caretBottom: 226, visibleTop: 24, visibleBottom: 160);

        Assert.InRange (50 + 226 - lift, 24, 160);
        Assert.True (50 + 200 - lift >= 24, "the top of the field should still be on the screen");
    }

    [Fact]
    public void A_field_taller_than_the_space_left_shows_its_top ()
        => Assert.Equal (24, 50 + 40 - KeyboardLift.For (top: 50, height: 300, caretTop: 40, caretBottom: 290, visibleTop: 24, visibleBottom: 160));

    [Fact]
    public void With_no_field_focused_the_title_bar_stays_in_view ()
        => Assert.Equal (50 - 24, KeyboardLift.For (top: 50, height: 300, caretTop: null, caretBottom: null, visibleTop: 24, visibleBottom: 160));
}
