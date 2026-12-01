using System;
using Majorsilence.Forms.Printing;
using Xunit;

namespace Majorsilence.Forms.Tests;

// What a Windows print job asks its driver for: the DEVMODE WinSpool writes from PrinterSettings and the
// page's PageSettings. The bytes are plain data, so these run on every OS and reach no spooler.
public class WindowsPrintJobTests
{
    // A driver's default DEVMODE as far as these tests care: the public fields, zeroed, with a marker in
    // each field the job may write so "left alone" can be told from "written as zero".
    private static byte[] DriverDefaults ()
    {
        var devmode = new byte[220];

        foreach (var offset in new[] { WinSpool.DevModeOrientation, WinSpool.DevModePaperSize, WinSpool.DevModeCopies,
                     WinSpool.DevModeDefaultSource, WinSpool.DevModeColor, WinSpool.DevModeDuplex, WinSpool.DevModeCollate })
            devmode[offset] = 0x77;

        return devmode;
    }

    private static short Field (byte[] devmode, int offset) => BitConverter.ToInt16 (devmode, offset);

    private static uint Fields (byte[] devmode) => BitConverter.ToUInt32 (devmode, WinSpool.DevModeFields);

    // A duplexing office printer: Letter (DMPAPER_LETTER 1) and A4 (DMPAPER_A4 9), two trays.
    private static NativePrinting.PrinterCapabilities Office ()
    {
        var capabilities = new NativePrinting.PrinterCapabilities { CanDuplex = true, CanCollate = true, MaximumCopies = 999 };
        capabilities.PaperSizes.Add (new PaperSize ("Letter", 850, 1100) { RawKind = 1 });
        capabilities.MediaKeywords.Add ("1");
        capabilities.PaperSizes.Add (new PaperSize ("A4", 827, 1169) { RawKind = 9 });
        capabilities.MediaKeywords.Add ("9");
        capabilities.PaperSources.Add (new PaperSource { SourceName = "Tray 1", RawKind = 257 });
        capabilities.PaperSources.Add (new PaperSource { SourceName = "Tray 2", RawKind = 258 });
        return capabilities;
    }

    [Fact]
    public void The_job_settings_are_written_into_the_drivers_devmode ()
    {
        var settings = new PrinterSettings { Copies = 3, Collate = true, Duplex = Duplex.Horizontal };
        var page = new PageSettings { PaperWidth = 827, PaperHeight = 1169, Landscape = true, Color = false };
        page.PaperSource = new PaperSource { SourceName = "Tray 2" };
        var devmode = DriverDefaults ();

        WinSpool.ApplyJob (devmode, settings, page, Office ());

        Assert.Equal (3, Field (devmode, WinSpool.DevModeCopies));
        Assert.Equal (1, Field (devmode, WinSpool.DevModeCollate));
        // DMDUP_HORIZONTAL, DMORIENT_LANDSCAPE, DMPAPER_A4, the tray's own id, DMCOLOR_MONOCHROME.
        Assert.Equal (3, Field (devmode, WinSpool.DevModeDuplex));
        Assert.Equal (2, Field (devmode, WinSpool.DevModeOrientation));
        Assert.Equal (9, Field (devmode, WinSpool.DevModePaperSize));
        Assert.Equal (258, Field (devmode, WinSpool.DevModeDefaultSource));
        Assert.Equal (1, Field (devmode, WinSpool.DevModeColor));

        const uint expected = WinSpool.DmCopies | WinSpool.DmCollate | WinSpool.DmDuplex | WinSpool.DmOrientation
            | WinSpool.DmPaperSize | WinSpool.DmDefaultSource | WinSpool.DmColor;
        Assert.Equal (expected, Fields (devmode));
    }

