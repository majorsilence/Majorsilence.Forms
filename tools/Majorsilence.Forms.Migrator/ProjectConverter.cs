using System.Xml.Linq;

namespace Majorsilence.Forms.Migrator;

/// <summary>
/// Rewrites an SDK-style <c>.csproj</c> so it targets Majorsilence.Forms instead of WinForms: it drops the
/// Windows-desktop opt-ins, retargets the framework, and wires in the Majorsilence.Forms references plus a
/// platform backend.
/// </summary>
internal static class ProjectConverter
{
    public sealed record Result(string Xml, bool Changed, IReadOnlyList<string> Warnings, IReadOnlyList<string> AddedPackages);

    /// <param name="centralPackageManagement">
    /// When true, the project is governed by a <c>Directory.Packages.props</c> with central management
    /// on, so added <c>PackageReference</c>s omit their <c>Version</c> (the version belongs in the props
    /// file). The added package ids are returned via <see cref="Result.AddedPackages"/> so the caller can
    /// pin their versions centrally.
    /// </param>
    /// <param name="addMajorsilenceReferences">
    /// Whether to add the <c>Majorsilence.Forms</c> + backend references. The migrator sets this false for
    /// a project that is neither a WinForms project nor contains any WinForms code, so non-UI projects in a
    /// solution aren't given a dependency they don't need.
    /// </param>
    public static Result Convert(string xml, MigrationOptions options, string projectDirectory,
        bool isVisualBasic = false, bool centralPackageManagement = false,
        IReadOnlyList<string>? removePackagePatterns = null, bool addMajorsilenceReferences = true)
    {
        var warnings = new List<string>();
        var addedPackages = new List<string>();
        XDocument doc;
        try
        {
            // Parse without preserving whitespace so the document re-serializes cleanly indented —
            // including any ItemGroup we inject — rather than leaving newly added nodes unformatted.
            doc = XDocument.Parse(xml);
        }
        catch (System.Xml.XmlException ex)
        {
            warnings.Add($"could not parse project XML ({ex.Message}); skipped");
            return new Result(xml, Changed: false, warnings, addedPackages);
        }

        var root = doc.Root;
        if (root is null || !string.Equals(root.Name.LocalName, "Project", StringComparison.Ordinal))
        {
            warnings.Add("not a recognizable MSBuild project; skipped");
            return new Result(xml, Changed: false, warnings, addedPackages);
        }

        // Majorsilence.Forms only supports SDK-style projects. A legacy project has no Sdk attribute.
        if (root.Attribute("Sdk") is null)
        {
            warnings.Add("legacy (non-SDK) project format — convert to SDK-style first; skipped");
            return new Result(xml, Changed: false, warnings, addedPackages);
        }

        var changed = false;

        // --dual-build keeps the project exactly as buildable-against-real-WinForms as it was: the point is
        // that only the source-level using/Imports get an #if MAJORSILENCE_FORMS toggle (see SourceConverter/
        // RoslynSourceConverter), while the project itself still has UseWindowsForms, its -windows TFM, and
        // its original WinForms-only packages available so that side of the #else branch actually compiles.
        // Not offered for VB: ApplyVisualBasicFixups' MyType=Empty switch turns off the VB WinForms
        // application framework outright (constructor, My.*, …), which can't be toggled by a preprocessor
        // symbol the same way a plain import can — VB projects fall back to the normal, non-dual-build
        // conversion below regardless of the option, with a warning explaining why.
        var dualBuild = options.DualBuild && !isVisualBasic;
        if (options.DualBuild && isVisualBasic)
            warnings.Add("--dual-build is not supported for Visual Basic projects yet (MyType=Empty and the " +
                "VB application framework can't be toggled via a preprocessor symbol) — converted normally, " +
                "same as without --dual-build");

        if (!dualBuild)
        {
            // The Windows-desktop SDK itself. Left in place it warns on every build of the converted
            // project, twice over: NETSDK1137 ("no longer necessary to use the
            // Microsoft.NET.Sdk.WindowsDesktop SDK") and, once UseWindowsForms is stripped just below,
            // NETSDK1106 ("requires UseWpf or UseWindowsForms"). Neither breaks the build, which is
            // exactly why they survive a migration and then follow the project around forever.
            var sdk = root.Attribute("Sdk");
            if (sdk is not null && sdk.Value.StartsWith("Microsoft.NET.Sdk.WindowsDesktop", StringComparison.OrdinalIgnoreCase))
            {
                sdk.Value = "Microsoft.NET.Sdk";
                changed = true;
            }

            // Strip the Windows-desktop opt-ins. UseWindowsForms/UseWPF pull in the Windows-only desktop
            // framework, which defeats the whole point of moving to a cross-platform stack.
            // ImportWindowsDesktopTargets is the same opt-in under its older name, and is easy to miss
            // because on its own it does not fail the build -- it imports the desktop targets, which then
            // warn NETSDK1106 ("requires UseWpf or UseWindowsForms") on every single build once the two
            // properties above have been removed.
            foreach (var prop in new[] { "UseWindowsForms", "UseWPF", "EnableWindowsTargeting", "ImportWindowsDesktopTargets" })
            {
                foreach (var el in root.Descendants().Where(e => e.Name.LocalName == prop).ToList())
                {
                    el.Remove();
                    changed = true;
                }
            }

            // Retarget the framework. WinForms projects pin a -windows TFM (e.g. net8.0-windows).
            if (options.TargetFramework is { } forcedTfm)
            {
                // Explicit --tfm: force the exact framework and collapse a plural list to it.
                foreach (var name in new[] { "TargetFramework", "TargetFrameworks" })
                {
                    foreach (var el in root.Descendants().Where(e => e.Name.LocalName == name).ToList())
                    {
                        if (!string.Equals(el.Value, forcedTfm, StringComparison.Ordinal))
                        {
                            el.Value = forcedTfm;
                            changed = true;
                        }
                        // Always normalize to the singular element name.
                        if (name == "TargetFrameworks")
                            el.Name = el.Name.Namespace + "TargetFramework";
                    }
                }
            }
            else
            {
                // Default: keep the project's .NET version, just drop the Windows desktop platform suffix
                // (net8.0-windows -> net8.0). A plural <TargetFrameworks> stays plural.
                if (TargetFrameworkRewriter.StripWindowsTargetFrameworks(root))
                    changed = true;
            }

            // Drop a WinForms FrameworkReference / Windows-desktop SDK reference if present.
            foreach (var fr in root.Descendants()
                         .Where(e => e.Name.LocalName == "FrameworkReference")
                         .Where(e => (e.Attribute("Include")?.Value ?? "").Contains("WindowsDesktop", StringComparison.OrdinalIgnoreCase))
                         .ToList())
            {
                fr.Remove();
                changed = true;
            }

            // Drop WinForms-only NuGet packages (Telerik UI for WinForms, DevExpress, …). Their vendor UI
            // suites map onto the Majorsilence.Forms.* compat layers (wired up via source rewrites / --map),
            // and the rest are Windows-desktop-only, so the original packages don't belong here.
            RemoveWinFormsPackages(root, removePackagePatterns ?? WinFormsPackages.DefaultPatterns, ref changed);
        }

        if (addMajorsilenceReferences)
        {
            AddReferences(root, options, projectDirectory, centralPackageManagement, ref changed, warnings, addedPackages);
            AddMediaPlayerReferences(root, options, projectDirectory, centralPackageManagement, ref changed, warnings, addedPackages);
        }

        AddDesktopSdkReplacementPackages(root, projectDirectory, centralPackageManagement, options, ref changed, addedPackages);

        AlignSharedPackageVersions(root, ref changed);
        if (addMajorsilenceReferences && options.Backend == Backend.Uno)
            WarnUnoAppHead(root, warnings);
        AddImplicitUsingReplacements(root, ref changed);

        if (dualBuild)
            AddDualBuildConstant(root, ref changed);

        if (isVisualBasic)
            ApplyVisualBasicFixups(root, ref changed, warnings);

        if (!changed)
            return new Result(xml, Changed: false, warnings, addedPackages);

        return new Result(doc.ToString(), Changed: true, warnings, addedPackages);
    }

