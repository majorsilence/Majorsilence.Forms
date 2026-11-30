using System.Diagnostics;
using System.Linq;
using Majorsilence.Forms.Printing;
using Xunit;

namespace Majorsilence.Forms.Tests;

// What PrinterSettings says a printer can do, read from CUPS (`lpoptions -l`) on macOS and Linux, and the
// print job that follows from it. No test asks the machine: each supplies the text lpoptions would print.
public class CupsPrinterCapabilityTests
{
    // A laser printer's driver, as lpoptions lists it: the keyword, a label, the choices, the default starred.
    private const string Laser = """
        PageSize/Media Size: *Letter Legal A4 A4.Fullbleed Env10 4x6 Custom.WIDTHxHEIGHT
        InputSlot/Paper Source: *Auto Manual Tray2
        Duplex/Two-Sided: *None DuplexNoTumble DuplexTumble
        ColorModel/Color Mode: *RGB Gray
        Resolution/Output Resolution: *600dpi 300x600dpi
        """;

    // A driverless (AirPrint) label printer: self-describing paper names, one side, one ink.
    private const string Labels = """
        PageSize/Media Size: *oe_address-label_1.125x3.5in iso_a6_105x148mm
        Duplex/2-Sided Printing: *None
        ColorModel/Output Mode: *Gray FastGray
        """;

    private static void With (Func<string, string> lpoptions, Action test)
    {
        NativePrinting.CapabilityQueryOverride = lpoptions;

        try {
            test ();
        } finally {
            NativePrinting.CapabilityQueryOverride = null;
        }
    }

    [Fact]
    public void A_printer_reports_its_own_papers_trays_and_resolutions ()
    {
        With (_ => Laser, () => {
            var settings = new PrinterSettings { PrinterName = "Laser" };

            // The borderless variant and the custom-size template name no sheet of their own.
            Assert.Equal (new[] { "Letter", "Legal", "A4", "Env10", "4x6" }, settings.PaperSizes.Select (size => size.PaperName));

            var a4 = settings.PaperSizes[2];
            Assert.Equal ((827, 1169, PaperKind.A4), (a4.Width, a4.Height, a4.Kind));
            Assert.Equal ((400, 600), (settings.PaperSizes[4].Width, settings.PaperSizes[4].Height));

            Assert.Equal (new[] { "Auto", "Manual", "Tray2" }, settings.PaperSources.Select (source => source.SourceName));
            Assert.Equal (new[] { PaperSourceKind.AutomaticFeed, PaperSourceKind.Manual, PaperSourceKind.Custom },
                settings.PaperSources.Select (source => source.Kind));

            Assert.Equal (new[] { (600, 600), (300, 600) }, settings.PrinterResolutions.Select (r => (r.X, r.Y)));
            Assert.True (settings.CanDuplex);
            Assert.True (settings.SupportsColor);
        });
    }

    [Fact]
    public void A_driverless_queue_s_self_describing_papers_are_sized ()
    {
        With (_ => Labels, () => {
            var settings = new PrinterSettings { PrinterName = "Labels" };

            Assert.Equal (new[] { (113, 350), (413, 583) }, settings.PaperSizes.Select (size => (size.Width, size.Height)));
            Assert.Equal (PaperKind.A6, settings.PaperSizes[1].Kind);
            Assert.False (settings.CanDuplex);
            Assert.False (settings.SupportsColor);
        });
    }

    [Fact]
    public void Capabilities_follow_the_printer_name ()
    {
        With (printer => printer == "Laser" ? Laser : Labels, () => {
            var settings = new PrinterSettings { PrinterName = "Laser" };
            var papers = settings.PaperSizes;

            // The same list until the printer changes: a caller may have added a custom size to it.
            Assert.Same (papers, settings.PaperSizes);
            Assert.True (settings.CanDuplex);

            settings.PrinterName = "Labels";

            Assert.NotSame (papers, settings.PaperSizes);
            Assert.Equal (2, settings.PaperSizes.Count);
            Assert.False (settings.CanDuplex);
        });
    }

