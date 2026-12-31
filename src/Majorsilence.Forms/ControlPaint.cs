using System.Drawing;
using Majorsilence.Forms.Drawing.Rendering;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Contains methods for drawing elements of controls.
    /// </summary>
    public static partial class ControlPaint
    {
        /// <summary>
        /// Draws an arrow glyph, as seen on ComboBoxes and TreeView dropdowns.
        /// </summary>
        internal static void DrawArrowGlyph (PaintEventArgs e, Rectangle rectangle, Color color, ArrowDirection direction)
        {
            var lines = e.LogicalToDeviceUnits (4);

            switch (direction) {
                case ArrowDirection.Left: {
                        var y = rectangle.Y + (rectangle.Height / 2);
                        var x = rectangle.X + (rectangle.Width / 2) - e.LogicalToDeviceUnits (2);

                        for (var i = 0; i < lines; i++)
                            e.Render.DrawLine (x + i, y - i, x + i, y + i + 1, color);

                        break;
                    }
                case ArrowDirection.Up: {
                        var y = rectangle.Y + (rectangle.Height / 2) - e.LogicalToDeviceUnits (2);
                        var x = rectangle.X + (rectangle.Width / 2);

                        for (var i = 0; i < lines; i++)
                            e.Render.DrawLine (x - i, y + i, x + i + 1, y + i, color);

                        break;
                    }
                case ArrowDirection.Right: {
                        var y = rectangle.Y + (rectangle.Height / 2);
                        var x = rectangle.X + (rectangle.Width / 2) - e.LogicalToDeviceUnits (1);

                        for (var i = 0; i < lines; i++)
                            e.Render.DrawLine (x + i, y - (lines - 1 - i), x + i, y + lines - i, color);

                        break;
                    }
                case ArrowDirection.Down: {
                        var y = rectangle.Y + (rectangle.Height / 2) - e.LogicalToDeviceUnits (1);
                        var x = rectangle.X + (rectangle.Width / 2);

                        for (var i = 0; i < lines; i++)
                            e.Render.DrawLine (x - (lines - 1 - i), y + i, x + lines - i, y + i, color);

                        break;
                    }
            }
        }

        /// <summary>
        /// Draws a CheckBox glyph.
        /// </summary>
        public static void DrawCheckBox (PaintEventArgs e, Rectangle rectangle, CheckState state, bool disabled = false)
        {
            // Before the upstream look, which a theme's rule overrides as a ScrollBar::thumb rule does.
            if (IndicatorColors.From (CheckBox.DefaultIndicatorStyle, disabled) is { } themed) {
                DrawFilledCheckBox (e, rectangle, state, themed, CheckBox.DefaultIndicatorStyle.Border.GetRadius ());
                return;
            }

            if (UsesUpstreamGlyphs) {
                DrawUpstreamCheckBox (e, rectangle, state, disabled);
                return;
            }

            var color = disabled ? Theme.ForegroundDisabledColor
                            : state == CheckState.Checked && !disabled ? Theme.AccentColor
                            : Theme.BorderLowColor;
            var unit_1 = e.LogicalToDeviceUnits (1);

            // Draw the border
            e.Render.DrawRectangle (rectangle, color.ToPaintColor (), unit_1);

            // Draw the checked glyph if needed
            if (state == CheckState.Checked) {
                var unit_2 = e.LogicalToDeviceUnits (2);
                var unit_5 = e.LogicalToDeviceUnits (5);
                var fill_bounds = new Rectangle (rectangle.Left + 1 + unit_2, rectangle.Top + 1 + unit_2, rectangle.Width - unit_5, rectangle.Height - unit_5);

                e.Render.FillRectangle (fill_bounds, color.ToPaintColor ());
            }

            // Draw the indeterminate glyph if needed
            if (state == CheckState.Indeterminate) {
                var unit_2 = e.LogicalToDeviceUnits (2);
                var unit_5 = e.LogicalToDeviceUnits (5);
                var center_y = rectangle.GetCenter ().Y;

                var fill_bounds = new Rectangle (rectangle.Left + 1 + unit_2, center_y, rectangle.Width - unit_5, unit_1 + unit_2);

                e.Render.FillRectangle (fill_bounds, color.ToPaintColor ());
            }
        }

        /// <summary>
        /// Draws a close glyph, as seen on FormTitleBar.
        /// </summary>
        public static void DrawCloseGlyph (PaintEventArgs e, Rectangle rectangle)
            => DrawCloseGlyph (e, rectangle, Theme.ForegroundColorOnAccent);

        internal static void DrawCloseGlyph (PaintEventArgs e, Rectangle rectangle, Color color)
        {
            e.Render.DrawLine (rectangle.X, rectangle.Y, rectangle.Right, rectangle.Bottom, color);
            e.Render.DrawLine (rectangle.X, rectangle.Bottom, rectangle.Right, rectangle.Y, color);
        }

        /// <summary>
        /// Draws a maximize glyph, as seen on FormTitleBar.
        /// </summary>
        public static void DrawMaximizeGlyph (PaintEventArgs e, Rectangle rectangle)
            => DrawMaximizeGlyph (e, rectangle, Theme.ForegroundColorOnAccent);

        internal static void DrawMaximizeGlyph (PaintEventArgs e, Rectangle rectangle, Color color)
        {
            e.Render.DrawRectangle (rectangle, color);
        }

        /// <summary>
        /// Draws a restore glyph, as seen on FormTitleBar when the window is maximized.
        /// </summary>
        public static void DrawRestoreGlyph (PaintEventArgs e, Rectangle rectangle)
            => DrawRestoreGlyph (e, rectangle, Theme.ForegroundColorOnAccent);

        internal static void DrawRestoreGlyph (PaintEventArgs e, Rectangle rectangle, Color color)
        {
            var offset = e.LogicalToDeviceUnits (2);

            var back = new Rectangle (
                rectangle.X + offset,
                rectangle.Y,
                rectangle.Width - offset - 1,
                rectangle.Height - offset - 1);

            var front = new Rectangle (
                rectangle.X,
                rectangle.Y + offset,
                rectangle.Width - offset,
                rectangle.Height - offset);

            // Draw "front" "window"
            e.Render.DrawRectangle (front, color);

            // Draw "back" "window"
            using var path = new RenderPath ();

            path.MoveTo (back.Left, front.Top);
            path.LineTo (back.Left, back.Top);
            path.LineTo (back.Right, back.Top);
            path.LineTo (back.Right, back.Bottom);
            path.LineTo (front.Right, back.Bottom);

            e.Render.DrawPath (path, color);
        }

        /// <summary>
        /// Draws a minimize glyph, as seen on FormTitleBar.
        /// </summary>
        public static void DrawMinimizeGlyph (PaintEventArgs e, Rectangle rectangle)
            => DrawMinimizeGlyph (e, rectangle, Theme.ForegroundColorOnAccent);

        internal static void DrawMinimizeGlyph (PaintEventArgs e, Rectangle rectangle, Color color)
        {
            e.Render.DrawLine (rectangle.X, rectangle.Y, rectangle.Right, rectangle.Y, color);
        }

        /// <summary>
        /// Draws a RadioButton glyph.
        /// </summary>
        public static void DrawRadioButton (PaintEventArgs e, Point origin, CheckState state, bool disabled = false)
        {
            if (IndicatorColors.From (RadioButton.DefaultIndicatorStyle, disabled) is { } themed) {
                DrawFilledRadioButton (e, origin, state, themed);
                return;
            }

            if (UsesUpstreamGlyphs) {
                DrawUpstreamRadioButton (e, origin, state, disabled);
                return;
            }

            // Sized for the 13px GDI-parity glyph box (see RadioButtonRenderer.GlyphSize).
            var outer_radius = e.LogicalToDeviceUnits (6);
            var inner_radius = e.LogicalToDeviceUnits (3);
            var border_color = disabled ? Theme.ForegroundDisabledColor :
                               state == CheckState.Checked ? Theme.AccentColor2 :
                               Theme.BorderLowColor;

            e.Render.DrawCircle (origin.X, origin.Y, outer_radius, border_color, e.LogicalToDeviceUnits (1));

            if (state == CheckState.Checked)
                e.Render.FillCircle (origin.X, origin.Y, inner_radius, disabled ? Theme.ForegroundDisabledColor : Theme.AccentColor2);
        }

        // ── Upstream's glyphs ──────────────────────────────────────────────────────
        //
        // A ported WinForms app (one that chose its font with Application.SetDefaultFont) gets the check
        // box and radio button WinForms draws under the Windows 11 theme, colours measured from it: a
        // rounded box or circle, outlined and pale when clear, filled with the accent and marked in white
        // when set. The theme's square-in-a-square read as a different control beside WinForms'.
        // Disabled, the outline of a clear glyph and the fill of a set one are #C3C3C3 and a clear glyph's
        // face #F9F9F9: they were drawn #A0A0A0 on the enabled face, a darker glyph than WinForms'.
        // Apps that have not chosen a font keep the theme's glyphs.

        private static readonly Color UpstreamAccent = Color.FromArgb (0x00, 0x5F, 0xB8);
        private static readonly Color UpstreamOutline = Color.FromArgb (0x62, 0x62, 0x62);
        private static readonly Color UpstreamClearFill = Color.FromArgb (0xF3, 0xF3, 0xF3);
        private static readonly Color UpstreamDisabled = Color.FromArgb (0xC3, 0xC3, 0xC3);
        private static readonly Color UpstreamDisabledClearFill = Color.FromArgb (0xF9, 0xF9, 0xF9);

        internal static bool UsesUpstreamGlyphs => SystemFonts.HasDefaultFontOverride;

        // Whether the theme has a CheckBox::indicator rule, for a caller that otherwise draws a box of its own.
        internal static bool HasThemedCheckBox => IndicatorColors.From (CheckBox.DefaultIndicatorStyle, disabled: false) is not null;

        // The colours of a glyph drawn as a filled shape: the fill and mark of a set one, the face and outline
        // of a clear one.
        private readonly record struct IndicatorColors (Color Fill, Color Mark, Color ClearFill, Color Outline)
        {
            public static IndicatorColors Upstream (bool disabled) => new (
                disabled ? UpstreamDisabled : UpstreamAccent, Color.FromArgb (255, 255, 255),
                disabled ? UpstreamDisabledClearFill : UpstreamClearFill, disabled ? UpstreamDisabled : UpstreamOutline);

            // What a theme's ::indicator rule asks for, or null when it has none. Any value counts, so that no
            // declaration the grammar accepts is ignored.
            public static IndicatorColors? From (ControlStyle style, bool disabled)
            {
                var fill = style.BackgroundPaintColor;
                var mark = style.ForegroundPaintColor;
                var outline = style.Border.Color;

                if (fill is null && mark is null && outline is null && style.Border.Radius is null)
                    return null;

                // A disabled mark takes the face colour: the on-accent colour is chosen against the accent, and
                // is dark in a dark theme, where the disabled fill is a mid grey.
                return disabled
                    ? new (Theme.ForegroundDisabledColor, Theme.ControlLowColor, Theme.ControlMidColor, Theme.ForegroundDisabledColor)
                    : new (fill ?? Theme.AccentColor, mark ?? Theme.ForegroundColorOnAccent, Theme.ControlLowColor,
                        outline is null ? Theme.BorderLowColor : style.Border.GetColor ());
            }
        }

        private static void DrawUpstreamCheckBox (PaintEventArgs e, Rectangle rectangle, CheckState state, bool disabled)
            => DrawFilledCheckBox (e, rectangle, state, IndicatorColors.Upstream (disabled), 3);

        private static void DrawFilledCheckBox (PaintEventArgs e, Rectangle rectangle, CheckState state, in IndicatorColors colors, int cornerRadius)
        {
            var scale = (float) e.Scaling;
            var box = (Left: (float) rectangle.X, Top: (float) rectangle.Y, Right: (float) rectangle.Right, Bottom: (float) rectangle.Bottom);
            var radius = cornerRadius * scale;
            var canvas = e.Render;

            if (state == CheckState.Unchecked) {
                canvas.FillRoundRectangle (colors.ClearFill, box.Left, box.Top, box.Right, box.Bottom, radius, radius, antialias: true);

                // The outline inside the box, on pixel centres, so a 1px line stays crisp.
                var half = 0.5f * scale;
                canvas.StrokeRoundRectangle (colors.Outline, new RenderStroke (scale),
                    box.Left + half, box.Top + half, box.Right - half, box.Bottom - half, Math.Max (0, radius - half), Math.Max (0, radius - half), antialias: true);
                return;
            }

            canvas.FillRoundRectangle (colors.Fill, box.Left, box.Top, box.Right, box.Bottom, radius, radius, antialias: true);

            var stroke = new RenderStroke (1.2f * scale, RenderStrokeCap.Round, RenderStrokeJoin.Round);

            float X (float logical) => box.Left + logical * scale;
            float Y (float logical) => box.Top + logical * scale;

            if (state == CheckState.Indeterminate) {
                canvas.StrokeLine (colors.Mark, stroke, X (3.5f), Y (6.5f), X (9.5f), Y (6.5f), antialias: true);
                return;
            }

            using var tick = new RenderPath ();
            tick.MoveTo (X (3.5f), Y (6.5f));
            tick.LineTo (X (5.5f), Y (8.5f));
            tick.LineTo (X (9.5f), Y (4.5f));
            canvas.StrokePath (colors.Mark, stroke, tick, antialias: true);
        }

        private static void DrawUpstreamRadioButton (PaintEventArgs e, Point origin, CheckState state, bool disabled)
            => DrawFilledRadioButton (e, origin, state, IndicatorColors.Upstream (disabled));

        private static void DrawFilledRadioButton (PaintEventArgs e, Point origin, CheckState state, in IndicatorColors colors)
        {
            // origin is the centre pixel of the 13px glyph box; the circle is centred on that pixel's
            // middle so its 13px span is symmetric.
            var scale = (float) e.Scaling;
            var cx = origin.X + 0.5f * scale;
            var cy = origin.Y + 0.5f * scale;
            var radius = 6.5f * scale;

            var canvas = e.Render;

            if (state == CheckState.Checked) {
                canvas.FillCircle (colors.Fill, cx, cy, radius, antialias: true);
                canvas.FillCircle (colors.Mark, cx, cy, 2.75f * scale, antialias: true);
                return;
            }

            canvas.FillCircle (colors.ClearFill, cx, cy, radius, antialias: true);
            canvas.StrokeCircle (colors.Outline, new RenderStroke (scale), cx, cy, radius - 0.5f * scale, antialias: true);
        }

        // --- WinForms compatibility overloads taking Majorsilence.Forms.Drawing.Graphics ---

        /// <summary>Draws a focus rectangle on the given graphics surface.</summary>
        public static void DrawFocusRectangle (Graphics graphics, Rectangle rectangle)
            => graphics.DrawFocusRectangle (rectangle);

        /// <summary>Draws a focus rectangle using the given foreground and background colours.</summary>
        public static void DrawFocusRectangle (Graphics graphics, Rectangle rectangle, System.Drawing.Color foreColor, System.Drawing.Color backColor)
            => graphics.DrawFocusRectangle (rectangle, foreColor, backColor);

        /// <inheritdoc cref="DrawBorder3D(Graphics,Rectangle)"/>
        public static void DrawBorder3D (Graphics graphics, int x, int y, int width, int height)
            => DrawBorder3D (graphics, new Rectangle (x, y, width, height));

        /// <inheritdoc cref="DrawBorder3D(Graphics,Rectangle,Border3DStyle)"/>
        public static void DrawBorder3D (Graphics graphics, int x, int y, int width, int height, Border3DStyle style)
            => DrawBorder3D (graphics, new Rectangle (x, y, width, height), style);

        /// <inheritdoc cref="DrawBorder3D(Graphics,Rectangle,Border3DStyle,Border3DSide)"/>
        public static void DrawBorder3D (Graphics graphics, int x, int y, int width, int height, Border3DStyle style, Border3DSide sides)
            => DrawBorder3D (graphics, new Rectangle (x, y, width, height), style, sides);

        /// <summary>Draws a button control using x/y/width/height. Stub in Majorsilence.Forms.</summary>
        public static void DrawButton (Graphics graphics, int x, int y, int width, int height, ButtonState state)
            => DrawButton (graphics, new Rectangle (x, y, width, height), state);

        /// <summary>Draws a check box using x/y/width/height. Stub in Majorsilence.Forms.</summary>
        public static void DrawCheckBox (Graphics graphics, int x, int y, int width, int height, ButtonState state)
            => DrawCheckBox (graphics, new Rectangle (x, y, width, height), state);

        /// <summary>Draws a combo box button using x/y/width/height. Stub in Majorsilence.Forms.</summary>
        public static void DrawComboButton (Graphics graphics, int x, int y, int width, int height, ButtonState state)
            => DrawComboButton (graphics, new Rectangle (x, y, width, height), state);

        /// <inheritdoc cref="DrawMenuGlyph(Graphics,Rectangle,MenuGlyph)"/>
        public static void DrawMenuGlyph (Graphics graphics, int x, int y, int width, int height, MenuGlyph glyph)
            => DrawMenuGlyph (graphics, new Rectangle (x, y, width, height), glyph);

        /// <inheritdoc cref="DrawMenuGlyph(Graphics,Rectangle,MenuGlyph,System.Drawing.Color,System.Drawing.Color)"/>
        public static void DrawMenuGlyph (Graphics graphics, int x, int y, int width, int height, MenuGlyph glyph,
            System.Drawing.Color foreColor, System.Drawing.Color backColor)
            => DrawMenuGlyph (graphics, new Rectangle (x, y, width, height), glyph, foreColor, backColor);

        /// <summary>
        /// Draws a grid of single-pixel dots spaced <paramref name="cellSize"/> apart within
        /// <paramref name="area"/>, in a color that contrasts with <paramref name="backColor"/>
        /// (matches System.Windows.Forms.ControlPaint.DrawGrid, used for design-surface alignment
        /// grids). Unlike most other members of this class, this one is a real implementation, not
        /// a stub -- report/form designers rely on it for visible drag-and-drop alignment dots.
        /// </summary>
        public static void DrawGrid (Graphics graphics, Rectangle area, System.Drawing.Size cellSize, System.Drawing.Color backColor)
        {
            if (cellSize.Width <= 0 || cellSize.Height <= 0)
                return;

            // Simple luminance-based contrast pick, same idea as WinForms' internal dot color.
            backColor = Majorsilence.Forms.Drawing.SystemColorPalette.Resolve (backColor);
            int luminance = (backColor.R * 299 + backColor.G * 587 + backColor.B * 114) / 1000;
            var dotColor = luminance > 128 ? System.Drawing.Color.Black : System.Drawing.Color.White;
            using var dotBrush = new Majorsilence.Forms.Drawing.SolidBrush (dotColor);

            for (int y = area.Top; y < area.Bottom; y += cellSize.Height)
                for (int x = area.Left; x < area.Right; x += cellSize.Width)
                    graphics.FillRectangle (dotBrush, x, y, 1, 1);
        }

        /// <inheritdoc cref="DrawRadioButton(Graphics,Rectangle,ButtonState)"/>
        public static void DrawRadioButton (Graphics graphics, int x, int y, int width, int height, ButtonState state)
            => DrawRadioButton (graphics, new Rectangle (x, y, width, height), state);

        /// <inheritdoc cref="DrawScrollButton(Graphics,Rectangle,ScrollButton,ButtonState)"/>
        public static void DrawScrollButton (Graphics graphics, int x, int y, int width, int height, ScrollButton button, ButtonState state)
            => DrawScrollButton (graphics, new Rectangle (x, y, width, height), button, state);

        /// <summary>Draws a size grip using x/y/width/height. Stub in Majorsilence.Forms.</summary>
        public static void DrawSizeGrip (Graphics graphics, System.Drawing.Color backColor, int x, int y, int width, int height)
            => DrawSizeGrip (graphics, backColor, new Rectangle (x, y, width, height));

        /// <summary>Draws a string greyed out, the way a disabled control's text is drawn.</summary>
        /// <remarks>The engraved two-pass look upstream draws, through TextRenderer; see the
        /// Graphics overload.</remarks>
        public static void DrawStringDisabled (Majorsilence.Forms.Drawing.IDeviceContext dc, string s,
            Majorsilence.Forms.Drawing.Font font, System.Drawing.Color color, Rectangle layoutRectangle, TextFormatFlags format)
        {
            // GFX-05: upstream (Rendering/ControlPaint.cs, the HDC overload) draws the same engraved pair
            // as the Graphics overload -- LightLight offset by one, then Dark on top -- and under high
            // contrast ignores the caller's colour for GrayText. This drew once, halfway to white, which
            // on a dark theme made disabled text BRIGHTER than enabled text.
            if (SystemInformation.HighContrast) {
                TextRenderer.DrawText (dc, s, font, layoutRectangle, SystemColors.GrayText, format);
                return;
            }

            layoutRectangle.Offset (1, 1);
            TextRenderer.DrawText (dc, s, font, layoutRectangle, LightLight (color), format);
            layoutRectangle.Offset (-1, -1);
            TextRenderer.DrawText (dc, s, font, layoutRectangle, Dark (color), format);
        }

#pragma warning disable CA1416
        /// <summary>Draws a string at the specified coordinates. Stub in Majorsilence.Forms.</summary>
        public static void DrawString (Graphics graphics, string s, Majorsilence.Forms.Drawing.Font font, System.Drawing.Color color, int x, int y)
        {
            using var brush = new Majorsilence.Forms.Drawing.SolidBrush (color);
            graphics.DrawString (s, font, brush, x, y);
        }

        /// <summary>Draws a string within the specified rectangle. Stub in Majorsilence.Forms.</summary>
        public static void DrawString (Graphics graphics, string s, Majorsilence.Forms.Drawing.Font font, System.Drawing.Color color, Rectangle layoutRectangle)
        {
            using var brush = new Majorsilence.Forms.Drawing.SolidBrush (color);
            graphics.DrawString (s, font, brush, new System.Drawing.RectangleF (layoutRectangle.X, layoutRectangle.Y, layoutRectangle.Width, layoutRectangle.Height));
        }

        /// <summary>Draws a string within the specified RectangleF with a StringFormat. Stub in Majorsilence.Forms.</summary>
        public static void DrawString (Graphics graphics, string s, Majorsilence.Forms.Drawing.Font font, System.Drawing.Color color, System.Drawing.RectangleF layoutRectangle, Majorsilence.Forms.Drawing.StringFormat format)
        {
            using var brush = new Majorsilence.Forms.Drawing.SolidBrush (color);
            graphics.DrawString (s, font, brush, layoutRectangle);
        }
#pragma warning restore CA1416

        // GFX-02. Two independent bugs, both fixed by going through HLSColor:
        //
        //  * The parameter is a 0.0-1.0 FRACTION, not a 0-100 percentage. Existing WinForms code calls
        //    ControlPaint.Light (c, 0.5f) -- the documented form -- and got +1 per channel here, a
        //    visually identical colour, so every hand-rolled bevel collapsed to flat.
        //  * Linear RGB addition desaturates towards white or black. Moving luminosity in HLS keeps the
        //    hue: Dark (Color.Red) is (85,0,0), as upstream's, not (230,0,0).
        //
        // Separate single-argument overloads rather than a default parameter, because the single-argument
        // FORM has to exist for reflection and delegate binding -- a default parameter is not an overload.

        /// <summary>Returns a lighter shade of the given colour.</summary>
        public static System.Drawing.Color Light (System.Drawing.Color baseColor) => new HLSColor (baseColor).Lighter (0.5f);

        /// <summary>Returns a lighter shade of the given colour, by the given fraction (0.0-1.0).</summary>
        public static System.Drawing.Color Light (System.Drawing.Color baseColor, float percOfLightLight)
            => new HLSColor (baseColor).Lighter (percOfLightLight);

        /// <summary>Returns a darker shade of the given colour.</summary>
        public static System.Drawing.Color Dark (System.Drawing.Color baseColor) => new HLSColor (baseColor).Darker (0.5f);

        /// <summary>Returns a darker shade of the given colour, by the given fraction (0.0-1.0).</summary>
        public static System.Drawing.Color Dark (System.Drawing.Color baseColor, float percOfDarkDark)
            => new HLSColor (baseColor).Darker (percOfDarkDark);

        /// <summary>Returns a colour significantly lighter than the given base colour.</summary>
        public static System.Drawing.Color LightLight (System.Drawing.Color baseColor) => new HLSColor (baseColor).Lighter (1.0f);

        /// <summary>Returns a colour significantly darker than the given base colour.</summary>
        public static System.Drawing.Color DarkDark (System.Drawing.Color baseColor) => new HLSColor (baseColor).Darker (1.0f);
    }
}
