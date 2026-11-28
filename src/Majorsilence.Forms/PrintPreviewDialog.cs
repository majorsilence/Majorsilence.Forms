using System;
using System.Drawing;
using System.Globalization;
using Majorsilence.Forms.Printing;

namespace Majorsilence.Forms
{
    /// <summary>
    /// A window that previews a document: its pages in a <see cref="Majorsilence.Forms.PrintPreviewControl"/>
    /// under a bar to print, zoom, lay pages out and move between them.
    /// </summary>
    public partial class PrintPreviewDialog : Form
    {
        private static readonly int[] s_zoom_percentages = { 25, 50, 75, 100, 150, 200 };

        // Rows by columns for each entry of the layout list.
        private static readonly (int Rows, int Columns, string Name)[] s_layouts = {
            (1, 1, "1 page"), (1, 2, "2 pages"), (2, 2, "4 pages"), (2, 3, "6 pages"),
        };

        private Panel? tool_bar;
        internal Button PrintButton = null!;
        internal ComboBox ZoomBox = null!;
        internal ComboBox LayoutBox = null!;
        internal NumericUpDown PageBox = null!;
        internal Label PageCountLabel = null!;
        internal Button CloseButton = null!;

        /// <summary>Gets or sets the document previewed.</summary>
        public PrintDocument? Document {
            get => PrintPreviewControl.Document;
            set => PrintPreviewControl.Document = value;
        }

        /// <summary>Gets or sets whether the previewed pages are scaled smoothly.</summary>
        /// <remarks>Forwarded to the hosted control as of W6 mechanisms; it used to be stored here and
        /// read nowhere, because the dialog had no preview to apply it to.</remarks>
        public bool UseAntiAlias {
            get => PrintPreviewControl.UseAntiAlias;
            set => PrintPreviewControl.UseAntiAlias = value;
        }

        /// <inheritdoc/>
        /// <remarks>The pages are captured here, so that every way of showing the dialog previews: the
        /// owner-window overloads of <c>ShowDialog</c> are not virtual and used to show it empty.</remarks>
        protected override void OnVisibleChanged (EventArgs e)
        {
            if (Visible)
                PreparePreview ();

            base.OnVisibleChanged (e);
        }

        private void PreparePreview ()
        {
            HostPreview ();

            var previous = Cursor;

            if (UseWaitCursor)
                Cursor = Cursors.Wait;

            try {
                PrintPreviewControl.InvalidatePreview ();
            } finally {
                if (UseWaitCursor)
                    Cursor = previous;
            }
        }

        // Done on first show rather than in the constructor because the control is created lazily, and a
        // caller may never ask for a preview at all.
        private void HostPreview ()
        {
            if (tool_bar is not null)
                return;

            if (string.IsNullOrEmpty (Text))
                Text = "Print preview";

            // The preview first: docking lays out from the last control added, so the bar takes its strip
            // and the preview fills the rest.
            PrintPreviewControl.Dock = DockStyle.Fill;
            Controls.Add (PrintPreviewControl);

            tool_bar = Controls.Add (new Panel { Height = 40, Dock = DockStyle.Top });

            PrintButton = tool_bar.Controls.Add (new Button { Text = "Print", Left = 8, Top = 6, Width = 70 });
            PrintButton.Click += (_, _) => PrintDocument ();

            ZoomBox = tool_bar.Controls.Add (new ComboBox { Left = 86, Top = 7, Width = 90, DropDownStyle = ComboBoxStyle.DropDownList });
            ZoomBox.Items.Add ("Auto");

            foreach (var percentage in s_zoom_percentages)
                ZoomBox.Items.Add (percentage.ToString (CultureInfo.CurrentCulture) + "%");

            var zoom_index = PrintPreviewControl.AutoZoom ? 0
                : 1 + Array.IndexOf (s_zoom_percentages, (int) Math.Round (PrintPreviewControl.Zoom * 100));
            ZoomBox.SelectedIndex = zoom_index;
            ZoomBox.SelectedIndexChanged += (_, _) => ApplyZoom ();

            LayoutBox = tool_bar.Controls.Add (new ComboBox { Left = 184, Top = 7, Width = 90, DropDownStyle = ComboBoxStyle.DropDownList });

            foreach (var layout in s_layouts)
                LayoutBox.Items.Add (layout.Name);

            LayoutBox.SelectedIndex = Array.FindIndex (s_layouts,
                l => l.Rows == PrintPreviewControl.Rows && l.Columns == PrintPreviewControl.Columns);
            LayoutBox.SelectedIndexChanged += (_, _) => ApplyLayout ();

            tool_bar.Controls.Add (new Label { Text = "Page", Left = 284, Top = 10, Width = 40 });
            PageBox = tool_bar.Controls.Add (new NumericUpDown { Left = 326, Top = 7, Width = 64, Minimum = 1, Maximum = 1, Value = 1 });
            PageBox.ValueChanged += (_, _) => PrintPreviewControl.StartPage = (int) PageBox.Value - 1;
            PageCountLabel = tool_bar.Controls.Add (new Label { Left = 396, Top = 10, Width = 60 });

            CloseButton = tool_bar.Controls.Add (new Button { Text = "Close", Left = 462, Top = 6, Width = 70 });
            CloseButton.Click += (_, _) => Close ();
            CancelButton = CloseButton;

            PrintPreviewControl.PagesChanged += (_, _) => ShowPageNumbers ();
            PrintPreviewControl.StartPageChanged += (_, _) => ShowPageNumbers ();
            ShowPageNumbers ();
        }

        private void ShowPageNumbers ()
        {
            var count = PrintPreviewControl.Pages.Count;

            PageBox.Maximum = Math.Max (1, count);
            PageBox.Value = Math.Min (PageBox.Maximum, PrintPreviewControl.StartPage + 1);
            PageCountLabel.Text = "of " + count.ToString (CultureInfo.CurrentCulture);
            PrintButton.Enabled = Document is not null;
        }

        private void ApplyZoom ()
        {
            var index = ZoomBox.SelectedIndex;

            if (index == 0) {
                PrintPreviewControl.AutoZoom = true;
            } else if (index > 0) {
                PrintPreviewControl.Zoom = s_zoom_percentages[index - 1] / 100d;
                PrintPreviewControl.AutoZoom = false;
            }
        }

        private void ApplyLayout ()
        {
            if (LayoutBox.SelectedIndex < 0)
                return;

            var layout = s_layouts[LayoutBox.SelectedIndex];
            PrintPreviewControl.Rows = layout.Rows;
            PrintPreviewControl.Columns = layout.Columns;
        }

        private void PrintDocument ()
        {
            try {
                Document?.Print ();
            } catch (InvalidPrinterException ex) {
                // Reported rather than thrown out of a click handler; not awaited, so a host that cannot
                // block shows it too.
                _ = MessageBox.ShowAsync (ex.Message, "Print");
            }
        }
    }
}
