using Majorsilence.Forms.Migrator;
using Xunit;

namespace Majorsilence.Forms.Migrator.Tests;

// The core exposes no SkiaSharp type (#686), so a migrated project that draws with SkiaSharp itself -- an SKControl
// from SkiaSharp.Views, whose package the migrator removes -- gets Majorsilence.Forms.Skia instead.
public class SkiaPackageTests
{
    private static string Convert(string source, bool shims)
    {
        var directory = Directory.CreateTempSubdirectory("mf-skia");

        try
        {
            if (source.Length > 0)
                File.WriteAllText(Path.Combine(directory.FullName, "Chart.cs"), source);

            var project = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net8.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms></PropertyGroup>
                  <ItemGroup><PackageReference Include="SkiaSharp.Views.WindowsForms" Version="2.88.8" /></ItemGroup>
                </Project>
                """;

            return ProjectConverter.Convert(project, new MigrationOptions { Input = directory.FullName, Shims = shims }, directory.FullName).Xml;
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void A_project_that_draws_with_SkiaSharp_gets_the_Skia_package()
    {
        var xml = Convert("using SkiaSharp.Views.Desktop;\nclass Chart : SKControl { }", shims: false);

        Assert.DoesNotContain("SkiaSharp.Views.WindowsForms", xml);
        Assert.Contains("Include=\"Majorsilence.Forms.Skia\"", xml);
    }

    [Fact]
    public void Under_shims_it_gets_the_compat_build_of_it()
    {
        var xml = Convert("using SkiaSharp;\nclass Chart { SKCanvas? canvas; }", shims: true);

        Assert.Contains("Include=\"Majorsilence.Forms.WinFormsShims.Compat.Skia\"", xml);
        Assert.DoesNotContain("Include=\"Majorsilence.Forms.Skia\"", xml);
    }

    [Fact]
    public void A_project_that_does_not_use_SkiaSharp_does_not()
    {
        var xml = Convert("class Chart { }", shims: false);

        Assert.DoesNotContain("Majorsilence.Forms.Skia", xml);
    }
}
