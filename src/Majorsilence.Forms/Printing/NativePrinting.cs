using System.Diagnostics;
using System.Linq;

namespace Majorsilence.Forms.Printing
{
    /// <summary>
    /// Hands a rendered PDF to the operating system's printing: CUPS (its library, else <c>lp</c>) on macOS
    /// and Linux (SVC-29). <see cref="PrintDocument.Print"/> used to write the PDF to the temp folder and stop
    /// there, so a migrated Print button did nothing at all. Windows prints through its spooler instead
    /// (<see cref="WinSpool"/>); the shell's <c>print</c> / <c>printto</c> verb below is what a test's
    /// launcher is shown there.
    /// </summary>
    internal static partial class NativePrinting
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
        internal static ProcessStartInfo Command (string pdf, PrinterSettings settings, string? title, PageSettings? page = null)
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
            }

            foreach (var option in JobOptions (settings, page ?? settings.DefaultPageSettings))
                AddOption (lp, option.Key + "=" + option.Value);

            if (!string.IsNullOrWhiteSpace (title)) {
                AddArgument (lp, "-t");
                AddArgument (lp, title!);
            }

            AddArgument (lp, pdf);
            return lp;
        }

        // The job's options as CUPS names them, the same whether lp carries them or the library does.
        internal static List<KeyValuePair<string, string>> JobOptions (PrinterSettings settings, PageSettings page)
        {
            var options = new List<KeyValuePair<string, string>> ();

            if (settings.Copies > 1 && settings.Collate)
                options.Add (new ("collate", "true"));

            // Simplex and Default are left to the queue: saying one-sided would override a printer set up
            // to print both sides by every caller that never touched Duplex.
            if (settings.Duplex == Duplex.Vertical)
                options.Add (new ("sides", "two-sided-long-edge"));
            else if (settings.Duplex == Duplex.Horizontal)
                options.Add (new ("sides", "two-sided-short-edge"));

            // The PDF's page size alone leaves the queue on its default paper, which scales or crops an A4
            // page onto Letter. Named only when the printer lists that paper: a size it does not have is
            // refused, where the queue's own choice still prints.
            if (MediaFor (settings, page) is { } media)
                options.Add (new ("media", media));

            return options;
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

        private static readonly Lazy<PrinterList> system_printers = new (QuerySystem);

        /// <summary>
        /// Whether a job goes to the Windows spooler (<see cref="WinSpool.Job"/>) rather than through
        /// <see cref="Submit"/>. Not while a test's launcher stands in for the submission.
        /// </summary>
        internal static bool SpoolsDirectly => LauncherOverride is null && OperatingSystemCompat.IsWindows ();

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

        // Windows asks its spooler. The mobile hosts and the browser have no lpstat; they report nothing and
        // print to whatever the system calls its default.
        private static PrinterList QuerySystem ()
        {
            if (OperatingSystemCompat.IsWindows ())
                return WinSpool.Printers ();

            if (!OperatingSystemCompat.IsLinux () && !OperatingSystemCompat.IsMacOS ())
                return new PrinterList (Array.Empty<string> (), string.Empty);

#if !NETSTANDARD2_0
            if (LibCups.Printers () is { } printers)
                return printers;
#endif

            // Without the library: the tools written on it, and their text.
            var names = ParsePrinterNames (RunCupsTool ("lpstat", "-e"));
            return new PrinterList (names, ParseDefaultPrinter (RunCupsTool ("lpstat", "-d")));
        }

        internal static IReadOnlyList<string> ParsePrinterNames (string output)
            => output.Split ('\n').Select (line => line.Trim ()).Where (line => line.Length > 0).ToArray ();

        // "system default destination: NAME", or "no system default destination".
        internal static string ParseDefaultPrinter (string output)
        {
            var colon = output.IndexOf (':');
            return colon < 0 ? string.Empty : output.Substring (colon + 1).Trim ();
        }

        private static string RunCupsTool (string tool, params string[] arguments)
        {
            try {
                var info = new ProcessStartInfo (tool) {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                foreach (var argument in arguments)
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
        internal static void Submit (string pdf, PrinterSettings settings, string? title, PageSettings? page = null)
        {
#if !NETSTANDARD2_0
            // A test's launcher stands in for the whole submission, so it is asked first.
            if (LauncherOverride is null && SubmitToCups (pdf, settings, title, page))
                return;
#endif

            var command = Command (pdf, settings, title, page);
            var jobs = OperatingSystemCompat.IsWindows () ? Math.Max (1, (int) settings.Copies) : 1;
            var started = true;
            var refusal = string.Empty;

            try {
                for (var job = 0; job < jobs && started; job++) {
                    if (LauncherOverride is { } launcher) {
                        started = launcher (command);
                    } else {
                        started = Run (command, out refusal);
                    }
                }
            } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) {
                throw new InvalidPrinterException ($"The document could not be sent to the printer: {ex.Message}", ex);
            }

            if (!started && refusal.Length > 0)
                throw new InvalidPrinterException ($"The document could not be sent to the printer: {refusal}");

            if (!started)
                throw new InvalidPrinterException (settings);
        }

#if !NETSTANDARD2_0
        // False when CUPS' library is not there to take the job, and lp is to be tried.
        private static bool SubmitToCups (string pdf, PrinterSettings settings, string? title, PageSettings? page)
        {
            if (!LibCups.Available)
                return false;

            // The library prints to a named queue; "the default" is ours to resolve.
            var printer = settings.PrinterName;

            if (string.IsNullOrEmpty (printer))
                throw new InvalidPrinterException (settings);

            var options = JobOptions (settings, page ?? settings.DefaultPageSettings);

            if (settings.Copies > 1)
                options.Add (new ("copies", settings.Copies.ToString (System.Globalization.CultureInfo.InvariantCulture)));

            if (LibCups.Print (pdf, printer, title, options) is not { } result)
                return false;

            if (result.Job == 0 && result.Refusal.Length == 0)
                throw new InvalidPrinterException (settings);

            if (result.Job == 0)
                throw new InvalidPrinterException ($"The document could not be sent to the printer: {result.Refusal}");

            return true;
        }
#endif

        // lp starts happily and then refuses the job -- no such destination, a queue that rejects jobs, no
        // scheduler -- by exiting non-zero with the reason on stderr. Taking "it started" as "it printed"
        // made every one of those a silent success.
        internal static bool Run (ProcessStartInfo command, out string refusal)
        {
            refusal = string.Empty;

            // The Windows shell verb hands the file to another application; there is no exit code to read.
            var waits = !command.UseShellExecute;

            if (waits)
                command.RedirectStandardError = true;

            using var process = Process.Start (command);

            if (process is null)
                return false;

            if (!waits)
                return true;

            var errors = process.StandardError.ReadToEndAsync ();

            // lp returns once the scheduler has the job, not once it is on paper. One still running after
            // this long is waiting on a slow scheduler, and is left to finish rather than reported failed.
            if (!process.WaitForExit (10000) || process.ExitCode == 0)
                return true;

            refusal = errors.GetAwaiter ().GetResult ().Trim ();
            return false;
        }
    }
}
