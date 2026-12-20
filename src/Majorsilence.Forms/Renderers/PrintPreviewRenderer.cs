using System.Drawing;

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

            e.Render.Save ();
            e.Render.Clip (control.DeviceClientRectangle);

            // The page is a bitmap at life size, nearly always shown smaller. Taking the nearest pixel keeps
            // a one-pixel rule or drops it by where it happens to fall -- a box drawn at the margins lost its
            // top and left sides at "Auto" zoom. Averaging the pixels a shrunk one covers keeps every line,
            // lighter, as upstream's preview does by replaying the page's drawing at the smaller size.

            for (var i = 0; i < control.Rows * control.Columns; i++) {
                var bounds = control.PageBoundsAt (i);

                if (bounds.IsEmpty)
                    break;

                e.Render.FillRectangle (bounds, Color.FromArgb (255, 255, 255));

                // The captured page is finished, so the draw can read its pixels rather than copy them.
                e.Render.DrawImageMipmapped (pages[control.StartPage + i].Image, bounds, control.UseAntiAlias);

                e.Render.DrawRectangle (bounds, Theme.BorderMidColor);
            }

            e.Render.Restore ();
        }
    }
}
