using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace Majorsilence.Forms.Tests;

// Guardrails for issue #686, which moves every SkiaSharp dependency into Majorsilence.Forms.Drawing.Common.
// Two checked-in lists pin where Skia is today, so each stage can only shrink them:
//
//  - SkiaPackageAllowlist.txt: every project that references a Skia-family package directly
//    (SkiaSharp*, HarfBuzzSharp*, Topten.RichTextKit, Avalonia.Skia, Uno's Skia runtime). A project that
//    gains one fails here; that is the "architecture test" the issue asks for.
//  - SkiaUsageInventory.txt: which SK* types each project's source names. A project can use SkiaSharp
//    without referencing it (it flows in through Majorsilence.Forms), so package references alone would
//    miss most of the coupling the epic is removing.
//
// Both scan source, not built assemblies, so every leg reports the same thing: the Windows-only projects
// compile to empty placeholders on Linux and the mobile heads are not built at all.
//
// An allowlist entry can carry a "-- reason" note (kept when regenerating) for a documented exception.
// Regenerate both lists with MAJORSILENCE_WRITE_SKIA_BASELINE=1.
public class SkiaIsolationGuardrailTests
{
    internal const string PackageAllowlistFileName = "SkiaPackageAllowlist.txt";
    internal const string UsageInventoryFileName = "SkiaUsageInventory.txt";
    internal const string PublicSurfaceFileName = "SkiaPublicSurface.txt";
    private const string WriteVariable = "MAJORSILENCE_WRITE_SKIA_BASELINE";

    [Fact]
    public void OnlyAllowlistedProjectsReferenceSkiaPackages ()
    {
        Check (PackageAllowlistFileName, SkiaSourceScanner.PackageReferences (SkiaSourceScanner.RepoRoot ()), [
            "# Projects allowed to reference a Skia-family package directly (issue #686). Format:",
            "#   <project file>: <package id>",
            "# The epic shrinks this to Majorsilence.Forms.Drawing.Common plus documented exceptions; give an",
            "# exception a trailing \"-- reason\" note, which regeneration keeps.",
            $"# Regenerate with {WriteVariable}=1.",
        ], "references a Skia-family package. Draw through Majorsilence.Forms.Drawing.Common instead, or, if this is a documented exception");
    }

    // The epic's end state (Stage 6): Drawing.Common is the Skia home, and every other project that references a
    // Skia-family package is an exception someone wrote down, so a new one cannot be waved through by regenerating.
    [Fact]
    public void EveryAllowlistedProjectOutsideDrawingCommonSaysWhy ()
    {
        var unexplained = StubSurfaceScanner.ReadBaseline (StubSurfaceScanner.LocateBaseline (PackageAllowlistFileName))
            .Where (l => !l.StartsWith ("src/Majorsilence.Forms.Drawing.Common/", StringComparison.Ordinal))
            .Where (l => l.Split (" --", StringSplitOptions.None) is not [_, { } reason] || reason.Trim ().Length == 0)
            .ToList ();

        Assert.True (unexplained.Count == 0,
            $"Entries in {PackageAllowlistFileName} with no \"-- reason\" note. Draw through Majorsilence.Forms.Drawing.Common "
            + "instead, or document the exception:\n  " + string.Join ("\n  ", unexplained));
    }

    [Fact]
    public void SkiaTypeUsageMatchesTheInventory ()
    {
        Check (UsageInventoryFileName, SkiaSourceScanner.TypeUsage (SkiaSourceScanner.RepoRoot ()), [
            "# The SK* types each project's source names, comments excluded (issue #686). Drawing.Common and its",
            "# tests, where Skia is meant to live, are left out. Format:",
            "#   <project folder>: <type>",
            "# Each stage of the epic should remove lines here, never add them.",
            $"# Regenerate with {WriteVariable}=1.",
        ], "names a SkiaSharp type it did not use before. Use the Drawing.Common types instead, or, if the use is deliberate");
    }

    // The public break (Stage 4) is measured on the built core rather than its source: a member is part of the
    // break when an application can see a SkiaSharp or RichTextKit type in its signature, whatever the file says.
    [Fact]
    public void PublicSkiaSurfaceMatchesTheBaseline ()
    {
        Check (PublicSurfaceFileName, SkiaPublicSurfaceScanner.Scan (typeof (Control).Assembly), [
            "# Public and protected members of Majorsilence.Forms whose signature names a SkiaSharp, HarfBuzzSharp",
            "# or Topten.RichTextKit type (issue #686, Stage 4). The epic empties this list; each line is one member",
            "# an application can still reach Skia through. Format:",
            "#   <declaring type>.<member>: <first Skia type in its signature>",
            $"# Regenerate with {WriteVariable}=1.",
        ], "exposes a Skia type in the core's public API. Take or return the System.Drawing type instead, or, if it must");
    }

