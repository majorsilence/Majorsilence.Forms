using Majorsilence.Forms.Migrator;
using Xunit;

namespace Majorsilence.Forms.Migrator.Tests;

public class WindowsMediaPlayerTests
{
    private const string Designer = """
        this.player = new AxWMPLib.AxWindowsMediaPlayer();
        ((System.ComponentModel.ISupportInitialize)(this.player)).BeginInit();
        this.player.Enabled = true;
        this.player.OcxState = ((System.Windows.Forms.AxHost.State)(resources.GetObject("player.OcxState")));
        this.other.OcxState = null;
        private AxWMPLib.AxWindowsMediaPlayer player;
        """;

    [Fact]
    public void The_players_saved_ActiveX_state_is_dropped_and_nothing_else()
    {
        var warnings = new List<string>();

        var converted = WindowsMediaPlayer.RemoveOcxState(Designer, warnings.Add);

        Assert.DoesNotContain("this.player.OcxState", converted);
        Assert.Contains("this.player.Enabled = true;", converted);
        Assert.Contains("this.other.OcxState = null;", converted);   // some other control
        Assert.Contains("private AxWMPLib.AxWindowsMediaPlayer player;", converted);
        Assert.Contains("player.OcxState", Assert.Single(warnings));
    }

    [Fact]
    public void The_Visual_Basic_designer_form_is_recognised_too()
    {
        var converted = WindowsMediaPlayer.RemoveOcxState(
            "Me.Player1 = New AxWMPLib.AxWindowsMediaPlayer()\nMe.Player1.OcxState = CType(resources.GetObject(\"x\"), AxHost.State)\nMe.Player1.TabIndex = 0\n",
            _ => { });

        Assert.DoesNotContain("OcxState", converted);
        Assert.Contains("TabIndex", converted);
    }

    [Fact]
    public void The_project_trades_its_COM_references_for_the_media_packages()
    {
        var directory = Directory.CreateTempSubdirectory("mf-wmp");

        try
        {
            var project = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net8.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms></PropertyGroup>
                  <ItemGroup>
                    <COMReference Include="AxWMPLib"><WrapperTool>aximp</WrapperTool></COMReference>
                    <COMReference Include="WMPLib"><WrapperTool>tlbimp</WrapperTool></COMReference>
                  </ItemGroup>
                </Project>
                """;

            var result = ProjectConverter.Convert(project, new MigrationOptions { Input = directory.FullName }, directory.FullName);

            Assert.DoesNotContain("COMReference", result.Xml);
            Assert.Contains("Include=\"Majorsilence.Forms.Media\"", result.Xml);
            Assert.Contains("Include=\"Majorsilence.Forms.Media.Native\"", result.Xml);
            Assert.Contains(result.Warnings, w => w.Contains("MediaEngines.Default"));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void A_project_without_the_player_gains_no_media_packages()
    {
        var directory = Directory.CreateTempSubdirectory("mf-wmp");

        try
        {
            var project = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><UseWindowsForms>true</UseWindowsForms></PropertyGroup></Project>""";

            var result = ProjectConverter.Convert(project, new MigrationOptions { Input = directory.FullName }, directory.FullName);

            Assert.DoesNotContain("Majorsilence.Forms.Media", result.Xml);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void A_project_that_gets_no_UI_references_gets_no_media_packages()
    {
        var directory = Directory.CreateTempSubdirectory("mf-wmp");

        try
        {
            File.WriteAllText(Path.Combine(directory.FullName, "Notes.cs"), "// WMPLib.WMPPlayState is only mentioned here");
            var project = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>""";

            var result = ProjectConverter.Convert(project, new MigrationOptions { Input = directory.FullName }, directory.FullName,
                addMajorsilenceReferences: false);

            Assert.DoesNotContain("Majorsilence.Forms.Media", result.Xml);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
