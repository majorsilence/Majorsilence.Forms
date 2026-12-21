using System.Drawing;
using Majorsilence.Forms.Drawing.Rendering;

namespace Majorsilence.Forms
{
    // A ported WinForms app (one that chose its font with Application.SetDefaultFont) gets the tool strips WinForms' default
    // ToolStripProfessionalRenderer draws under Windows 11, from its colour table there (ProfessionalColorTable, as
    // measured): a toolbar shaded down from near-white to Control, its 1px edging and rounded corner pixels, and the
    // ToolStripPanel round it shaded left to right across its parent. The theme's flat Control stood for all of these.
    // Drawn in device pixels, as upstream's GDI+ brushes and one-pixel pens are; the gradients' 12px widths scale with
    // the DPI, as upstream's ICON_WELL_GRADIENT_WIDTH does.
    internal static class ToolStripUpstreamLook
    {
        internal static Color GradientBegin => UpstreamPalette.Pick (Color.FromArgb (0xFC, 0xFC, 0xFC), UpstreamPalette.Role.Face);         // ToolStripGradientBegin
        internal static Color GradientMiddle => UpstreamPalette.Pick (Color.FromArgb (0xF8, 0xF8, 0xF8), UpstreamPalette.Role.Face);        // ToolStripGradientMiddle
        internal static Color GradientEnd => UpstreamPalette.Pick (Color.FromArgb (0xF0, 0xF0, 0xF0), UpstreamPalette.Role.Face);           // ToolStripGradientEnd
        internal static Color BorderColour => UpstreamPalette.Pick (Color.FromArgb (0xF2, 0xF2, 0xF2), UpstreamPalette.Role.Outline);                // ToolStripBorder
        internal static Color OverflowBegin => UpstreamPalette.Pick (Color.FromArgb (0xF5, 0xF5, 0xF5), UpstreamPalette.Role.Raised);         // OverflowButtonGradientBegin
        internal static Color OverflowMiddle => UpstreamPalette.Pick (Color.FromArgb (0xF2, 0xF2, 0xF2), UpstreamPalette.Role.Raised);        // OverflowButtonGradientMiddle
        internal static Color OverflowEnd => UpstreamPalette.Pick (Color.FromArgb (0xA0, 0xA0, 0xA0), UpstreamPalette.Role.Edge);           // OverflowButtonGradientEnd
        internal static Color PanelBegin => UpstreamPalette.Pick (Color.FromArgb (0xF0, 0xF0, 0xF0), UpstreamPalette.Role.Face);            // ToolStripPanelGradientBegin
        internal static Color PanelEnd => UpstreamPalette.Pick (Color.FromArgb (0xFC, 0xFC, 0xFC), UpstreamPalette.Role.Face);              // ToolStripPanelGradientEnd

        private const int IconWellGradientWidth = 12;

        // Upstream's ToolStripRenderer.ShouldPaintBackground: no BackColor or BackgroundImage of the control's own.
        internal static bool ShouldPaintBackground (Control control)
            => control.Style.BackgroundColor is null && control.BackgroundImage is null;

        // OnRenderToolStripBackground: the toolbar's FillWithDoubleGradient, down a horizontal strip, across a vertical one.
        internal static void Background (RenderCanvas canvas, ToolStrip strip, Rectangle bounds)
        {
            var width = strip.LogicalToDeviceUnits (IconWellGradientWidth);
            FillWithDoubleGradient (canvas, GradientBegin, GradientMiddle, GradientEnd, bounds, width, width, vertical: strip.Orientation == Orientation.Horizontal);
        }

