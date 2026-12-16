using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Drawing.Drawing2D;

namespace Majorsilence.Forms.Charting
{
    // Draws a layout. Everything goes through Majorsilence.Forms.Drawing, never SkiaSharp: the chart is also a test that
    // ordinary GDI+ style drawing code works. A wrong result here is to be fixed in the drawing layer.
    internal static class ChartPainter
    {
        public static void Paint (Graphics g, ChartLayout layout, Font font, Font titleFont, ChartColors colors, Chart chart, ChartMark? focused = null)
        {
            var state = g.Save ();

            try {
                g.SmoothingMode = SmoothingMode.AntiAlias;

                using var text = new SolidBrush (colors.Text);
                using var axis_text = new SolidBrush (colors.Axis);

                if (layout.Title is { } title) {
                    using var title_text = new SolidBrush (colors.Title);
                    DrawText (g, title, titleFont, title_text);
                }

                if (layout.Message is { } message) {
                    DrawMessage (g, message, font, text, layout.PlotArea);
                    return;
                }

                if (!colors.Plot.IsEmpty) {
                    using var plot = new SolidBrush (colors.Plot);
                    g.FillRectangle (plot, layout.PlotArea);
                }

                if (!layout.IsPie)
                    DrawGrid (g, layout, colors, chart);

                DrawMarks (g, layout, colors.Surface);

                if (focused is not null)
                    DrawFocus (g, focused, colors);

                foreach (var label in layout.ValueLabels)
                    DrawText (g, label, font, axis_text);

                foreach (var label in layout.CategoryLabels)
                    DrawText (g, label, font, axis_text);

                foreach (var label in layout.DataLabels)
                    DrawText (g, label, font, text);

                if (layout.ValueTitle is { } value_title)
                    DrawText (g, value_title, font, axis_text);

                if (layout.SecondaryTitle is { } secondary_title)
                    DrawText (g, secondary_title, font, axis_text);

                if (layout.CategoryTitle is { } category_title)
                    DrawText (g, category_title, font, axis_text);

                DrawLegend (g, layout, font, colors);
            } finally {
                g.Restore (state);
            }
        }

        private static void DrawGrid (Graphics g, ChartLayout layout, ChartColors colors, Chart chart)
        {
            var plot = layout.PlotArea;

            if (chart.ValueAxis.ShowStripes) {
                using var stripe = new SolidBrush (colors.Stripe);

                for (var i = 0; i + 1 < layout.ValueTicks.Count; i += 2) {
                    var a = layout.ValueTicks[i];
                    var b = layout.ValueTicks[i + 1];

                    if (layout.Horizontal)
                        g.FillRectangle (stripe, a, plot.Y, b - a, plot.Height);
                    else
                        g.FillRectangle (stripe, plot.X, b, plot.Width, a - b);
                }
            }

            // On half units, so a one-unit line fills one row of pixels and does not blur over two.
            static float Crisp (float position) => MathF.Floor (position) + 0.5f;

            void Line (Pen pen, float position, bool vertical)
            {
                position = Crisp (position);

                if (vertical)
                    g.DrawLine (pen, position, plot.Top, position, plot.Bottom);
                else
                    g.DrawLine (pen, plot.Left, position, plot.Right, position);
            }

            using var grid = new Pen (colors.Grid);
            using var axis = new Pen (colors.AxisLine);

            if (chart.ValueAxis.ShowGridLines) {
                foreach (var tick in layout.ValueTicks)
                    Line (grid, tick, layout.Horizontal);
            }

            if (chart.SecondaryValueAxis.ShowGridLines) {
                foreach (var tick in layout.SecondaryTicks)
                    Line (grid, tick, layout.Horizontal);
            }

            if (chart.CategoryAxis.ShowGridLines) {
                foreach (var position in layout.CategoryLines)
                    Line (grid, position, !layout.Horizontal);
            }

            Line (axis, layout.ZeroLine ?? (layout.Horizontal ? plot.Left : plot.Bottom), layout.Horizontal);
        }

