
namespace Majorsilence.Forms
{
    // A ported WinForms app (one that chose its font with Application.SetDefaultFont) gets the tab control
    // WinForms draws under the Windows 11 theme, measured from it: tabs sized to their caption and
    // TabControl.Padding (6, 3 by default), starting 2px in; a pale bordered box per tab with the selected
    // one raised and open into the page; and the page inside a bordered frame, at upstream's
    // DisplayRectangle (4, row + 4, width - 8, height - row - 8). The theme's flat underlined captions and
    // edge-to-edge page put every control on a tab page 4px left of where the designer placed it.
    // Top-aligned, normal-appearance, non-owner-drawn tabs only. Apps that have not chosen a font keep
    // the theme's tabs.
    public partial class TabControl
    {
        internal static System.Drawing.Color UpstreamTabBorder => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0xE5, 0xE5, 0xE5), UpstreamPalette.Role.Outline);
        internal static System.Drawing.Color UpstreamTabFill => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0xF3, 0xF3, 0xF3), UpstreamPalette.Role.Tab);
        internal static System.Drawing.Color UpstreamSelectedTabFill => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0xF9, 0xF9, 0xF9), UpstreamPalette.Role.SelectedTab);

        // Where the tabs start, and how far the page is inset from the frame's edges.
        internal const int UpstreamTabOrigin = 2;
        internal const int UpstreamPageInset = 4;

        /// <summary>Whether this tab control lays out and paints as upstream's themed one.</summary>
        internal bool UsesUpstreamTabs
            => StripLook is null
               && ControlPaint.UsesUpstreamGlyphs
               && Appearance == TabAppearance.Normal
               && Alignment is TabAlignment.Top or TabAlignment.Bottom
               && !IsOwnerDrawn
               && TabStripVisible;

        // Upstream's tabs below the page (Alignment = Bottom): the frame's bottom edge runs along the top of
        // the strip and the tabs hang from it, the selected one open up into the page.
        internal bool UpstreamTabsBelow => Alignment == TabAlignment.Bottom;

        /// <summary>How a derived tab control lays out and paints its strip its own way, or null for this one's.</summary>
        internal virtual TabStripLook? StripLook => null;

        /// <summary>Whether a derived control places the pages itself, after the layout here, which then leaves them undocked
        /// where they are (Telerik's page view in its ExplorerBar mode, which stacks them).</summary>
        internal virtual bool LaysOutPagesItself => false;

        /// <summary>The tab padding in effect: as set, else upstream's (6, 3) default under its look.</summary>
        internal System.Drawing.Point EffectiveTabPadding
            => !tab_padding_set && UsesUpstreamTabs ? new System.Drawing.Point (6, 3) : tab_padding;

        /// <inheritdoc/>
        protected override void OnLayout (LayoutEventArgs e)
        {
            // A page fills the space under the strip (Dock = Fill) unless upstream's inset applies, which
            // the dock pass cannot express: it would inset the strip too. Undocked, the page is placed here.
            var upstream = UsesUpstreamTabs;
            var look = StripLook;
            var own = LaysOutPagesItself;

            foreach (var page in TabPages) {
                var dock = upstream || look is not null || own ? DockStyle.None : DockStyle.Fill;
                if (page.Dock != dock)
                    page.Dock = dock;
            }

            base.OnLayout (e);

            if (own)
                return;

            if (look is not null) {
                var page_bounds = look.PageBounds;

                foreach (var page in TabPages)
                    if (page.Bounds != page_bounds)
                        page.Bounds = page_bounds;

                return;
            }

            if (!upstream)
                return;

            // Upstream's DisplayRectangle: the page is inset from the frame on three sides and starts
            // below the strip, which already includes the tabs' 2px origin and the frame's top edge --
            // or, with the tabs below, starts at the inset and ends above the strip.
            var top = UpstreamTabsBelow ? UpstreamPageInset : TabStrip.Height;
            var bounds = new System.Drawing.Rectangle (UpstreamPageInset, top,
                System.Math.Max (0, Width - 2 * UpstreamPageInset),
                System.Math.Max (0, Height - TabStrip.Height - UpstreamPageInset));

            foreach (var page in TabPages)
                if (page.Bounds != bounds)
                    page.Bounds = bounds;
        }

        /// <inheritdoc/>
        protected override void OnPaintBackground (PaintEventArgs e)
        {
            base.OnPaintBackground (e);

            if (StripLook is { } look) {
                using var look_device = e.DeviceSpace ();
                look.Paint (e);
                return;
            }

            if (!UsesUpstreamTabs)
                return;

            using var device = e.DeviceSpace ();

            // The frame around the page: its top edge runs along the bottom of the tabs, two pixels up
            // from where the page starts, and a light band shows between it and the page.
            var scale = (float) e.Scaling;
            var strip = (TabStrip.Height - UpstreamTabOrigin) * scale;
            var frame = UpstreamTabsBelow
                ? (Left: 0.5f * scale, Top: 0.5f * scale, Right: ScaledWidth - 0.5f * scale, Bottom: ScaledHeight - strip - 0.5f * scale)
                : (Left: 0.5f * scale, Top: strip + 0.5f * scale, Right: ScaledWidth - 0.5f * scale, Bottom: ScaledHeight - 0.5f * scale);

            e.Render.FillRectangleLTRB (UpstreamSelectedTabFill, frame.Left, frame.Top, frame.Right, frame.Bottom);
            e.Render.StrokeRectangle (UpstreamTabBorder, scale, frame.Left, frame.Top, frame.Right, frame.Bottom);
        }
    }
}
