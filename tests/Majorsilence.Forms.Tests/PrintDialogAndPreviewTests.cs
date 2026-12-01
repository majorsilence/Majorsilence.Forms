using System.Diagnostics;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Printing;
using Xunit;

namespace Majorsilence.Forms.Tests;

// The print, page setup and preview dialogs, and the job settings that reach the printer.
[Collection ("Headless")]
public class PrintDialogAndPreviewTests
{
    private static PrintDocument Pages (int count)
    {
        var document = new PrintDocument ();
        var page = 0;
        document.BeginPrint += (_, _) => page = 0;
        document.PrintPage += (_, e) => e.HasMorePages = ++page < count;
        return document;
    }

    private static Form Owner ()
    {
        HeadlessRenderer.Use ();
        var owner = new Form ();
        owner.Show ();
        return owner;
    }

    [Fact]
    public void QueryPageSettings_changes_apply_to_that_page_only ()
    {
        using var document = Pages (3);
        var sizes = new System.Collections.Generic.List<System.Drawing.Size> ();
        var query = 0;
        document.QueryPageSettings += (_, e) => {
            if (++query == 2) {
                e.PageSettings.Landscape = true;
                e.PageSettings.Margins.Left = 25;
            }
        };
        var lefts = new System.Collections.Generic.List<int> ();
        document.PrintPage += (_, e) => {
            sizes.Add (e.PageBounds.Size);
            lefts.Add (e.MarginBounds.Left);
        };

        using var stream = new System.IO.MemoryStream ();
        document.PrintToPdf (stream);

        Assert.Equal (new System.Drawing.Size (850, 1100), sizes[0]);
        Assert.Equal (new System.Drawing.Size (1100, 850), sizes[1]);
        Assert.Equal (new System.Drawing.Size (850, 1100), sizes[2]);
        Assert.Equal (new[] { 100, 25, 100 }, lefts);
        Assert.False (document.DefaultPageSettings.Landscape);
        Assert.Equal (100, document.DefaultPageSettings.Margins.Left);
    }

    [Fact]
    public void Job_settings_become_lp_options ()
    {
        if (System.OperatingSystem.IsWindows ())
            return;

        var settings = new PrinterSettings { Copies = 3, Collate = true, Duplex = Duplex.Horizontal };
        ProcessStartInfo command = NativePrinting.Command ("a.pdf", settings, "Report");

        Assert.Equal (new[] { "-n", "3", "-o", "collate=true", "-o", "sides=two-sided-short-edge", "-t", "Report", "a.pdf" },
            command.ArgumentList);
    }

    [Fact]
    public void The_installed_and_default_printers_are_reported ()
    {
        NativePrinting.PrinterQueryOverride = () => new NativePrinting.PrinterList (
            NativePrinting.ParsePrinterNames ("Laser\nInk\n"),
            NativePrinting.ParseDefaultPrinter ("system default destination: Ink\n"));

        try {
            var settings = new PrinterSettings ();

            Assert.Equal (new[] { "Laser", "Ink" }, PrinterSettings.InstalledPrinters.Cast<string> ());
            Assert.Equal ("Ink", settings.PrinterName);
            Assert.True (settings.IsDefaultPrinter);
            // The default is not named on the command line: nothing was chosen.
            Assert.Empty (settings.ExplicitPrinterName);

            settings.PrinterName = "Nowhere";
            Assert.False (settings.IsValid);
            Assert.False (settings.IsDefaultPrinter);
            Assert.Empty (NativePrinting.ParseDefaultPrinter ("no system default destination\n"));
        } finally {
            NativePrinting.PrinterQueryOverride = null;
        }
    }

