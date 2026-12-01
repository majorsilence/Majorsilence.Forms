using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Majorsilence.Forms.Printing
{
    // What a printer can do, as CUPS reports it on macOS and Linux: through its library (LibCups) where
    // that loads, else from what `lpoptions -p NAME -l` prints. On Windows, as its driver reports it
    // through DeviceCapabilities (WinSpool).
    // PrinterSettings answered these from fixed lists, so a page-setup dialog offered A3 to a label printer
    // and CanDuplex was false on every printer there is.
    internal static partial class NativePrinting
    {
        // Test seam, as the launcher's: what lpoptions printed for the named printer.
        internal static Func<string, string>? DefaultCapabilityQuery;

        private static readonly System.Threading.AsyncLocal<Func<string, string>?> scoped_capabilities = new ();

        internal static Func<string, string>? CapabilityQueryOverride {
            get => scoped_capabilities.Value ?? DefaultCapabilityQuery;
            set => scoped_capabilities.Value = value;
        }

        // A driver is not swapped under a running application; one lpoptions run per printer per process.
        private static readonly ConcurrentDictionary<string, PrinterCapabilities> system_capabilities = new ();

        /// <summary>The named printer's capabilities; <see cref="PrinterCapabilities.Unknown"/> when it has
        /// no name or the system cannot say.</summary>
        internal static PrinterCapabilities CapabilitiesOf (string printer)
        {
            if (string.IsNullOrEmpty (printer))
                return PrinterCapabilities.Unknown;

            if (CapabilityQueryOverride is { } query)
                return ParseCapabilities (query (printer));

            if (OperatingSystemCompat.IsWindows ())
                return system_capabilities.GetOrAdd (printer, WinSpool.Capabilities);

            if (!OperatingSystemCompat.IsLinux () && !OperatingSystemCompat.IsMacOS ())
                return PrinterCapabilities.Unknown;

            return system_capabilities.GetOrAdd (printer, name => {
#if !NETSTANDARD2_0
                if (LibCups.Capabilities (name) is { } reported)
                    return reported;
#endif

                // Without the library: lpoptions prints one line per driver option --
                // "PageSize/Media Size: *Letter Legal A4" -- with the default choice starred.
                return ParseCapabilities (RunCupsTool ("lpoptions", "-p", name, "-l"));
            });
        }

        internal sealed class PrinterCapabilities
        {
            internal static readonly PrinterCapabilities Unknown = new ();

            /// <summary>The papers the printer takes.</summary>
            internal List<PaperSize> PaperSizes { get; } = new ();

            /// <summary>For each of <see cref="PaperSizes"/>, the keyword the <c>media</c> job option takes
            /// for it -- the paper's name is the one a person reads, where the library gives one.</summary>
            internal List<string> MediaKeywords { get; } = new ();

            internal List<PaperSource> PaperSources { get; } = new ();

            internal List<PrinterResolution> Resolutions { get; } = new ();

            internal bool CanDuplex { get; set; }

            /// <summary>Null when the driver has no colour option, which says nothing either way.</summary>
            internal bool? SupportsColor { get; set; }

            /// <summary>How many copies the driver makes of a job by itself (Windows); more are sent again.</summary>
            internal int MaximumCopies { get; set; } = 1;

            /// <summary>Whether the driver collates the copies it makes (Windows).</summary>
            internal bool CanCollate { get; set; }
        }

        private static readonly char[] choice_separators = { ' ', '\t', '\r' };

        internal static PrinterCapabilities ParseCapabilities (string output)
        {
            var capabilities = new PrinterCapabilities ();

            foreach (var raw in output.Split ('\n')) {
                var colon = raw.IndexOf (':');

                if (colon < 0)
                    continue;

                // "PageSize/Media Size": the keyword, then the label a person reads.
                var keyword = raw.Substring (0, colon).Split ('/')[0].Trim ();
                var choices = raw.Substring (colon + 1).Split (choice_separators, StringSplitOptions.RemoveEmptyEntries);

                switch (keyword) {
                case "PageSize":
                    foreach (var choice in choices) {
                        if (PaperFor (choice.TrimStart ('*')) is { } paper) {
                            capabilities.PaperSizes.Add (paper);
                            capabilities.MediaKeywords.Add (paper.PaperName);
                        }
                    }

                    break;
                case "InputSlot":
                    foreach (var choice in choices) {
                        var name = choice.TrimStart ('*');
                        capabilities.PaperSources.Add (new PaperSource { SourceName = name, Kind = SourceKindFor (name) });
                    }

                    break;
                case "Duplex":
                    capabilities.CanDuplex = choices.Any (choice
                        => !string.Equals (choice.TrimStart ('*'), "None", StringComparison.OrdinalIgnoreCase));
                    break;
                case "ColorModel":
                    capabilities.SupportsColor = choices.Any (choice => !IsMonochrome (choice));
                    break;
                case "Resolution":
                    foreach (var choice in choices) {
                        if (ResolutionFor (choice.TrimStart ('*')) is { } resolution)
                            capabilities.Resolutions.Add (resolution);
                    }

                    break;
                }
            }

            return capabilities;
        }

        // Gray, Grayscale, KGray, FastGray, Gray16, Black, Mono: the names drivers give a one-ink mode.
        private static bool IsMonochrome (string choice)
        {
            // Lowered rather than compared ignoring case: netstandard2.0 has no Contains taking a comparison.
            var name = choice.ToLowerInvariant ();
            return name.Contains ("gray") || name.Contains ("black") || name.Contains ("mono");
        }

        // A driver's spellings (lpoptions) and IPP's media-source keywords (the library).
        internal static PaperSourceKind SourceKindFor (string name) => name.ToLowerInvariant () switch {
            // "Default" is how a Brother driver spells letting the printer pick the tray.
            "auto" or "automatic" or "default" => PaperSourceKind.AutomaticFeed,
            "manual" or "manualfeed" => PaperSourceKind.Manual,
            "envelope" => PaperSourceKind.Envelope,
            "upper" or "top" => PaperSourceKind.Upper,
            "middle" => PaperSourceKind.Middle,
            "lower" or "bottom" => PaperSourceKind.Lower,
            "cassette" => PaperSourceKind.Cassette,
            "largecapacity" or "large-capacity" => PaperSourceKind.LargeCapacity,
            _ => PaperSourceKind.Custom,
        };

        // "600dpi" or "300x600dpi".
        private static PrinterResolution? ResolutionFor (string choice)
        {
            if (!choice.EndsWith ("dpi", StringComparison.OrdinalIgnoreCase))
                return null;

            var parts = choice.Substring (0, choice.Length - 3).Split ('x');

            if (parts.Length is < 1 or > 2
                || !int.TryParse (parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var x))
                return null;

            var y = x;

            if (parts.Length == 2 && !int.TryParse (parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out y))
                return null;

            return new PrinterResolution { X = x, Y = y, Kind = PrinterResolutionKind.Custom };
        }

        // The PPD keywords for the papers a driver commonly lists, in hundredths of an inch (the Adobe PPD
        // specification's standard page size names). lpoptions gives the keyword and no dimensions.
        private static readonly Dictionary<string, (int Width, int Height, PaperKind Kind)> known_papers
            = new (StringComparer.OrdinalIgnoreCase) {
                ["Letter"] = (850, 1100, PaperKind.Letter),
                ["Legal"] = (850, 1400, PaperKind.Legal),
                ["Tabloid"] = (1100, 1700, PaperKind.Tabloid),
                ["Ledger"] = (1700, 1100, PaperKind.Ledger),
                ["Executive"] = (725, 1050, PaperKind.Executive),
                ["Statement"] = (550, 850, PaperKind.Statement),
                ["A2"] = (1654, 2339, PaperKind.A2),
                ["A3"] = (1169, 1654, PaperKind.A3),
                ["A4"] = (827, 1169, PaperKind.A4),
                ["A5"] = (583, 827, PaperKind.A5),
                ["A6"] = (413, 583, PaperKind.A6),
                ["B4"] = (1012, 1433, PaperKind.B4),
                ["B5"] = (717, 1012, PaperKind.B5),
                ["Env10"] = (413, 950, PaperKind.Number10Envelope),
                ["EnvDL"] = (433, 866, PaperKind.DLEnvelope),
                ["EnvC5"] = (638, 902, PaperKind.C5Envelope),
                ["EnvMonarch"] = (388, 750, PaperKind.MonarchEnvelope),
                ["EnvISOB5"] = (693, 984, PaperKind.B5Envelope),
            };

        // "4x6": inches, as a driver names a photo paper. "iso_a4_210x297mm", "na_index-4x6_4x6in": the
        // self-describing names a driverless (IPP Everywhere / AirPrint) queue uses.
        private static readonly Regex inch_paper = new (@"^(\d+(?:\.\d+)?)x(\d+(?:\.\d+)?)$", RegexOptions.CultureInvariant);

        private static readonly Regex described_paper
            = new (@"_(\d+(?:\.\d+)?)x(\d+(?:\.\d+)?)(mm|in)$", RegexOptions.CultureInvariant);

        // Null for a name whose size cannot be told -- "Custom.WIDTHxHEIGHT", or a borderless variant such
        // as "A4.Fullbleed", which is the same sheet as the A4 already listed.
        internal static PaperSize? PaperFor (string keyword)
        {
            if (known_papers.TryGetValue (keyword, out var known))
                return new PaperSize (keyword, known.Width, known.Height) { Kind = known.Kind };

            var inches = inch_paper.Match (keyword);

            if (inches.Success)
                return Sized (keyword, inches.Groups[1].Value, inches.Groups[2].Value, 100m);

            var described = described_paper.Match (keyword);

            if (described.Success)
                return Sized (keyword, described.Groups[1].Value, described.Groups[2].Value,
                    described.Groups[3].Value == "mm" ? 100m / 25.4m : 100m);

            return null;
        }

        private static PaperSize Sized (string keyword, string width, string height, decimal hundredths_per_unit)
        {
            var w = (int) Math.Round (decimal.Parse (width, CultureInfo.InvariantCulture) * hundredths_per_unit, MidpointRounding.AwayFromZero);
            var h = (int) Math.Round (decimal.Parse (height, CultureInfo.InvariantCulture) * hundredths_per_unit, MidpointRounding.AwayFromZero);
            return Named (keyword, w, h);
        }

        // A paper the library reports: its dimensions in hundredths of a millimetre. A driver rounds those
        // through whole points (A4 arrives as 209.9mm), so a sheet within a hundredth of an inch of a
        // standard one is that one, by its usual name and exact size; the name given is for the rest.
        internal static PaperSize PaperOf (string name, int width, int length)
        {
            var w = (int) Math.Round (width / 25.4m, MidpointRounding.AwayFromZero);
            var h = (int) Math.Round (length / 25.4m, MidpointRounding.AwayFromZero);

            foreach (var known in known_papers) {
                if (Math.Abs (known.Value.Width - w) <= 1 && Math.Abs (known.Value.Height - h) <= 1)
                    return new PaperSize (known.Key, known.Value.Width, known.Value.Height) { Kind = known.Value.Kind };
            }

            return Named (name, w, h);
        }

        private static PaperSize Named (string name, int w, int h)
        {
            var kind = known_papers.Values.FirstOrDefault (paper => paper.Width == w && paper.Height == h).Kind;
            return new PaperSize (name, w, h) { Kind = kind };
        }

        // The keyword of the printer's paper that is this page's sheet, null when it lists none such.
        private static string? MediaFor (PrinterSettings settings, PageSettings page)
            => MediaFor (CapabilitiesOf (settings.PrinterName), page);

        internal static string? MediaFor (PrinterCapabilities capabilities, PageSettings page)
        {
            // PaperWidth/PaperHeight describe the sheet; Landscape turns the drawing, not the paper.
            for (var index = 0; index < capabilities.PaperSizes.Count; index++) {
                var paper = capabilities.PaperSizes[index];

                if (Math.Abs (paper.Width - page.PaperWidth) <= 1 && Math.Abs (paper.Height - page.PaperHeight) <= 1)
                    return capabilities.MediaKeywords[index];
            }

            return null;
        }
    }
}
