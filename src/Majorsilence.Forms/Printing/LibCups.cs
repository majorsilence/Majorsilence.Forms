#if !NETSTANDARD2_0
using System.Runtime.InteropServices;

namespace Majorsilence.Forms.Printing
{
    /// <summary>
    /// CUPS' own library, the one <c>lp</c>, <c>lpstat</c> and <c>lpoptions</c> are written on: macOS and
    /// Linux printing without starting a process or reading back text meant for a person. It answers what
    /// the tools' output cannot -- a paper's dimensions, whether the printer prints colour, which queues are
    /// installed rather than merely seen on the network -- and a refused job comes back with its reason.
    /// </summary>
    /// <remarks>
    /// Every member answers null (or false) when the library is not there, and the caller falls back to
    /// the tools. Signatures are from <c>cups/cups.h</c> and <c>cups/ipp.h</c>, CUPS 2.0 and later.
    /// </remarks>
    internal static class LibCups
    {
        // Loaded by name rather than [DllImport]: the runtime's probing turns one name into libNAME.dylib
        // and libNAME.so, and Linux ships this library only as libcups.so.2 outside a -dev package.
        private static readonly Lazy<Functions?> functions = new (Load);

        internal static bool Available => functions.Value is not null;

        private static Functions? Load ()
        {
            string[] names;

            if (OperatingSystemCompat.IsMacOS ())
                names = new[] { "libcups.2.dylib", "libcups.dylib" };
            else if (OperatingSystemCompat.IsLinux ())
                names = new[] { "libcups.so.2" };
            else
                return null;

            foreach (var name in names) {
                if (!NativeLibrary.TryLoad (name, out var library))
                    continue;

                try {
                    return new Functions (library);
                } catch (EntryPointNotFoundException) {
                    // A CUPS older than 2.0: the tools still work with it.
                    return null;
                }
            }

            return null;
        }

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate int DestCallback (IntPtr userData, uint flags, IntPtr dest);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate int EnumDests (uint flags, int msec, IntPtr cancel, uint type, uint mask, DestCallback callback, IntPtr userData);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate IntPtr GetNamedDest (IntPtr http, IntPtr name, IntPtr instance);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate void FreeDests (int count, IntPtr dests);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate IntPtr CopyDestInfo (IntPtr http, IntPtr dest);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate void FreeDestInfo (IntPtr info);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate int CheckDestSupported (IntPtr http, IntPtr dest, IntPtr info, IntPtr option, IntPtr value);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate IntPtr FindDestSupported (IntPtr http, IntPtr dest, IntPtr info, IntPtr option);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate int GetDestMediaCount (IntPtr http, IntPtr dest, IntPtr info, uint flags);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate int GetDestMediaByIndex (IntPtr http, IntPtr dest, IntPtr info, int index, uint flags, IntPtr size);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate IntPtr LocalizeDestMedia (IntPtr http, IntPtr dest, IntPtr info, uint flags, IntPtr size);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate int AddOption (IntPtr name, IntPtr value, int count, ref IntPtr options);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate void FreeOptions (int count, IntPtr options);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate int PrintFile (IntPtr name, IntPtr filename, IntPtr title, int optionCount, IntPtr options);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate IntPtr LastErrorString ();

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate int IppGetCount (IntPtr attribute);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate IntPtr IppGetString (IntPtr attribute, int element, IntPtr language);

        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate int IppGetResolution (IntPtr attribute, int element, out int yres, out int units);

        private sealed class Functions
        {
            internal readonly EnumDests EnumDests;
            internal readonly GetNamedDest GetNamedDest;
            internal readonly FreeDests FreeDests;
            internal readonly CopyDestInfo CopyDestInfo;
            internal readonly FreeDestInfo FreeDestInfo;
            internal readonly CheckDestSupported CheckDestSupported;
            internal readonly FindDestSupported FindDestSupported;
            internal readonly GetDestMediaCount GetDestMediaCount;
            internal readonly GetDestMediaByIndex GetDestMediaByIndex;
            internal readonly LocalizeDestMedia LocalizeDestMedia;
            internal readonly AddOption AddOption;
            internal readonly FreeOptions FreeOptions;
            internal readonly PrintFile PrintFile;
            internal readonly LastErrorString LastErrorString;
            internal readonly IppGetCount IppGetCount;
            internal readonly IppGetString IppGetString;
            internal readonly IppGetResolution IppGetResolution;