    private static void Check (string fileName, IReadOnlyList<string> actual, string[] header, string addedAdvice)
    {
        var path = StubSurfaceScanner.LocateBaseline (fileName);

        if (Environment.GetEnvironmentVariable (WriteVariable) == "1") {
            StubSurfaceScanner.WriteBaseline (path, header, actual);
            return;
        }

        var baseline = StubSurfaceScanner.ReadBaseline (path)
            .Select (l => l.Split (" --", StringSplitOptions.None)[0].Trim ())
            .ToList ();

        var added = actual.Except (baseline).ToList ();
        var removed = baseline.Except (actual).ToList ();

        Assert.True (added.Count == 0,
            $"New entries for {fileName}: each {addedAdvice}, regenerate with {WriteVariable}=1:\n  " +
            string.Join ("\n  ", added));

        // The point of the lists is that they shrink; a stale line would let the dependency come back unseen.
        Assert.True (removed.Count == 0,
            $"{removed.Count} entry/entries in {fileName} are gone. Good: regenerate with {WriteVariable}=1 so they " +
            "cannot come back unnoticed:\n  " + string.Join ("\n  ", removed));
    }
}

internal static class SkiaPublicSurfaceScanner
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
        | BindingFlags.Static | BindingFlags.DeclaredOnly;

    internal static List<string> Scan (Assembly assembly)
    {
        var lines = new SortedSet<string> (StringComparer.Ordinal);

        foreach (var type in assembly.GetTypes ().Where (IsVisible)) {
            var name = type.FullName ?? type.Name;

            if (type.BaseType is { } baseType && SkiaType (baseType) is { } inherited)
                lines.Add ($"{name}: {inherited}");
            foreach (var iface in type.GetInterfaces ())
                if (SkiaType (iface) is { } implemented)
                    lines.Add ($"{name}: {implemented}");

            foreach (var member in type.GetMembers (Declared)) {
                var found = member switch {
                    FieldInfo f when f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly => SkiaType (f.FieldType),
                    PropertyInfo p when Visible (p.GetMethod) || Visible (p.SetMethod)
                        => SkiaType (p.PropertyType) ?? First (p.GetIndexParameters ().Select (i => i.ParameterType)),
                    EventInfo e when Visible (e.AddMethod) => SkiaType (e.EventHandlerType!),
                    MethodBase m when !m.IsSpecialName || m is ConstructorInfo
                        => Visible (m) ? First (Signature (m)) : null,
                    _ => null,
                };
                if (found is not null)
                    lines.Add ($"{name}.{(member is ConstructorInfo ? "ctor" : member.Name)}: {found}");
            }
        }

        return [.. lines];
    }

    private static IEnumerable<Type> Signature (MethodBase method)
    {
        if (method is MethodInfo info)
            yield return info.ReturnType;
        foreach (var parameter in method.GetParameters ())
            yield return parameter.ParameterType;
    }

    private static bool IsVisible (Type type)
    {
        for (var t = type; t is not null; t = t.DeclaringType)
            if (!(t.IsPublic || t.IsNestedPublic || t.IsNestedFamily || t.IsNestedFamORAssem))
                return false;
        return true;
    }

    private static bool Visible (MethodBase? m) => m is not null && (m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly);

    private static string? First (IEnumerable<Type> types)
    {
        foreach (var type in types)
            if (SkiaType (type) is { } found)
                return found;
        return null;
    }

    // Unwraps arrays, by-refs, pointers and generic arguments: List<SKColor> exposes SKColor as surely as SKColor does.
    private static string? SkiaType (Type type)
    {
        if (type.HasElementType)
            return SkiaType (type.GetElementType ()!);
        if (type.IsGenericType && !type.IsGenericTypeDefinition)
            foreach (var argument in type.GetGenericArguments ())
                if (SkiaType (argument) is { } found)
                    return found;

        var assembly = type.Assembly.GetName ().Name ?? "";
        return assembly.StartsWith ("SkiaSharp", StringComparison.Ordinal)
            || assembly.StartsWith ("HarfBuzzSharp", StringComparison.Ordinal)
            || assembly.StartsWith ("Topten.RichTextKit", StringComparison.Ordinal)
            ? type.Name
            : null;
    }
}

