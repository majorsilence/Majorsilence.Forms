
namespace Majorsilence.Forms
{
    // A ported WinForms app (one that chose its font with Application.SetDefaultFont) gets the scroll bar
    // Windows 11 draws for WinForms, measured from it: a plain SystemColors.Control track with no arrow
    // boxes, and a thin rounded thumb -- 2px wide while the pointer is elsewhere, wider with small arrows
    // while it is over the bar. The geometry (arrow areas at each end, the thumb between them) is the
    // classic one; only the drawing changes. The theme's boxed arrows and broad thumb read as a different
    // control beside WinForms'. Apps that have not chosen a font keep the theme's scroll bar.
    public abstract partial class ScrollBar
    {
        internal static System.Drawing.Color UpstreamTrack => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0xF0, 0xF0, 0xF0), UpstreamPalette.Role.Face);
        internal static System.Drawing.Color UpstreamThumb => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0x85, 0x85, 0x85), UpstreamPalette.Role.Edge);

        // The measured colours give way to ones an application chose: the bar's BackColor or a `ScrollBar` rule for
        // the track, a `ScrollBar::thumb` rule for the thumb. Both were silently ignored under this look. A value
        // still equal to the one the style declares is nobody's choice, so the measured colour stands for it.
        internal System.Drawing.Color? ChosenTrackColor
            => Style.BackgroundColor ?? Chosen (DefaultStyle, Theme.ControlMidHighColor);

        internal static System.Drawing.Color? ChosenThumbColor => Chosen (DefaultThumbStyle, Theme.ControlLowColor);

        private static System.Drawing.Color? Chosen (ControlStyle style, System.Drawing.Color declared)
            => style.BackgroundColor is { } colour && colour.ToArgb () != declared.ToArgb () ? colour : null;

        // The one-pixel line upstream draws along the bar's leading edge: the left column of a vertical bar,
        // the top row of a horizontal one. The thumb is centred on the track beside it.
        internal static System.Drawing.Color UpstreamEdge => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (255, 255, 255), UpstreamPalette.Role.Field);

        // Upstream's bar, measured under Windows 11 (probes/wfscrollw): SystemInformation.VerticalScrollBarWidth,
        // HorizontalScrollBarHeight and both arrow lengths are 17 at 96 DPI and 34 at 192, and so is the bar
        // every ListBox, TreeView, multiline TextBox, AutoScroll Panel and DataGridView shows (Telerik's grid's
        // too). The theme's bar is 15: a ported form's lists were 2px wider inside than upstream's.
        internal const int UpstreamThickness = 17;

        private const int ThemeThickness = 15;

        // The shortest thumb upstream draws. It hit-tests a shorter one (8px, as here) on a long list.
        internal const int UpstreamDrawnThumbMinimum = 17;

        /// <summary>The width of a vertical bar and the height of a horizontal one, in logical pixels.</summary>
        /// <remarks>Read when a bar is created (its default size) and when a ScrollableControl lays its bars out.</remarks>
        internal static int DefaultThickness => ControlPaint.UsesUpstreamGlyphs ? UpstreamThickness : ThemeThickness;

        /// <summary>Whether this scroll bar is drawn as upstream's Windows 11 one.</summary>
        internal bool PaintsUpstreamLook => ControlPaint.UsesUpstreamGlyphs && !TouchStyle;
    }
}
