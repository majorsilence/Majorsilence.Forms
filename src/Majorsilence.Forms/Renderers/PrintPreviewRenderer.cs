using System.Drawing;
using SkiaSharp;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Renders a <see cref="PrintPreviewControl"/>: the pages its document produced, laid out in the
    /// control's <see cref="PrintPreviewControl.Rows"/> by <see cref="PrintPreviewControl.Columns"/>
    /// grid from <see cref="PrintPreviewControl.StartPage"/>, each on a white sheet with a thin border
    /// (W6 mechanisms — the control used to paint nothing at all).
    /// </summary>
    public class PrintPreviewRenderer : Renderer<PrintPreviewControl>
    {
        /// <inheritdoc/>
        protected override void Render (PrintPreviewControl control, PaintEventArgs e)
        {
            var pages = control.Pages;

            if (pages.Count == 0)
                return;

            e.Canvas.Save ();
            e.Render.Clip (control.DeviceClientRectangle);

            using var paint = new SKPaint { IsAntialias = control.UseAntiAlias };

            // The page is a bitmap at life size, nearly always shown smaller. Taking the nearest pixel keeps
            // a one-pixel rule or drops it by where it happens to fall -- a box drawn at the margins lost its
            // top and left sides at "Auto" zoom. Averaging the pixels a shrunk one covers keeps every line,
            // lighter, as upstream's preview does by replaying the page's drawing at the smaller size.
            var sampling = new SKSamplingOptions (SKFilterMode.Linear, SKMipmapMode.Linear);

            for (var i = 0; i < control.Rows * control.Columns; i++) {
                var bounds = control.PageBoundsAt (i);

                if (bounds.IsEmpty)
                    break;

                e.Render.FillRectangle (bounds, Color.FromArgb (255, 255, 255));

                if (pages[control.StartPage + i].Image.GetSKBitmap () is { } bitmap) {
                    // The captured page is finished, so the image can read its pixels rather than copy them.
                    using var pixels = bitmap.PeekPixels ();
                    using var image = pixels is null ? SKImage.FromBitmap (bitmap) : SKImage.FromPixels (pixels);

                    e.Canvas.DrawImage (image, SKRect.Create (bitmap.Width, bitmap.Height),
                        SKRect.Create (bounds.Left, bounds.Top, bounds.Width, bounds.Height), sampling, paint);
                }

                e.Render.DrawRectangle (bounds, Theme.BorderMidColor);
            }

            e.Canvas.Restore ();
        }
    }
}
