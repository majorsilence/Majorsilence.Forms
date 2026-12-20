using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using Majorsilence.Forms.Drawing.Rendering;

namespace Majorsilence.Forms.Printing
{
    /// <summary>
    /// Windows printing through the spooler, as upstream's own printing is: the installed printers and the
    /// default from <c>winspool</c>, a printer's papers, trays and duplexing from its driver
    /// (<c>DeviceCapabilities</c>), and the job drawn page by page onto a printer device context whose
    /// DEVMODE carries copies, collation, duplex, paper and orientation.
    /// </summary>
    /// <remarks>
    /// The shell's print verb this replaces needed a PDF viewer registered for it, ignored every job option
    /// but the printer, and showed whichever viewer was installed. Each page is drawn into a raster at the
    /// printer's own resolution (300 DPI at most), a band at a time, and only the inked part of each band
    /// is sent, so a page never needs a whole-page bitmap and a text page spools small. Signatures are from <c>winspool.h</c> and <c>wingdi.h</c>; strings
    /// are passed as pointers so every import is blittable (no marshalling stubs under trimming or AOT).
    /// </remarks>
    internal static class WinSpool
    {
        private const string Spooler = "winspool.drv";
        private const string Gdi = "gdi32.dll";

        // ---- Printers -------------------------------------------------------------------------------

        // PRINTER_INFO_4W: the cheapest level, read from the registry without asking each printer.
        [StructLayout (LayoutKind.Sequential)]
        private struct PrinterInfo4
        {
            internal IntPtr PrinterName;
            internal IntPtr ServerName;
            internal uint Attributes;
        }

        private const uint PrinterEnumLocal = 0x2;
        private const uint PrinterEnumConnections = 0x4;

        [DllImport (Spooler, EntryPoint = "EnumPrintersW", SetLastError = true)]
        private static extern int EnumPrinters (uint flags, IntPtr name, uint level, IntPtr buffer, uint size, out uint needed, out uint returned);

        [DllImport (Spooler, EntryPoint = "GetDefaultPrinterW", SetLastError = true)]
        private static extern int GetDefaultPrinter (IntPtr buffer, ref int size);

        /// <summary>The printers installed here and the ones connected from a print server, and the default.</summary>
        internal static NativePrinting.PrinterList Printers ()
        {
            var names = new List<string> ();

            try {
                const uint flags = PrinterEnumLocal | PrinterEnumConnections;
                _ = EnumPrinters (flags, IntPtr.Zero, 4, IntPtr.Zero, 0, out var needed, out _);

                if (needed > 0) {
                    var buffer = Marshal.AllocHGlobal ((int) needed);

                    try {
                        if (EnumPrinters (flags, IntPtr.Zero, 4, buffer, needed, out _, out var count) != 0) {
                            var stride = Marshal.SizeOf<PrinterInfo4> ();

                            for (var index = 0; index < count; index++) {
                                var info = Marshal.PtrToStructure<PrinterInfo4> (buffer + (index * stride));
                                var name = Marshal.PtrToStringUni (info.PrinterName);

                                if (!string.IsNullOrEmpty (name) && !names.Contains (name!))
                                    names.Add (name!);
                            }
                        }
                    } finally {
                        Marshal.FreeHGlobal (buffer);
                    }
                }

                return new NativePrinting.PrinterList (names, DefaultPrinter ());
            } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) {
                // Nano Server and other installs without the spooler: nothing to list, as on the browser.
                return new NativePrinting.PrinterList (names, string.Empty);
            }
        }

        private static string DefaultPrinter ()
        {
            var size = 0;
            _ = GetDefaultPrinter (IntPtr.Zero, ref size);

            // No default printer: the call fails and asks for nothing.
            if (size <= 0)
                return string.Empty;

            var buffer = Marshal.AllocHGlobal (size * sizeof (char));

            try {
                return GetDefaultPrinter (buffer, ref size) != 0 ? Marshal.PtrToStringUni (buffer) ?? string.Empty : string.Empty;
            } finally {
                Marshal.FreeHGlobal (buffer);
            }
        }