            internal Functions (IntPtr library)
            {
                EnumDests = Export<EnumDests> (library, "cupsEnumDests");
                GetNamedDest = Export<GetNamedDest> (library, "cupsGetNamedDest");
                FreeDests = Export<FreeDests> (library, "cupsFreeDests");
                CopyDestInfo = Export<CopyDestInfo> (library, "cupsCopyDestInfo");
                FreeDestInfo = Export<FreeDestInfo> (library, "cupsFreeDestInfo");
                CheckDestSupported = Export<CheckDestSupported> (library, "cupsCheckDestSupported");
                FindDestSupported = Export<FindDestSupported> (library, "cupsFindDestSupported");
                GetDestMediaCount = Export<GetDestMediaCount> (library, "cupsGetDestMediaCount");
                GetDestMediaByIndex = Export<GetDestMediaByIndex> (library, "cupsGetDestMediaByIndex");
                LocalizeDestMedia = Export<LocalizeDestMedia> (library, "cupsLocalizeDestMedia");
                AddOption = Export<AddOption> (library, "cupsAddOption");
                FreeOptions = Export<FreeOptions> (library, "cupsFreeOptions");
                PrintFile = Export<PrintFile> (library, "cupsPrintFile");
                LastErrorString = Export<LastErrorString> (library, "cupsLastErrorString");
                IppGetCount = Export<IppGetCount> (library, "ippGetCount");
                IppGetString = Export<IppGetString> (library, "ippGetString");
                IppGetResolution = Export<IppGetResolution> (library, "ippGetResolution");
            }

            private static T Export<T> (IntPtr library, string name) where T : Delegate
                => Marshal.GetDelegateForFunctionPointer<T> (NativeLibrary.GetExport (library, name));
        }

        // A C string in memory this side owns, for the length of one call.
        private sealed class Utf8 : IDisposable
        {
            internal readonly IntPtr Pointer;

            internal Utf8 (string? text) => Pointer = text is null ? IntPtr.Zero : Marshal.StringToCoTaskMemUTF8 (text);

            public void Dispose () => Marshal.FreeCoTaskMem (Pointer);
        }

        // cups_ptype_t: a printer some machine on the network advertises, with no queue for it here.
        private const uint PrinterDiscovered = 0x1000000;

        // cups_dest_cb_t flags: the destination went away while the list was being built.
        private const uint DestRemoved = 0x04;