internal static class SkiaSourceScanner
{
    // Folders that hold copies of the real source (CompatSync output, agent worktrees) or build output.
    private static readonly HashSet<string> skipped_folders = new (StringComparer.OrdinalIgnoreCase) {
        ".git", ".claude", ".vs", "bin", "obj", "generated", "node_modules", "artifacts", "nupkg", "sample-out",
    };

    // Where SkiaSharp is meant to live once the epic is done; their SK* use is the point, not coupling.
    private static readonly HashSet<string> skia_homes = new (StringComparer.Ordinal) {
        "src/Majorsilence.Forms.Drawing.Common",
        "tests/Majorsilence.Forms.Drawing.Common.Tests",
    };

    private static readonly Regex skia_package = new (@"skia|harfbuzz|richtextkit", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // SkiaSharp's public types are all SK + a capitalised word (SKPaint, SKXamlCanvas). Requiring a lower-case
    // letter third keeps out constants such as SKIP.
    private static readonly Regex skia_type = new (@"\bSK[A-Z][a-z]\w*", RegexOptions.CultureInvariant);

    private static readonly Regex xml_comment = new (@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant);
    private static readonly Regex package_reference = new (@"<PackageReference\b[^>]*?\b(?:Include|Update)=""([^""]+)""", RegexOptions.CultureInvariant);

    private static readonly Regex cs_comment = new (@"/\*.*?\*/|//[^\n]*", RegexOptions.Singleline | RegexOptions.CultureInvariant);
    private static readonly Regex vb_comment = new (@"'[^\n]*", RegexOptions.CultureInvariant);

    internal static string RepoRoot ()
    {
        for (var dir = new DirectoryInfo (AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists (Path.Combine (dir.FullName, "Majorsilence.Forms.slnx")))
                return dir.FullName;

        throw new DirectoryNotFoundException ("No Majorsilence.Forms.slnx above " + AppContext.BaseDirectory);
    }

    internal static List<string> PackageReferences (string root)
    {
        var entries = new SortedSet<string> (StringComparer.Ordinal);

        foreach (var project in Files (root).Where (IsProject)) {
            // Read as text, not XML: a few tracked project files (the template heads) hold comments that
            // XmlReader rejects ("--" inside a comment) and that MSBuild accepts.
            var text = xml_comment.Replace (File.ReadAllText (project), "");
            foreach (Match match in package_reference.Matches (text)) {
                var id = match.Groups[1].Value;
                if (skia_package.IsMatch (id))
                    entries.Add ($"{Relative (root, project)}: {id}");
            }
        }

        return [.. entries];
    }

    internal static List<string> TypeUsage (string root)
    {
        var all = Files (root).ToList ();

        // Longest first, so a file belongs to the innermost project folder that contains it.
        var projects = all.Where (IsProject)
            .Select (p => Path.GetDirectoryName (p)! + Path.DirectorySeparatorChar)
            .Distinct (StringComparer.Ordinal)
            .OrderByDescending (d => d.Length)
            .ToList ();

        var entries = new SortedSet<string> (StringComparer.Ordinal);

        foreach (var file in all) {
            var vb = file.EndsWith (".vb", StringComparison.OrdinalIgnoreCase);
            if (!vb && !file.EndsWith (".cs", StringComparison.OrdinalIgnoreCase))
                continue;

            var owner = projects.FirstOrDefault (d => file.StartsWith (d, StringComparison.Ordinal));
            if (owner is null || skia_homes.Contains (Relative (root, owner.TrimEnd (Path.DirectorySeparatorChar))))
                continue;

            var text = (vb ? vb_comment : cs_comment).Replace (File.ReadAllText (file), "");
            foreach (Match match in skia_type.Matches (text))
                entries.Add ($"{Relative (root, owner.TrimEnd (Path.DirectorySeparatorChar))}: {match.Value}");
        }

        return [.. entries];
    }

    private static bool IsProject (string path)
        => path.EndsWith (".csproj", StringComparison.OrdinalIgnoreCase) || path.EndsWith (".vbproj", StringComparison.OrdinalIgnoreCase);

    private static string Relative (string root, string path)
        => Path.GetRelativePath (root, path).Replace ('\\', '/');

    private static IEnumerable<string> Files (string root)
    {
        var pending = new Stack<string> ();
        pending.Push (root);

        while (pending.Count > 0) {
            var dir = pending.Pop ();

            foreach (var file in Directory.EnumerateFiles (dir))
                yield return file;

            foreach (var sub in Directory.EnumerateDirectories (dir))
                if (!skipped_folders.Contains (Path.GetFileName (sub)))
                    pending.Push (sub);
        }
    }
}
