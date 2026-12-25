using Majorsilence.Forms.Migrator;
using Xunit;

namespace Majorsilence.Forms.Migrator.Tests;

public class CentralPackageManagementTests : IDisposable
{
    private readonly string _dir;

    public CentralPackageManagementTests ()
    {
        _dir = Path.Combine (Path.GetTempPath (), "cfm-cpm-" + Guid.NewGuid ().ToString ("N"));
        Directory.CreateDirectory (_dir);
    }

    public void Dispose ()
    {
        Directory.Delete (_dir, recursive: true);
        GC.SuppressFinalize (this);
    }

    [Fact]
    public void Find_walks_up_to_an_ancestor_props_file ()
    {
        var props = Path.Combine (_dir, "Directory.Packages.props");
        File.WriteAllText (props, "<Project />");
        var nested = Path.Combine (_dir, "src", "App");
        Directory.CreateDirectory (nested);

        Assert.Equal (props, CentralPackageManagement.Find (nested));
    }

    [Fact]
    public void Find_returns_null_when_no_props_file_exists ()
    {
        Assert.Null (CentralPackageManagement.Find (_dir));
    }

    [Fact]
    public void IsEnabled_is_true_by_the_files_mere_presence ()
    {
        Assert.True (CentralPackageManagement.IsEnabled ("<Project><ItemGroup /></Project>"));
    }

    [Fact]
    public void IsEnabled_honours_an_explicit_false ()
    {
        var xml = "<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>";
        Assert.False (CentralPackageManagement.IsEnabled (xml));
    }

    [Fact]
    public void EnsureVersions_appends_missing_entries ()
    {
        var xml = "<Project>\n  <ItemGroup>\n    <PackageVersion Include=\"SkiaSharp\" Version=\"3.0.0\" />\n  </ItemGroup>\n</Project>";

        var (updated, changed) = CentralPackageManagement.EnsureVersions (
            xml, new[] { ("Majorsilence.Forms", "0.3.0"), ("Majorsilence.Forms.Avalonia", "0.3.0") });

        Assert.True (changed);
        Assert.Contains ("<PackageVersion Include=\"Majorsilence.Forms\" Version=\"0.3.0\" />", updated);
        Assert.Contains ("<PackageVersion Include=\"Majorsilence.Forms.Avalonia\" Version=\"0.3.0\" />", updated);
    }

    [Theory]
    [InlineData ("\n")]
    [InlineData ("\r\n")]
    public void RaiseVersions_raises_only_pins_below_the_floor (string newline)
    {
        var xml = "<Project>\n  <!-- kept -->\n  <ItemGroup>\n    <PackageVersion Include=\"SkiaSharp\" Version=\"3.119.4\" />\n" +
            "    <PackageVersion Include=\"SkiaSharp.NativeAssets.Win32\" Version=\"9.0.0\" />\n" +
            "    <PackageVersion Include=\"Other\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>";
        xml = xml.Replace ("\n", newline);

        var (updated, raised) = CentralPackageManagement.RaiseVersions (xml, ProjectConverter.SharedPackageFloor);

        Assert.Equal (new[] { "SkiaSharp" }, raised);
        Assert.Equal (xml.Replace ("3.119.4", ProjectConverter.SharedPackageFloor ("SkiaSharp")), updated);
    }

    [Fact]
    public void A_central_SkiaSharp_pin_below_the_floor_is_raised_by_a_run ()
    {
        var props = Path.Combine (_dir, "Directory.Packages.props");
        File.WriteAllText (props, "<Project><ItemGroup><PackageVersion Include=\"SkiaSharp\" Version=\"3.119.4\" /></ItemGroup></Project>");
        File.WriteAllText (Path.Combine (_dir, "App.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net8.0-windows</TargetFramework>" +
            "<UseWindowsForms>true</UseWindowsForms></PropertyGroup><ItemGroup><PackageReference Include=\"SkiaSharp\" /></ItemGroup></Project>");

        new Migrator (new MigrationOptions { Input = _dir, NoBackup = true, NoReport = true }).Run ();

        var floor = ProjectConverter.SharedPackageFloor ("SkiaSharp");
        Assert.Contains ($"Include=\"SkiaSharp\" Version=\"{floor}\"", File.ReadAllText (props));
    }

    [Fact]
    public void EnsureVersions_leaves_existing_entries_untouched ()
    {
        var xml = "<Project>\n  <ItemGroup>\n    <PackageVersion Include=\"Majorsilence.Forms\" Version=\"9.9.9\" />\n  </ItemGroup>\n</Project>";

        var (updated, changed) = CentralPackageManagement.EnsureVersions (
            xml, new[] { ("Majorsilence.Forms", "0.3.0") });

        Assert.False (changed);
        Assert.Contains ("Version=\"9.9.9\"", updated);
        Assert.DoesNotContain ("0.3.0", updated);
    }
}