    // Uno 7 builds an application only from an Uno.Sdk project (UNOB0029). The project is left as it is: the
    // new head also needs a global.json entry and a startup of its own, so the owner is told instead.
    private static void WarnUnoAppHead(XElement root, List<string> warnings)
    {
        var isApplication = root.Descendants().Any(e => e.Name.LocalName == "OutputType"
            && (e.Value.Trim().Equals("Exe", StringComparison.OrdinalIgnoreCase)
                || e.Value.Trim().Equals("WinExe", StringComparison.OrdinalIgnoreCase)));
        var sdk = root.Attribute("Sdk")?.Value ?? "";

        if (isApplication && !sdk.StartsWith("Uno.Sdk", StringComparison.OrdinalIgnoreCase))
            warnings.Add("Uno 7 builds an application only from an Uno.Sdk project (UNOB0029) — make this an " +
                "Uno.Sdk app head, or have one reference it; see docs/backends.md");
    }

    // VB WinForms projects lean on the "My" application framework (MyType=Windows/WindowsForms), which
    // drags in Microsoft.VisualBasic.Devices.Computer, WinForms.Form and ApplicationSettingsBase — none
    // of which exist cross-platform. Switching MyType to Empty turns that framework off.
    private static void ApplyVisualBasicFixups(XElement root, ref bool changed, List<string> warnings)
    {
        var ns = root.Name.Namespace;

        // 1. Force MyType=Empty (set the existing element, or add one to the first PropertyGroup).
        var myType = root.Descendants().FirstOrDefault(e => e.Name.LocalName == "MyType");
        if (myType is not null)
        {
            if (!string.Equals(myType.Value, "Empty", StringComparison.Ordinal))
            {
                myType.Value = "Empty";
                changed = true;
            }
        }
        else
        {
            var group = root.Elements(ns + "PropertyGroup").FirstOrDefault()
                ?? AddTo(root, new XElement(ns + "PropertyGroup"));
            group.Add(new XElement(ns + "MyType", "Empty"));
            changed = true;
        }

        // 2. The My Project designer files won't compile with MyType=Empty — exclude them.
        const string designerGlob = @"My Project\*.Designer.vb";
        var alreadyRemoved = root.Descendants()
            .Any(e => e.Name.LocalName == "Compile" && (e.Attribute("Remove")?.Value ?? "")
                .Contains("My Project", StringComparison.OrdinalIgnoreCase));
        if (!alreadyRemoved)
        {
            root.Add(new XElement(ns + "ItemGroup",
                new XElement(ns + "Compile", new XAttribute("Remove", designerGlob))));
            changed = true;
        }

        // 2b. My Project\Resources.resx backs classic My.Resources. The migrator generates a companion
        // My Project\Resources.vb that embeds the .resx content as a string literal and exposes typed
        // properties over it (see MyResourcesGenerator) — so the SDK's default EmbeddedResource glob,
        // which would otherwise compile the same .resx into a separate .resources binary nobody reads
        // (and fails outright on non-string entries without System.Resources.Extensions), needs to leave
        // it alone.
        const string myResourcesGlob = @"My Project\Resources.resx";
        var resourcesAlreadyRemoved = root.Descendants()
            .Any(e => e.Name.LocalName == "EmbeddedResource" && (e.Attribute("Remove")?.Value ?? "")
                .Contains("Resources.resx", StringComparison.OrdinalIgnoreCase));
        if (!resourcesAlreadyRemoved)
        {
            root.Add(new XElement(ns + "ItemGroup",
                new XElement(ns + "EmbeddedResource", new XAttribute("Remove", myResourcesGlob))));
            changed = true;
        }

        // 3. Rewrite project-level VB global imports (<Import Include="System.Windows.Forms" />).
        foreach (var import in root.Descendants().Where(e => e.Name.LocalName == "Import").ToList())
        {
            var includeAttr = import.Attribute("Include");
            if (includeAttr is null)
                continue;
            foreach (var (from, to) in NamespaceMap.NamespacePrefixes)
            {
                if (includeAttr.Value.Equals(from, StringComparison.Ordinal))
                {
                    includeAttr.Value = to;
                    changed = true;
                    break;
                }
            }
        }

        // 4. With MyType=Empty there is no auto-generated entry point — but only an executable needs one.
        //    Class libraries (the SDK default when <OutputType> is absent) have no entry point to lose,
        //    so warning about them is just noise.
        if (IsExecutable(root))
            warnings.Add("VB project: MyType=Empty removes the auto entry point — add a Module with " +
                "<STAThread> Sub Main calling Application.Run(...), set <StartupObject>, and ensure each " +
                "Form's constructor calls InitializeComponent()");
    }