    [Fact]
    public void A_printer_that_says_nothing_keeps_the_common_papers ()
    {
        With (_ => string.Empty, () => {
            var settings = new PrinterSettings { PrinterName = "Silent" };

            Assert.Contains (settings.PaperSizes, size => size.PaperName == "A4");
            Assert.Single (settings.PaperSources);
            Assert.Single (settings.PrinterResolutions);
            Assert.False (settings.CanDuplex);
            // No colour option is no evidence of a one-ink printer.
            Assert.True (settings.SupportsColor);
        });
    }

    [Fact]
    public void The_job_names_the_page_s_paper_when_the_printer_has_it ()
    {
        if (System.OperatingSystem.IsWindows ())
            return;

        With (_ => Laser, () => {
            var settings = new PrinterSettings { PrinterName = "Laser" };
            var page = new PageSettings { PaperWidth = 827, PaperHeight = 1169, Landscape = true };

            Assert.Equal (new[] { "-d", "Laser", "-o", "media=A4", "a.pdf" },
                NativePrinting.Command ("a.pdf", settings, null, page).ArgumentList);

            // A sheet the printer does not list is left to the queue: naming it would fail the job.
            page.PaperWidth = 1169;
            page.PaperHeight = 1654;

            Assert.Equal (new[] { "-d", "Laser", "a.pdf" }, NativePrinting.Command ("a.pdf", settings, null, page).ArgumentList);
        });
    }

    [Fact]
    public void A_job_the_print_system_refuses_is_reported_with_its_reason ()
    {
        if (System.OperatingSystem.IsWindows ())
            return;

        // Stands in for lp, which starts and then exits non-zero with the reason on stderr.
        var refusing = new ProcessStartInfo ("sh") { UseShellExecute = false, CreateNoWindow = true };
        refusing.ArgumentList.Add ("-c");
        refusing.ArgumentList.Add ("echo 'lp: The printer or class does not exist.' >&2; exit 1");

        Assert.False (NativePrinting.Run (refusing, out var refusal));
        Assert.Equal ("lp: The printer or class does not exist.", refusal);

        var accepting = new ProcessStartInfo ("sh") { UseShellExecute = false, CreateNoWindow = true };
        accepting.ArgumentList.Add ("-c");
        accepting.ArgumentList.Add ("exit 0");

        Assert.True (NativePrinting.Run (accepting, out refusal));
        Assert.Empty (refusal);
    }

    [Fact]
    public void A_paper_the_library_reports_a_point_off_standard_is_the_standard_one ()
    {
        // A driver's A4, rounded through whole points: 209.9mm by 297.04mm, in hundredths of a millimetre.
        var a4 = NativePrinting.PaperOf ("iso_a4_210x297mm", 20990, 29704);
        Assert.Equal (("A4", 827, 1169, PaperKind.A4), (a4.PaperName, a4.Width, a4.Height, a4.Kind));

        // A sheet that is no standard one keeps the name it came with and its own size.
        var label = NativePrinting.PaperOf ("Shipping Label", 10000, 15000);
        Assert.Equal (("Shipping Label", 394, 591, PaperKind.Custom), (label.PaperName, label.Width, label.Height, label.Kind));
    }

    [Fact]
    public void Copies_collation_and_sides_are_the_same_options_for_the_library_as_for_lp ()
    {
        var settings = new PrinterSettings { Copies = 2, Collate = true, Duplex = Duplex.Vertical };

        Assert.Equal (new[] { "collate=true", "sides=two-sided-long-edge" },
            NativePrinting.JobOptions (settings, settings.DefaultPageSettings).Select (option => option.Key + "=" + option.Value));
    }

    [Fact]
    public void Asking_the_print_system_s_library_never_throws ()
    {
        // Whatever this machine has -- no library, no scheduler, no printers -- the answer is a value. What
        // the value is depends on the machine, so nothing more is asserted of it.
        var printers = LibCups.Printers ();

        Assert.True (printers is null || printers.Names.All (name => name.Length > 0));
        Assert.Null (LibCups.Capabilities ("no-such-printer-" + System.Guid.NewGuid ().ToString ("N")));
    }
}
