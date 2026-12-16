using System;
using System.Drawing;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Printing;

namespace Majorsilence.Forms.Charting
{
    // Drawing somewhere other than on the form.
    public partial class Chart
    {
        private bool on_paper;

        private bool IsForDark => ChartColors.IsDark (Opaque (BackColor));

        // The colours to draw with. Paper is white, and a chart that is dark on the screen has the colours of a light one there.
        private Color Background => on_paper ? Color.White : Opaque (BackColor);

        private Color Foreground => on_paper && IsForDark ? Color.Black : ForeColor;

        private bool Themed => !(on_paper && IsForDark);

        /// <summary>Draws the chart into part of a drawing, as it is zoomed but without the selection.</summary>
        /// <param name="graphics">What to draw on.</param>
        /// <param name="bounds">Where, in its units. The chart is laid out again to fill it, with text at its usual size.</param>
        public void Draw (Graphics graphics, RectangleF bounds)
        {
            ArgumentNullException.ThrowIfNull (graphics);

            if (!(bounds.Width > 0 && bounds.Height > 0))
                return;

            var state = graphics.Save ();

            try {
                if (!on_paper) {
                    using var back = new SolidBrush (Background);
                    graphics.FillRectangle (back, bounds);
                }

                graphics.TranslateTransform (bounds.X, bounds.Y);
                PaintChart (graphics, ChartLayout.Create (this, bounds.Size, Font, TitleFont (), (text, font) => graphics.MeasureString (text, font)), ChartOverlay.None);
            } finally {
                graphics.Restore (state);
            }
        }

        /// <summary>The same as <see cref="Draw"/> but for white paper: without the background, and in the colours of a light chart if it is dark.</summary>
        /// <remarks>Use it in a <see cref="PrintDocument.PrintPage"/> handler, to put a chart on a page with other things.</remarks>
        public void DrawForPrint (Graphics graphics, RectangleF bounds)
        {
            on_paper = true;

            try {
                Draw (graphics, bounds);
            } finally {
                on_paper = false;
            }
        }

        /// <summary>Returns a document of one page with the chart on it, to print or to preview.</summary>
        /// <remarks>The chart is as large as the margins allow in the proportions it has now. The page is landscape if the chart is wider than it is
        /// high, which <see cref="PrintDocument.DefaultPageSettings"/> can change. It is drawn when the document is printed, with the data of then.</remarks>
        public PrintDocument CreatePrintDocument ()
        {
            var document = new PrintDocument { DocumentName = Title.Length > 0 ? Title : "Chart" };
            document.DefaultPageSettings.Landscape = Width > Height;

            document.PrintPage += (_, e) => {
                RectangleF page = e.MarginBounds;
                var (width, height) = Width > 0 && Height > 0 ? (Width, Height) : (DefaultSize.Width, DefaultSize.Height);
                var scale = Math.Min (page.Width / width, page.Height / height);
                DrawForPrint (e.Graphics, new RectangleF (page.X + (page.Width - width * scale) / 2, page.Y, width * scale, height * scale));
                e.HasMorePages = false;
            };

            return document;
        }
    }
}