    [Fact]
    public void What_the_caller_never_chose_is_left_to_the_driver ()
    {
        // Default settings, and a paper (Legal) this printer does not list.
        var settings = new PrinterSettings ();
        var page = new PageSettings { PaperWidth = 850, PaperHeight = 1400 };
        var devmode = DriverDefaults ();

        WinSpool.ApplyJob (devmode, settings, page, Office ());

        // The driver's own duplex, paper, tray and colour stand, and the fields word does not claim them.
        Assert.Equal (0x77, Field (devmode, WinSpool.DevModeDuplex));
        Assert.Equal (0x77, Field (devmode, WinSpool.DevModePaperSize));
        Assert.Equal (0x77, Field (devmode, WinSpool.DevModeDefaultSource));
        Assert.Equal (0x77, Field (devmode, WinSpool.DevModeColor));
        Assert.Equal (0x77, Field (devmode, WinSpool.DevModeCollate));

        Assert.Equal (1, Field (devmode, WinSpool.DevModeCopies));
        Assert.Equal (1, Field (devmode, WinSpool.DevModeOrientation));
        Assert.Equal (WinSpool.DmCopies | WinSpool.DmOrientation, Fields (devmode));
    }

    [Fact]
    public void Fields_the_driver_already_set_are_kept ()
    {
        var devmode = DriverDefaults ();
        // DM_PRINTQUALITY, which the job never writes.
        const uint quality = 0x400;
        Array.Copy (BitConverter.GetBytes (quality), 0, devmode, WinSpool.DevModeFields, 4);

        WinSpool.ApplyJob (devmode, new PrinterSettings (), new PageSettings (), Office ());

        Assert.Equal (quality, Fields (devmode) & quality);
    }

    [Fact]
    public void Copies_the_driver_cannot_make_are_left_for_the_job_to_repeat ()
    {
        var office = Office ();
        var one_at_a_time = new NativePrinting.PrinterCapabilities ();
        var no_collation = new NativePrinting.PrinterCapabilities { MaximumCopies = 99 };

        Assert.Equal (5, WinSpool.DriverCopies (new PrinterSettings { Copies = 5, Collate = true }, office));
        Assert.Equal (1, WinSpool.DriverCopies (new PrinterSettings { Copies = 5 }, one_at_a_time));
        // It can count to five, but not keep the sets together.
        Assert.Equal (1, WinSpool.DriverCopies (new PrinterSettings { Copies = 5, Collate = true }, no_collation));
        Assert.Equal (5, WinSpool.DriverCopies (new PrinterSettings { Copies = 5 }, no_collation));
        Assert.Equal (1, WinSpool.DriverCopies (new PrinterSettings { Copies = 0 }, office));

        // And the DEVMODE asks for one, not five, when the job will send the rest.
        var devmode = DriverDefaults ();
        WinSpool.ApplyJob (devmode, new PrinterSettings { Copies = 5, Collate = true }, new PageSettings (), no_collation);
        Assert.Equal (1, Field (devmode, WinSpool.DevModeCopies));
        Assert.Equal (0u, Fields (devmode) & WinSpool.DmCollate);
    }

    [Fact]
    public void A_devmode_too_short_to_hold_the_fields_is_not_written ()
    {
        var devmode = new byte[WinSpool.DevModeMinimumSize - 1];

        WinSpool.ApplyJob (devmode, new PrinterSettings { Copies = 2 }, new PageSettings (), Office ());

        Assert.All (devmode, value => Assert.Equal (0, value));
    }

    [Fact]
    public void The_spooler_answers_for_its_printers_without_throwing ()
    {
        if (!OperatingSystem.IsWindows ())
            return;

        // Whatever this machine has installed: only that asking is safe, and the default is one of them.
        var printers = WinSpool.Printers ();

        if (printers.Default.Length > 0)
            Assert.Contains (printers.Default, printers.Names);

        // A printer that does not exist has nothing to report, rather than an exception.
        var nowhere = WinSpool.Capabilities ("No Such Printer " + Guid.NewGuid ());
        Assert.Empty (nowhere.PaperSizes);
        Assert.False (nowhere.CanDuplex);
    }

    [Fact]
    public void A_job_for_a_printer_that_is_not_installed_is_refused ()
    {
        if (!OperatingSystem.IsWindows ())
            return;

        var settings = new PrinterSettings { PrinterName = "No Such Printer " + Guid.NewGuid () };

        Assert.Throws<InvalidPrinterException> (() => WinSpool.Job.Open (settings, "Report"));
    }