        private static void DrawMarks (Graphics g, ChartLayout layout, Color surface)
        {
            var state = g.Save ();

            // A fixed axis limit can put values outside the plot. The allowance keeps markers on its edge whole.
            if (!layout.IsPie)
                g.SetClip (RectangleF.Inflate (layout.PlotArea, ChartLayout.PlotOverhang, ChartLayout.PlotOverhang));

            // Behind everything else, as they cover the most.
            foreach (var area in layout.Areas)
                DrawArea (g, area, surface);

            foreach (var mark in layout.Marks) {
                if (mark is BarMark bar) {
                    using var fill = new SolidBrush (bar.Color);
                    g.FillRectangle (fill, RectangleF.Intersect (WithGap (bar, layout.Horizontal), layout.PlotArea));
                } else if (mark is SliceMark slice) {
                    DrawSlice (g, slice, surface, separate: layout.Marks.Count > 1);
                }
            }

            foreach (var line in layout.Lines) {
                using var pen = new Pen (line.Color, line.Series.LineWidth) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };

                if (line.Beziers is { } beziers)
                    g.DrawBeziers (pen, beziers);
                else
                    g.DrawLines (pen, line.Points);
            }

            foreach (var bubble in layout.Bubbles) {
                using var fill = new SolidBrush (Color.FromArgb (150, bubble.Color));
                using var edge = new Pen (bubble.Color, 1.5f);
                g.FillEllipse (fill, bubble.Bounds);
                g.DrawEllipse (edge, bubble.Bounds);
            }

            foreach (var mark in layout.Marks) {
                if (mark is not MarkerMark { Visible: true } marker || mark.Series.ChartType == ChartSeriesType.Bubble)
                    continue;

                // A ring of background keeps markers apart where lines cross.
                using var ring = new SolidBrush (surface);
                g.FillEllipse (ring, RectangleF.Inflate (marker.Bounds, 1.5f, 1.5f));
                using var fill = new SolidBrush (marker.Color);
                g.FillEllipse (fill, marker.Center.X - marker.Radius, marker.Center.Y - marker.Radius, marker.Radius * 2, marker.Radius * 2);
            }

            g.Restore (state);
        }

        private static void DrawArea (Graphics g, AreaRun area, Color surface)
        {
            using var path = new GraphicsPath ();

            if (area.UpperBeziers is { } upper)
                path.AddBeziers (upper);
            else
                path.AddLines (area.Upper);

            // Back along the lower edge, which makes one closed shape.
            if (area.LowerBeziers is { } lower)
                path.AddBeziers (lower.Reverse ().ToArray ());
            else
                path.AddLines (area.Lower.Reverse ().ToArray ());

            path.CloseFigure ();

            // Areas that each start at zero lie over one another, so they are see-through. Stacked ones never overlap.
            using var fill = new SolidBrush (area.Stacked ? area.Color : Color.FromArgb (56, area.Color));
            g.FillPath (fill, path);

            if (!area.Stacked)
                return;

            using var gap = new Pen (surface, 1.5f) { LineJoin = LineJoin.Round };

            if (area.UpperBeziers is not null)
                g.DrawBeziers (gap, area.UpperBeziers);
            else
                g.DrawLines (gap, area.Upper);
        }

        // Bars that touch are separated by a strip of background, so telling them apart does not depend on colour.
        private static RectangleF WithGap (BarMark bar, bool horizontal)
        {
            var r = bar.Bounds;
            var thickness = horizontal ? r.Height : r.Width;
            var length = horizontal ? r.Width : r.Height;
            var side = thickness > 6 ? 0.75f : 0;
            var end = bar.OnAnother && length > 4 ? 1.5f : 0;   // taken from the end nearest zero
            var positive = bar.Value >= 0;

            return horizontal
                ? new RectangleF (r.X + (positive ? end : 0), r.Y + side, r.Width - end, r.Height - 2 * side)
                : new RectangleF (r.X + side, r.Y + (positive ? 0 : end), r.Width - 2 * side, r.Height - end);
        }

        // An outline with a ring of background inside it, so it shows against the shape as well as around it.
        private static void DrawFocus (Graphics g, ChartMark mark, ChartColors colors)
        {
            using var outer = new Pen (colors.Focus, 2) { LineJoin = LineJoin.Round };
            using var inner = new Pen (colors.Surface, 5) { LineJoin = LineJoin.Round };

            foreach (var pen in new[] { inner, outer }) {
                if (mark is SliceMark slice) {
                    using var path = SlicePath (slice);
                    g.DrawPath (pen, path);
                } else if (mark is MarkerMark) {
                    g.DrawEllipse (pen, RectangleF.Inflate (mark.Bounds, 3, 3));
                } else {
                    g.DrawRectangle (pen, RectangleF.Inflate (mark.Bounds, 1, 1));
                }
            }
        }

