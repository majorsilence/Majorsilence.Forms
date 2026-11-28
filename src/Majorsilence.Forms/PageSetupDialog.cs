using System;
using System.Drawing;
using System.Globalization;
using Majorsilence.Forms.Printing;

namespace Majorsilence.Forms
{
    /// <summary>
    /// A dialog for choosing the paper size, orientation and margins of a page.
    /// </summary>
    /// <remarks>
    /// A <see cref="Form"/> standing in for the Win32 <c>PageSetupDlg</c> dialog upstream wraps
    /// (<c>Printing/PageSetupDialog.cs</c>). OK writes the choices into <see cref="PageSettings"/>. Margins are
    /// shown in millimetres when <see cref="EnableMetric"/> is set and the current region is metric, otherwise
    /// in inches; they are stored in hundredths of an inch either way.
    /// </remarks>
    public partial class PageSetupDialog : Form
    {
        private PrintDocument? document;
        private PageSettings? assigned_page;
        private PrinterSettings? assigned_printer;
        private PageSettings? own_page;
        private bool metric;

        internal readonly ComboBox PaperBox;
        internal readonly RadioButton PortraitButton;
        internal readonly RadioButton LandscapeButton;
        internal readonly NumericUpDown LeftBox;
        internal readonly NumericUpDown RightBox;
        internal readonly NumericUpDown TopBox;
        internal readonly NumericUpDown BottomBox;
        internal readonly Label ErrorLabel;
        internal readonly Button OkButton;
        private readonly Label margins_label;

        /// <summary>Initializes a new instance.</summary>
        public PageSetupDialog ()
        {
            Text = "Page setup";
            AllowMaximize = false;
            AllowMinimize = false;
            Size = new Size (380, 370);
            StartPosition = FormStartPosition.CenterParent;

            Controls.Add (new Label { Text = "Paper:", Left = 14, Top = 16, Width = 90 });
            PaperBox = Controls.Add (new ComboBox { Left = 110, Top = 14, Width = 240, DropDownStyle = ComboBoxStyle.DropDownList });

            var orientation = Controls.Add (new Panel { Left = 14, Top = 50, Width = 340, Height = 34 });
            orientation.Controls.Add (new Label { Text = "Orientation:", Left = 0, Top = 6, Width = 90 });
            PortraitButton = orientation.Controls.Add (new RadioButton { Text = "Portrait", Left = 96, Top = 4, Width = 100 });
            LandscapeButton = orientation.Controls.Add (new RadioButton { Text = "Landscape", Left = 200, Top = 4, Width = 120 });

            margins_label = Controls.Add (new Label { Left = 14, Top = 96, Width = 340 });
            LeftBox = AddMargin ("Left:", 14, 124);
            RightBox = AddMargin ("Right:", 190, 124);
            TopBox = AddMargin ("Top:", 14, 160);
            BottomBox = AddMargin ("Bottom:", 190, 160);

            ErrorLabel = Controls.Add (new Label { Left = 14, Top = 200, Width = 340, Height = 40, Visible = false, ForeColor = Color.Firebrick });

            OkButton = Controls.Add (new Button { Text = "OK", Width = 80, Left = 182, Top = 280 });
            OkButton.Click += (_, _) => {
                if (Commit ())
                    DialogResult = DialogResult.OK;
            };

            var cancel = Controls.Add (new Button { Text = "Cancel", Width = 80, Left = 270, Top = 280 });
            cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;

            AcceptButton = OkButton;
            CancelButton = cancel;
        }

        private NumericUpDown AddMargin (string text, int left, int top)
        {
            Controls.Add (new Label { Text = text, Left = left, Top = top + 2, Width = 60 });
            return Controls.Add (new NumericUpDown { Left = left + 64, Top = top, Width = 90, Maximum = 10000 });
        }

        /// <summary>Gets or sets the document whose page and printer settings are edited.</summary>
        public PrintDocument? Document {
            get => document;
            set {
                document = value;
                assigned_page = null;
                assigned_printer = null;
            }
        }

        /// <summary>Gets or sets the page settings the dialog edits. Setting them clears <see cref="Document"/>, as upstream.</summary>
        public PageSettings PageSettings {
            get => assigned_page ?? document?.DefaultPageSettings ?? (own_page ??= new PageSettings ());
            set {
                if (ReferenceEquals (value, PageSettings))
                    return;

                assigned_page = value;
                document = null;
            }
        }