    [Fact]
    public void A_page_is_rasterised_at_300_DPI_at_most ()
    {
        // Letter on a 1200 DPI laser: a quarter of the device's pixels each way, not 540 MB of them.
        Assert.Equal ((2550, 3300, 300, 300), WinSpool.RasterFor (1200, 1200, 10200, 13200));
        // A 203 DPI label printer keeps its own pixels.
        Assert.Equal ((812, 1218, 203, 203), WinSpool.RasterFor (203, 203, 812, 1218));
        // Each axis by itself, for a driver with unequal resolutions.
        Assert.Equal ((2550, 3300, 300, 300), WinSpool.RasterFor (600, 1200, 5100, 13200));

        // Raster edges land on device pixels by one rounding, so bands and their neighbours meet.
        Assert.Equal (400, WinSpool.Scale (100, 1200, 300));
        Assert.Equal (100, WinSpool.Scale (100, 203, 203));
    }

    [Fact]
    public void Only_the_inked_part_of_a_band_is_sent ()
    {
        const int width = 8, rows = 5;
        var pixels = new byte[width * (rows + 1) * 4];
        Array.Fill (pixels, (byte) 0xFF);

        Assert.Null (WinSpool.InkBounds (pixels, width, rows));

        // Ink at (2,1) and (5,3); and at (0,5), a row past the ones asked about.
        pixels[((1 * width) + 2) * 4] = 0;
        pixels[((3 * width) + 5) * 4 + 1] = 0x10;
        pixels[5 * width * 4] = 0;

        Assert.Equal (System.Drawing.Rectangle.FromLTRB (2, 1, 6, 4), WinSpool.InkBounds (pixels, width, rows));
    }

    // The whole job, through the real spooler, to the "Microsoft Print to PDF" virtual printer writing a
    // file: opt-in (MAJORSILENCE_PRINT_TO_PDF_PRINTER=1), since it needs that printer and a running spooler.
    [Fact]
    public void A_job_reaches_the_spooler_and_comes_out_of_a_virtual_printer ()
    {
        const string printer = "Microsoft Print to PDF";

        if (!OperatingSystem.IsWindows () || Environment.GetEnvironmentVariable ("MAJORSILENCE_PRINT_TO_PDF_PRINTER") != "1")
            return;

        var output = System.IO.Path.Combine (System.IO.Path.GetTempPath (), "mf-spooler-" + Guid.NewGuid ().ToString ("N") + ".pdf");
        var settings = new PrinterSettings { PrinterName = printer, Copies = 2, Collate = true };

        try {
            using (var job = WinSpool.Job.Open (settings, "Majorsilence.Forms spooler test")) {
                job.OutputFile = output;

                // Two pages, the second landscape, so the device context is reset between them.
                foreach (var landscape in new[] { false, true }) {
                    var page = new PageSettings { Landscape = landscape };
                    using var recorder = new SkiaSharp.SKPictureRecorder ();
                    var canvas = recorder.BeginRecording (new SkiaSharp.SKRect (0, 0, page.Bounds.Width, page.Bounds.Height));
                    using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black };
                    canvas.DrawRect (100, 100, 300, 200, paint);
                    job.Page (recorder.EndRecording (), page);
                }

                job.Finish ();
            }

            // The spooler writes the file after EndDoc returns.
            var deadline = DateTime.UtcNow.AddSeconds (30);

            while (DateTime.UtcNow < deadline && (!System.IO.File.Exists (output) || new System.IO.FileInfo (output).Length == 0))
                System.Threading.Thread.Sleep (200);

            Assert.True (System.IO.File.Exists (output), "the virtual printer wrote no file");
            Assert.True (new System.IO.FileInfo (output).Length > 0);
        } finally {
            var keep = Environment.GetEnvironmentVariable ("MAJORSILENCE_KEEP_PRINT_OUTPUT");

            if (keep is not null && System.IO.File.Exists (output))
                System.IO.File.Copy (output, keep, overwrite: true);

            try { System.IO.File.Delete (output); } catch (System.IO.IOException) { }
        }
    }
}
