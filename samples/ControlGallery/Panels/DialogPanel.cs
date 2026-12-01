using System.Linq;
using Majorsilence.Forms;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Printing;

namespace ControlGallery.Panels
{
    public class DialogPanel : Panel
    {
        public DialogPanel ()
        {
            var label = Controls.Add (new Label {
                Left = 160,
                Top = 10,
                Width = 400
            });

            var button1 = Controls.Add (new Button {
                Text = "Show Dialog",
                Left = 10,
                Top = 10,
                Width = 130
            });

            button1.Click += async (o, e) => {
                label.Text = (await new DialogForm ().ShowDialogAsync (FindForm ()!)).ToString ();
            };

            // This dialog shouldn't show because the DialogResult has already been set
            var button2 = Controls.Add (new Button {
                Text = "Already Set Dialog",
                Left = 10,
                Top = 50,
                Width = 130
            });

            button2.Click += async (o, e) => {
                var dialog = new DialogForm { DialogResult = DialogResult.OK };
                label.Text = (await dialog.ShowDialogAsync (FindForm ()!)).ToString ();
            };

            var button3 = Controls.Add (new Button {
                Text = "Two Dialogs",
                Left = 10,
                Top = 90,
                Width = 130
            });

            button3.Click += async (o, e) => {
                label.Text = (await new DialogForm ().ShowDialogAsync (FindForm ()!)).ToString ();
                label.Text = (await new DialogForm ().ShowDialogAsync (FindForm ()!)).ToString ();
            };

            // One three-page document behind the three printing dialogs.
            var document = CreateDocument ();

            var info = Controls.Add (new Label { Left = 160, Top = 130, Width = 520, Height = 300 });

            var setup = Controls.Add (new Button { Text = "Page Setup", Left = 10, Top = 130, Width = 130 });
            setup.Click += async (o, e) => {
                using var dialog = new PageSetupDialog { Document = document };
                label.Text = (await dialog.ShowDialogAsync (FindForm ())).ToString ();
            };

            var preview = Controls.Add (new Button { Text = "Print Preview", Left = 10, Top = 170, Width = 130 });
            preview.Click += async (o, e) => {
                using var dialog = new PrintPreviewDialog { Document = document };
                await dialog.ShowDialogAsync (FindForm ());
            };

            var print = Controls.Add (new Button { Text = "Print", Left = 10, Top = 210, Width = 130 });
            print.Click += async (o, e) => {
                using var dialog = new PrintDialog { Document = document };

                if (await dialog.ShowDialogAsync (FindForm ()) != DialogResult.OK)
                    return;

                try {
                    var path = document.Print ();
                    var settings = document.PrinterSettings;
                    label.Text = settings.PrintToFile
                        ? "Wrote " + path
                        : $"Sent to {settings.PrinterName} ({settings.Copies} x)";
                } catch (InvalidPrinterException ex) {
                    label.Text = ex.Message;
                }

                info.Text = Describe (document.PrinterSettings);
            };

            // What the system says about its printers: the spooler on Windows, CUPS on macOS and Linux.
            var printers = Controls.Add (new Button { Text = "Printers", Left = 10, Top = 250, Width = 130 });
            printers.Click += (o, e) => info.Text = Describe (document.PrinterSettings);
        }

        private static string Describe (PrinterSettings settings)
        {
            var installed = PrinterSettings.InstalledPrinters;

            if (installed.Count == 0)
                return "The system reports no printers.";

            var lines = new System.Collections.Generic.List<string> { $"{installed.Count} printer(s):" };

            foreach (var name in installed)
                lines.Add ((name == settings.PrinterName ? "  > " : "    ") + name);

            var sizes = settings.PaperSizes;
            var shown = string.Join (", ", sizes.Take (6).Select (size => size.PaperName));

            lines.Add (string.Empty);
            lines.Add (settings.PrinterName + (settings.IsDefaultPrinter ? " (default)" : string.Empty));
            lines.Add ($"  Paper: {shown}{(sizes.Count > 6 ? $", and {sizes.Count - 6} more" : string.Empty)}");
            lines.Add ("  Trays: " + string.Join (", ", settings.PaperSources.Select (source => source.SourceName)));
            lines.Add ("  Resolutions: " + string.Join (", ", settings.PrinterResolutions.Take (4).Select (r => $"{r.X}x{r.Y}")));
            lines.Add ($"  Two-sided: {(settings.CanDuplex ? "yes" : "no")}   Colour: {(settings.SupportsColor ? "yes" : "no")}");

            return string.Join ("\n", lines);
        }

        private static PrintDocument CreateDocument ()
        {
            var document = new PrintDocument { DocumentName = "Gallery sample" };
            var page = 0;

            document.BeginPrint += (o, e) => page = 0;
            document.PrintPage += (o, e) => {
                using var font = new Font ("Arial", 24);
                e.Graphics.DrawString ($"Page {++page} of 3", font, Brushes.Black, e.MarginBounds.Left, e.MarginBounds.Top);
                e.Graphics.DrawRectangle (Pens.Black, e.MarginBounds);
                e.HasMorePages = page < 3;
            };

            return document;
        }
    }
}
