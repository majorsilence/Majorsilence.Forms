using SkiaSharp;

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
        private static readonly System.Drawing.Color FaceColor = System.Drawing.Color.FromArgb (0xFD, 0xFD, 0xFD);
        private static readonly System.Drawing.Color OutlineColor = System.Drawing.Color.FromArgb (0xD0, 0xD0, 0xD0);
        private static readonly System.Drawing.Color OutlineBottomColor = System.Drawing.Color.FromArgb (0xBA, 0xBA, 0xBA);
        private static readonly System.Drawing.Color AccentOutlineColor = System.Drawing.Color.FromArgb (0x00, 0x78, 0xD4);
        private static readonly System.Drawing.Color AccentBottomColor = System.Drawing.Color.FromArgb (0x00, 0x6B, 0xBE);
        private static readonly System.Drawing.Color HoverFaceColor = System.Drawing.Color.FromArgb (0xE0, 0xEE, 0xF9);
        private static readonly System.Drawing.Color PressedFaceColor = System.Drawing.Color.FromArgb (0xCC, 0xE4, 0xF7);
        private static readonly System.Drawing.Color PressedOutlineColor = System.Drawing.Color.FromArgb (0x00, 0x54, 0x99);
        // A disabled button, Standard or System alike: a #F9F9F9 face in a #E9E9E9 outline all round, with no
        // darker bottom edge (measured from WinForms, .NET 10, Windows 11).
        private static readonly System.Drawing.Color DisabledFaceColor = System.Drawing.Color.FromArgb (0xF9, 0xF9, 0xF9);
        private static readonly System.Drawing.Color DisabledOutlineColor = System.Drawing.Color.FromArgb (0xE9, 0xE9, 0xE9);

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
            e.Canvas.Clear ((Parent?.GetEffectiveBackgroundColor () ?? Theme.BackgroundColor).ToSKColor ());

            var scale = (float) e.Scaling;
            var half = 0.5f * scale;
            var radius = 4f * scale;

            // Upstream's themed push button leaves a pixel of its bounds round the outline, in every state:
            // a 27px Cancel button's outline runs along its second row, the first showing the parent.
            var inset = scale + half;
            var box = new SKRect (inset, inset, ScaledWidth - inset, ScaledHeight - inset);

            var pressed = IsPressed && IsHovering;
            var accent = Enabled && (IsDefault || (Selected && ShowFocusCues));

            var (face, outline, bottom) =
                !Enabled ? (DisabledFaceColor, DisabledOutlineColor, DisabledOutlineColor)
                : pressed ? (PressedFaceColor, PressedOutlineColor, PressedOutlineColor)
                : IsHovering ? (HoverFaceColor, AccentOutlineColor, AccentBottomColor)
                : accent ? (FaceColor, AccentOutlineColor, AccentBottomColor)
                : (FaceColor, OutlineColor, OutlineBottomColor);

            using var paint = new SKPaint { IsAntialias = true, Color = face.ToSKColor () };
            e.Canvas.DrawRoundRect (box, radius, radius, paint);

            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = scale;
            paint.Color = outline.ToSKColor ();
            e.Canvas.DrawRoundRect (box, radius, radius, paint);

            // The darker bottom edge, between the rounded corners.
            if (bottom != outline) {
                paint.Color = bottom.ToSKColor ();
                e.Canvas.DrawLine (box.Left + radius, box.Bottom, box.Right - radius, box.Bottom, paint);
            }

            if (BackgroundImage is not null)
                PaintBackgroundImage (e);
        }
    }
}