    // An SDK project is an app only when OutputType is Exe/WinExe; absent OutputType defaults to a library.
    private static bool IsExecutable(XElement root)
    {
        var outputType = root.Descendants().FirstOrDefault(e => e.Name.LocalName == "OutputType")?.Value;
        return outputType is not null
            && (outputType.Equals("Exe", StringComparison.OrdinalIgnoreCase)
                || outputType.Equals("WinExe", StringComparison.OrdinalIgnoreCase));
    }

    private static XElement AddTo(XElement parent, XElement child)
    {
        parent.Add(child);
        return child;
    }

    // Propagates the MAJORSILENCE_FORMS MSBuild property (typically set in a repo-root
    // Directory.Build.props once a developer is ready to build against Majorsilence.Forms) into
    // DefineConstants, so the #if MAJORSILENCE_FORMS blocks SourceConverter/RoslynSourceConverter write
    // into --dual-build source files actually take effect. Left unset (the property's default state), the
    // condition is false and every wrapped import falls through to its #else branch — real WinForms.
    /// <summary>
    /// The namespaces the WinForms SDK used to import implicitly, restated for the plain SDK.
    /// </summary>
    /// <remarks>
    /// `&lt;UseWindowsForms&gt;true&lt;/UseWindowsForms&gt;` on the WindowsDesktop SDK adds System.Windows.Forms
    /// and System.Drawing to a project's implicit usings. Conversion moves the project to
    /// Microsoft.NET.Sdk, which does not -- so a project whose files never imported those namespaces
    /// explicitly, relying entirely on the implicit ones, loses every WinForms and drawing type at once.
    /// It shows up as hundreds of CS0246s on names as basic as Form and Color, in the projects that look
    /// cleanest. Restated as Using items so ImplicitUsings keeps doing the same job it did before.
    /// </remarks>
    private static readonly string[] ImplicitUsingReplacements =
    [
        "Majorsilence.Forms",
        "Majorsilence.Forms.Drawing",
        // Still System.Drawing: this fork keeps Color, Point, Rectangle and Size as the BCL types rather
        // than reintroducing its own, so the namespace the WinForms SDK imported is still the right one.
        "System.Drawing",
    ];

