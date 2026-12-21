using System.Drawing;

namespace Majorsilence.Forms.Renderers
{
    // A ported WinForms app (one that chose its font with Application.SetDefaultFont) gets the menus WinForms' default
    // ToolStripProfessionalRenderer draws under Windows 11, from its colour table there (ProfessionalColorTable, as
    // measured): a menu bar shaded left to right from Control to near-white; a hovered item in the selection blue inside
    // the accent; the open item a near-white box in a grey line that runs on round its drop-down; and a near-white
    // drop-down with a shaded image margin, grey separators and GrayText for a disabled item. The theme's flat greys
    // stood for all of these. Apps that have not chosen a font keep the theme's menus.
    internal static class MenuUpstreamLook
    {
        internal static Color BarBegin => UpstreamPalette.Pick (Color.FromArgb (0xF0, 0xF0, 0xF0), UpstreamPalette.Role.Face);          // MenuStripGradientBegin
        internal static Color BarEnd => UpstreamPalette.Pick (Color.FromArgb (0xFC, 0xFC, 0xFC), UpstreamPalette.Role.Face);            // MenuStripGradientEnd
        internal static Color PressedBegin => UpstreamPalette.Pick (Color.FromArgb (0xFC, 0xFC, 0xFC), UpstreamPalette.Role.Raised);      // MenuItemPressedGradientBegin
        internal static Color PressedEnd => UpstreamPalette.Pick (Color.FromArgb (0xF8, 0xF8, 0xF8), UpstreamPalette.Role.Raised);        // MenuItemPressedGradientEnd
        internal static Color Border => UpstreamPalette.Pick (Color.FromArgb (0x80, 0x80, 0x80), UpstreamPalette.Role.Edge);            // MenuBorder
        internal static Color DropDownBackground => UpstreamPalette.Pick (Color.FromArgb (0xFD, 0xFD, 0xFD), UpstreamPalette.Role.Raised); // ToolStripDropDownBackground
        internal static Color MarginBegin => UpstreamPalette.Pick (Color.FromArgb (0xFC, 0xFC, 0xFC), UpstreamPalette.Role.Raised);       // ImageMarginGradientBegin
        internal static Color MarginMiddle => UpstreamPalette.Pick (Color.FromArgb (0xF8, 0xF8, 0xF8), UpstreamPalette.Role.Raised);      // ImageMarginGradientMiddle
        internal static Color MarginEnd => UpstreamPalette.Pick (Color.FromArgb (0xF0, 0xF0, 0xF0), UpstreamPalette.Role.Raised);         // ImageMarginGradientEnd
        internal static Color Separator => UpstreamPalette.Pick (Color.FromArgb (0xBD, 0xBD, 0xBD), UpstreamPalette.Role.Edge);         // SeparatorDark
        internal static Color SelectedFill => UpstreamPalette.Pick (Color.FromArgb (0xB3, 0xD7, 0xF3), UpstreamPalette.Role.Selection);      // MenuItemSelectedGradient
        internal static readonly Color SelectedBorder = Color.FromArgb (0x00, 0x78, 0xD7);    // MenuItemBorder

        internal static bool Applies => ControlPaint.UsesUpstreamGlyphs;

        internal static Color DisabledText => SystemColors.GrayText.ToPaintColor ();

        // Fills a rectangle with a linear gradient through the colours, evenly spaced, across it or down it.
        internal static void FillGradient (PaintEventArgs e, Rectangle rect, bool horizontal, params Color[] colours)
        {
            if (rect.Width <= 0 || rect.Height <= 0)
                return;

            var end = horizontal ? new PointF (rect.Right, rect.Top) : new PointF (rect.Left, rect.Bottom);
            e.Render.FillLinearGradient (rect, new PointF (rect.Left, rect.Top), end, colours);
        }

        // A one-pixel (one device unit per logical pixel) line round the inside of a rectangle.
        internal static void Frame (PaintEventArgs e, Rectangle rect, Color colour)
        {
            var px = e.LogicalToDeviceUnits (1);
            e.Render.FillRectangle (colour, rect.Left, rect.Top, rect.Width, px);
            e.Render.FillRectangle (colour, rect.Left, rect.Bottom - px, rect.Width, px);
            e.Render.FillRectangle (colour, rect.Left, rect.Top, px, rect.Height);
            e.Render.FillRectangle (colour, rect.Right - px, rect.Top, px, rect.Height);
        }

        // A selected item: the selection blue inside the accent.
        internal static void Selection (PaintEventArgs e, Rectangle rect)
        {
            e.Render.FillRectangle (SelectedFill, rect.Left, rect.Top, rect.Width, rect.Height);

            Frame (e, rect, SelectedBorder);
        }
    }
}
