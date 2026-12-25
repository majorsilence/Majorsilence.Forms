using Majorsilence.Forms.Migrator;
using Xunit;

namespace Majorsilence.Forms.Migrator.Tests;

// Majorsilence.Forms brings SkiaSharp with it, so a project's own older pin on it is a downgrade (NU1605) and is
// raised. SkiaSharp's native libraries are packages of their own and have to be the managed one's version: SkiaSharp
// asks for the Win32 and macOS ones at its own version, so an older pin left on either is NU1605 again.
public class SharedPackageFloorTests
{
    private static string Convert(string references)
    {
        var directory = Directory.CreateTempSubdirectory("mf-floor");

        try
        {
            var project = $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net8.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms></PropertyGroup>
                  <ItemGroup>
                {references}
                  </ItemGroup>
                </Project>
                """;

            return ProjectConverter.Convert(project, new MigrationOptions { Input = directory.FullName }, directory.FullName).Xml;
        }
        finally
        {
            directory.Delete(true);
        }
    }

    private static string Reference(string package, string version) => $"<PackageReference Include=\"{package}\" Version=\"{version}\" />";

    [Theory]
    [InlineData("SkiaSharp.NativeAssets.Win32")]
    [InlineData("SkiaSharp.NativeAssets.macOS")]
    [InlineData("SkiaSharp.NativeAssets.Linux")]
    [InlineData("SkiaSharp.NativeAssets.Linux.NoDependencies")]
    [InlineData("SkiaSharp.NativeAssets.WebAssembly")]
    public void A_native_library_pinned_with_SkiaSharp_is_raised_with_it(string native)
    {
        var xml = Convert(Reference("SkiaSharp", "3.119.4") + Reference(native, "3.119.4"));

        var raised = ReferenceVersion(xml, "SkiaSharp");
        Assert.NotEqual("3.119.4", raised);
        Assert.Equal(raised, ReferenceVersion(xml, native));
    }

    // Majorsilence.Forms brings the newer SkiaSharp whether or not the project names it.
    [Fact]
    public void A_native_library_pinned_alone_is_raised_too()
    {
        var with_skia = Convert(Reference("SkiaSharp", "3.119.4"));
        var alone = Convert(Reference("SkiaSharp.NativeAssets.Win32", "3.119.4"));

        Assert.Equal(ReferenceVersion(with_skia, "SkiaSharp"), ReferenceVersion(alone, "SkiaSharp.NativeAssets.Win32"));
    }

    [Fact]
    public void A_pin_above_the_floor_is_left()
    {
        var xml = Convert(Reference("SkiaSharp", "9.0.0") + Reference("SkiaSharp.NativeAssets.Win32", "9.0.0"));

        Assert.Equal("9.0.0", ReferenceVersion(xml, "SkiaSharp"));
        Assert.Equal("9.0.0", ReferenceVersion(xml, "SkiaSharp.NativeAssets.Win32"));
    }

    [Theory]
    [InlineData("<PackageReference Update=\"SkiaSharp\" Version=\"3.119.4\" />")]
    [InlineData("<PackageReference Include=\"SkiaSharp\"><Version>3.119.4</Version></PackageReference>")]
    [InlineData("<PackageReference Include=\"SkiaSharp\" VersionOverride=\"3.119.4\" />")]
    [InlineData("<PackageReference Update=\"SkiaSharp\"><VersionOverride>3.119.4</VersionOverride></PackageReference>")]
    public void A_pin_is_raised_however_it_is_written(string reference)
    {
        var xml = Convert(reference);

        Assert.Contains("SkiaSharp", xml);
        Assert.DoesNotContain("3.119.4", xml);
    }

    [Theory]
    [InlineData("Microsoft.NET.Sdk", "WinExe", true)]
    [InlineData("Microsoft.NET.Sdk", "Library", false)]
    [InlineData("Uno.Sdk", "Exe", false)]
    public void An_application_Uno_7_cannot_build_is_warned_about(string sdk, string output, bool warned)
    {
        var directory = Directory.CreateTempSubdirectory("mf-uno");

        try
        {
            var project = $"""
                <Project Sdk="{sdk}">
                  <PropertyGroup><OutputType>{output}</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup>
                </Project>
                """;
            var options = new MigrationOptions { Input = directory.FullName, Backend = Backend.Uno };

            var warnings = ProjectConverter.Convert(project, options, directory.FullName).Warnings;

            Assert.Equal(warned, warnings.Any(w => w.Contains("UNOB0029", StringComparison.Ordinal)));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    private static string ReferenceVersion(string xml, string package)
    {
        var reference = System.Xml.Linq.XDocument.Parse(xml).Descendants()
            .Single(e => e.Name.LocalName == "PackageReference" && (string?)e.Attribute("Include") == package);
        return (string)reference.Attribute("Version")!;
    }
}