    private static void AddImplicitUsingReplacements(XElement root, ref bool changed)
    {
        var ns = root.Name.Namespace;

        // Only meaningful when the feature that provided them is on; a project with ImplicitUsings
        // disabled imports everything explicitly and needs nothing here.
        var enabled = root.Descendants(ns + "ImplicitUsings")
            .Any(e => string.Equals(e.Value?.Trim(), "enable", StringComparison.OrdinalIgnoreCase));
        if (!enabled)
            return;

        var existing = root.Descendants(ns + "Using")
            .Select(e => e.Attribute("Include")?.Value)
            .Where(v => v is not null)
            .ToHashSet(StringComparer.Ordinal);

        var missing = ImplicitUsingReplacements.Where(u => !existing.Contains(u)).ToList();
        if (missing.Count == 0)
            return;

        var group = AddTo(root, new XElement(ns + "ItemGroup"));
        foreach (var import in missing)
            group.Add(new XElement(ns + "Using", new XAttribute("Include", import)));

        changed = true;
    }

    private static void AddDualBuildConstant(XElement root, ref bool changed)
    {
        var ns = root.Name.Namespace;
        var already = root.Descendants().Any(e =>
            e.Name.LocalName == "DefineConstants"
            && (e.Value?.Contains(ConditionalImports.ConditionSymbol, StringComparison.Ordinal) ?? false));
        if (already)
            return;

        var group = root.Elements(ns + "PropertyGroup").FirstOrDefault()
            ?? AddTo(root, new XElement(ns + "PropertyGroup"));
        group.Add(new XElement(ns + "DefineConstants",
            new XAttribute("Condition", $"'$({ConditionalImports.ConditionSymbol})' == 'true'"),
            $"$(DefineConstants);{ConditionalImports.ConditionSymbol}"));
        changed = true;
    }