        private static void DrawSlice (Graphics g, SliceMark slice, Color backColor, bool separate)
        {
            using var path = SlicePath (slice);
            using var fill = new SolidBrush (slice.Color);
            g.FillPath (fill, path);

            if (!separate)
                return;

            // A thin gap tells neighbours apart without relying on colour.
            using var edge = new Pen (backColor, 1.5f) { LineJoin = LineJoin.Round };
            g.DrawPath (edge, path);
        }

        internal static GraphicsPath SlicePath (SliceMark slice)
        {
            var path = new GraphicsPath ();
            var outer = Circle (slice.Center, slice.OuterRadius);
            var inner = Circle (slice.Center, slice.InnerRadius);

            if (slice.SweepAngle >= 359.999f) {
                // The default fill mode is Alternate, so the second circle is a hole.
                path.AddEllipse (outer);

                if (slice.InnerRadius > 0)
                    path.AddEllipse (inner);
            } else if (slice.InnerRadius > 0) {
                path.AddArc (outer, slice.StartAngle, slice.SweepAngle);
                path.AddArc (inner, slice.StartAngle + slice.SweepAngle, -slice.SweepAngle);
                path.CloseFigure ();
            } else {
                path.AddPie (outer.X, outer.Y, outer.Width, outer.Height, slice.StartAngle, slice.SweepAngle);
            }

            return path;
        }

        private static RectangleF Circle (PointF center, float radius)
            => new (center.X - radius, center.Y - radius, radius * 2, radius * 2);

        private static void DrawLegend (Graphics g, ChartLayout layout, Font font, ChartColors colors)
        {
            if (layout.Legend.Count == 0)
                return;

            using var text = new SolidBrush (colors.Legend);

            if (!colors.LegendBack.IsEmpty) {
                using var back = new SolidBrush (colors.LegendBack);
                g.FillRectangle (back, RectangleF.Inflate (layout.Legend.Select (e => e.Swatch.IsEmpty ? e.TextBounds : RectangleF.Union (e.Swatch, e.TextBounds)).Aggregate (RectangleF.Union), 4, 0));
            }

            using var format = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

            foreach (var entry in layout.Legend) {
                if (entry.Color is { } color) {
                    using var fill = new SolidBrush (color);
                    g.FillRectangle (fill, entry.Swatch);
                }

                g.DrawString (entry.Text, font, text, Roomy (entry.TextBounds), format);
            }
        }

        private static void DrawMessage (Graphics g, string message, Font font, Brush text, RectangleF area)
        {
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString (message, font, text, area, format);
        }

        private static void DrawText (Graphics g, ChartText text, Font font, Brush brush)
        {
            using var format = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using var own = text.Color is { } color ? new SolidBrush (color) : null;

            var (width, height) = (text.Size.Width, text.Size.Height);
            var bounds = new RectangleF (-width / 2, -height / 2, width, height);

            switch (text.Anchor) {
                case TextAnchor.MiddleRight:
                    bounds.X = -width;
                    format.Alignment = StringAlignment.Far;
                    break;
                case TextAnchor.MiddleLeft:
                    bounds.X = 0;
                    break;
                case TextAnchor.TopCenter:
                    bounds.Y = 0;
                    format.Alignment = StringAlignment.Center;
                    break;
                default:
                    format.Alignment = StringAlignment.Center;
                    break;
            }

            var state = g.Save ();
            g.TranslateTransform (text.Location.X, text.Location.Y);

            if (text.Angle != 0)
                g.RotateTransform (text.Angle);

            g.DrawString (text.Text, font, own ?? brush, Roomy (bounds, format.Alignment), format);
            g.Restore (state);
        }

        // Text measured at a width does not always fit in exactly that width once rounded, and would end in an ellipsis.
        private static RectangleF Roomy (RectangleF bounds, StringAlignment alignment = StringAlignment.Near)
        {
            const float extra = 2;

            return alignment switch {
                StringAlignment.Far => new RectangleF (bounds.X - extra, bounds.Y, bounds.Width + extra, bounds.Height),
                StringAlignment.Center => new RectangleF (bounds.X - extra, bounds.Y, bounds.Width + 2 * extra, bounds.Height),
                _ => new RectangleF (bounds.X, bounds.Y, bounds.Width + extra, bounds.Height),
            };
        }

        internal static Color Blend (Color from, Color to, float amount)
            => Color.FromArgb (255,
                (int) (from.R + (to.R - from.R) * amount),
                (int) (from.G + (to.G - from.G) * amount),
                (int) (from.B + (to.B - from.B) * amount));
    }
}
