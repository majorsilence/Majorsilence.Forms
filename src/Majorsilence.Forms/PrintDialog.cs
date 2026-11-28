using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using Majorsilence.Forms.Printing;

namespace Majorsilence.Forms
{
    /// <summary>
    /// A dialog for choosing the printer, the number of copies and the pages to print.
    /// </summary>
    /// <remarks>
    /// A <see cref="Form"/> standing in for the Win32 <c>PrintDlg</c> dialog upstream wraps
    /// (<c>Printing/PrintDialog.cs</c>). OK writes the choices into <see cref="PrinterSettings"/>; nothing is
    /// printed until the caller prints. The page range is information for the <c>PrintPage</c> handler, as in
    /// WinForms: the document is not filtered for it.
    /// </remarks>
    public partial class PrintDialog : Form
    {
        private const string SystemDefault = "System default printer";

        private PrintDocument? document;
        private PrinterSettings? assigned_settings;
        private PrinterSettings? own_settings;

        internal readonly ComboBox PrinterBox;
        internal readonly NumericUpDown CopiesBox;
        internal readonly CheckBox CollateBox;
        internal readonly RadioButton AllPagesButton;
        internal readonly RadioButton SomePagesButton;
        internal readonly RadioButton SelectionButton;
        internal readonly RadioButton CurrentPageButton;
        internal readonly NumericUpDown FromBox;
        internal readonly NumericUpDown ToBox;
        internal readonly CheckBox PrintToFileBox;
        internal readonly TextBox FileNameBox;
        internal readonly Label ErrorLabel;
        internal readonly Button PrintButton;

        /// <summary>Initializes a new instance.</summary>
        public PrintDialog ()
        {
            Text = "Print";
            AllowMaximize = false;
            AllowMinimize = false;
            Size = new Size (420, 400);
            StartPosition = FormStartPosition.CenterParent;

            Controls.Add (new Label { Text = "Printer:", Left = 14, Top = 16, Width = 70 });
            PrinterBox = Controls.Add (new ComboBox { Left = 90, Top = 14, Width = 300, DropDownStyle = ComboBoxStyle.DropDownList });

            Controls.Add (new Label { Text = "Copies:", Left = 14, Top = 52, Width = 70 });
            CopiesBox = Controls.Add (new NumericUpDown { Left = 90, Top = 50, Width = 80, Minimum = 1, Maximum = 9999, Value = 1 });
            CollateBox = Controls.Add (new CheckBox { Text = "Collate", Left = 190, Top = 52, Width = 100 });

            // In a panel of their own so the four make one radio group.
            var range = Controls.Add (new Panel { Left = 14, Top = 86, Width = 380, Height = 136 });
            AllPagesButton = range.Controls.Add (new RadioButton { Text = "All pages", Left = 0, Top = 4, Width = 140 });
            SomePagesButton = range.Controls.Add (new RadioButton { Text = "Pages from", Left = 0, Top = 36, Width = 110 });
            FromBox = range.Controls.Add (new NumericUpDown { Left = 114, Top = 34, Width = 80, Minimum = 0, Maximum = int.MaxValue });
            range.Controls.Add (new Label { Text = "to", Left = 202, Top = 36, Width = 24 });
            ToBox = range.Controls.Add (new NumericUpDown { Left = 230, Top = 34, Width = 80, Minimum = 0, Maximum = int.MaxValue });
            SelectionButton = range.Controls.Add (new RadioButton { Text = "Selection", Left = 0, Top = 68, Width = 140 });
            CurrentPageButton = range.Controls.Add (new RadioButton { Text = "Current page", Left = 0, Top = 100, Width = 140 });

            PrintToFileBox = Controls.Add (new CheckBox { Text = "Print to file (PDF)", Left = 14, Top = 232, Width = 200 });
            FileNameBox = Controls.Add (new TextBox { Left = 14, Top = 260, Width = 376 });
            PrintToFileBox.CheckedChanged += (_, _) => FileNameBox.Enabled = PrintToFileBox.Checked;

            ErrorLabel = Controls.Add (new Label { Left = 14, Top = 292, Width = 376, Visible = false, ForeColor = Color.Firebrick });

            PrintButton = Controls.Add (new Button { Text = "Print", Width = 80, Left = 222, Top = 320 });
            PrintButton.Click += (_, _) => {
                if (Commit ())
                    DialogResult = DialogResult.OK;
            };

            var cancel = Controls.Add (new Button { Text = "Cancel", Width = 80, Left = 310, Top = 320 });
            cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;

            AcceptButton = PrintButton;
            CancelButton = cancel;
        }

        /// <summary>Gets or sets the document whose <see cref="PrintDocument.PrinterSettings"/> are edited.</summary>
        public PrintDocument? Document {
            get => document;
            set {
                document = value;
                assigned_settings = null;
            }
        }

        /// <summary>Gets or sets the settings the dialog edits. Setting them clears <see cref="Document"/>, as upstream.</summary>
        public PrinterSettings PrinterSettings {
            get => assigned_settings ?? document?.PrinterSettings ?? (own_settings ??= new PrinterSettings ());
            set {
                if (ReferenceEquals (value, PrinterSettings))
                    return;

                assigned_settings = value;
                document = null;
            }
        }