        // OnRenderToolStripBorder for a plain toolbar: a shadow line along the bottom (the right of a vertical strip), and
        // with rounded edges a corner pixel, the 1px edging down the far side and the corner pixels RenderToolStripCurve sets.
        internal static void Border (RenderCanvas canvas, ToolStrip strip, Rectangle bounds, bool roundedEdges)
        {
            int w = bounds.Width, h = bounds.Height;
            var horizontal = strip.Orientation == Orientation.Horizontal;

            canvas.Save ();
            canvas.Translate (bounds.Left, bounds.Top);

            if (horizontal)
                canvas.FillRectangle (BorderColour, 0, h - 1, w, 1);
            else
                canvas.FillRectangle (BorderColour, w - 1, 0, 1, h);

            if (roundedEdges) {
                // One pixel of corner rounding at the bottom right: GDI+'s line from (w-2, h-2) to (w-1, h-3).
                canvas.FillRectangle (BorderColour, w - 2, h - 2, 1, 1);
                canvas.FillRectangle (BorderColour, w - 1, h - 3, 1, 1);

                // The overflow button paints its own effects over the border; without one, the strip is edged.
                if (!strip.OverflowButton.Visible) {
                    var edging = horizontal ? new Rectangle (w - 1, 3, 1, h - 3) : new Rectangle (3, h - 1, w - 3, h - 1);
                    var width = strip.LogicalToDeviceUnits (IconWellGradientWidth);
                    FillWithDoubleGradient (canvas, OverflowBegin, OverflowMiddle, OverflowEnd, edging, width, width, vertical: true);
                    Curve (canvas, strip, w, h);
                }

                ClearTransparentRegion (canvas, strip, w, h);
            }

            canvas.Restore ();
        }

        // GetTransparentRegion: the corner pixels upstream leaves to the parent, so a toolbar with rounded edges shows the
        // panel through them. Cleared here, the strip's surface lets the panel under it show when it is composited.
        private static void ClearTransparentRegion (RenderCanvas canvas, ToolStrip strip, int w, int h)
        {
            if (strip.Parent is null)
                return;

            var corners = new System.Collections.Generic.List<RectangleF> {
                new RectangleF (0, 0, 1, 1),
                new RectangleF (0, h - 1, 2, 1), new RectangleF (0, h - 2, 1, 2),
                new RectangleF (w - 2, h - 1, 2, 1), new RectangleF (w - 1, h - 2, 1, 2),
            };

            if (strip.OverflowButton.Visible) {
                corners.Add (new RectangleF (w - 2, 0, 1, 1));
                corners.Add (new RectangleF (w - 1, 0, 1, 2));
            } else {
                corners.Add (new RectangleF (w - 3, 0, 2, 1));
                corners.Add (new RectangleF (w - 1, 0, 1, 3));
            }

            // Clear ignores the colour: the pixels become transparent.
            foreach (var corner in corners)
                canvas.FillRectangle (Color.Black, corner.X, corner.Y, corner.Width, corner.Height, blend: RenderBlendMode.Clear);
        }

        // RenderToolStripCurve: two shadow pixels at each top corner in the middle colour, and two at the bottom left in
        // the end colour, each only where it would not cover the strip's display rectangle (its items).
        private static void Curve (RenderCanvas canvas, ToolStrip strip, int w, int h)
        {
            // Upstream's ToolStrip.DisplayRectangle leaves out the grip, so the corner pixels beside it are painted.
            var logical = strip.DisplayRectangle;

            if (strip.GripStyle == ToolStripGripStyle.Visible && strip.Orientation == Orientation.Horizontal) {
                var grip = strip.GripRectangle.Right + strip.GripMargin.Right;
                logical = Rectangle.FromLTRB (System.Math.Max (logical.Left, grip), logical.Top, logical.Right, logical.Bottom);
            }

            var display = strip.LogicalToDeviceUnits (logical);

            foreach (var (x, y) in new[] { (1, 0), (0, 1), (w - 3, 0), (w - 2, 1) })
                if (!display.IntersectsWith (new Rectangle (x, y, 1, 1)))
                    canvas.FillRectangle (GradientMiddle, x, y, 1, 1);

            if (!display.Contains (new Point (1, h - 2)))
                canvas.FillRectangle (GradientEnd, 1, h - 2, 1, 1);

            if (!display.IntersectsWith (new Rectangle (0, h - 3, 1, 1)))
                canvas.FillRectangle (GradientEnd, 0, h - 3, 1, 1);
        }