    [Fact]
    public async Task PrintDialog_writes_the_choices_into_the_document_settings_on_OK ()
    {
        using var owner = Owner ();
        using var document = Pages (1);
        document.PrinterSettings.MaximumPage = 10;
        using var dialog = new PrintDialog { Document = document, AllowSomePages = true };

        var shown = dialog.ShowDialogAsync (owner);
        dialog.CopiesBox.Value = 4;
        dialog.CollateBox.Checked = true;
        dialog.SomePagesButton.Checked = true;
        dialog.FromBox.Value = 2;
        dialog.ToBox.Value = 11;
        dialog.PrintButton.PerformClick ();

        // Past MaximumPage: refused, the dialog stays and nothing is written.
        Assert.False (shown.IsCompleted);
        Assert.True (dialog.ErrorLabel.Visible);
        Assert.Equal (1, document.PrinterSettings.Copies);

        dialog.ToBox.Value = 5;
        dialog.PrintButton.PerformClick ();

        Assert.Equal (DialogResult.OK, await shown);
        var settings = document.PrinterSettings;
        Assert.Equal (4, settings.Copies);
        Assert.True (settings.Collate);
        Assert.Equal (PrintRange.SomePages, settings.PrintRange);
        Assert.Equal (2, settings.FromPage);
        Assert.Equal (5, settings.ToPage);
    }

    [Fact]
    public async Task PrintDialog_Cancel_changes_nothing_and_a_second_show_reads_again ()
    {
        using var owner = Owner ();
        var settings = new PrinterSettings ();
        using var dialog = new PrintDialog { PrinterSettings = settings };
        Assert.Same (settings, dialog.PrinterSettings);

        var shown = dialog.ShowDialogAsync (owner);
        dialog.CopiesBox.Value = 7;
        dialog.DialogResult = DialogResult.Cancel;
        await shown;
        Assert.Equal (1, settings.Copies);

        settings.Copies = 2;
        shown = dialog.ShowDialogAsync (owner);
        Assert.Equal (2, dialog.CopiesBox.Value);
        dialog.DialogResult = DialogResult.Cancel;
        await shown;
    }

    [Fact]
    public async Task PageSetupDialog_writes_paper_orientation_and_margins ()
    {
        using var owner = Owner ();
        var page = new PageSettings ();
        using var dialog = new PageSetupDialog { PageSettings = page, EnableMetric = false };

        var shown = dialog.ShowDialogAsync (owner);
        Assert.Equal (1.00m, dialog.LeftBox.Value);

        dialog.PaperBox.SelectedIndex = dialog.PaperBox.Items.Cast<object> ().ToList ().FindIndex (i => i.ToString () == "A4");
        dialog.LandscapeButton.Checked = true;
        dialog.LeftBox.Value = 0.25m;
        dialog.OkButton.PerformClick ();

        Assert.Equal (DialogResult.OK, await shown);
        Assert.Equal (827, page.PaperWidth);
        Assert.Equal (1169, page.PaperHeight);
        Assert.True (page.Landscape);
        Assert.Equal (25, page.Margins.Left);
        Assert.Equal (100, page.Margins.Top);
    }

    [Fact]
    public async Task Preview_dialog_shown_with_an_owner_previews_under_a_bar ()
    {
        using var owner = Owner ();
        using var document = Pages (3);
        using var dialog = new PrintPreviewDialog { Document = document };
        var preview = dialog.PrintPreviewControl;

        var shown = dialog.ShowDialogAsync ((IWin32Window) owner);

        Assert.Same (dialog, preview.FindForm ());
        Assert.Equal ("of 3", dialog.PageCountLabel.Text);
        // The bar has its own strip: the preview starts below it.
        Assert.True (preview.Top >= dialog.PrintButton.Parent!.Bottom, $"preview at {preview.Top}");

        dialog.PageBox.Value = 3;
        Assert.Equal (2, preview.StartPage);

        dialog.LayoutBox.SelectedIndex = 1;
        Assert.Equal (2, preview.Columns);

        dialog.ZoomBox.SelectedIndex = 4; // 100%
        Assert.False (preview.AutoZoom);
        Assert.Equal (1d, preview.Zoom);

        dialog.CloseButton.PerformClick ();
        await shown;
    }

