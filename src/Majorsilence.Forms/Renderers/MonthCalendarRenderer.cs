using System.Drawing;
using System.Globalization;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Renders a <see cref="MonthCalendar"/>: a title band with scroll arrows, a day-of-week header,
    /// six week rows of day cells, an optional week-number column and an optional "Today" strip.
    /// </summary>
    /// <remarks>
    /// Added for W5.20c (finding SMP-42, P0). There was no renderer registered for
    /// <c>MonthCalendar</c> at all, so <c>RenderManager</c> walked up to <c>Control</c>, found
    /// nothing, and the control's own <c>OnPaint</c> drew one centred <c>ToShortDateString()</c> in an
    /// empty box. Every geometry decision here comes from <c>MonthCalendar.Geometry</c>, which
    /// <c>HitTest</c> and the mouse handlers read too, so a cell is clickable exactly where it is
    /// drawn.
    /// <para>
    /// <c>CalendarDimensions</c> greater than 1x1 draws one block per month, each laid out by
    /// <c>MonthCalendar.GetMonthGeometry</c> (SMP-46): a title per month, the scroll arrows only at the
    /// two ends of the top row, and one "Today" strip under them all. The control is sized to fit
    /// them, as upstream's is.
    /// </para>
    /// </remarks>
    public class MonthCalendarRenderer : Renderer<MonthCalendar>
    {
        /// <inheritdoc/>
        protected override void Render (MonthCalendar control, PaintEventArgs e)
        {
            var font = control.GetEffectiveFont ();
            var font_size = control.LogicalToDeviceUnits (control.GetEffectiveFontSize ());
            var foreground = control.Enabled ? control.GetEffectiveForegroundColor () : Theme.ForegroundDisabledColor;

            for (var index = 0; index < control.MonthsShown; index++) {
                var geometry = control.GetMonthGeometry (index);

                RenderTitle (control, e, geometry, font, font_size);
                RenderDayHeader (control, e, geometry, font, font_size, foreground);
                RenderWeekNumbers (control, e, geometry, font, font_size);
                RenderDays (control, e, geometry, font, font_size, foreground);
            }

            RenderTodayBand (control, e, control.Geometry, font, font_size, foreground);
        }

        private static void RenderTitle (MonthCalendar control, PaintEventArgs e, MonthCalendarGeometry geometry, RenderTypeface font, int fontSize)
        {
            var background = Resolve (control.TitleBackColor, Theme.ControlHighlightLowColor);
            var title_colour = Resolve (control.TitleForeColor, ReadableOn (Over (background, control.GetEffectiveBackgroundColor ())));

            e.Render.FillRectangle (geometry.Title, background);

            // Shared with HitTest, which finds the month and year runs inside this same caption.
            var caption = MonthCalendar.TitleCaptionOf (geometry.Month);
            var text_area = MonthCalendar.TitleTextArea (geometry);

            e.Render.DrawText (caption, font, fontSize, text_area,
                               title_colour,
                               ContentAlignment.MiddleCenter, maxLines: 1);

            if (!geometry.PrevButton.IsEmpty)
                ControlPaint.DrawArrowGlyph (e, Glyph (geometry.PrevButton, e), title_colour, ArrowDirection.Left);

            if (!geometry.NextButton.IsEmpty)
                ControlPaint.DrawArrowGlyph (e, Glyph (geometry.NextButton, e), title_colour, ArrowDirection.Right);
        }

        // The heading's fill is a highlight, not the accent, and a theme may make that a pale tint (Classic's is
        // white) or a strong colour (PointOfSale's amber). So take whichever of the theme's two text colours
        // reads better on it.
        private static Color ReadableOn (Color background)
            => Contrast (Theme.ForegroundColor, background) > Contrast (Theme.ForegroundColorOnAccent, background)
                ? Theme.ForegroundColor
                : Theme.ForegroundColorOnAccent;

        // What a translucent fill looks like once painted: an application can give the heading one, and its own
        // colour says nothing then about which text reads on it.
        private static Color Over (Color top, Color bottom)
        {
            if (top.A == 255)
                return top;

            int Mix (byte over, byte under) => (over * top.A + under * (255 - top.A) + 127) / 255;
            return Color.FromArgb (Mix (top.R, bottom.R), Mix (top.G, bottom.G), Mix (top.B, bottom.B));
        }

        // WCAG 2 contrast ratio.
        private static double Contrast (Color a, Color b)
        {
            var (x, y) = (Luminance (a), Luminance (b));
            return (Math.Max (x, y) + 0.05) / (Math.Min (x, y) + 0.05);
        }

        private static double Luminance (Color color)
        {
            static double Channel (byte value)
            {
                var c = value / 255.0;
                return c <= 0.04045 ? c / 12.92 : Math.Pow ((c + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Channel (color.R) + 0.7152 * Channel (color.G) + 0.0722 * Channel (color.B);
        }

        private static void RenderDayHeader (MonthCalendar control, PaintEventArgs e, MonthCalendarGeometry geometry, RenderTypeface font, int fontSize, Color foreground)
        {
            var names = CultureInfo.CurrentCulture.DateTimeFormat.ShortestDayNames;
            var first = (int)control.FirstDayOfWeekAsDayOfWeek;

            // FirstDayOfWeek rotates the header and the grid together: the offset used here is the one
            // MonthCalendar.FirstDisplayedCellDate pads the grid with, so column n always carries the
            // same weekday in both.
            for (var column = 0; column < 7; column++)
                e.Render.DrawText (names[(first + column) % 7], font, fontSize, MonthCalendar.GetDayHeaderBounds (geometry, column),
                                   foreground, ContentAlignment.MiddleCenter, maxLines: 1);

            e.Render.DrawLine (geometry.DayHeader.Left, geometry.DayHeader.Bottom,
                               geometry.DayHeader.Right, geometry.DayHeader.Bottom, Theme.BorderLowColor);
        }

        private static void RenderWeekNumbers (MonthCalendar control, PaintEventArgs e, MonthCalendarGeometry geometry, RenderTypeface font, int fontSize)
        {
            if (geometry.WeekNumberColumn.IsEmpty)
                return;

            var calendar = CultureInfo.CurrentCulture.Calendar;

            for (var week = 0; week < 6; week++) {
                var number = calendar.GetWeekOfYear (MonthCalendar.GetDateAt (geometry, week, 0),
                                                     CalendarWeekRule.FirstFourDayWeek,
                                                     control.FirstDayOfWeekAsDayOfWeek);

                e.Render.DrawText (number.ToString (CultureInfo.CurrentCulture), font, fontSize,
                                   MonthCalendar.GetWeekNumberBounds (geometry, week), Theme.ForegroundDisabledColor,
                                   ContentAlignment.MiddleCenter, maxLines: 1);
            }

            e.Render.DrawLine (geometry.WeekNumberColumn.Right, geometry.WeekNumberColumn.Top,
                               geometry.WeekNumberColumn.Right, geometry.WeekNumberColumn.Bottom, Theme.BorderLowColor);
        }

        private static void RenderDays (MonthCalendar control, PaintEventArgs e, MonthCalendarGeometry geometry, RenderTypeface font, int fontSize, Color foreground)
        {
            var displayed = geometry.Month;
            var trailing = Resolve (control.TrailingForeColor, Theme.ForegroundDisabledColor);
            var selection_start = control.SelectionStart.Date;
            var selection_end = control.SelectionEnd.Date;
            var today = control.TodayDate.Date;

            for (var week = 0; week < 6; week++) {
                for (var column = 0; column < 7; column++) {
                    var date = MonthCalendar.GetDateAt (geometry, week, column);
                    var cell = MonthCalendar.GetCellBounds (geometry, week, column);
                    var in_month = date.Year == displayed.Year && date.Month == displayed.Month;

                    // Between two months on screen, the neighbour draws these days (SMP-46).
                    if (!MonthCalendar.IsDrawn (geometry, date))
                        continue;

                    if (date >= selection_start && date <= selection_end)
                        e.Render.FillRectangle (cell, Theme.ControlHighlightMidColor);

                    if (control.ShowTodayCircle && date == today)
                        e.Render.DrawRectangle (cell, Theme.AccentColor);

                    e.Render.DrawText (date.Day.ToString (CultureInfo.CurrentCulture),
                                       control.IsBoldedDate (date) ? Theme.UIFontBold : font, fontSize, cell,
                                       in_month ? foreground : trailing, ContentAlignment.MiddleCenter, maxLines: 1);
                }
            }
        }

        private static void RenderTodayBand (MonthCalendar control, PaintEventArgs e, MonthCalendarGeometry geometry, RenderTypeface font, int fontSize, Color foreground)
        {
            if (geometry.TodayBand.IsEmpty)
                return;

            e.Render.DrawText (control.TodayCaption, font, fontSize,
                               geometry.TodayBand, foreground, ContentAlignment.MiddleCenter, maxLines: 1);
        }

        // Color.Empty is the "not set, use the theme" sentinel these MonthCalendar colour properties
        // default to, matching how ListViewRenderer treats a per-item ForeColor.
        private static Color Resolve (Color color, Color fallback)
            => color == Color.Empty ? fallback : color.ToPaintColor ();

        // A small centred box inside a scroll-arrow band; ControlPaint draws the chevron within it.
        private static Rectangle Glyph (Rectangle band, PaintEventArgs e)
        {
            var centre = band.GetCenter ();
            var size = e.LogicalToDeviceUnits (8);

            return new Rectangle (centre.X - (size / 2), centre.Y - (size / 2), size, size);
        }
    }
}
