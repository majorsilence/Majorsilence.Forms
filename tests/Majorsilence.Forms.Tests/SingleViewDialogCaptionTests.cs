using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // A single-view host (Android, iOS, browser) hid every form's title bar, dialogs included, so a dialog was
    // a bordered box that did not say what it was and had no close button.
    [Collection ("Headless")]
    public sealed class SingleViewDialogCaptionTests : System.IDisposable
    {
        private readonly HeadlessPlatformBackend backend;

        public SingleViewDialogCaptionTests ()
        {
            HeadlessRenderer.Use ();
            backend = (HeadlessPlatformBackend)Majorsilence.Forms.Backends.Platform.Backend;
        }

        public void Dispose () => backend.ConfigureWindow = null;

        private Form SingleView (bool overlay)
        {
            backend.ConfigureWindow = host => {
                host.IsSingleView = true;
                host.IsOverlay = overlay;
            };

            return new Form { Text = "Attributes" };
        }

        [Fact]
        public void TheRootForm_HasNoTitleBar ()
        {
            using var form = SingleView (overlay: false);

            Assert.False (form.TitleBar.Visible);
        }

        [Fact]
        public void ADialog_HasATitleBar_WithOnlyACloseButton ()
        {
            using var form = SingleView (overlay: true);

            Assert.True (form.TitleBar.Visible);
            Assert.True (form.TitleBar.AllowClose);
            Assert.False (form.TitleBar.AllowMinimize);
            Assert.False (form.TitleBar.AllowMaximize);

            // Setting the boxes, as designer code does, must not bring them back.
            form.MinimizeBox = true;
            form.MaximizeBox = true;

            Assert.False (form.TitleBar.AllowMinimize);
            Assert.False (form.TitleBar.AllowMaximize);
        }

        [Fact]
        public void ADialog_KeepsItsClientSize ()
        {
            using var form = SingleView (overlay: true);
            form.ClientSize = new System.Drawing.Size (300, 200);
            form.Show ();

            Assert.Equal (new System.Drawing.Size (300, 200), form.ClientSize);
            Assert.True (form.Height > 200, "the title bar is added to the client area, not taken out of it");
            form.Close ();
        }

        // macOS asks for the system's decorations on every form, and an overlay has no system to draw them. Only
        // a macOS run takes that path in the constructor, so set it here for the others.
        [Fact]
        public void AskingForSystemDecorations_DoesNotTakeTheCaptionFromADialog ()
        {
            using var form = SingleView (overlay: true);
            form.UseSystemDecorations = true;

            Assert.True (form.TitleBar.Visible);
        }

        [Fact]
        public void ABorderlessDialog_StillHasNone ()
        {
            using var form = SingleView (overlay: true);
            form.FormBorderStyle = FormBorderStyle.None;

            Assert.False (form.TitleBar.Visible);
        }
    }
}
