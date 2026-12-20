using System.Xml.Linq;
using Xunit;

namespace Majorsilence.Forms.WinFormsShims.Compat.Tests
{
    // The generated sources follow the real projects automatically; the Compat csprojs do not. A package the
    // real project gains (a new dependency of a new file) would otherwise surface only as a compile error in
    // generated/, or not at all if it is loaded at run time.
    public class ProjectDriftTests
    {
        public static TheoryData<string, string> Pairs => new () {
            { "Majorsilence.Forms/Majorsilence.Forms.csproj", "Majorsilence.Forms.WinFormsShims.Compat/Majorsilence.Forms.WinFormsShims.Compat.csproj" },
            { "Majorsilence.Forms.Drawing.Common/Majorsilence.Forms.Drawing.Common.csproj", "Majorsilence.Forms.WinFormsShims.Compat.Drawing/Majorsilence.Forms.WinFormsShims.Compat.Drawing.csproj" },
            { "Majorsilence.Forms.Avalonia/Majorsilence.Forms.Avalonia.csproj", "Majorsilence.Forms.WinFormsShims.Compat.Avalonia/Majorsilence.Forms.WinFormsShims.Compat.Avalonia.csproj" },
            { "Majorsilence.Forms.Skia/Majorsilence.Forms.Skia.csproj", "Majorsilence.Forms.WinFormsShims.Compat.Skia/Majorsilence.Forms.WinFormsShims.Compat.Skia.csproj" },
        };

        [Theory]
        [MemberData (nameof (Pairs))]
        public void A_compat_project_references_the_packages_its_source_project_does_on_desktop (string source, string compat)
        {
            var src = Path.Combine (RepoRoot (), "src");
            var expected = DesktopPackages (Path.Combine (src, source));
            var actual = DesktopPackages (Path.Combine (src, compat));

            Assert.NotEmpty (expected);
            Assert.Equal (expected, actual);
        }

        // Package ids referenced on net8.0/net10.0 desktop: unconditioned item groups, plus the backend's
        // "not single-view" group. Build-only packages (PrivateAssets=all: SourceLink, PolySharp) are not
        // dependencies and are left out.
        private static SortedSet<string> DesktopPackages (string csproj)
        {
            var doc = XDocument.Load (csproj);
            var ids = new SortedSet<string> (StringComparer.Ordinal);

            foreach (var reference in doc.Descendants ().Where (e => e.Name.LocalName == "PackageReference")) {
                var condition = (string?) reference.Parent?.Attribute ("Condition") ?? (string?) reference.Attribute ("Condition");
                if (condition is not null && !condition.Contains ("IsSingleView)' != 'true'", StringComparison.Ordinal))
                    continue;

                var privateAssets = (string?) reference.Attribute ("PrivateAssets")
                    ?? reference.Elements ().FirstOrDefault (e => e.Name.LocalName == "PrivateAssets")?.Value;
                if (string.Equals (privateAssets, "all", StringComparison.OrdinalIgnoreCase))
                    continue;

                ids.Add ((string) reference.Attribute ("Include")!);
            }

            return ids;
        }

        private static string RepoRoot ()
        {
            for (var dir = new DirectoryInfo (AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                if (File.Exists (Path.Combine (dir.FullName, "Majorsilence.Forms.slnx")))
                    return dir.FullName;

            throw new DirectoryNotFoundException ("No Majorsilence.Forms.slnx above " + AppContext.BaseDirectory);
        }
    }
}
