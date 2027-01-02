using System.Drawing;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Represents a class that can render a NumericUpDown.
    /// </summary>
    public class NumericUpDownRenderer : Renderer<NumericUpDown>
    {
        /// <inheritdoc/>
        protected override void Render (NumericUpDown control, PaintEventArgs e)
        {
            var client = control.DeviceClientRectangle;
            // The buttons are painted inside the frame, as upstream's are: the hit-test areas run the
            // control's full height, and filled as they were they covered the border beside them, so the
            // frame seemed to stop where the buttons began.
            // The areas are logical (they are what the mouse is tested against); painting is in device pixels.
            var inc_area = Rectangle.Intersect (ToDevice (control, control.GetIncrementArea ()), client);
            var dec_area = Rectangle.Intersect (ToDevice (control, control.GetDecrementArea ()), client);

            // SMP-33: the control's OWN font, size and colour -- these were Theme.UIFont,
            // Theme.FontSize and Theme.ForegroundColor, so setting Font on a NumericUpDown had no
            // effect at all and the control did not scale with the rest of the form.
            var font = control.GetEffectiveFont ();
            var font_size = control.LogicalToDeviceUnits (control.GetEffectiveFontSize ());
            var foreground = control.Enabled ? control.GetEffectiveForegroundColor () : Theme.ForegroundDisabledColor;

            // The text sits on whichever side the buttons are not (SMP-33): UpDownAlign was stored and
            // the button strip was always at the right-hand edge.
            var buttons_left = control.ButtonsOnLeft;
            var inset = control.ThemedInset is { } themed ? control.LogicalToDeviceUnits (themed) : 3;

            // The theme's inset is on both sides of the number; without one, only the outer side has a gap.
            var width = Math.Max (0, client.Width - inc_area.Width - (control.ThemedInset is null ? inset : 2 * inset));
            var text_area = new Rectangle (buttons_left ? inc_area.Right + inset : client.X + inset, client.Y, width, client.Height);

            // And in whichever alignment TextAlign asks for -- right-aligned numeric columns were all
            // drawn left-aligned.
            var alignment = control.EffectiveTextAlign switch {
                HorizontalAlignment.Center => ContentAlignment.MiddleCenter,
                HorizontalAlignment.Right => ContentAlignment.MiddleRight,
                _ => ContentAlignment.MiddleLeft,
            };

            // DisplayText, not Value.ToString: it is what the user is typing while they are typing, and
            // the Hexadecimal/ThousandsSeparator-aware formatting of Value otherwise (SMP-32, SMP-33).
            e.Render.DrawText (control.DisplayText, font, font_size, text_area, foreground, alignment, maxLines: 1);

            DrawCaret (control, e, text_area, font, font_size, foreground);

            // Button separator, on the buttons' own inner edge.
            var separator_x = buttons_left ? inc_area.Right : inc_area.Left;
            e.Render.DrawLine (separator_x, client.Y, separator_x, client.Bottom, Theme.BorderLowColor);

            // Up button
            var inc_color = control.IncrementAreaHot ? Theme.ControlHighlightMidColor : Theme.ControlMidColor;
            e.Render.FillRectangle (inc_area, inc_color.ToPaintColor ());
            var inc_center = inc_area.GetCenter ();
            ControlPaint.DrawArrowGlyph (e, new Rectangle (inc_center.X - 4, inc_center.Y - 3, 8, 6), foreground, ArrowDirection.Up);

            // Down button
            var dec_color = control.DecrementAreaHot ? Theme.ControlHighlightMidColor : Theme.ControlMidColor;
            e.Render.FillRectangle (dec_area, dec_color.ToPaintColor ());
            var dec_center = dec_area.GetCenter ();
            ControlPaint.DrawArrowGlyph (e, new Rectangle (dec_center.X - 4, dec_center.Y - 2, 8, 6), foreground, ArrowDirection.Down);

            // Divider between up/down
            e.Render.DrawLine (inc_area.Left, inc_area.Bottom, inc_area.Right, inc_area.Bottom, Theme.BorderLowColor);
        }

        private static Rectangle ToDevice (NumericUpDown control, Rectangle logical)
            => Rectangle.FromLTRB (
                control.LogicalToDeviceUnits (logical.Left), control.LogicalToDeviceUnits (logical.Top),
                control.LogicalToDeviceUnits (logical.Right), control.LogicalToDeviceUnits (logical.Bottom));

        // A one-pixel caret at the typing position, so a control the user can now type into shows where
        // the next character will land. Only while focused and only while there is typed text -- an
        // unfocused spin box showing a caret would read as focused.
        private static void DrawCaret (NumericUpDown control, PaintEventArgs e, Rectangle textArea,
            RenderTypeface font, int fontSize, System.Drawing.Color color)
        {
            var position = control.CaretPosition;

            if (position < 0)
                return;

            var before = control.DisplayText.Substring (0, System.Math.Min (position, control.DisplayText.Length));
            var offset = (int)TextMeasurer.MeasureText (before, font, fontSize).Width;
            var x = textArea.Left + offset;
            var inset = e.LogicalToDeviceUnits (3);

            e.Render.DrawLine (x, textArea.Top + inset, x, textArea.Bottom - inset, color);
        }
    }
}