        // ---- Capabilities ---------------------------------------------------------------------------

        [DllImport (Spooler, EntryPoint = "DeviceCapabilitiesW")]
        private static extern int DeviceCapabilities (IntPtr device, IntPtr port, ushort capability, IntPtr output, IntPtr devmode);

        private const ushort DcPapers = 2;
        private const ushort DcPaperSize = 3;
        private const ushort DcBins = 6;
        private const ushort DcDuplex = 7;
        private const ushort DcBinNames = 12;
        private const ushort DcEnumResolutions = 13;
        private const ushort DcPaperNames = 16;
        private const ushort DcCopies = 18;
        private const ushort DcCollate = 22;
        private const ushort DcColorDevice = 32;

        // The fixed widths of the name arrays DeviceCapabilities fills, in characters.
        private const int PaperNameLength = 64;
        private const int BinNameLength = 24;

        /// <summary>What the printer's driver says it can do; <see cref="NativePrinting.PrinterCapabilities.Unknown"/>
        /// when the driver will not answer.</summary>
        internal static NativePrinting.PrinterCapabilities Capabilities (string printer)
        {
            var device = Marshal.StringToHGlobalUni (printer);

            try {
                var capabilities = new NativePrinting.PrinterCapabilities ();

                // Papers: one WORD DMPAPER_* id, one 64-character name and one size in tenths of a
                // millimetre each, in the same order. The id is what DEVMODE's dmPaperSize takes, so it is
                // the paper's media keyword here, and its Kind as upstream reports it (RawKind is the id).
                var ids = Words (device, DcPapers);
                var names = Strings (device, DcPaperNames, PaperNameLength);
                var sizes = Points (device, DcPaperSize);

                for (var index = 0; index < ids.Length && index < names.Length && index < sizes.Length; index++) {
                    var width = (int) Math.Round (sizes[index].X / 2.54m, MidpointRounding.AwayFromZero);
                    var height = (int) Math.Round (sizes[index].Y / 2.54m, MidpointRounding.AwayFromZero);
                    capabilities.PaperSizes.Add (new PaperSize (names[index], width, height) { RawKind = ids[index] });
                    capabilities.MediaKeywords.Add (ids[index].ToString (System.Globalization.CultureInfo.InvariantCulture));
                }

                // Trays: DMBIN_* ids, which is what PaperSourceKind numbers too; a driver's own trays are 256 up.
                var bins = Words (device, DcBins);
                var bin_names = Strings (device, DcBinNames, BinNameLength);

                for (var index = 0; index < bins.Length && index < bin_names.Length; index++)
                    capabilities.PaperSources.Add (new PaperSource { SourceName = bin_names[index], RawKind = bins[index] });

                foreach (var resolution in Points (device, DcEnumResolutions)) {
                    if (resolution.X > 0 && resolution.Y > 0)
                        capabilities.Resolutions.Add (new PrinterResolution { X = resolution.X, Y = resolution.Y, Kind = PrinterResolutionKind.Custom });
                }

                capabilities.CanDuplex = DeviceCapabilities (device, IntPtr.Zero, DcDuplex, IntPtr.Zero, IntPtr.Zero) == 1;

                var color = DeviceCapabilities (device, IntPtr.Zero, DcColorDevice, IntPtr.Zero, IntPtr.Zero);

                if (color >= 0)
                    capabilities.SupportsColor = color == 1;

                capabilities.MaximumCopies = Math.Max (1, DeviceCapabilities (device, IntPtr.Zero, DcCopies, IntPtr.Zero, IntPtr.Zero));
                capabilities.CanCollate = DeviceCapabilities (device, IntPtr.Zero, DcCollate, IntPtr.Zero, IntPtr.Zero) == 1;

                return capabilities;
            } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) {
                return NativePrinting.PrinterCapabilities.Unknown;
            } finally {
                Marshal.FreeHGlobal (device);
            }
        }

        // DeviceCapabilities is asked twice for each list: how many, then the list itself. -1 is "no such
        // printer" or "the driver does not say", either way an empty list.
        private static int Count (IntPtr device, ushort capability)
            => Math.Max (0, DeviceCapabilities (device, IntPtr.Zero, capability, IntPtr.Zero, IntPtr.Zero));

        private static ushort[] Words (IntPtr device, ushort capability)
        {
            var count = Count (device, capability);
            var result = new ushort[count];

            if (count == 0)
                return result;

            var buffer = Marshal.AllocHGlobal (count * sizeof (ushort));

            try {
                count = Math.Min (count, Math.Max (0, DeviceCapabilities (device, IntPtr.Zero, capability, buffer, IntPtr.Zero)));

                for (var index = 0; index < count; index++)
                    result[index] = (ushort) Marshal.ReadInt16 (buffer, index * sizeof (ushort));

                return result.Take (count).ToArray ();
            } finally {
                Marshal.FreeHGlobal (buffer);
            }
        }

        private static string[] Strings (IntPtr device, ushort capability, int length)
        {
            var count = Count (device, capability);

            if (count == 0)
                return Array.Empty<string> ();

            var bytes = length * sizeof (char);
            var buffer = Marshal.AllocHGlobal (count * bytes);

            try {
                count = Math.Min (count, Math.Max (0, DeviceCapabilities (device, IntPtr.Zero, capability, buffer, IntPtr.Zero)));
                var result = new string[count];

                // Each name fills its slot and is NUL-terminated only when it is shorter than the slot.
                for (var index = 0; index < count; index++) {
                    var name = Marshal.PtrToStringUni (buffer + (index * bytes), length);
                    var end = name.IndexOf ('\0');
                    result[index] = end < 0 ? name : name.Substring (0, end);
                }

                return result;
            } finally {
                Marshal.FreeHGlobal (buffer);
            }
        }

        // POINT for paper sizes, LONG pairs for resolutions: the same two 32-bit integers.
        private static System.Drawing.Point[] Points (IntPtr device, ushort capability)
        {
            var count = Count (device, capability);

            if (count == 0)
                return Array.Empty<System.Drawing.Point> ();

            var buffer = Marshal.AllocHGlobal (count * 2 * sizeof (int));

            try {
                count = Math.Min (count, Math.Max (0, DeviceCapabilities (device, IntPtr.Zero, capability, buffer, IntPtr.Zero)));
                var result = new System.Drawing.Point[count];

                for (var index = 0; index < count; index++)
                    result[index] = new System.Drawing.Point (Marshal.ReadInt32 (buffer, index * 8), Marshal.ReadInt32 (buffer, (index * 8) + 4));

                return result;
            } finally {
                Marshal.FreeHGlobal (buffer);
            }
        }

        // ---- DEVMODE --------------------------------------------------------------------------------

        // DEVMODEW: dmDeviceName is 32 WCHARs, then the fields below at these byte offsets. Only the
        // printer half of the union is touched.
        internal const int DevModeFields = 72;
        internal const int DevModeOrientation = 76;
        internal const int DevModePaperSize = 78;
        internal const int DevModeCopies = 86;
        internal const int DevModeDefaultSource = 88;
        internal const int DevModeColor = 92;
        internal const int DevModeDuplex = 94;
        internal const int DevModeCollate = 100;

        // The minimum a DEVMODEW must hold to reach dmCollate.
        internal const int DevModeMinimumSize = DevModeCollate + sizeof (short);

        internal const uint DmOrientation = 0x1;
        internal const uint DmPaperSize = 0x2;
        internal const uint DmCopies = 0x100;
        internal const uint DmDefaultSource = 0x200;
        internal const uint DmColor = 0x800;
        internal const uint DmDuplex = 0x1000;
        internal const uint DmCollate = 0x8000;

        /// <summary>How many copies the driver is asked for, the rest being sent again by <see cref="Job"/>:
        /// all of them when the driver can make that many (and collate them, if asked), else one.</summary>
        internal static short DriverCopies (PrinterSettings settings, NativePrinting.PrinterCapabilities capabilities)
        {
            var copies = Math.Max ((short) 1, settings.Copies);

            if (copies == 1)
                return 1;

            var fits = copies <= capabilities.MaximumCopies;
            var collates = !settings.Collate || capabilities.CanCollate;

            return fits && collates ? copies : (short) 1;
        }

        /// <summary>
        /// Writes the job's choices into a DEVMODEW the driver filled with its defaults: copies, collation,
        /// duplex, orientation, and the paper and tray when the printer has them. As with CUPS' job options,
        /// a choice left at its default is left to the driver, so a printer set up for two-sided printing
        /// is not switched to one side by a caller that never touched <see cref="PrinterSettings.Duplex"/>.
        /// </summary>
        internal static void ApplyJob (byte[] devmode, PrinterSettings settings, PageSettings page,
            NativePrinting.PrinterCapabilities capabilities)
        {
            if (devmode.Length < DevModeMinimumSize)
                return;

            var fields = BitConverter.ToUInt32 (devmode, DevModeFields);

            var copies = DriverCopies (settings, capabilities);
            Write (devmode, DevModeCopies, copies);
            fields |= DmCopies;

            if (copies > 1) {
                // DMCOLLATE_TRUE / DMCOLLATE_FALSE.
                Write (devmode, DevModeCollate, (short) (settings.Collate ? 1 : 0));
                fields |= DmCollate;
            }

            // DMDUP_SIMPLEX, _VERTICAL and _HORIZONTAL are Duplex's own values.
            if (settings.Duplex is Duplex.Vertical or Duplex.Horizontal) {
                Write (devmode, DevModeDuplex, (short) settings.Duplex);
                fields |= DmDuplex;
            }

            // DMORIENT_PORTRAIT / DMORIENT_LANDSCAPE: the page's own, so a page QueryPageSettings turned
            // comes out turned.
            Write (devmode, DevModeOrientation, (short) (page.Landscape ? 2 : 1));
            fields |= DmOrientation;

            // Named only when the printer lists that paper, as the media option is for CUPS: a size the
            // driver does not have is rejected or substituted unpredictably, where its default still prints.
            if (NativePrinting.MediaFor (capabilities, page) is { } media
                && short.TryParse (media, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var paper)) {
                Write (devmode, DevModePaperSize, paper);
                fields |= DmPaperSize;
            }

            var source = capabilities.PaperSources.FirstOrDefault (tray
                => string.Equals (tray.SourceName, page.PaperSource?.SourceName, StringComparison.OrdinalIgnoreCase));

            if (source is not null) {
                Write (devmode, DevModeDefaultSource, (short) source.RawKind);
                fields |= DmDefaultSource;
            }

            // DMCOLOR_MONOCHROME: asked for only when the page says so; colour is the driver's default.
            if (!page.Color) {
                Write (devmode, DevModeColor, 1);
                fields |= DmColor;
            }

            var bytes = BitConverter.GetBytes (fields);
            Array.Copy (bytes, 0, devmode, DevModeFields, bytes.Length);
        }

        private static void Write (byte[] devmode, int offset, short value)
        {
            devmode[offset] = (byte) (value & 0xFF);
            devmode[offset + 1] = (byte) ((value >> 8) & 0xFF);
        }

        // ---- The job --------------------------------------------------------------------------------

        [DllImport (Spooler, EntryPoint = "OpenPrinterW", SetLastError = true)]
        private static extern int OpenPrinter (IntPtr name, out IntPtr printer, IntPtr defaults);

        [DllImport (Spooler, EntryPoint = "ClosePrinter")]
        private static extern int ClosePrinter (IntPtr printer);

        [DllImport (Spooler, EntryPoint = "DocumentPropertiesW", SetLastError = true)]
        private static extern int DocumentProperties (IntPtr window, IntPtr printer, IntPtr name, IntPtr output, IntPtr input, uint mode);

        private const uint DmOutBuffer = 2;
        private const uint DmInBuffer = 8;

        [StructLayout (LayoutKind.Sequential)]
        private struct DocInfo
        {
            internal int Size;
            internal IntPtr DocName;
            internal IntPtr Output;
            internal IntPtr DataType;
            internal uint Type;
        }

        [StructLayout (LayoutKind.Sequential)]
        private struct BitmapInfoHeader
        {
            internal int Size;
            internal int Width;
            internal int Height;
            internal short Planes;
            internal short BitCount;
            internal int Compression;
            internal int SizeImage;
            internal int XPelsPerMeter;
            internal int YPelsPerMeter;
            internal int ClrUsed;
            internal int ClrImportant;
        }

        [DllImport (Gdi, EntryPoint = "CreateDCW", SetLastError = true)]
        private static extern IntPtr CreateDC (IntPtr driver, IntPtr device, IntPtr output, IntPtr devmode);

        [DllImport (Gdi, EntryPoint = "ResetDCW", SetLastError = true)]
        private static extern IntPtr ResetDC (IntPtr dc, IntPtr devmode);

        [DllImport (Gdi, EntryPoint = "DeleteDC")]
        private static extern int DeleteDC (IntPtr dc);

        [DllImport (Gdi, EntryPoint = "StartDocW", SetLastError = true)]
        private static extern int StartDoc (IntPtr dc, ref DocInfo info);

        [DllImport (Gdi, EntryPoint = "StartPage", SetLastError = true)]
        private static extern int StartPage (IntPtr dc);

        [DllImport (Gdi, EntryPoint = "EndPage", SetLastError = true)]
        private static extern int EndPage (IntPtr dc);

        [DllImport (Gdi, EntryPoint = "EndDoc", SetLastError = true)]
        private static extern int EndDoc (IntPtr dc);

        [DllImport (Gdi, EntryPoint = "AbortDoc")]
        private static extern int AbortDoc (IntPtr dc);

        [DllImport (Gdi, EntryPoint = "SetStretchBltMode")]
        private static extern int SetStretchBltMode (IntPtr dc, int mode);

        [DllImport (Gdi, EntryPoint = "GetDeviceCaps")]
        private static extern int GetDeviceCaps (IntPtr dc, int index);

        [DllImport (Gdi, EntryPoint = "StretchDIBits", SetLastError = true)]
        private static extern int StretchDIBits (IntPtr dc, int x, int y, int width, int height, int sourceX, int sourceY,
            int sourceWidth, int sourceHeight, IntPtr bits, ref BitmapInfoHeader info, uint usage, uint rop);

        private const int LogPixelsX = 88;
        private const int LogPixelsY = 90;
        private const int PhysicalWidth = 110;
        private const int PhysicalHeight = 111;
        private const int PhysicalOffsetX = 112;
        private const int PhysicalOffsetY = 113;
        private const uint SourceCopy = 0x00CC0020;

        // A band of a page is at most this many bytes of raster. Small, so the blank stretches between
        // lines of text fall out band by band and what is sent is close to what has ink on it.
        private const int BandBytes = 2 * 1024 * 1024;

        // A page is rasterised at no more than this; see Job.Draw.
        internal const int MaximumRasterDpi = 300;

        /// <summary>The raster a page of the given device size is drawn into: the device's own pixels up to
        /// <see cref="MaximumRasterDpi"/>, and that resolution's share of them above it.</summary>
        internal static (int Width, int Height, int DpiX, int DpiY) RasterFor (int dpiX, int dpiY, int width, int height)
        {
            var raster_x = Math.Min (dpiX, MaximumRasterDpi);
            var raster_y = Math.Min (dpiY, MaximumRasterDpi);

            return (Math.Max (1, (int) Math.Ceiling (width * (double) raster_x / dpiX)),
                    Math.Max (1, (int) Math.Ceiling (height * (double) raster_y / dpiY)), raster_x, raster_y);
        }

        // A raster coordinate in device pixels.
        internal static int Scale (int value, int deviceDpi, int rasterDpi)
            => deviceDpi == rasterDpi ? value : (int) Math.Round (value * (double) deviceDpi / rasterDpi, MidpointRounding.AwayFromZero);

        /// <summary>The smallest rectangle holding every pixel of the first <paramref name="rows"/> rows that
        /// is not opaque white (32 bits a pixel); null when there is none.</summary>
        internal static System.Drawing.Rectangle? InkBounds (ReadOnlySpan<byte> pixels, int width, int rows)
        {
            var words = MemoryMarshal.Cast<byte, uint> (pixels);
            int left = width, right = -1, top = -1, bottom = -1;

            for (var y = 0; y < rows; y++) {
                var row = words.Slice (y * width, width);
                var first = 0;

                while (first < width && row[first] == 0xFFFFFFFF)
                    first++;

                if (first == width)
                    continue;

                var last = width - 1;

                while (row[last] == 0xFFFFFFFF)
                    last--;

                if (top < 0)
                    top = y;

                bottom = y;
                left = Math.Min (left, first);
                right = Math.Max (right, last);
            }

            return top < 0 ? null : System.Drawing.Rectangle.FromLTRB (left, top, right + 1, bottom + 1);
        }

        /// <summary>
        /// One print job on a Windows printer. The document is started at the first page, so a job
        /// BeginPrint cancels never reaches the spooler; disposing a job that was not finished abandons it.
        /// </summary>
        internal sealed class Job : IDisposable
        {
            private readonly PrinterSettings settings;
            private readonly string title;
            private readonly string printer;
            private readonly NativePrinting.PrinterCapabilities capabilities;
            private IntPtr handle;
            private readonly byte[] defaults;

            private IntPtr device;
            private IntPtr dc;
            private IntPtr current_devmode;
            private byte[]? current;
            private bool finished;

            // Copies the driver was not asked for, sent here: each page repeated (uncollated), or the
            // whole document again (collated), which needs its pages kept until the last one.
            private readonly int extra_copies;
            private readonly List<(RenderPicture Picture, PageSettings Page)> kept = new ();

            /// <summary>Test seam: the file the spooler writes the job to instead of the printer's port
            /// (DOCINFO's lpszOutput), which is how a job to a virtual printer is checked unattended.</summary>
            internal string? OutputFile { get; set; }

            private Job (PrinterSettings settings, string title, string printer, IntPtr device, IntPtr handle, byte[] defaults)
            {
                this.settings = settings;
                this.title = title;
                this.printer = printer;
                this.device = device;
                this.handle = handle;
                this.defaults = defaults;
                capabilities = NativePrinting.CapabilitiesOf (printer);
                extra_copies = Math.Max (1, (int) settings.Copies) - DriverCopies (settings, capabilities);
            }

            /// <exception cref="InvalidPrinterException">There is no such printer, or no printer at all.</exception>
            internal static Job Open (PrinterSettings settings, string? title)
            {
                var printer = settings.PrinterName;

                if (string.IsNullOrEmpty (printer))
                    throw new InvalidPrinterException (settings);

                var device = Marshal.StringToHGlobalUni (printer);

                try {
                    if (OpenPrinter (device, out var handle, IntPtr.Zero) == 0)
                        throw new InvalidPrinterException (settings);

                    var size = DocumentProperties (IntPtr.Zero, handle, device, IntPtr.Zero, IntPtr.Zero, 0);

                    if (size < DevModeMinimumSize) {
                        _ = ClosePrinter (handle);
                        throw new InvalidPrinterException (settings);
                    }

                    var buffer = Marshal.AllocHGlobal (size);

                    try {
                        if (DocumentProperties (IntPtr.Zero, handle, device, buffer, IntPtr.Zero, DmOutBuffer) < 0) {
                            _ = ClosePrinter (handle);
                            throw new InvalidPrinterException (settings);
                        }

                        var defaults = new byte[size];
                        Marshal.Copy (buffer, defaults, 0, size);
                        return new Job (settings, string.IsNullOrWhiteSpace (title) ? "document" : title!, printer, device, handle, defaults);
                    } finally {
                        Marshal.FreeHGlobal (buffer);
                    }
                } catch {
                    Marshal.FreeHGlobal (device);
                    throw;
                }
            }

            /// <summary>Prints one page, drawn in hundredths of an inch. The job takes the picture.</summary>
            internal void Page (RenderPicture picture, PageSettings page)
            {
                var keep = false;

                try {
                    var copies = settings.Collate ? 1 : 1 + extra_copies;

                    for (var copy = 0; copy < copies; copy++)
                        Send (picture, page);

                    if (settings.Collate && extra_copies > 0) {
                        kept.Add ((picture, page));
                        keep = true;
                    }
                } finally {
                    if (!keep)
                        picture.Dispose ();
                }
            }

            /// <summary>Sends the collated copies the driver was not asked for, and ends the document.</summary>
            internal void Finish ()
            {
                for (var copy = 0; copy < extra_copies && kept.Count > 0; copy++) {
                    foreach (var (picture, page) in kept)
                        Send (picture, page);
                }

                if (dc != IntPtr.Zero && EndDoc (dc) <= 0)
                    throw Refused ();

                finished = true;
            }

            private void Send (RenderPicture picture, PageSettings page)
            {
                Prepare (page);

                if (StartPage (dc) <= 0)
                    throw Refused ();

                Draw (picture);

                if (EndPage (dc) <= 0)
                    throw Refused ();
            }

            // The device context is made for the first page's settings; a later page whose orientation or
            // paper differs resets it between pages, which is where GDI allows that.
            private void Prepare (PageSettings page)
            {
                var devmode = (byte[]) defaults.Clone ();
                ApplyJob (devmode, settings, page, capabilities);

                if (current is not null && devmode.SequenceEqual (current))
                    return;

                var merged = Merge (devmode);

                if (dc == IntPtr.Zero) {
                    var driver = Marshal.StringToHGlobalUni ("WINSPOOL");

                    try {
                        dc = CreateDC (driver, device, IntPtr.Zero, merged);
                    } finally {
                        Marshal.FreeHGlobal (driver);
                    }

                    if (dc == IntPtr.Zero) {
                        Marshal.FreeHGlobal (merged);
                        throw new InvalidPrinterException (settings);
                    }

                    var name = Marshal.StringToHGlobalUni (title);
                    var output = OutputFile is null ? IntPtr.Zero : Marshal.StringToHGlobalUni (OutputFile);

                    try {
                        var info = new DocInfo { Size = Marshal.SizeOf<DocInfo> (), DocName = name, Output = output };

                        if (StartDoc (dc, ref info) <= 0) {
                            Marshal.FreeHGlobal (merged);
                            throw Refused ();
                        }
                    } finally {
                        Marshal.FreeHGlobal (name);
                        Marshal.FreeHGlobal (output);
                    }
                } else if (ResetDC (dc, merged) == IntPtr.Zero) {
                    Marshal.FreeHGlobal (merged);
                    throw Refused ();
                }

                if (current_devmode != IntPtr.Zero)
                    Marshal.FreeHGlobal (current_devmode);

                current_devmode = merged;
                current = devmode;
            }

            // The driver checks what was written into its DEVMODE and brings its private part (after the
            // public fields) into line with it -- a duplex choice the driver keeps in both, for one.
            private IntPtr Merge (byte[] devmode)
            {
                var input = Marshal.AllocHGlobal (devmode.Length);
                var output = Marshal.AllocHGlobal (devmode.Length);

                try {
                    Marshal.Copy (devmode, 0, input, devmode.Length);

                    if (DocumentProperties (IntPtr.Zero, handle, device, output, input, DmInBuffer | DmOutBuffer) < 0)
                        Marshal.Copy (devmode, 0, output, devmode.Length);

                    var merged = output;
                    output = IntPtr.Zero;
                    return merged;
                } finally {
                    Marshal.FreeHGlobal (input);

                    if (output != IntPtr.Zero)
                        Marshal.FreeHGlobal (output);
                }
            }

            // The device context's origin is the printable area's corner, the paper's own corner being
            // PHYSICALOFFSET outside it; the page is drawn from the paper's corner, as the PDF is.
            //
            // The raster is made at no more than MaximumRasterDpi and stretched by the driver to its own
            // resolution. At a 1200 DPI printer's own resolution a Letter page is 540 MB of pixels, and a
            // page with one line down its margin sends all of it: minutes in the spooler for a page that
            // prints no better, since a laser's halftoning, not the raster, sets what it can show.
            private void Draw (RenderPicture picture)
            {
                var dpi_x = GetDeviceCaps (dc, LogPixelsX);
                var dpi_y = GetDeviceCaps (dc, LogPixelsY);
                var width = GetDeviceCaps (dc, PhysicalWidth);
                var height = GetDeviceCaps (dc, PhysicalHeight);
                var offset_x = GetDeviceCaps (dc, PhysicalOffsetX);
                var offset_y = GetDeviceCaps (dc, PhysicalOffsetY);

                if (dpi_x <= 0 || dpi_y <= 0 || width <= 0 || height <= 0)
                    throw Refused ();

                var raster = RasterFor (dpi_x, dpi_y, width, height);
                var band = Math.Max (1, Math.Min (raster.Height, BandBytes / (raster.Width * 4)));

                using var bitmap = new RenderBuffer (raster.Width, band, RenderPixelFormat.Bgra8888);
                using var paint = bitmap.Open (subpixelText: false);
                var canvas = paint.Render;

                var header = new BitmapInfoHeader {
                    Size = Marshal.SizeOf<BitmapInfoHeader> (),
                    Width = raster.Width,
                    Planes = 1,
                    BitCount = 32,
                };

                // COLORONCOLOR: the default mode combines rows when it shrinks and is not meant for colour.
                _ = SetStretchBltMode (dc, 3);

                for (var top = 0; top < raster.Height; top += band) {
                    var rows = Math.Min (band, raster.Height - top);

                    canvas.Clear (System.Drawing.Color.White);
                    var saved = canvas.Save ();
                    canvas.Translate (0, -top);
                    canvas.Scale (raster.DpiX / 100f, raster.DpiY / 100f);
                    canvas.DrawPicture (picture);
                    canvas.RestoreToCount (saved);
                    canvas.Flush ();

                    // Paper is already white: only the part of the band with ink in it is sent, which
                    // keeps a text page's spool file a fraction of the full raster.
                    if (InkBounds (bitmap.PixelBytes, raster.Width, rows) is not { } ink)
                        continue;

                    // Each edge is placed by the same rounding, so neighbouring bands meet exactly.
                    var left = Scale (ink.Left, dpi_x, raster.DpiX);
                    var right = Scale (ink.Right, dpi_x, raster.DpiX);
                    var first = Scale (top + ink.Top, dpi_y, raster.DpiY);
                    var last = Scale (top + ink.Bottom, dpi_y, raster.DpiY);

                    // Negative height: top-down rows, as Skia lays them out, starting at the first inked
                    // row so the source rectangle never has to name a row of a top-down bitmap.
                    header.Height = -ink.Height;

                    if (StretchDIBits (dc, left - offset_x, first - offset_y, right - left, last - first,
                            ink.Left, 0, ink.Width, ink.Height,
                            bitmap.Pixels + (ink.Top * bitmap.RowBytes), ref header, 0, SourceCopy) == 0)
                        throw Refused ();
                }
            }

            private InvalidPrinterException Refused ()
            {
                var error = Marshal.GetLastWin32Error ();
                var reason = error == 0 ? $"the printer '{printer}' did not accept the page" : new Win32Exception (error).Message;
                return new InvalidPrinterException ($"The document could not be sent to the printer: {reason}");
            }

            public void Dispose ()
            {
                foreach (var (picture, _) in kept)
                    picture.Dispose ();

                kept.Clear ();

                if (dc != IntPtr.Zero) {
                    if (!finished)
                        _ = AbortDoc (dc);

                    _ = DeleteDC (dc);
                    dc = IntPtr.Zero;
                }

                if (current_devmode != IntPtr.Zero) {
                    Marshal.FreeHGlobal (current_devmode);
                    current_devmode = IntPtr.Zero;
                }

                if (handle != IntPtr.Zero) {
                    _ = ClosePrinter (handle);
                    handle = IntPtr.Zero;
                }

                if (device != IntPtr.Zero) {
                    Marshal.FreeHGlobal (device);
                    device = IntPtr.Zero;
                }
            }
        }
    }
}
