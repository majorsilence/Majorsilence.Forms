using System.Diagnostics;
using System.Linq;

namespace Majorsilence.Forms.Printing
{
    /// <summary>
    /// Hands a rendered PDF to the operating system's printing: CUPS' <c>lp</c> on macOS and Linux, and the
    /// shell's <c>print</c> / <c>printto</c> verb on Windows (SVC-29). <see cref="PrintDocument.Print"/> used
    /// to write the PDF to the temp folder and stop there, so a migrated Print button did nothing at all.
    /// </summary>
    internal static class NativePrinting
    {
        // Test seams: a launcher that sees the command instead of running it, returning whether the launch
        // succeeded. LauncherOverride is scoped to the calling flow (one test), DefaultLauncher applies
        // everywhere else (a test assembly's "never reach a real printer").
        internal static Func<ProcessStartInfo, bool>? DefaultLauncher;

        private static readonly System.Threading.AsyncLocal<Func<ProcessStartInfo, bool>?> scoped_launcher = new ();

        internal static Func<ProcessStartInfo, bool>? LauncherOverride {
            get => scoped_launcher.Value ?? DefaultLauncher;
            set => scoped_launcher.Value = value;
        }

        // lp takes the job's options; the Windows shell verb takes only a printer, so Submit repeats it per copy.
        internal static ProcessStartInfo Command (string pdf, PrinterSettings settings, string? title)
        {
            var printer = settings.ExplicitPrinterName;

            if (OperatingSystemCompat.IsWindows ()) {
                var verb = string.IsNullOrEmpty (printer) ? "print" : "printto";
                return new ProcessStartInfo (pdf) {
                    UseShellExecute = true,
                    Verb = verb,
                    Arguments = string.IsNullOrEmpty (printer) ? string.Empty : $"\"{printer}\"",
                    CreateNoWindow = true,
                };
            }

            var lp = new ProcessStartInfo ("lp") { UseShellExecute = false, CreateNoWindow = true };

            if (!string.IsNullOrEmpty (printer)) {
                AddArgument (lp, "-d");
                AddArgument (lp, printer!);
            }

            if (settings.Copies > 1) {
                AddArgument (lp, "-n");
                AddArgument (lp, settings.Copies.ToString (System.Globalization.CultureInfo.InvariantCulture));

                if (settings.Collate)
                    AddOption (lp, "collate=true");
            }

            // Simplex and Default are left to the queue: saying one-sided would override a printer set up
            // to print both sides by every caller that never touched Duplex.
            if (settings.Duplex == Duplex.Vertical)
                AddOption (lp, "sides=two-sided-long-edge");
            else if (settings.Duplex == Duplex.Horizontal)
                AddOption (lp, "sides=two-sided-short-edge");

            if (!string.IsNullOrWhiteSpace (title)) {
                AddArgument (lp, "-t");
                AddArgument (lp, title!);
            }

            AddArgument (lp, pdf);
            return lp;
        }

        private static void AddOption (ProcessStartInfo info, string option)
        {
            AddArgument (info, "-o");
            AddArgument (info, option);
        }

        // ArgumentList quotes for us; netstandard2.0 has only the Arguments string (as NativeAudio does it).
        private static void AddArgument (ProcessStartInfo info, string argument)
        {
#if NETSTANDARD2_0
            var quoted = argument.Length > 0 && argument.IndexOf (' ') < 0 && argument.IndexOf ('"') < 0
                ? argument
                : "\"" + argument.Replace ("\"", "\\\"") + "\"";
            info.Arguments = string.IsNullOrEmpty (info.Arguments) ? quoted : info.Arguments + " " + quoted;
#else
            info.ArgumentList.Add (argument);
#endif
        }

        // Test seam, as the launcher's: the printers a test says are installed, instead of asking CUPS.
        internal static Func<PrinterList>? DefaultPrinterQuery;

        private static readonly System.Threading.AsyncLocal<Func<PrinterList>?> scoped_query = new ();

        internal static Func<PrinterList>? PrinterQueryOverride {
            get => scoped_query.Value ?? DefaultPrinterQuery;
            set => scoped_query.Value = value;
        }

        private static readonly Lazy<PrinterList> system_printers = new (QueryCups);

        /// <summary>The installed printers and the default one, asked once per process.</summary>
        internal static PrinterList Printers => PrinterQueryOverride?.Invoke () ?? system_printers.Value;

        internal sealed class PrinterList
        {
            internal PrinterList (IReadOnlyList<string> names, string defaultName)
            {
                Names = names;
                Default = defaultName;
            }

            internal IReadOnlyList<string> Names { get; }

            internal string Default { get; }
        }

        // Windows, the mobile hosts and the browser have no lpstat; they report nothing and print to
        // whatever the system calls its default.
        private static PrinterList QueryCups ()
        {
            if (!OperatingSystemCompat.IsLinux () && !OperatingSystemCompat.IsMacOS ())
                return new PrinterList (Array.Empty<string> (), string.Empty);

            var names = ParsePrinterNames (RunLpstat ("-e"));
            return new PrinterList (names, ParseDefaultPrinter (RunLpstat ("-d")));
        }

        internal static IReadOnlyList<string> ParsePrinterNames (string output)
            => output.Split ('\n').Select (line => line.Trim ()).Where (line => line.Length > 0).ToArray ();

        // "system default destination: NAME", or "no system default destination".
        internal static string ParseDefaultPrinter (string output)
        {
            var colon = output.IndexOf (':');
            return colon < 0 ? string.Empty : output.Substring (colon + 1).Trim ();
        }

        private static string RunLpstat (string argument)
        {
            try {
                var info = new ProcessStartInfo ("lpstat") {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                AddArgument (info, argument);

                // The default-destination line is translated; ask for the untranslated one.
                info.Environment["LC_ALL"] = "C";

                using var process = Process.Start (info);

                if (process is null)
                    return string.Empty;

                var output = process.StandardOutput.ReadToEndAsync ();

                // A scheduler that is not answering must not hang a Print button.
                if (!process.WaitForExit (3000)) {
                    process.Kill ();
                    return string.Empty;
                }

                return process.ExitCode == 0 ? output.GetAwaiter ().GetResult () : string.Empty;
            } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException) {
                return string.Empty;
            }
        }

        /// <exception cref="InvalidPrinterException">The job could not be submitted -- no print system, or
        /// no such printer -- as upstream throws when it has no printer to print to.</exception>
        internal static void Submit (string pdf, PrinterSettings settings, string? title)
        {
            var command = Command (pdf, settings, title);
            var jobs = OperatingSystemCompat.IsWindows () ? Math.Max (1, (int) settings.Copies) : 1;
            var started = true;

            try {
                for (var job = 0; job < jobs && started; job++) {
                    if (LauncherOverride is { } launcher) {
                        started = launcher (command);
                    } else {
                        using var process = Process.Start (command);
                        started = process is not null;
                    }
                }
            } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) {
                throw new InvalidPrinterException ($"The document could not be sent to the printer: {ex.Message}", ex);
            }

            if (!started)
                throw new InvalidPrinterException (settings);
        }
    }
}
