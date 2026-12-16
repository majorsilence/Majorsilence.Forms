using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Majorsilence.Forms.Migrator;

/// <summary>
/// The Windows Media Player ActiveX control, which <c>Majorsilence.Forms.Media</c> stands in for under its own
/// names (<c>AxWMPLib.AxWindowsMediaPlayer</c>), so the source keeps them and only the wiring changes.
/// </summary>
internal static class WindowsMediaPlayer
{
    public static readonly string[] Packages = ["Majorsilence.Forms.Media", "Majorsilence.Forms.Media.Native"];

    public const string EngineWarning = "uses Windows Media Player: AxWindowsMediaPlayer is now the one in " +
        "Majorsilence.Forms.Media. Set an engine once at startup (MediaEngines.Default = new NativeMediaEngine ()). " +
        "Members it does not have fail to compile, and the non-visual WMPLib.WindowsMediaPlayer class has no " +
        "replacement";

    // The variables a file creates the control in: "this.x = new AxWMPLib.AxWindowsMediaPlayer ()", or VB's form.
    private static readonly Regex Created = new(
        @"(?i)\b(\w+)\s*=\s*new\s+(?:AxWMPLib\.)?AxWindowsMediaPlayer\b", RegexOptions.Compiled);

    public static bool IsUsed(string source) =>
        source.Contains("AxWMPLib", StringComparison.Ordinal) || source.Contains("WMPLib.", StringComparison.Ordinal);

    /// <summary>
    /// Removes the designer's <c>OcxState</c> assignments to the player: the ActiveX control's saved state, typed
    /// as <c>AxHost.State</c>, which has nothing to become.
    /// </summary>
    public static string RemoveOcxState(string source, Action<string> warn)
    {
        foreach (var name in Created.Matches(source).Select(m => m.Groups[1].Value).Distinct().ToList())
        {
            var assignment = new Regex($@"(?m)^[ \t]*(?:(?:this|Me)\.)?{Regex.Escape(name)}\.OcxState\s*=.*(?:\r?\n|$)");

            if (!assignment.IsMatch(source))
                continue;

            source = assignment.Replace(source, "");
            warn($"removed {name}.OcxState: set in code whatever was set in the control's property pages (URL, " +
                "settings, uiMode)");
        }

        return source;
    }

    /// <summary>Removes the project's references to the player's COM and interop assemblies.</summary>
    public static bool RemoveReferences(XElement root)
    {
        var references = root.Descendants()
            .Where(e => e.Name.LocalName is "COMReference" or "Reference" or "COMFileReference")
            .Where(e =>
            {
                var id = (e.Attribute("Include")?.Value ?? "").Split(',')[0].Trim();
                return id.Equals("WMPLib", StringComparison.OrdinalIgnoreCase)
                    || id.Equals("AxWMPLib", StringComparison.OrdinalIgnoreCase)
                    || id.Equals("Interop.WMPLib", StringComparison.OrdinalIgnoreCase)
                    || id.Equals("AxInterop.WMPLib", StringComparison.OrdinalIgnoreCase);
            })
            .ToList();

        foreach (var reference in references)
        {
            var parent = reference.Parent;
            reference.Remove();

            if (parent is not null && parent.Name.LocalName == "ItemGroup" && !parent.Elements().Any())
                parent.Remove();
        }

        return references.Count > 0;
    }
}