        /// <summary>Gets or sets whether the print-to-file option is shown.</summary>
        public bool AllowPrintToFile { get; set; } = true;

        /// <summary>Gets or sets whether the page-range choice is enabled.</summary>
        public bool AllowSomePages { get; set; }

        /// <summary>Gets or sets whether the "Selection" choice is enabled.</summary>
        public bool AllowSelection { get; set; }

        /// <inheritdoc/>
        protected override void OnVisibleChanged (EventArgs e)
        {
            // Read on every show: a dialog kept in a field is shown again with different settings.
            if (Visible)
                ReadSettings ();

            base.OnVisibleChanged (e);
        }

        private void ReadSettings ()
        {
            var settings = PrinterSettings;

            PrinterBox.Items.Clear ();

            foreach (string? name in PrinterSettings.InstalledPrinters)
                PrinterBox.Items.Add (name!);

            var current = settings.PrinterName;

            if (current.Length == 0) {
                PrinterBox.Items.Insert (0, SystemDefault);
                current = SystemDefault;
            } else if (!PrinterBox.Items.Contains (current)) {
                PrinterBox.Items.Add (current);
            }

            PrinterBox.SelectedIndex = PrinterBox.Items.IndexOf (current);

            CopiesBox.Maximum = Math.Max (1, settings.MaximumCopies);
            CopiesBox.Value = Math.Min (CopiesBox.Maximum, Math.Max (1, (int) settings.Copies));
            CollateBox.Checked = settings.Collate;

            SomePagesButton.Enabled = AllowSomePages;
            SelectionButton.Enabled = AllowSelection;
            CurrentPageButton.Visible = AllowCurrentPage;
            FromBox.Enabled = ToBox.Enabled = AllowSomePages;
            FromBox.Value = Math.Max (0, settings.FromPage);
            ToBox.Value = Math.Max (0, settings.ToPage);

            var selected = settings.PrintRange switch {
                PrintRange.SomePages when AllowSomePages => SomePagesButton,
                PrintRange.Selection when AllowSelection => SelectionButton,
                PrintRange.CurrentPage when AllowCurrentPage => CurrentPageButton,
                _ => AllPagesButton,
            };
            selected.Checked = true;

            PrintToFileBox.Visible = FileNameBox.Visible = AllowPrintToFile;
            PrintToFileBox.Checked = PrintToFile || settings.PrintToFile;
            FileNameBox.Enabled = PrintToFileBox.Checked;
            FileNameBox.Text = settings.PrintFileName.Length > 0 ? settings.PrintFileName : DefaultFileName ();

            ErrorLabel.Visible = false;
        }

        private string DefaultFileName ()
            => Path.Combine (Environment.GetFolderPath (Environment.SpecialFolder.MyDocuments),
                PrintDocument.MakeSafeFileName (document?.DocumentName ?? "document") + ".pdf");

        // Takes the choices into PrinterSettings. A range or file name that cannot be printed keeps the dialog
        // open with the reason shown, where PrintDlg shows a message box.
        private bool Commit ()
        {
            var settings = PrinterSettings;
            var range = SomePagesButton.Checked ? PrintRange.SomePages
                : SelectionButton.Checked ? PrintRange.Selection
                : CurrentPageButton.Checked ? PrintRange.CurrentPage
                : PrintRange.AllPages;

            var from = (int) FromBox.Value;
            var to = (int) ToBox.Value;

            if (range == PrintRange.SomePages) {
                // A MaximumPage of 0 is one nobody set.
                var maximum = settings.MaximumPage > 0 ? settings.MaximumPage : int.MaxValue;

                if (from > to || from < settings.MinimumPage || to > maximum)
                    return Refuse (maximum == int.MaxValue
                        ? "The last page must not come before the first."
                        : string.Format (CultureInfo.CurrentCulture, "Enter pages between {0} and {1}.", settings.MinimumPage, maximum));
            }

            var to_file = AllowPrintToFile && PrintToFileBox.Checked;

            if (to_file && string.IsNullOrWhiteSpace (FileNameBox.Text))
                return Refuse ("Enter the name of the file to print to.");

            var printer = PrinterBox.SelectedItem?.ToString () ?? SystemDefault;

            // Left alone unless changed, so an untouched default stays "the default".
            if (printer != SystemDefault && printer != settings.PrinterName)
                settings.PrinterName = printer;

            settings.Copies = (short) Math.Min (short.MaxValue, CopiesBox.Value);
            settings.Collate = CollateBox.Checked;
            settings.PrintRange = range;
            settings.FromPage = from;
            settings.ToPage = to;

            if (AllowPrintToFile) {
                PrintToFile = to_file;
                settings.PrintToFile = to_file;

                if (to_file)
                    settings.PrintFileName = FileNameBox.Text.Trim ();
            }

            return true;
        }

        private bool Refuse (string reason)
        {
            ErrorLabel.Text = reason;
            ErrorLabel.Visible = true;
            return false;
        }
    }
}
