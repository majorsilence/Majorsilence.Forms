using Xunit;

namespace Majorsilence.Forms.Tests;

public class HiddenPopupDeactivationTests
{
    [Fact]
    public void AHiddenPopupIsDeactivatedOnce ()
    {
        using var form = new Form ();
        form.Show ();

        try {
            var popup = new PopupWindow (form);
            var deactivated = 0;
            popup.Deactivated += (_, _) => deactivated++;
            popup.Show (form.Location);

            popup.DeactivateHidden ();
            popup.DeactivateHidden ();

            Assert.False (popup.IsActive);
            Assert.Equal (1, deactivated);
            popup.Close ();
        } finally {
            form.Close ();
        }
    }
}