    /// <summary>
    /// The minimum versions of packages Majorsilence.Forms itself depends on.
    /// </summary>
    /// <remarks>
    /// A converted project that pins one of these LOWER than the library does is a NuGet downgrade
    /// error (NU1605), not a warning -- the build simply stops. SkiaSharp is the one that bites,
    /// because it is this library's renderer, so any project that also draws with Skia (a charting
    /// suite, say) carries its own pin and that pin is usually older. Raising rather than removing
    /// keeps the project's intent visible.
    /// <para>
    /// SkiaSharp's native libraries are packages of their own (<c>SkiaSharp.NativeAssets.Win32</c>, <c>.macOS</c>,
    /// <c>.Linux</c>, <c>.WebAssembly</c>, ...) and have to be the managed one's version, so every one of them
    /// takes SkiaSharp's floor. SkiaSharp itself asks for the Win32 and macOS ones at its own version: an older
    /// pin left on either is NU1605 again.
    /// </para>
    /// </remarks>
    private static readonly (string Package, string MinimumVersion)[] SharedPackageFloors =
    [
        ("SkiaSharp", SkiaSharpFloor),
        ("HarfBuzzSharp", "8.3.1.1"),
    ];

    private const string SkiaSharpFloor = "4.159.0";
    private const string SkiaSharpNativeAssetsPrefix = "SkiaSharp.NativeAssets.";

    internal static string? SharedPackageFloor(string package)
    {
        if (package.StartsWith(SkiaSharpNativeAssetsPrefix, StringComparison.OrdinalIgnoreCase))
            return SkiaSharpFloor;

        foreach (var (shared, floor) in SharedPackageFloors)
        {
            if (string.Equals(package, shared, StringComparison.OrdinalIgnoreCase))
                return floor;
        }

        return null;
    }

    private static void AlignSharedPackageVersions(XElement root, ref bool changed)
    {
        foreach (var reference in root.Descendants().Where(e => e.Name.LocalName == "PackageReference").ToList())
        {
            var include = reference.Attribute("Include")?.Value;
            // VersionOverride is how a project under central package management pins its own.
            var version = reference.Attribute("Version") ?? reference.Attribute("VersionOverride");
            if (include is null || version is null)
                continue;

            if (SharedPackageFloor(include) is { } floor
                && System.Version.TryParse(version.Value, out var pinned)
                && System.Version.TryParse(floor, out var minimum)
                && pinned < minimum)
            {
                version.Value = floor;
                changed = true;
            }
        }
    }

    /// <summary>
    /// Packages the Windows Desktop SDK supplied implicitly, which a converted project must now name.
    /// </summary>
    /// <remarks>
    /// Dropping <c>UseWindowsForms</c> and the <c>-windows</c> TFM also drops the WindowsDesktop
    /// framework reference — and with it assemblies that are perfectly cross-platform when referenced as
    /// packages. <c>System.Configuration.ConfigurationManager</c> is the one that bites: every
    /// designer-generated <c>Settings.Designer.cs</c> derives from
    /// <c>ApplicationSettingsBase</c>, so a project with an application-settings file goes from building
    /// to hundreds of CS1069s, all of them saying "add a reference to this assembly".
    ///
    /// Keyed off the source actually using the namespace, so a project without settings does not gain a
    /// dependency it never asked for.
    /// </remarks>
    private static readonly (string Namespace, string Package, string Version)[] DesktopSdkReplacements =
    [
        ("System.Configuration", "System.Configuration.ConfigurationManager", "9.0.0"),
        // Runtime code generation: in the framework on .NET Framework, a package on modern .NET. Pinned
        // to the 10.x band because its usual companions (System.Management, for one) depend on 10.0.0,
        // and a lower pin here is a downgrade error rather than a warning.
        ("System.CodeDom", "System.CodeDom", "10.0.0"),
    ];

