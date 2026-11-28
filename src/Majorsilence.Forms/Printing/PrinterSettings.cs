namespace Majorsilence.Forms.Printing
{
    /// <summary>
    /// Specifies which pages to print.
    /// </summary>
    public enum PrintRange
    {
        /// <summary>All pages are printed.</summary>
        AllPages,
        /// <summary>The selected pages are printed.</summary>
        Selection,
        /// <summary>The pages between FromPage and ToPage are printed.</summary>
        SomePages,

        // --- Aliases and values completed from upstream System.Drawing.Common (see docs/gdi-gap-plan.md, Phase 2). ---
        /// <summary>Current page.</summary>
        CurrentPage = 4194304,
    }

    /// <summary>
    /// Specifies information about how a document is printed, including which pages and how many copies.
    /// </summary>
    public sealed partial class PrinterSettings
    {
        /// <summary>Initializes a new instance with its own default page settings.</summary>
        public PrinterSettings ()
        {
            // Wire the back-reference here so PageSettings.PrinterSettings never has to allocate a
            // second PrinterSettings for the settings this instance owns.
            DefaultPageSettings = new PageSettings { PrinterSettings = this };
        }

        /// <summary>Gets or sets the number of the first page to print.</summary>
        public int FromPage { get; set; }

        /// <summary>Gets or sets the number of the last page to print.</summary>
        public int ToPage { get; set; }

        /// <summary>Gets or sets the minimum page number allowed in FromPage/ToPage.</summary>
        public int MinimumPage { get; set; }

        /// <summary>Gets or sets the maximum page number allowed in FromPage/ToPage.</summary>
        public int MaximumPage { get; set; }

        /// <summary>Gets or sets the number of copies to print.</summary>
        /// <remarks>A <c>short</c>, as WinForms declares it -- it maps onto the Win32 print dialog's
        /// <c>nCopies</c> field, which is 16-bit. It was an <c>int</c> here, so code passing it into a
        /// print-dialog structure needed a cast it does not need upstream.</remarks>
        public short Copies { get; set; } = 1;

        /// <summary>Gets or sets the maximum number of copies allowed.</summary>
        public int MaximumCopies { get; set; } = 9999;

        /// <summary>Gets or sets which pages of the document to print.</summary>
        public PrintRange PrintRange { get; set; } = PrintRange.AllPages;

        /// <summary>
        /// Gets or sets the name of the printer to use. Until one is set this is the system's default
        /// printer, where the system can say (CUPS, on macOS and Linux), and empty otherwise.
        /// </summary>
        public string PrinterName {
            get => string.IsNullOrEmpty (printer_name) ? NativePrinting.Printers.Default : printer_name!;
            set => printer_name = value;
        }

        private string? printer_name;

        // The name the caller chose, empty when the system's default is wanted: what the print command takes.
        internal string ExplicitPrinterName => printer_name ?? string.Empty;

        /// <summary>Gets or sets whether to print to a file instead of a printer.</summary>
        public bool PrintToFile { get; set; }

        /// <summary>Gets whether <see cref="PrinterName"/> is the system's default printer.</summary>
        public bool IsDefaultPrinter
            => ExplicitPrinterName.Length == 0 || ExplicitPrinterName == NativePrinting.Printers.Default;

        /// <summary>
        /// Gets the paper sources (trays) supported by the printer. Stub: a single automatic-feed
        /// source (Majorsilence.Forms has no OS print-spooler integration).
        /// </summary>
        public List<PaperSource> PaperSources { get; } = new () { new PaperSource () };

        /// <summary>
        /// Gets the paper sizes supported by the printer. Majorsilence.Forms has no real OS
        /// print-spooler integration (see MIGRATION-NOTES.md in the Majorsilence Reporting repo),
        /// so this can't reflect an actual printer driver's capabilities the way
        /// System.Drawing.Printing.PrinterSettings.PaperSizes does -- instead it returns a fixed
        /// list of common ISO/ANSI paper sizes, useful for populating a page-size picker even
        /// without a real printer behind it.
        /// </summary>
        public System.Collections.Generic.List<PaperSize> PaperSizes { get; } = new()
        {
            new PaperSize ("Letter", 850, 1100) { Kind = PaperKind.Letter },
            new PaperSize ("Legal", 850, 1400) { Kind = PaperKind.Legal },
            new PaperSize ("A3", 1169, 1654) { Kind = PaperKind.A3 },
            new PaperSize ("A4", 827, 1169) { Kind = PaperKind.A4 },
            new PaperSize ("A5", 583, 827) { Kind = PaperKind.Custom },
            new PaperSize ("Tabloid", 1100, 1700) { Kind = PaperKind.Custom },
            new PaperSize ("Executive", 725, 1050) { Kind = PaperKind.Custom },
        };

        /// <summary>
        /// Gets whether <see cref="PrinterName"/> names an installed printer. True when the system cannot
        /// list its printers, since nothing can then be ruled out.
        /// </summary>
        public bool IsValid {
            get {
                var installed = NativePrinting.Printers.Names;
                return ExplicitPrinterName.Length == 0 || installed.Count == 0 || installed.Contains (ExplicitPrinterName);
            }
        }

        /// <summary>Gets the default page settings for the printer.</summary>
        public PageSettings DefaultPageSettings { get; }

        /// <summary>Gets or sets whether the printer supports duplex printing. Stub in Majorsilence.Forms.</summary>
        public bool CanDuplex => false;

        /// <summary>Gets or sets the duplex setting. Stub in Majorsilence.Forms.</summary>
        public Duplex Duplex { get; set; } = Duplex.Simplex;

        /// <summary>Gets or sets the file name when printing to a file. Stub in Majorsilence.Forms.</summary>
        public string PrintFileName { get; set; } = string.Empty;

        /// <summary>
        /// Gets the installed printers, as CUPS lists them on macOS and Linux. Empty on other systems,
        /// where this layer has no way to ask.
        /// </summary>
        public static System.Collections.Specialized.StringCollection InstalledPrinters {
            get {
                var printers = new System.Collections.Specialized.StringCollection ();

                foreach (var name in NativePrinting.Printers.Names)
                    printers.Add (name);

                return printers;
            }
        }

        /// <summary>Gets or sets whether the printed output is collated.</summary>
        public bool Collate { get; set; }

        /// <summary>Gets whether this printer supports color. Always true: output is a PDF.</summary>
        public bool SupportsColor => true;

        /// <summary>Gets whether this printer is a plotter. Always false for the PDF pipeline.</summary>
        public bool IsPlotter => false;

        /// <summary>
        /// Gets the angle, in degrees, that landscape orientation is rotated by. Zero here: the page is
        /// laid out in landscape directly (see <see cref="PageSettings.Landscape"/>) rather than by
        /// rotating a portrait surface, which is what a driver's angle describes.
        /// </summary>
        public int LandscapeAngle => 0;

        /// <summary>
        /// Returns whether the given image format can be sent straight to the printer. Always false:
        /// everything is rendered through the PDF pipeline rather than handed to a driver.
        /// </summary>
        public bool IsDirectPrintingSupported (Majorsilence.Forms.Drawing.Imaging.ImageFormat imageFormat) => false;

        /// <inheritdoc cref="IsDirectPrintingSupported(Majorsilence.Forms.Drawing.Imaging.ImageFormat)"/>
        public bool IsDirectPrintingSupported (Majorsilence.Forms.Drawing.Image image) => false;

        /// <summary>Gets the printer resolutions this printer supports.</summary>
        public PrinterResolutionCollection PrinterResolutions { get; } = new ([new PrinterResolution ()]);

        /// <summary>
        /// Creates a <see cref="Majorsilence.Forms.Drawing.Graphics"/> for measuring against this printer's
        /// page, in hundredths of an inch -- the unit a <c>PrintPage</c> handler draws in.
        /// </summary>
        public Majorsilence.Forms.Drawing.Graphics CreateMeasurementGraphics ()
        {
            // In the unit a PrintPage handler draws in, hundredths of an inch, so text measured here lays
            // out the same when it is printed (SVC-28).
            var bounds = DefaultPageSettings.Bounds;
            var graphics = Majorsilence.Forms.Drawing.Graphics.FromImage (
                new Majorsilence.Forms.Drawing.Bitmap (Math.Max (1, bounds.Width), Math.Max (1, bounds.Height)));
            graphics.UnitsPerInch = 100f;
            return graphics;
        }

        /// <inheritdoc cref="CreateMeasurementGraphics()"/>
        public Majorsilence.Forms.Drawing.Graphics CreateMeasurementGraphics (PageSettings pageSettings) => CreateMeasurementGraphics ();


        // Nested, matching System.Drawing: these are PrinterSettings.PaperSizeCollection and friends in
        // source, so declaring them at namespace level would not satisfy migrated code that names them.

        /// <summary>A collection of <see cref="PaperSize"/> values.</summary>
        public sealed class PaperSizeCollection : System.Collections.ObjectModel.ReadOnlyCollection<PaperSize>
        {
            /// <summary>Initializes a new instance wrapping the given sizes.</summary>
            public PaperSizeCollection (System.Collections.Generic.IList<PaperSize> array) : base (array) { }
        }

        /// <summary>A collection of <see cref="PaperSource"/> values.</summary>
        public sealed class PaperSourceCollection : System.Collections.ObjectModel.ReadOnlyCollection<PaperSource>
        {
            /// <summary>Initializes a new instance wrapping the given sources.</summary>
            public PaperSourceCollection (System.Collections.Generic.IList<PaperSource> array) : base (array) { }
        }

        /// <summary>A collection of <see cref="PrinterResolution"/> values.</summary>
        public sealed class PrinterResolutionCollection : System.Collections.ObjectModel.ReadOnlyCollection<PrinterResolution>
        {
            /// <summary>Initializes a new instance wrapping the given resolutions.</summary>
            public PrinterResolutionCollection (System.Collections.Generic.IList<PrinterResolution> array) : base (array) { }
        }

        /// <summary>A collection of strings, used for the installed-printer list.</summary>
        public sealed class StringCollection : System.Collections.ObjectModel.ReadOnlyCollection<string>
        {
            /// <summary>Initializes a new instance wrapping the given strings.</summary>
            public StringCollection (System.Collections.Generic.IList<string> array) : base (array) { }
        }

        /// <inheritdoc cref="CreateMeasurementGraphics()"/>
        /// <param name="honorOriginAtMargins">Accepted for API compatibility; the surface always starts at the page origin.</param>
        public Majorsilence.Forms.Drawing.Graphics CreateMeasurementGraphics (bool honorOriginAtMargins) => CreateMeasurementGraphics ();

        /// <inheritdoc cref="CreateMeasurementGraphics(bool)"/>
        public Majorsilence.Forms.Drawing.Graphics CreateMeasurementGraphics (PageSettings pageSettings, bool honorOriginAtMargins)
            => CreateMeasurementGraphics ();

        /// <summary>Creates an independent copy of these settings.</summary>
        public PrinterSettings Clone () => new () {
            FromPage = FromPage,
            ToPage = ToPage,
            MinimumPage = MinimumPage,
            MaximumPage = MaximumPage,
            Copies = Copies,
            MaximumCopies = MaximumCopies,
            PrintRange = PrintRange,
            printer_name = printer_name,
            PrintToFile = PrintToFile,
            Duplex = Duplex,
            PrintFileName = PrintFileName,
            Collate = Collate,
        };
    }




    /// <summary>Specifies the duplex (double-sided) printing setting.</summary>
    public enum Duplex
    {
        /// <summary>The printer's default duplex setting.</summary>
        Default = -1,
        /// <summary>Single-sided printing.</summary>
        Simplex = 1,
        /// <summary>Double-sided, flipped along the vertical axis.</summary>
        Vertical = 2,
        /// <summary>Double-sided, flipped along the horizontal axis.</summary>
        Horizontal = 3
    }
}