        // OnRenderGrip on a horizontal strip: from GRIP_PADDING (4px, scaled) down, one square every 4 pixels -- a GripLight 2x2
        // square at the grip's middle, then a ControlText one a pixel up and to the left over it.
        internal static void Grip (RenderCanvas canvas, ToolStrip strip, Rectangle grip)
        {
            var padding = strip.LogicalToDeviceUnits (4);
            var count = (grip.Height - padding * 2) / 4;

            if (count <= 0)
                return;

            var x = grip.Left + grip.Width / 2;
            var light = UpstreamPalette.Pick (Color.FromArgb (255, 255, 255), UpstreamPalette.Role.Face);                       // GripLight
            var dark = UpstreamPalette.Pick (SystemColors.ControlText, UpstreamPalette.Role.Edge);

            for (var i = 0; i < count; i++) {
                var y = grip.Top + padding + 1 + 4 * i;
                canvas.FillRectangle (light, x, y, 2, 2);
                canvas.FillRectangle (dark, x - 1, y - 1, 2, 2);
            }
        }

        // OnRenderToolStripPanelBackground: RenderBackgroundGradient, the panel showing its slice of one gradient run left
        // to right across its parent (a panel with none runs it across itself).
        internal static void PanelBackground (RenderCanvas canvas, ToolStripPanel panel)
        {
            float left, width;

            if (panel.Parent is { } parent) {
                left = -panel.ScaledLeft;
                width = parent.ScaledWidth;
            } else {
                left = 0;
                width = panel.ScaledWidth;
            }

            var (begin, end) = panel.RightToLeft == RightToLeft.Yes ? (PanelEnd, PanelBegin) : (PanelBegin, PanelEnd);

            if (width <= 0 || panel.ScaledWidth <= 0 || panel.ScaledHeight <= 0)
                return;

            canvas.FillLinearGradient (new RectangleF (0, 0, panel.ScaledWidth, panel.ScaledHeight), new PointF (left, 0), new PointF (left + width, 0),
                begin, end, antialias: false);
        }

        // Upstream's FillWithDoubleGradient: the middle colour throughout, the begin colour shaded into it over the first
        // `first` pixels, and the middle shaded into the end colour over the last `second`. A rectangle too short for both
        // gradients gets one, begin to end, across all of it.
        private static void FillWithDoubleGradient (RenderCanvas canvas, Color begin, Color middle, Color end, Rectangle bounds, int first, int second, bool vertical)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return;

            var length = vertical ? bounds.Height : bounds.Width;

            if (length <= first + second) {
                Gradient (canvas, bounds, begin, end, vertical);
                return;
            }

            canvas.FillRectangle (middle, bounds.Left, bounds.Top, bounds.Width, bounds.Height);

            // The first gradient over the first `first` pixels.
            var head = vertical ? new Rectangle (bounds.Left, bounds.Top, bounds.Width, first) : new Rectangle (bounds.Left, bounds.Top, first, bounds.Height);
            Gradient (canvas, head, begin, middle, vertical);

            // The second gradient is laid out over `second + 1` pixels at the end and painted over all but its first.
            var tail = vertical
                ? new Rectangle (bounds.Left, bounds.Bottom - (second + 1), bounds.Width, second + 1)
                : new Rectangle (bounds.Right - (second + 1), bounds.Top, second + 1, bounds.Height);
            var painted = vertical
                ? new Rectangle (tail.Left, tail.Top + 1, tail.Width, tail.Height - 1)
                : new Rectangle (tail.Left + 1, tail.Top, tail.Width - 1, tail.Height);
            Gradient (canvas, tail, middle, end, vertical, painted);
        }

        // A linear gradient laid out over `layout`, painted over `paintRect` (all of it by default).
        private static void Gradient (RenderCanvas canvas, Rectangle layout, Color from, Color to, bool vertical, Rectangle? paintRect = null)
        {
            var end = vertical ? new PointF (layout.Left, layout.Bottom) : new PointF (layout.Right, layout.Top);
            var r = paintRect ?? layout;
            canvas.FillLinearGradient (r, new PointF (layout.Left, layout.Top), end, from, to, antialias: false);
        }
    }
}