    private static void AddDesktopSdkReplacementPackages(XElement root, string projectDirectory,
        bool centralPackageManagement, MigrationOptions options, ref bool changed, List<string> addedPackages)
    {
        var ns = root.Name.Namespace;
        var itemGroup = new XElement(ns + "ItemGroup");

        foreach (var (usedNamespace, package, version) in DesktopSdkReplacements)
        {
            if (ReferenceAlreadyPresent(root, package))
                continue;

            if (!ProjectSourceUsesNamespace(projectDirectory, usedNamespace))
                continue;

            var packageRef = new XElement(ns + "PackageReference", new XAttribute("Include", package));
            if (!centralPackageManagement)
                packageRef.Add(new XAttribute("Version", version));

            itemGroup.Add(packageRef);
            addedPackages.Add(package);
            changed = true;
        }

        if (itemGroup.HasElements)
            root.Add(itemGroup);
    }

    // A cheap textual scan of the project's own folder: enough to tell "this project has settings" from
    // "this one does not", without loading the project or resolving symbols.
    private static bool ProjectSourceUsesNamespace(string projectDirectory, string usedNamespace)
    {
        if (!Directory.Exists(projectDirectory))
            return false;

        foreach (var file in Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            if (File.ReadAllText(file).Contains(usedNamespace, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    // A project that uses Windows Media Player trades its COM references for the media packages.
    private static void AddMediaPlayerReferences(XElement root, MigrationOptions options, string projectDirectory,
        bool centralPackageManagement, ref bool changed, List<string> warnings, List<string> addedPackages)
    {
        var referenced = WindowsMediaPlayer.RemoveReferences(root);
        changed |= referenced;

        if (!referenced && !ProjectSourceUsesNamespace(projectDirectory, "WMPLib"))
            return;

        var ns = root.Name.Namespace;
        var itemGroup = new XElement(ns + "ItemGroup");

        foreach (var package in WindowsMediaPlayer.Packages)
        {
            if (ReferenceAlreadyPresent(root, package))
                continue;

            if (options.ReferenceMode == ReferenceMode.Package)
            {
                var reference = new XElement(ns + "PackageReference", new XAttribute("Include", package));
                if (!centralPackageManagement)
                    reference.Add(new XAttribute("Version", options.PackageVersion));
                itemGroup.Add(reference);
                addedPackages.Add(package);
            }
            else
            {
                itemGroup.Add(new XElement(ns + "ProjectReference",
                    new XAttribute("Include", RelativeProjectPath(package, projectDirectory, options, warnings))));
            }

            changed = true;
        }

        if (itemGroup.HasElements)
        {
            root.Add(itemGroup);
            warnings.Add(WindowsMediaPlayer.EngineWarning);
        }
    }

    private static void AddReferences(XElement root, MigrationOptions options, string projectDirectory,
        bool centralPackageManagement, ref bool changed, List<string> warnings, List<string> addedPackages)
    {
        var ns = root.Name.Namespace;
        var backendCore = options.Backend switch
        {
            Backend.Avalonia => "Majorsilence.Forms.Avalonia",
            Backend.Uno => "Majorsilence.Forms.Uno",
            Backend.Headless => "Majorsilence.Forms.Headless",
            _ => "Majorsilence.Forms.Avalonia",
        };
        // --shims swaps both packages for the generated System.Windows.Forms builds of them
        // (tools/CompatSync): the namespaces stay as written and resolve against those, in C# and Visual
        // Basic. They are standalone copies, not add-ons, so Majorsilence.Forms itself is not referenced
        // alongside. Only the Avalonia backend has such a build so far.
        if (options.Shims && options.Backend != Backend.Avalonia)
            warnings.Add($"--shims: there is no System.Windows.Forms build of the {options.Backend} backend yet, so " +
                "the Avalonia one was referenced instead; reference the backend you want once it exists.");

        var packages = options.Shims
            ? new[] { "Majorsilence.Forms.WinFormsShims.Compat", "Majorsilence.Forms.WinFormsShims.Compat.Avalonia" }
            : new[] { "Majorsilence.Forms", backendCore };

        // Code that draws with SkiaSharp itself -- an SKControl from SkiaSharp.Views (whose package was just removed),
        // Graphics.FromCanvas, any SKCanvas -- needs the package that holds the SkiaSharp surface: the core exposes no
        // SkiaSharp type (#686), and once that work is finished it will not bring SkiaSharp in either.
        if (ProjectSourceUsesNamespace(projectDirectory, "SkiaSharp"))
            packages = [.. packages, options.Shims ? "Majorsilence.Forms.WinFormsShims.Compat.Skia" : "Majorsilence.Forms.Skia"];

        var itemGroup = new XElement(ns + "ItemGroup");

        foreach (var pkg in packages)
        {
            if (ReferenceAlreadyPresent(root, pkg))
                continue;

            if (options.ReferenceMode == ReferenceMode.Package)
            {
                var packageRef = new XElement(ns + "PackageReference", new XAttribute("Include", pkg));
                // Under central package management the version is pinned in Directory.Packages.props,
                // and a Version here would be a build error (NU1008) — omit it and report the package
                // so the caller can add the central <PackageVersion> entry.
                if (!centralPackageManagement)
                    packageRef.Add(new XAttribute("Version", options.PackageVersion));
                itemGroup.Add(packageRef);
                addedPackages.Add(pkg);
            }
            else
            {
                var relative = RelativeProjectPath(pkg, projectDirectory, options, warnings);
                itemGroup.Add(new XElement(ns + "ProjectReference",
                    new XAttribute("Include", relative)));
            }
            changed = true;
        }

        if (itemGroup.HasElements)
            root.Add(itemGroup);
    }

    // Removes every <PackageReference> (and any matching <PackageVersion>, for central package
    // management) whose id matches a WinForms-only pattern, tidying up any ItemGroup it empties out.
    private static void RemoveWinFormsPackages(XElement root, IReadOnlyList<string> patterns, ref bool changed)
    {
        if (patterns.Count == 0)
            return;

        var toRemove = root.Descendants()
            .Where(e => e.Name.LocalName is "PackageReference" or "PackageVersion")
            .Where(e =>
            {
                var id = e.Attribute("Include")?.Value ?? e.Attribute("Update")?.Value;
                return id is not null && WinFormsPackages.IsMatch(id, patterns);
            })
            .ToList();

        foreach (var el in toRemove)
        {
            var parent = el.Parent;
            el.Remove();
            changed = true;
            // Don't leave an empty <ItemGroup> behind once its last reference is gone.
            if (parent is not null && parent.Name.LocalName == "ItemGroup" && !parent.Elements().Any())
                parent.Remove();
        }
    }

    private static bool ReferenceAlreadyPresent(XElement root, string id) =>
        root.Descendants()
            .Where(e => e.Name.LocalName is "PackageReference" or "ProjectReference")
            .Any(e =>
            {
                var include = e.Attribute("Include")?.Value ?? "";
                return include.Equals(id, StringComparison.OrdinalIgnoreCase)
                    || include.EndsWith($"{id}.csproj", StringComparison.OrdinalIgnoreCase);
            });

    private static string RelativeProjectPath(string projectName, string projectDirectory, MigrationOptions options, List<string> warnings)
    {
        var repoRoot = options.RepoRoot ?? Directory.GetCurrentDirectory();
        var target = Path.Combine(repoRoot, "src", projectName, $"{projectName}.csproj");
        if (!File.Exists(target))
            warnings.Add($"project reference target not found: {target}");

        var relative = Path.GetRelativePath(projectDirectory, target);
        // Use Windows-style separators in the csproj for portability with VS on Windows.
        return relative.Replace('/', '\\');
    }
}