        /// <summary>The queues set up on this machine and the default among them; null without the library.</summary>
        internal static NativePrinting.PrinterList? Printers ()
        {
            if (functions.Value is not { } cups)
                return null;

            var names = new List<string> ();

            // cups_dest_t starts with its name. Returning 1 asks for the next destination.
            DestCallback collect = (_, flags, dest) => {
                var name = Marshal.PtrToStringUTF8 (Marshal.ReadIntPtr (dest));

                if (!string.IsNullOrEmpty (name)) {
                    if ((flags & DestRemoved) != 0)
                        names.Remove (name!);
                    else if (!names.Contains (name!))
                        names.Add (name!);
                }

                return 1;
            };

            // Masking out the discovered printers also skips the network search, so the timeout only
            // bounds a scheduler that is not answering.
            cups.EnumDests (0, 3000, IntPtr.Zero, 0, PrinterDiscovered, collect, IntPtr.Zero);
            GC.KeepAlive (collect);

            // No name: the user's default (lpoptions -d, $PRINTER), else the system's.
            var chosen = cups.GetNamedDest (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            var default_name = string.Empty;

            if (chosen != IntPtr.Zero) {
                default_name = Marshal.PtrToStringUTF8 (Marshal.ReadIntPtr (chosen)) ?? string.Empty;
                cups.FreeDests (1, chosen);
            }

            return new NativePrinting.PrinterList (names, default_name);
        }

        // sizeof (cups_size_t): char media[128], then width, length and four margins as ints, in
        // hundredths of a millimetre.
        private const int SizeBytes = 128 + (6 * sizeof (int));

        /// <summary>The named printer's capabilities; null without the library or when the printer does not
        /// answer, so the caller can try the tools.</summary>
        internal static NativePrinting.PrinterCapabilities? Capabilities (string printer)
        {
            if (functions.Value is not { } cups)
                return null;

            using var name = new Utf8 (printer);
            var dest = cups.GetNamedDest (IntPtr.Zero, name.Pointer, IntPtr.Zero);

            if (dest == IntPtr.Zero)
                return null;

            var info = cups.CopyDestInfo (IntPtr.Zero, dest);

            if (info == IntPtr.Zero) {
                cups.FreeDests (1, dest);
                return null;
            }

            var size = Marshal.AllocHGlobal (SizeBytes);

            try {
                var capabilities = new NativePrinting.PrinterCapabilities ();
                var count = cups.GetDestMediaCount (IntPtr.Zero, dest, info, 0);

                for (var index = 0; index < count; index++) {
                    if (cups.GetDestMediaByIndex (IntPtr.Zero, dest, info, index, 0, size) == 0)
                        continue;

                    var keyword = Marshal.PtrToStringUTF8 (size);

                    // The same sheet comes once per margin set (borderless, duplex); one entry each.
                    if (string.IsNullOrEmpty (keyword) || capabilities.MediaKeywords.Contains (keyword!))
                        continue;

                    var label = Marshal.PtrToStringUTF8 (cups.LocalizeDestMedia (IntPtr.Zero, dest, info, 0, size));
                    var paper = NativePrinting.PaperOf (string.IsNullOrEmpty (label) ? keyword! : label!,
                        Marshal.ReadInt32 (size, 128), Marshal.ReadInt32 (size, 132));

                    capabilities.PaperSizes.Add (paper);
                    capabilities.MediaKeywords.Add (keyword!);
                }

                capabilities.CanDuplex = Supports (cups, dest, info, "sides", "two-sided-long-edge");

                // A queue that takes no colour-mode option at all has said nothing about its ink.
                if (Supports (cups, dest, info, "print-color-mode", null))
                    capabilities.SupportsColor = Supports (cups, dest, info, "print-color-mode", "color");

                using (var option = new Utf8 ("media-source")) {
                    var sources = cups.FindDestSupported (IntPtr.Zero, dest, info, option.Pointer);
                    var source_count = sources == IntPtr.Zero ? 0 : cups.IppGetCount (sources);

                    for (var index = 0; index < source_count; index++) {
                        var source = Marshal.PtrToStringUTF8 (cups.IppGetString (sources, index, IntPtr.Zero));

                        if (!string.IsNullOrEmpty (source))
                            capabilities.PaperSources.Add (new PaperSource { SourceName = source!, Kind = NativePrinting.SourceKindFor (source!) });
                    }
                }

                using (var option = new Utf8 ("printer-resolution")) {
                    var resolutions = cups.FindDestSupported (IntPtr.Zero, dest, info, option.Pointer);
                    var resolution_count = resolutions == IntPtr.Zero ? 0 : cups.IppGetCount (resolutions);

                    for (var index = 0; index < resolution_count; index++) {
                        var x = cups.IppGetResolution (resolutions, index, out var y, out var units);

                        // ipp_res_t: 3 is per inch, 4 per centimetre.
                        if (units == 4) {
                            x = (int) Math.Round (x * 2.54);
                            y = (int) Math.Round (y * 2.54);
                        }

                        if (x > 0 && y > 0)
                            capabilities.Resolutions.Add (new PrinterResolution { X = x, Y = y, Kind = PrinterResolutionKind.Custom });
                    }
                }

                return capabilities;
            } finally {
                Marshal.FreeHGlobal (size);
                cups.FreeDestInfo (info);
                cups.FreeDests (1, dest);
            }
        }

        private static bool Supports (Functions cups, IntPtr dest, IntPtr info, string option, string? value)
        {
            using var option_text = new Utf8 (option);
            using var value_text = new Utf8 (value);
            return cups.CheckDestSupported (IntPtr.Zero, dest, info, option_text.Pointer, value_text.Pointer) != 0;
        }

        /// <summary>Submits the file as a print job. Null without the library; otherwise the job's number,
        /// or zero with the scheduler's reason for refusing it -- no reason when there is no such printer.</summary>
        internal static (int Job, string Refusal)? Print (string pdf, string printer, string? title,
            IEnumerable<KeyValuePair<string, string>> job_options)
        {
            if (functions.Value is not { } cups)
                return null;

            using var name = new Utf8 (printer);

            // Asked first: for a name it does not know, the library's own reason is "No such file or
            // directory". No reason at all tells the caller the printer is the problem.
            var dest = cups.GetNamedDest (IntPtr.Zero, name.Pointer, IntPtr.Zero);

            if (dest == IntPtr.Zero)
                return (0, string.Empty);

            cups.FreeDests (1, dest);

            var options = IntPtr.Zero;
            var count = 0;

            foreach (var option in job_options) {
                using var key = new Utf8 (option.Key);
                using var value = new Utf8 (option.Value);
                count = cups.AddOption (key.Pointer, value.Pointer, count, ref options);
            }

            try {
                using var file = new Utf8 (pdf);
                using var job_title = new Utf8 (string.IsNullOrWhiteSpace (title) ? System.IO.Path.GetFileName (pdf) : title);

                var job = cups.PrintFile (name.Pointer, file.Pointer, job_title.Pointer, count, options);

                return job > 0
                    ? (job, string.Empty)
                    : (0, Marshal.PtrToStringUTF8 (cups.LastErrorString ()) ?? string.Empty);
            } finally {
                cups.FreeOptions (count, options);
            }
        }
    }
}
#endif
