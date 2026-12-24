using System.ComponentModel;
using System.Drawing;
using System.Reflection;
using System.Resources;
using Xunit;

namespace Majorsilence.Forms.WinFormsShims.Compat.Tests
{
    // Written as WinForms source is, with nothing of this project's named: what the package's buildTransitive targets
    // are for. Without them both managers fail on the image with FileNotFoundException for System.Drawing.Common.
    public class ResourceManagerTests
    {
#pragma warning disable CA1304  // the overloads without a culture are the ones designer code calls
        private const string BaseName = "Majorsilence.Forms.WinFormsShims.Compat.Tests.Resx.PictureForm";

        [Fact]
        public void The_designers_resource_class_reads_an_image ()
        {
            var resources = new ResourceManager (BaseName, typeof (ResourceManagerTests).Assembly);
            var image = (Bitmap) resources.GetObject ("picture.Image", null)!;

            Assert.Equal (new Size (5, 3), image.Size);
            Assert.Equal (Color.Red.ToArgb (), image.GetPixel (2, 1).ToArgb ());
            Assert.Equal ("Red", resources.GetString ("picture.Text"));
        }

        [Fact]
        public void A_forms_component_resource_manager_reads_and_applies_an_image ()
        {
            var resources = new ComponentResourceManager (typeof (Resx.PictureForm));
            Assert.Equal (new Size (5, 3), ((Image) resources.GetObject ("picture.Image")!).Size);

            using var button = new System.Windows.Forms.Button ();
            resources.ApplyResources (button, "picture");
            Assert.Equal ("Red", button.Text);
            Assert.Equal (new Size (5, 3), button.Image!.Size);
        }

        [Fact]
        public void They_are_still_the_frameworks_managers ()
        {
            // Code that is handed one, or that asks for something absent, sees no difference.
            Assert.IsAssignableFrom (typeof (object).Assembly.GetType ("System.Resources.ResourceManager")!, new ResourceManager (typeof (Resx.PictureForm)));

            var resources = new ResourceManager (BaseName, Assembly.GetExecutingAssembly ());
            Assert.Null (resources.GetObject ("no such entry"));
            Assert.Throws<MissingManifestResourceException> (() => new ResourceManager ("No.Such.Resources", Assembly.GetExecutingAssembly ()).GetObject ("x"));
        }
#pragma warning restore CA1304
    }
}

namespace Majorsilence.Forms.WinFormsShims.Compat.Tests.Resx
{
    internal sealed class PictureForm { }
}