        /// <summary>Gets or sets the printer settings, whose paper sizes are offered. Setting them clears <see cref="Document"/>.</summary>
        public PrinterSettings PrinterSettings {
            get => assigned_printer ?? document?.PrinterSettings ?? PageSettings.PrinterSettings;
            set {
                if (ReferenceEquals (value, PrinterSettings))
                    return;

                assigned_printer = value;
                document = null;
            }
        }

        /// <summary>Gets or sets whether the margins can be changed.</summary>
        public bool AllowMargins { get; set; } = true;

        /// <summary>Gets or sets whether the orientation can be changed.</summary>
        public bool AllowOrientation { get; set; } = true;

        /// <summary>Gets or sets whether the paper size can be changed.</summary>
        public bool AllowPaper { get; set; } = true;

        /// <summary>Gets or sets whether the printer button is shown.</summary>
        public bool AllowPrinter { get; set; } = true;

        /// <inheritdoc/>
        protected override void OnVisibleChanged (EventArgs e)
        {
            // Read on every show: a dialog kept in a field is shown again with different settings.
            if (Visible)
                ReadSettings ();

            base.OnVisibleChanged (e);
        }

        private static bool IsMetricRegion ()
        {
            try {
                return new RegionInfo (CultureInfo.CurrentCulture.Name).IsMetric;
            } catch (ArgumentException) {
                // The invariant and neutral cultures name no region.
                return false;
            }
        }

        private decimal ToDisplay (int hundredths)
            => metric ? Math.Round (hundredths * 0.254m, 1) : hundredths / 100m;

        private int FromDisplay (decimal value)
            => (int) Math.Round (metric ? value / 0.254m : value * 100m);

        private void ReadSettings ()
        {
            var page = PageSettings;

            metric = EnableMetric && IsMetricRegion ();
            margins_label.Text = metric ? "Margins (millimetres)" : "Margins (inches)";

            PaperBox.Items.Clear ();
            PaperChoice? current = null;

            foreach (var size in PrinterSettings.PaperSizes) {
                var choice = new PaperChoice (size.PaperName, size.Width, size.Height);
                PaperBox.Items.Add (choice);

                if (size.Width == page.PaperWidth && size.Height == page.PaperHeight)
                    current ??= choice;
            }

            if (current is null) {
                current = new PaperChoice ("Custom", page.PaperWidth, page.PaperHeight);
                PaperBox.Items.Add (current);
            }

            PaperBox.SelectedIndex = PaperBox.Items.IndexOf (current);
            PaperBox.Enabled = AllowPaper;

            (page.Landscape ? LandscapeButton : PortraitButton).Checked = true;
            PortraitButton.Enabled = LandscapeButton.Enabled = AllowOrientation;

            ReadMargin (LeftBox, page.Margins.Left, MinMargins.Left);
            ReadMargin (RightBox, page.Margins.Right, MinMargins.Right);
            ReadMargin (TopBox, page.Margins.Top, MinMargins.Top);
            ReadMargin (BottomBox, page.Margins.Bottom, MinMargins.Bottom);

            ErrorLabel.Visible = false;
        }

        private void ReadMargin (NumericUpDown box, int hundredths, int minimum)
        {
            box.DecimalPlaces = metric ? 1 : 2;
            box.Increment = metric ? 1m : 0.1m;
            box.Minimum = 0;
            box.Minimum = ToDisplay (minimum);
            box.Value = Math.Min (box.Maximum, Math.Max (box.Minimum, ToDisplay (hundredths)));
            box.Enabled = AllowMargins;
        }

        private bool Commit ()
        {
            var page = PageSettings;
            var paper = PaperBox.SelectedItem as PaperChoice
                ?? new PaperChoice ("Custom", page.PaperWidth, page.PaperHeight);
            var landscape = LandscapeButton.Checked;
            var margins = new Margins (FromDisplay (LeftBox.Value), FromDisplay (RightBox.Value),
                FromDisplay (TopBox.Value), FromDisplay (BottomBox.Value));

            var width = landscape ? paper.Height : paper.Width;
            var height = landscape ? paper.Width : paper.Height;

            if (margins.Left + margins.Right >= width || margins.Top + margins.Bottom >= height) {
                ErrorLabel.Text = "The margins leave no room on the paper.";
                ErrorLabel.Visible = true;
                return false;
            }

            page.PaperWidth = paper.Width;
            page.PaperHeight = paper.Height;
            page.Landscape = landscape;
            page.Margins = margins;
            return true;
        }

        private sealed class PaperChoice
        {
            internal PaperChoice (string name, int width, int height)
            {
                Name = name;
                Width = width;
                Height = height;
            }

            internal string Name { get; }

            internal int Width { get; }

            internal int Height { get; }

            public override string ToString () => Name;
        }
    }
}
