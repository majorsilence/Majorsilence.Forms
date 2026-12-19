using System.Drawing;
using System.Globalization;
using SkiaSharp;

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
            var foreground = control.Enabled ? control.GetEffectiveForegroundColor () : Theme.ForegroundDisabledColorSK;

            for (var index = 0; index < control.MonthsShown; index++) {
                var geometry = control.GetMonthGeometry (index);

                RenderTitle (control, e, geometry, font, font_size);
                RenderDayHeader (control, e, geometry, font, font_size, foreground);
                RenderWeekNumbers (control, e, geometry, font, font_size);
                RenderDays (control, e, geometry, font, font_size, foreground);
            }

            RenderTodayBand (control, e, control.Geometry, font, font_size, foreground);
        }

        private static void RenderTitle (MonthCalendar control, PaintEventArgs e, MonthCalendarGeometry geometry, SKTypeface font, int fontSize)
        {
            e.Canvas.FillRectangle (geometry.Title, Resolve (control.TitleBackColor, Theme.ControlHighlightLowColorSK));

            // Shared with HitTest, which finds the month and year runs inside this same caption.
            var caption = MonthCalendar.TitleCaptionOf (geometry.Month);
            var text_area = MonthCalendar.TitleTextArea (geometry);

            e.Canvas.DrawText (caption, font, fontSize, text_area,
                               Resolve (control.TitleForeColor, Theme.ForegroundColorOnAccentSK),
                               ContentAlignment.MiddleCenter, maxLines: 1);

            var arrow_colour = Resolve (control.TitleForeColor, Theme.ForegroundColorOnAccentSK);

            if (!geometry.PrevButton.IsEmpty)
                ControlPaint.DrawArrowGlyph (e, Glyph (geometry.PrevButton, e), arrow_colour, ArrowDirection.Left);

            if (!geometry.NextButton.IsEmpty)
                ControlPaint.DrawArrowGlyph (e, Glyph (geometry.NextButton, e), arrow_colour, ArrowDirection.Right);
        }

        private static void RenderDayHeader (MonthCalendar control, PaintEventArgs e, MonthCalendarGeometry geometry, SKTypeface font, int fontSize, SKColor foreground)
        {
            var names = CultureInfo.CurrentCulture.DateTimeFormat.ShortestDayNames;
            var first = (int)control.FirstDayOfWeekAsDayOfWeek;

            // FirstDayOfWeek rotates the header and the grid together: the offset used here is the one
            // MonthCalendar.FirstDisplayedCellDate pads the grid with, so column n always carries the
            // same weekday in both.
            for (var column = 0; column < 7; column++)
                e.Canvas.DrawText (names[(first + column) % 7], font, fontSize, MonthCalendar.GetDayHeaderBounds (geometry, column),
                                   foreground, ContentAlignment.MiddleCenter, maxLines: 1);

            e.Canvas.DrawLine (geometry.DayHeader.Left, geometry.DayHeader.Bottom,
                               geometry.DayHeader.Right, geometry.DayHeader.Bottom, Theme.BorderLowColorSK);
        }

        private static void RenderWeekNumbers (MonthCalendar control, PaintEventArgs e, MonthCalendarGeometry geometry, SKTypeface font, int fontSize)
        {
            if (geometry.WeekNumberColumn.IsEmpty)
                return;

            var calendar = CultureInfo.CurrentCulture.Calendar;

            for (var week = 0; week < 6; week++) {
                var number = calendar.GetWeekOfYear (MonthCalendar.GetDateAt (geometry, week, 0),
                                                     CalendarWeekRule.FirstFourDayWeek,
                                                     control.FirstDayOfWeekAsDayOfWeek);

                e.Canvas.DrawText (number.ToString (CultureInfo.CurrentCulture), font, fontSize,
                                   MonthCalendar.GetWeekNumberBounds (geometry, week), Theme.ForegroundDisabledColorSK,
                                   ContentAlignment.MiddleCenter, maxLines: 1);
            }

            e.Canvas.DrawLine (geometry.WeekNumberColumn.Right, geometry.WeekNumberColumn.Top,
                               geometry.WeekNumberColumn.Right, geometry.WeekNumberColumn.Bottom, Theme.BorderLowColorSK);
        }

        private static void RenderDays (MonthCalendar control, PaintEventArgs e, MonthCalendarGeometry geometry, SKTypeface font, int fontSize, SKColor foreground)
        {
            var displayed = geometry.Month;
            var trailing = Resolve (control.TrailingForeColor, Theme.ForegroundDisabledColorSK);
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
                        e.Canvas.FillRectangle (cell, Theme.ControlHighlightMidColorSK);

                    if (control.ShowTodayCircle && date == today)
                        e.Canvas.DrawRectangle (cell, Theme.AccentColorSK);

                    e.Canvas.DrawText (date.Day.ToString (CultureInfo.CurrentCulture),
                                       control.IsBoldedDate (date) ? Theme.UIFontBold : font, fontSize, cell,
                                       in_month ? foreground : trailing, ContentAlignment.MiddleCenter, maxLines: 1);
                }
            }
        }

        private static void RenderTodayBand (MonthCalendar control, PaintEventArgs e, MonthCalendarGeometry geometry, SKTypeface font, int fontSize, SKColor foreground)
        {
            if (geometry.TodayBand.IsEmpty)
                return;

            e.Canvas.DrawText (control.TodayCaption, font, fontSize,
                               geometry.TodayBand, foreground, ContentAlignment.MiddleCenter, maxLines: 1);
        }

        // Color.Empty is the "not set, use the theme" sentinel these MonthCalendar colour properties
        // default to, matching how ListViewRenderer treats a per-item ForeColor.
        private static SKColor Resolve (Color color, SKColor fallback)
            => color == Color.Empty ? fallback : color.ToSKColor ();

        // A small centred box inside a scroll-arrow band; ControlPaint draws the chevron within it.
        private static Rectangle Glyph (Rectangle band, PaintEventArgs e)
        {
            var centre = band.GetCenter ();
            var size = e.LogicalToDeviceUnits (8);

            return new Rectangle (centre.X - (size / 2), centre.Y - (size / 2), size, size);
        }
    }
}
