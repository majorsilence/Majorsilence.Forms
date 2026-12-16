using System;
using System.Drawing;
using System.IO;
using System.Linq;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Printing;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    // Nothing here calls Print, which could reach a printer.
    public class ChartPrintingTests
    {
        private static Chart Columns ()
        {
            var chart = Charts.With (ChartSeriesType.Column, 10, 20);
            chart.Size = new Size (400, 200);
            return chart;
        }

        private static Bitmap Page (PrintDocument document)
        {
            var preview = new PreviewPrintController ();
            document.PrintController = preview;
            document.PrintToPdf (new MemoryStream ());
            var page = Assert.Single (preview.GetPreviewPageInfo ());
            using var picture = new MemoryStream ();
            page.Image.Save (picture, Drawing.Imaging.ImageFormat.Png);
            picture.Position = 0;
            return new Bitmap (picture);
        }

        private static Rectangle Inked (Bitmap image)
        {
            var (left, top, right, bottom) = (image.Width, image.Height, 0, 0);

            for (var y = 0; y < image.Height; y++) {
                for (var x = 0; x < image.Width; x++) {
                    if (image.GetPixel (x, y) is { A: > 0 } c && c.ToArgb () != Color.White.ToArgb ())
                        (left, top, right, bottom) = (Math.Min (left, x), Math.Min (top, y), Math.Max (right, x), Math.Max (bottom, y));
                }
            }

            return Rectangle.FromLTRB (left, top, right, bottom);
        }

        [Fact]
        public void A_chart_is_drawn_inside_the_bounds_only ()
        {
            using var chart = Columns ();
            chart.BackColor = Color.FromArgb (250, 240, 230);
            using var image = new Bitmap (300, 200);
            using (var g = Graphics.FromImage (image)) {
                g.Clear (Color.White);
                chart.Draw (g, new RectangleF (50, 20, 200, 150));
                using var dot = new SolidBrush (Color.Red);
                g.FillRectangle (dot, 0, 0, 2, 2);   // the drawing is as it was before
            }

            Assert.Equal (Color.Red.ToArgb (), image.GetPixel (1, 1).ToArgb ());
            Assert.Equal (Color.White.ToArgb (), image.GetPixel (48, 100).ToArgb ());
            Assert.Equal (Color.White.ToArgb (), image.GetPixel (252, 100).ToArgb ());
            Assert.Equal (chart.BackColor.ToArgb (), image.GetPixel (51, 21).ToArgb ());
            Assert.Equal (chart.BackColor.ToArgb (), image.GetPixel (248, 168).ToArgb ());
        }

        [Fact]
        public void A_document_has_one_page_with_the_chart_between_its_margins ()
        {
            using var chart = Columns ();
            using var document = chart.CreatePrintDocument ();
            Assert.True (document.DefaultPageSettings.Landscape);
            using var page = Page (document);
            var ink = Inked (page);
            var margin = page.Width / 11f;

            Assert.True (page.Width > page.Height);
            Assert.True (ink.Left >= margin - 1 && ink.Top >= margin - 1 && ink.Right <= page.Width - margin + 1, ink.ToString ());
            Assert.True (ink.Width > (page.Width - 2 * margin) * 0.9f);
            Assert.True (ink.Height < ink.Width * 0.55f);   // twice as wide as it is high, as on the form
        }

        [Fact]
        public void A_tall_chart_has_a_portrait_page_and_the_title_names_the_document ()
        {
            using var chart = Columns ();
            (chart.Size, chart.Title) = (new Size (200, 400), "Visitors");
            using var document = chart.CreatePrintDocument ();

            Assert.False (document.DefaultPageSettings.Landscape);
            Assert.Equal ("Visitors", document.DocumentName);
        }

        [Fact]
        public void A_document_can_be_saved_as_a_pdf ()
        {
            using var chart = Columns ();
            using var document = chart.CreatePrintDocument ();
            using var empty = new PrintDocument ();
            using var file = new MemoryStream ();
            using var blank = new MemoryStream ();
            document.PrintToPdf (file);
            empty.PrintToPdf (blank);

            Assert.Equal ("%PDF-"u8.ToArray (), file.ToArray ().Take (5));
            Assert.True (file.Length > blank.Length * 2, $"{file.Length} {blank.Length}");
        }

        [Fact]
        public void A_dark_chart_is_printed_as_a_light_one_and_stays_dark_on_the_form ()
        {
            using var light = Columns ();
            using var dark = Columns ();
            (light.BackColor, light.ForeColor) = (Color.White, Color.Black);
            (dark.BackColor, dark.ForeColor) = (Color.FromArgb (30, 30, 30), Color.White);
            var on_form = dark.CurrentLayout ().Bars ()[0].Color;
            using var expected = Page (light.CreatePrintDocument ());
            using var printed = Page (dark.CreatePrintDocument ());

            for (var y = 0; y < expected.Height; y += 2)
                for (var x = 0; x < expected.Width; x += 2)
                    Assert.Equal (expected.GetPixel (x, y), printed.GetPixel (x, y));

            dark.Title = "Changed";   // lays it out again
            Assert.Equal (on_form, dark.CurrentLayout ().Bars ()[0].Color);
        }

        [Fact]
        public void Nothing_is_drawn_into_no_space ()
        {
            using var chart = Columns ();
            using var image = new Bitmap (20, 20);
            using var g = Graphics.FromImage (image);
            chart.Draw (g, new RectangleF (5, 5, 0, 10));
            chart.Draw (g, new RectangleF (5, 5, 10, float.NaN));
            chart.Draw (g, new RectangleF (15, 15, -10, -10));

            Assert.Equal (0, image.GetPixel (6, 6).A);
            Assert.Throws<ArgumentNullException> (() => chart.Draw (null!, default));
        }
    }
}
