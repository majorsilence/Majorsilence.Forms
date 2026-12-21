using Majorsilence.Forms.Drawing.Rendering;

namespace Majorsilence.Forms
{
    // A ported WinForms app (one that chose its font with Application.SetDefaultFont) gets the push button
    // WinForms draws under the Windows 11 theme, colours measured from it: a near-white rounded face with
    // a light outline and a darker bottom edge, the default button outlined in the accent, a pale blue
    // face under the pointer. The theme's square grey button, filled with the accent on hover and framed
    // two pixels thick when default, read as a different control beside WinForms'. Only where upstream
    // draws the themed button too -- a Standard or System button keeping its visual-style back colour.
    // Apps that have not chosen a font keep the theme's button.
    public partial class Button
    {
        private static System.Drawing.Color FaceColor => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0xFD, 0xFD, 0xFD), UpstreamPalette.Role.Raised);
        private static System.Drawing.Color OutlineColor => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0xD0, 0xD0, 0xD0), UpstreamPalette.Role.Outline);
        private static System.Drawing.Color OutlineBottomColor => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0xBA, 0xBA, 0xBA), UpstreamPalette.Role.Edge);
        private static readonly System.Drawing.Color AccentOutlineColor = System.Drawing.Color.FromArgb (0x00, 0x78, 0xD4);
        private static readonly System.Drawing.Color AccentBottomColor = System.Drawing.Color.FromArgb (0x00, 0x6B, 0xBE);
        private static System.Drawing.Color HoverFaceColor => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0xE0, 0xEE, 0xF9), UpstreamPalette.Role.Hover);
        private static System.Drawing.Color PressedFaceColor => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0xCC, 0xE4, 0xF7), UpstreamPalette.Role.Hover);
        private static readonly System.Drawing.Color PressedOutlineColor = System.Drawing.Color.FromArgb (0x00, 0x54, 0x99);
        // A disabled button, Standard or System alike: a #F9F9F9 face in a #E9E9E9 outline all round, with no
        // darker bottom edge (measured from WinForms, .NET 10, Windows 11).
        private static System.Drawing.Color DisabledFaceColor => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0xF9, 0xF9, 0xF9), UpstreamPalette.Role.Face);
        private static System.Drawing.Color DisabledOutlineColor => UpstreamPalette.Pick (System.Drawing.Color.FromArgb (0xE9, 0xE9, 0xE9), UpstreamPalette.Role.Outline);

        /// <summary>Whether this button paints upstream's themed face rather than the theme's.</summary>
        internal bool PaintsUpstreamLook
            => ControlPaint.UsesUpstreamGlyphs
               && UseVisualStyleBackColor
               && FlatStyle is FlatStyle.Standard or FlatStyle.System
               && Style.BackgroundColor is null;

        /// <inheritdoc/>
        protected override void OnPaintBackground (PaintEventArgs e)
        {
            if (!PaintsUpstreamLook) {
                base.OnPaintBackground (e);
                return;
            }

            using var device = e.DeviceSpace ();

            // The rounded corners show what is behind the button.
            e.Render.Clear (Parent?.GetEffectiveBackgroundColor () ?? Theme.BackgroundColor);

            var scale = (float) e.Scaling;
            var half = 0.5f * scale;
            var radius = 4f * scale;

            // Upstream's themed push button leaves a pixel of its bounds round the outline, in every state:
            // a 27px Cancel button's outline runs along its second row, the first showing the parent.
            var inset = scale + half;
            var box = (Left: inset, Top: inset, Right: ScaledWidth - inset, Bottom: ScaledHeight - inset);

            var pressed = IsPressed && IsHovering;
            var accent = Enabled && (IsDefault || (Selected && ShowFocusCues));

            var (face, outline, bottom) =
                !Enabled ? (DisabledFaceColor, DisabledOutlineColor, DisabledOutlineColor)
                : pressed ? (PressedFaceColor, PressedOutlineColor, PressedOutlineColor)
                : IsHovering ? (HoverFaceColor, AccentOutlineColor, AccentBottomColor)
                : accent ? (FaceColor, AccentOutlineColor, AccentBottomColor)
                : (FaceColor, OutlineColor, OutlineBottomColor);

            var canvas = e.Render;
            var stroke = new RenderStroke (scale);
            canvas.FillRoundRectangle (face, box.Left, box.Top, box.Right, box.Bottom, radius, radius, antialias: true);
            canvas.StrokeRoundRectangle (outline, stroke, box.Left, box.Top, box.Right, box.Bottom, radius, radius, antialias: true);

            // The darker bottom edge, between the rounded corners.
            if (bottom != outline)
                canvas.StrokeLine (bottom, stroke, box.Left + radius, box.Bottom, box.Right - radius, box.Bottom, antialias: true);

            if (BackgroundImage is not null)
                PaintBackgroundImage (e);
        }
    }
}