    [Fact]
    public async Task Preview_Print_button_prints_the_document ()
    {
        using var owner = Owner ();
        using var document = Pages (1);
        using var dialog = new PrintPreviewDialog { Document = document };
        var sent = 0;
        NativePrinting.LauncherOverride = _ => { sent++; return true; };

        try {
            var shown = dialog.ShowDialogAsync (owner);
            dialog.PrintButton.PerformClick ();
            Assert.Equal (1, sent);
            dialog.Close ();
            await shown;
        } finally {
            NativePrinting.LauncherOverride = null;
        }
    }

    [Fact]
    public void Turning_a_preview_page_does_not_run_the_document_again ()
    {
        HeadlessRenderer.Use ();
        using var document = Pages (3);
        var runs = 0;
        document.BeginPrint += (_, _) => runs++;
        using var preview = new PrintPreviewControl { Document = document };

        preview.StartPage = 2;

        Assert.Equal (1, runs);
        Assert.Equal (2, preview.StartPage);
    }

    [Fact]
    public void A_zoomed_page_scrolls_with_the_wheel_before_turning ()
    {
        HeadlessRenderer.Use ();
        using var form = new Form { Width = 500, Height = 400 };
        using var document = Pages (2);
        var preview = new PrintPreviewControl { Width = 300, Height = 200, AutoZoom = false, Zoom = 0.5 };
        form.Controls.Add (preview);
        form.Show ();
        preview.Document = document;

        var top = preview.PageBoundsAt (0).Top;
        preview.RaiseMouseWheel (new MouseEventArgs (MouseButtons.None, 0, 10, 10, new System.Drawing.Point (0, -1)));
        Assert.True (preview.PageBoundsAt (0).Top < top, "the page did not scroll");
        Assert.Equal (0, preview.StartPage);

        for (var i = 0; i < 20 && preview.StartPage == 0; i++)
            preview.RaiseMouseWheel (new MouseEventArgs (MouseButtons.None, 0, 10, 10, new System.Drawing.Point (0, -1)));

        Assert.Equal (1, preview.StartPage);
    }

    [Fact]
    public void A_thin_line_survives_the_preview_s_scaling_on_every_side ()
    {
        HeadlessRenderer.Use ();
        using var document = new PrintDocument ();
        document.PrintPage += (_, e) => e.Graphics!.DrawRectangle (Majorsilence.Forms.Drawing.Pens.Black, e.MarginBounds);

        // Small enough that the page is shown at well under half size, where picking the nearest pixel
        // keeps a one-pixel line or loses it by where the line happens to fall.
        var preview = new PrintPreviewControl { Width = 400, Height = 500, Document = document };
        // At the scale the control really paints at (RenderOnForm's default), so the bitmap is in the same
        // device pixels as PageBoundsAt: at an explicit 1f the probes fell outside it under MF_HEADLESS_SCALE=2.
        using var bitmap = PaintSurface.RenderOnForm (preview);

        var page = preview.PageBoundsAt (0);
        var scale = page.Width / 850f;

        // The margin box: an inch in from each edge of a Letter page.
        var left = page.Left + (100 * scale);
        var top = page.Top + (100 * scale);
        var right = page.Left + (750 * scale);
        var bottom = page.Top + (1000 * scale);
        var centre_x = (left + right) / 2;
        var centre_y = (top + bottom) / 2;

        int Darkest (float x, float y, bool across_x)
        {
            var darkest = 255;

            for (var d = -3; d <= 3; d++) {
                var pixel = bitmap.GetPixel ((int) (across_x ? x + d : x), (int) (across_x ? y : y + d));
                darkest = Math.Min (darkest, (pixel.Red + pixel.Green + pixel.Blue) / 3);
            }

            return darkest;
        }

        var paper = Darkest (centre_x, centre_y, true);

        Assert.True (paper - Darkest (left, centre_y, true) > 40, "the left edge is missing");
        Assert.True (paper - Darkest (right, centre_y, true) > 40, "the right edge is missing");
        Assert.True (paper - Darkest (centre_x, top, false) > 40, "the top edge is missing");
        Assert.True (paper - Darkest (centre_x, bottom, false) > 40, "the bottom edge is missing");
    }
}
