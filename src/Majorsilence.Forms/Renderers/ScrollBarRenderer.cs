using System.Drawing;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Represents a class that can render a ScrollBar.
    /// </summary>
    public class ScrollBarRenderer : Renderer<ScrollBar>
    {
        /// <summary>
        /// Minimum size of the scroll bar thumb element.
        /// </summary>
        protected const int THUMB_MIN_SIZE = 8;
        /// <summary>
        /// Minimum size of the scroll bar which will show the thumb element.
        /// </summary>
        protected const int THUMB_NOTSHOWN_SIZE = 40;

        /// <inheritdoc/>
        protected override void Render (ScrollBar control, PaintEventArgs e)
        {
            if (control.TouchStyle) {
                RenderTouchIndicator (control, e);
                return;
            }

            if (control.PaintsUpstreamLook) {
                RenderUpstream (control, e);
                return;
            }

            var top_arrow_area = GetDecrementArrowBounds (control);
            top_arrow_area.Width -= 1;
            top_arrow_area.Height -= 1;

            var bottom_arrow_area = GetIncrementArrowBounds (control);
            bottom_arrow_area.Width -= 1;
            bottom_arrow_area.Height -= 1;

            var arrow = ScrollBar.DefaultArrowStyle;

            // Top Arrow
            e.Canvas.FillRectangle (top_arrow_area, arrow.GetBackgroundColor ());
            e.Canvas.DrawRectangle (top_arrow_area, arrow.Border.GetColor ());
            ControlPaint.DrawArrowGlyph (e, top_arrow_area, arrow.GetForegroundColor (), GetDecrementArrowDirection (control));

            // Bottom Arrow
            e.Canvas.FillRectangle (bottom_arrow_area, arrow.GetBackgroundColor ());
            e.Canvas.DrawRectangle (bottom_arrow_area, arrow.Border.GetColor ());
            ControlPaint.DrawArrowGlyph (e, bottom_arrow_area, arrow.GetForegroundColor (), GetIncrementArrowDirection (control));

            if (!control.Enabled)
                return;

            // Grip
            var thumb_bounds = GetThumbDragBounds (control);

            if (thumb_bounds.Width > 0 && thumb_bounds.Height > 0) {
                var thumb = ScrollBar.DefaultThumbStyle;
                var radius = e.LogicalToDeviceUnits (thumb.Border.GetRadius ());
                var stroke = thumb.Border.GetWidth ();

                if (radius > 0) {
                    e.Canvas.FillRoundedRectangle (thumb_bounds.X, thumb_bounds.Y, thumb_bounds.Width, thumb_bounds.Height, thumb.GetBackgroundColor (), radius, radius);
                    if (stroke > 0)
                        e.Canvas.DrawRoundedRectangle (thumb_bounds.X, thumb_bounds.Y, thumb_bounds.Width, thumb_bounds.Height, thumb.Border.GetColor (), radius, radius, stroke);
                } else {
                    e.Canvas.FillRectangle (thumb_bounds, thumb.GetBackgroundColor ());
                    if (stroke > 0)
                        e.Canvas.DrawRectangle (thumb_bounds, thumb.Border.GetColor (), stroke);
                }
            }
        }

        // Upstream's Windows 11 scroll bar (ScrollBar.PaintsUpstreamLook): a plain track with a white line
        // along its leading edge, and a rounded thumb centred on the track -- 2px thick at rest, 6px with
        // small arrows under the pointer, and never drawn shorter than 17px.
        private void RenderUpstream (ScrollBar control, PaintEventArgs e)
        {
            var client = control.DeviceClientRectangle;
            e.Canvas.FillRectangle (client, ScrollBar.UpstreamTrack);

            var vertical = control is VerticalScrollBar;
            var edge = e.LogicalToDeviceUnits (1);
            e.Canvas.FillRectangle (vertical ? new Rectangle (client.Left, client.Top, edge, client.Height)
                                             : new Rectangle (client.Left, client.Top, client.Width, edge), ScrollBar.UpstreamEdge);

            // The track beside the edge line, which the thumb is centred across.
            var track = vertical ? new Rectangle (client.Left + edge, client.Top, client.Width - edge, client.Height)
                                 : new Rectangle (client.Left, client.Top + edge, client.Width, client.Height - edge);
            var hovered = control.IsHovering && control.Enabled;
            var colour = control.Enabled ? ScrollBar.UpstreamThumb : Theme.ForegroundDisabledColor;

            // A disabled bar -- a text box's, with nothing to scroll -- shows its arrows greyed and no thumb,
            // as Windows 11 draws it; it used to show an empty track.
            if (hovered || !control.Enabled) {
                DrawUpstreamArrow (e, GetDecrementArrowBounds (control), colour, vertical, decrement: true);
                DrawUpstreamArrow (e, GetIncrementArrowBounds (control), colour, vertical, decrement: false);
            }

            if (!control.Enabled)
                return;

            var bounds = GetThumbDragBounds (control);
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return;

            var thickness = e.LogicalToDeviceUnits (hovered ? 6 : 2);

            // Lengthened to the shortest thumb upstream draws, about its centre and kept inside the track
            // between the arrows: a long list's 8px thumb is drawn 17px long.
            var start = vertical ? bounds.Y : bounds.X;
            var length = (vertical ? bounds.Height : bounds.Width) + 1;
            var shortest = e.LogicalToDeviceUnits (ScrollBar.UpstreamDrawnThumbMinimum);

            if (length < shortest) {
                var lane = GetTotalTrackBounds (control);
                var lane_start = vertical ? lane.Top : lane.Left;
                var lane_end = vertical ? lane.Bottom : lane.Right;

                start -= (shortest - length) / 2;
                length = Math.Min (shortest, lane_end - lane_start);
                start = Math.Max (lane_start, Math.Min (start, lane_end - length));
            }

            var thumb = vertical
                ? new Rectangle (track.Left + (track.Width - thickness) / 2, start, thickness, length)
                : new Rectangle (start, track.Top + (track.Height - thickness) / 2, length, thickness);

            using var paint = new SkiaSharp.SKPaint { Color = colour.ToSKColor (), IsAntialias = true };
            var radius = thickness / 2f;
            e.Canvas.DrawRoundRect (new SkiaSharp.SKRect (thumb.Left, thumb.Top, thumb.Right, thumb.Bottom), radius, radius, paint);
        }

        // A small filled triangle pointing along the bar, as Windows 11 shows over a hovered scroll bar.
        private static void DrawUpstreamArrow (PaintEventArgs e, Rectangle area, System.Drawing.Color colour, bool vertical, bool decrement)
        {
            var half = e.LogicalToDeviceUnits (3);
            var depth = e.LogicalToDeviceUnits (3);
            var cx = area.Left + area.Width / 2f;
            var cy = area.Top + area.Height / 2f;

            using var path = new SkiaSharp.SKPath ();

            if (vertical) {
                var tip = decrement ? cy - depth / 2f : cy + depth / 2f;
                var bas = decrement ? cy + depth / 2f : cy - depth / 2f;
                path.MoveTo (cx, tip);
                path.LineTo (cx - half, bas);
                path.LineTo (cx + half, bas);
            } else {
                var tip = decrement ? cx - depth / 2f : cx + depth / 2f;
                var bas = decrement ? cx + depth / 2f : cx - depth / 2f;
                path.MoveTo (tip, cy);
                path.LineTo (bas, cy - half);
                path.LineTo (bas, cy + half);
            }

            path.Close ();

            using var paint = new SkiaSharp.SKPaint { Color = colour.ToSKColor (), IsAntialias = true };
            e.Canvas.DrawPath (path, paint);
        }

        // The mobile look: only a slim, fully rounded, translucent thumb, hugging the trailing edge of the strip.
        // The strip itself stays wide (GetThumbDragBounds) so it is easy to grab.
        private static void RenderTouchIndicator (ScrollBar control, PaintEventArgs e)
        {
            if (!control.Enabled)
                return;

            var bounds = ((ScrollBarRenderer) RenderManager.GetRenderer<ScrollBarRenderer> ()!).GetThumbDragBounds (control);
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return;

            var vertical = control is VerticalScrollBar;
            var thickness = Math.Min (control.LogicalToDeviceUnits (4), vertical ? bounds.Width : bounds.Height);
            var inset = control.LogicalToDeviceUnits (2);
            var thumb = vertical
                ? new Rectangle (bounds.Right - thickness - inset, bounds.Y, thickness, bounds.Height)
                : new Rectangle (bounds.X, bounds.Bottom - thickness - inset, bounds.Width, thickness);
            var radius = thickness / 2;

            e.Canvas.FillRoundedRectangle (thumb.X, thumb.Y, thumb.Width, thumb.Height, System.Drawing.Color.FromArgb (150, 110, 110, 118), radius, radius);
        }

        /// <summary>
        /// Gets the size of an arrow button.
        /// </summary>
        public virtual int GetArrowButtonSize (ScrollBar control)
        {
            if (control.TouchStyle)
                return 0;

            // Upstream's arrows are as long as its bar is thick (17); the theme's are 15.
            var unit_15 = control.LogicalToDeviceUnits (control.PaintsUpstreamLook ? ScrollBar.UpstreamThickness : 15);

            if (control is VerticalScrollBar)
                return control.DeviceClientRectangle.Height < unit_15 * 2 ? control.DeviceClientRectangle.Height / 2 : unit_15;
            else
                return control.DeviceClientRectangle.Width < unit_15 * 2 ? control.DeviceClientRectangle.Width / 2 : unit_15;
        }

        /// <summary>
        /// Gets the bounds of the decrement arrow button.
        /// </summary>
        public virtual Rectangle GetDecrementArrowBounds (ScrollBar control)
        {
            if (control is VerticalScrollBar)
                return new Rectangle (0, 0, control.DeviceClientRectangle.Width, GetArrowButtonSize (control));
            else
                return new Rectangle (0, 0, GetArrowButtonSize (control), control.DeviceClientRectangle.Height); ;
        }

        /// <summary>
        /// Gets the direction of the decrement arrow.
        /// </summary>
        public virtual ArrowDirection GetDecrementArrowDirection (ScrollBar control) => control is VerticalScrollBar ? ArrowDirection.Up : ArrowDirection.Left;

        /// <summary>
        /// Gets the bounds of the decrement track area.
        /// </summary>
        public virtual Rectangle GetDecrementTrackBounds (ScrollBar control)
        {
            var arrow_button_size = GetArrowButtonSize (control);
            var thumb_drag_bounds = GetThumbDragBounds (control);

            if (control is VerticalScrollBar)
                return new Rectangle (0, arrow_button_size + 1, control.DeviceClientRectangle.Width, thumb_drag_bounds.Top - 1);
            else
                return new Rectangle (arrow_button_size + 1, 0, thumb_drag_bounds.Left - 1, control.DeviceClientRectangle.Height);
        }

        /// <summary>
        /// Gets the bounds of the total track area.
        /// </summary>
        public virtual Rectangle GetEffectiveTrackBounds (ScrollBar control)
        {
            var arrow_button_size = GetArrowButtonSize (control);
            var thumb_drag_size = GetThumbDragSize (control);

            if (control is VerticalScrollBar)
                return new Rectangle (0, arrow_button_size + (int)(thumb_drag_size / 2f), control.DeviceClientRectangle.Width, control.DeviceClientRectangle.Height - (2 * arrow_button_size) - thumb_drag_size);
            else
                return new Rectangle (arrow_button_size + (int)(thumb_drag_size / 2f), 0, control.DeviceClientRectangle.Width - (2 * arrow_button_size) - thumb_drag_size, control.DeviceClientRectangle.Height);
        }

        /// <summary>
        /// Gets the bounds of the increment arrow area.
        /// </summary>
        public virtual Rectangle GetIncrementArrowBounds (ScrollBar control)
        {
            if (control is VerticalScrollBar)
                return new Rectangle (0, control.DeviceClientRectangle.Height - GetArrowButtonSize (control), control.DeviceClientRectangle.Width, GetArrowButtonSize (control));
            else
                return new Rectangle (control.DeviceClientRectangle.Width - GetArrowButtonSize (control), 0, GetArrowButtonSize (control), control.DeviceClientRectangle.Height);
        }

        /// <summary>
        /// Gets the direction of the increment arrow.
        /// </summary>
        public virtual ArrowDirection GetIncrementArrowDirection (ScrollBar control) => control is VerticalScrollBar ? ArrowDirection.Down : ArrowDirection.Right;

        /// <summary>
        /// Gets the bounds of the increment track area.
        /// </summary>
        public virtual Rectangle GetIncrementTrackBounds (ScrollBar control)
        {
            var arrow_button_size = GetArrowButtonSize (control);
            var thumb_drag_bounds = GetThumbDragBounds (control);

            if (control is VerticalScrollBar)
                return new Rectangle (0, thumb_drag_bounds.Bottom + 1, control.DeviceClientRectangle.Width, control.DeviceClientRectangle.Height - arrow_button_size - thumb_drag_bounds.Bottom);
            else
                return new Rectangle (thumb_drag_bounds.Right + 1, 0, control.DeviceClientRectangle.Width - arrow_button_size - thumb_drag_bounds.Right, control.DeviceClientRectangle.Height);
        }

        private static int GetPossibleValues (ScrollBar control) => control.Maximum - control.Minimum + 1;

        /// <summary>
        /// Gets the bounds of the thumb drag element.
        /// </summary>
        public virtual Rectangle GetThumbDragBounds (ScrollBar control)
        {
            var thumb_size = GetThumbDragSize (control);
            var half_thumb = thumb_size / 2;

            if (control is VerticalScrollBar)
                return new Rectangle (0, GetThumbDragPosition (control) - half_thumb, control.DeviceClientRectangle.Width - 1, thumb_size - 1);
            else
                return new Rectangle (GetThumbDragPosition (control) - half_thumb, 0, thumb_size - 1, control.DeviceClientRectangle.Height - 1);
        }

        /// <summary>
        /// Gets the size of the thumb drag element.
        /// </summary>
        public virtual int GetThumbDragSize (ScrollBar control)
        {
            if (control is VerticalScrollBar) {
                if (control.Height < THUMB_NOTSHOWN_SIZE)
                    return 0;

                // Give the user something to drag if LargeChange is zero
                if (control.LargeChange == 0)
                    return control.LogicalToDeviceUnits (17);

                var size = control.LogicalToDeviceUnits (1) + (int)(((double)control.LargeChange / (GetPossibleValues (control) + control.LargeChange)) * GetTotalTrackBounds (control).Height);

                return Math.Max (size, THUMB_MIN_SIZE);
            } else {
                if (control.Width < THUMB_NOTSHOWN_SIZE)
                    return 0;

                // Give the user something to drag if LargeChange is zero
                if (control.LargeChange == 0)
                    return control.LogicalToDeviceUnits (17);

                var size = control.LogicalToDeviceUnits (1) + (int)(((double)control.LargeChange / (GetPossibleValues (control) + control.LargeChange)) * GetTotalTrackBounds (control).Width);

                return Math.Max (size, THUMB_MIN_SIZE);
            }
        }

        /// <summary>
        /// Gets the position of the thumb drag element.
        /// </summary>
        public virtual int GetThumbDragPosition (ScrollBar control) => control.thumb_drag_position;

        /// <summary>
        /// Gets the bounds of the track area.
        /// </summary>
        public virtual Rectangle GetTotalTrackBounds (ScrollBar control)
        {
            if (control is VerticalScrollBar)
                return new Rectangle (0, GetArrowButtonSize (control), control.DeviceClientRectangle.Width, control.DeviceClientRectangle.Height - (2 * GetArrowButtonSize (control)));
            else
                return new Rectangle (GetArrowButtonSize (control), 0, control.DeviceClientRectangle.Width - (2 * GetArrowButtonSize (control)), control.DeviceClientRectangle.Height);
        }
    }
}
