using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Drawing.Drawing2D;

namespace Majorsilence.Forms.Charting
{
    // What is drawn over the data because of what the user is doing. Points and not shapes, as those move during an animation.
    internal readonly record struct ChartOverlay (ChartPoint? Focused, IReadOnlyList<ChartPoint> Selected, IReadOnlyList<ChartPoint> Crosshair, RectangleF Region)
    {
        public static ChartOverlay None => new (null, [], [], RectangleF.Empty);
    }

    // Draws a layout. Everything goes through Majorsilence.Forms.Drawing, never SkiaSharp: the chart is also a test that
    // ordinary GDI+ style drawing code works. A wrong result here is to be fixed in the drawing layer.
    internal static class ChartPainter
    {
        public static void Paint (Graphics g, ChartLayout layout, Font font, Font titleFont, ChartColors colors, Chart chart, ChartOverlay overlay)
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

                if (layout.Round is { } round) {
                    DrawRound (g, layout, round, colors, chart);
                } else if (!layout.NoAxes) {
                    DrawBands (g, layout, colors);

                    if (!chart.Sparkline)
                        DrawGrid (g, layout, colors, chart);
                } else if (layout.Gauge is { } gauge) {
                    DrawGauge (g, layout, gauge, colors);
                }

                // With a selection the rest is faded, so that what is selected stands out without changing its colour.
                var selected = overlay.Selected.Count == 0 ? null : new HashSet<ChartPoint> (overlay.Selected);
                Color Shade (ChartMark mark) => selected is null || selected.Contains (mark.Point) ? mark.Color : Blend (mark.Color, colors.Surface, 0.65f);

                if (layout.Connectors.Count > 0) {
                    using var connector = new Pen (colors.AxisLine);

                    foreach (var line in layout.Connectors)
                        g.DrawLines (connector, line);
                }

                DrawMarks (g, layout, colors, Shade);
                DrawReferenceLines (g, layout, colors);

                if (layout.Gauge is { } arcs)
                    DrawGaugeLines (g, layout, arcs, colors);

                DrawOverlay (g, layout, colors, overlay, selected);
                DrawReferenceLabels (g, layout, font, text, colors);

                foreach (var label in layout.ValueLabels)
                    DrawText (g, label, font, axis_text);

                foreach (var label in layout.CenterTexts)
                    DrawText (g, label, label.Headline ? chart.HeadlineFont () : font, text);

                foreach (var label in layout.CategoryLabels)
                    DrawText (g, label, font, axis_text);

                foreach (var label in layout.DataLabels) {
                    // Not struck through by a reference line.
                    if (label.On is null && layout.Round is null && layout.IsCrossed (label))
                        DrawBacking (g, label, colors.Surface);

                    DrawText (g, label.On is { } on ? label with { Color = ChartLayout.Contrast (Shade (on)) } : label, font, text);
                }

                if (layout.ValueTitle is { } value_title)
                    DrawText (g, value_title, font, axis_text);

                if (layout.SecondaryTitle is { } secondary_title)
                    DrawText (g, secondary_title, font, axis_text);

                foreach (var more_title in layout.MoreTitles)
                    DrawText (g, more_title, font, axis_text);

                if (layout.CategoryTitle is { } category_title)
                    DrawText (g, category_title, font, axis_text);

                DrawAnnotations (g, layout, font, colors);
                DrawLegend (g, layout, font, colors);
            } finally {
                g.Restore (state);
            }
        }

        // On half units, so a one-unit line fills one row of pixels and does not blur over two.
        private static float Crisp (float position) => MathF.Floor (position) + 0.5f;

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

            foreach (var tick in layout.GridLines)
                Line (grid, tick, layout.Horizontal);

            foreach (var (from, to) in layout.MoreAxes)
                g.DrawLine (axis, Crisp (from.X), Crisp (from.Y), Crisp (to.X), Crisp (to.Y));

            if (chart.CategoryAxis.ShowGridLines) {
                foreach (var position in layout.CategoryLines)
                    Line (grid, position, !layout.Horizontal);
            }

            // The cells of a heatmap have edges of their own.
            if (!layout.IsHeatmap)
                Line (axis, layout.ZeroLine ?? (layout.Horizontal ? plot.Left : plot.Bottom), layout.Horizontal);
        }

        private static void DrawMarks (Graphics g, ChartLayout layout, ChartColors colors, Func<ChartMark, Color> shade)
        {
            var surface = colors.Surface;
            var state = g.Save ();

            // A fixed axis limit or zooming in can put values outside the plot.
            if (layout.Round is { } round) {
                using var plot = new GraphicsPath ();
                plot.AddEllipse (Circle (round.Center, round.Radius + ChartLayout.PlotOverhang));
                g.SetClip (plot);
            } else if (!layout.NoAxes)
                g.SetClip (layout.Clip);

            // Behind everything else, as they cover the most.
            foreach (var area in layout.Areas)
                DrawArea (g, area, surface);

            var several_histograms = layout.Marks.Where (m => m.Series.ChartType == ChartSeriesType.Histogram).Select (m => m.Series).Distinct ().Skip (1).Any ();

            foreach (var mark in layout.Marks) {
                if (mark.Hidden)
                    continue;

                if (mark is BarMark { Series.ChartType: ChartSeriesType.Dumbbell } dumbbell) {
                    DrawDumbbell (g, dumbbell, shade (dumbbell), surface);
                } else if (mark is BarMark { Box: { } box } boxed) {
                    DrawBox (g, boxed, box, shade (boxed), surface);
                } else if (mark is BarMark bar) {
                    if (bar.Bullet is { } bullet)
                        DrawRanges (g, bullet, colors);

                    // Two histograms are usually compared, so one shows through the other.
                    var color = shade (bar);
                    using var fill = new SolidBrush (several_histograms && bar.Series.ChartType == ChartSeriesType.Histogram ? Color.FromArgb (150, color) : color);
                    g.FillRectangle (fill, RectangleF.Intersect (WithGap (bar, layout.Horizontal), layout.PlotArea));
                } else if (mark is SliceMark slice) {
                    DrawSlice (g, slice, shade (slice), surface, separate: layout.Marks.Count > 1 && layout.Gauge is null);
                } else if (mark is TrapezoidMark shape) {
                    // Set apart by a thin gap, as slices are.
                    var corners = shape.Corners;
                    using var fill = new SolidBrush (shade (shape));
                    using var edge = new Pen (surface, 1.5f) { LineJoin = LineJoin.Round };
                    g.FillPolygon (fill, corners);

                    // The gaps between very small cells would be all there is to see.
                    if (!layout.IsHeatmap || Math.Min (shape.Bounds.Width, shape.Bounds.Height) > 5)
                        g.DrawPolygon (edge, corners);
                }
            }

            DrawConnectors (g, layout, colors);

            foreach (var mark in layout.Marks) {
                if (mark is BarMark { Bullet.Target: { } target }) {
                    using var fill = new SolidBrush (colors.Text);
                    g.FillRectangle (fill, target);
                }
            }

            DrawErrors (g, layout, colors);

            foreach (var line in layout.Lines) {
                using var pen = new Pen (line.Color, line.Series.LineWidth) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };

                if (line.Beziers is { } beziers)
                    g.DrawBeziers (pen, beziers);
                else
                    g.DrawLines (pen, line.Points);
            }

            foreach (var bubble in layout.Bubbles) {
                using var fill = new SolidBrush (Color.FromArgb (150, shade (bubble)));
                using var edge = new Pen (shade (bubble), 1.5f);
                g.FillEllipse (fill, bubble.Bounds);
                g.DrawEllipse (edge, bubble.Bounds);
            }

            foreach (var mark in layout.Marks) {
                if (mark is not MarkerMark { Visible: true, Hidden: false } marker || mark.Series.ChartType == ChartSeriesType.Bubble)
                    continue;

                DrawMarker (g, marker, marker.Radius, shade (marker), surface);
            }

            foreach (var trend in layout.Trends) {
                using var pen = TrendPen (trend.Series.Trend!, trend.Color);
                g.DrawLines (pen, trend.Points);
            }

            g.Restore (state);
        }

        private static Pen TrendPen (ChartTrend trend, Color color)
        {
            var pen = new Pen (color, trend.LineWidth) { LineJoin = LineJoin.Round };

            if (trend.Dashed)
                pen.DashPattern = [4, 2];

            return pen;
        }

        // In the colour of the text, so that they show on the bar as well as beyond it.
        private static void DrawErrors (Graphics g, ChartLayout layout, ChartColors colors)
        {
            using var pen = new Pen (Blend (colors.Surface, colors.Text, 0.8f), 1.5f);

            foreach (var mark in layout.Marks) {
                if (mark.Error is not { } error)
                    continue;

                var cap = mark is BarMark ? Math.Min (5, (layout.Horizontal ? mark.Bounds.Height : mark.Bounds.Width) * 0.3f) : 4;

                if (layout.Horizontal) {
                    var y = mark.Anchor.Y;
                    g.DrawLine (pen, error.Low, y, error.High, y);
                    g.DrawLine (pen, error.Low, y - cap, error.Low, y + cap);
                    g.DrawLine (pen, error.High, y - cap, error.High, y + cap);
                } else {
                    var x = mark.Anchor.X;
                    g.DrawLine (pen, x, error.Low, x, error.High);
                    g.DrawLine (pen, x - cap, error.Low, x + cap, error.Low);
                    g.DrawLine (pen, x - cap, error.High, x + cap, error.High);
                }
            }
        }

        private static void DrawBox (Graphics g, BarMark mark, BoxParts box, Color color, Color surface)
        {
            var r = mark.Bounds;
            var x = r.X + r.Width / 2;
            var (top, bottom) = (mark.PlaceOf (box.Top), mark.PlaceOf (box.Bottom));
            using var pen = new Pen (color, r.Width > 4 ? 1.5f : 1);

            if (mark.Series.ChartType == ChartSeriesType.Ohlc) {
                var (open, close) = box.Rose ? (bottom, top) : (top, bottom);
                g.DrawLine (pen, x, r.Top, x, r.Bottom);
                g.DrawLine (pen, r.Left, open, x, open);
                g.DrawLine (pen, x, close, r.Right, close);
                return;
            }

            g.DrawLine (pen, x, r.Top, x, top);
            g.DrawLine (pen, x, bottom, x, r.Bottom);

            // At least a line where the two ends are the same.
            var body = RectangleF.Inflate (new RectangleF (r.X, top, r.Width, Math.Max (bottom - top, 0.5f)), r.Width > 4 ? -0.75f : 0, 0);
            using var fill = new SolidBrush (box.Middle is not null ? Blend (surface, color, 0.3f) : box.Rose ? surface : color);
            g.FillRectangle (fill, body);
            g.DrawRectangle (pen, body.X, body.Y, body.Width, body.Height);

            if (box.Middle is not { } middle)
                return;

            var cap = r.Width / 4;
            g.DrawLine (pen, x - cap, r.Top, x + cap, r.Top);
            g.DrawLine (pen, x - cap, r.Bottom, x + cap, r.Bottom);

            using var thick = new Pen (color, 2.5f);
            g.DrawLine (thick, body.Left, mark.PlaceOf (middle), body.Right, mark.PlaceOf (middle));

            foreach (var outlier in box.Outliers)
                g.DrawEllipse (pen, Circle (new PointF (x, mark.PlaceOf (outlier)), 2.5f));
        }

        // Shades of the text, the darkest nearest zero, so the bar's own colour is the only one.
        private static void DrawRanges (Graphics g, BulletParts bullet, ChartColors colors)
        {
            for (var i = 0; i < bullet.Ranges.Length; i++) {
                using var fill = new SolidBrush (Blend (colors.Surface, colors.Text, 0.08f + 0.22f * i / Math.Max (2, bullet.Ranges.Length - 1)));
                g.FillRectangle (fill, bullet.Ranges[i]);
            }
        }

        private static void DrawDumbbell (Graphics g, BarMark mark, Color color, Color surface)
        {
            var r = mark.Bounds;
            var radius = r.Height / 2;
            var middle = r.Y + radius;
            var left = new PointF (r.X + radius, middle);
            var right = new PointF (r.Right - radius, middle);
            var (low, high) = mark.Rises ? (left, right) : (right, left);

            using var line = new Pen (color, Math.Max (1.5f, radius / 2));
            using var fill = new SolidBrush (color);
            using var hole = new SolidBrush (surface);
            g.DrawLine (line, left, right);
            g.FillEllipse (fill, Circle (low, radius));
            g.FillEllipse (hole, Circle (low, radius * 0.55f));
            g.FillEllipse (fill, Circle (high, radius));
        }

        // From where each bar of a waterfall ends to where the next one starts.
        private static void DrawConnectors (Graphics g, ChartLayout layout, ChartColors colors)
        {
            BarMark? before = null;
            using var pen = new Pen (colors.AxisLine);

            foreach (var mark in layout.Marks) {
                if (mark is not BarMark { Series.ChartType: ChartSeriesType.Waterfall } bar) {
                    before = null;
                    continue;
                }

                if (before is not null && ReferenceEquals (before.Series, bar.Series)) {
                    var y = Crisp (before.Rises ? before.Bounds.Top : before.Bounds.Bottom);
                    g.DrawLine (pen, before.Bounds.Right, y, bar.Bounds.Left, y);
                }

                before = bar;
            }
        }

        // ── Reference lines and bands ──────────────────────────────────────────────────────────────

        private static void DrawBands (Graphics g, ChartLayout layout, ChartColors colors)
        {
            foreach (var shape in layout.References) {
                if (shape.Reference is not ChartReferenceBand)
                    continue;

                using var fill = new SolidBrush (Color.FromArgb (BandTint, shape.Reference.Color.Or (colors.Reference)));
                g.FillRectangle (fill, shape.Bounds);
            }
        }

        private static void DrawReferenceLines (Graphics g, ChartLayout layout, ChartColors colors)
        {
            foreach (var shape in layout.References) {
                if (shape.Reference is not ChartReferenceLine line || (shape.Arc is not null && shape.Radii is null))
                    continue;

                using var pen = new Pen (line.Color.Or (colors.Reference), line.LineWidth);

                if (line.Dashed)
                    pen.DashPattern = [4, 3];

                if (shape is { Arc: { } arc, Radii: { } radii }) {
                    var round = layout.Round!;

                    if (arc.Sweep == 0) {
                        g.DrawLine (pen, round.Center, round.At (arc.Start, radii.Outer));
                    } else {
                        using var ring = RingPath (round, radii.Outer);
                        g.DrawPath (pen, ring);
                    }

                    continue;
                }

                g.DrawLine (pen, shape.Bounds.Left, shape.Bounds.Top, shape.Bounds.Right, shape.Bounds.Bottom);
            }
        }

        // What is behind the data of a radar or polar chart: bands, and a grid of rings and spokes.
        private static void DrawRound (Graphics g, ChartLayout layout, RoundPlot round, ChartColors colors, Chart chart)
        {
            if (chart.ValueAxis.ShowStripes && !chart.Sparkline) {
                using var stripe = new SolidBrush (colors.Stripe);

                for (var i = 0; i + 1 < round.Rings.Length; i += 2) {
                    using var between = RingPath (round, round.Rings[i + 1], round.Rings[i]);
                    g.FillPath (stripe, between);
                }
            }

            foreach (var shape in layout.References) {
                if (shape is not { Reference: ChartReferenceBand, Arc: { } arc, Radii: { } radii })
                    continue;

                using var fill = new SolidBrush (Color.FromArgb (BandTint, shape.Reference.Color.Or (colors.Reference)));

                if (!shape.Vertical) {
                    using var band = RingPath (round, radii.Outer, radii.Inner);
                    g.FillPath (fill, band);
                    continue;
                }

                // A slice of the whole, which has the corners of the rings.
                var state = g.Save ();
                using var whole = RingPath (round, round.Radius);
                using var slice = ArcPath (round.Center, round.Radius, 0, arc.Start, arc.Sweep);
                g.SetClip (whole);
                g.FillPath (fill, slice);
                g.Restore (state);
            }

            using var grid = new Pen (colors.Grid);
            using var edge = new Pen (colors.AxisLine);

            if (chart.ValueAxis.ShowGridLines && !chart.Sparkline) {
                foreach (var ring in round.Rings) {
                    if (ring < 0.5f || ring > round.Radius - 0.5f)
                        continue;

                    using var path = RingPath (round, ring);
                    g.DrawPath (grid, path);
                }
            }

            if (!chart.Sparkline) {
                foreach (var spoke in round.Spokes)
                    g.DrawLine (grid, round.Center, round.At (spoke, round.Radius));
            }

            using var rim = RingPath (round, round.Radius);
            g.DrawPath (edge, rim);
        }

        // All the way round at one distance from the centre, with a hole if there is a second.
        private static GraphicsPath RingPath (RoundPlot round, float outer, float inner = 0)
        {
            if (round.Sides == 0)
                return ArcPath (round.Center, outer, inner, 0, 360);

            var path = new GraphicsPath ();
            path.AddPolygon (Array.ConvertAll (round.Spokes, s => round.At (s, outer)));

            if (inner > 0)
                path.AddPolygon (Array.ConvertAll (round.Spokes, s => round.At (s, inner)));

            return path;
        }

        // What is behind the values of a radial gauge: the rest of each arc, and the bands of the axis around them.
        private static void DrawGauge (Graphics g, ChartLayout layout, GaugeParts gauge, ChartColors colors)
        {
            using var track = new SolidBrush (Blend (colors.Surface, colors.Text, 0.1f));

            foreach (var (outer, inner) in gauge.Rings) {
                using var path = ArcPath (gauge.Center, outer, inner, gauge.Start, gauge.Sweep);
                g.FillPath (track, path);
            }

            foreach (var shape in layout.References) {
                var (start, sweep) = shape.Arc!.Value;

                if (shape.Reference is ChartReferenceBand band) {
                    using var fill = new SolidBrush (band.Color.Or (colors.Reference));
                    using var path = ArcPath (gauge.Center, gauge.Radius, gauge.Radius - gauge.ZoneWidth, start, sweep);
                    g.FillPath (fill, path);
                }
            }
        }

        private static void DrawGaugeLines (Graphics g, ChartLayout layout, GaugeParts gauge, ChartColors colors)
        {
            foreach (var shape in layout.References) {
                if (shape.Reference is not ChartReferenceLine line)
                    continue;

                var (sin, cos) = MathF.SinCos (shape.Arc!.Value.Start * MathF.PI / 180);
                using var pen = new Pen (line.Color.Or (colors.Reference), line.LineWidth * 2);
                var (from, to) = (gauge.Rings[^1].Inner - 2, gauge.Radius + 2);
                g.DrawLine (pen, gauge.Center.X + from * cos, gauge.Center.Y + from * sin, gauge.Center.X + to * cos, gauge.Center.Y + to * sin);
            }
        }

        // On some background, as it can be over the data.
        private static void DrawReferenceLabels (Graphics g, ChartLayout layout, Font font, Brush text, ChartColors colors)
        {
            foreach (var shape in layout.References) {
                if (shape.Label is not { } label)
                    continue;

                // The same colour as a band, so it shows only where it covers something.
                DrawBacking (g, label, shape.Reference is ChartReferenceBand ? Blend (colors.Surface, shape.Reference.Color.Or (colors.Reference), BandTint / 255f) : colors.Surface);
                DrawText (g, label, font, text);
            }
        }

        private static void DrawAnnotations (Graphics g, ChartLayout layout, Font font, ChartColors colors)
        {
            if (layout.Annotations.Count == 0)
                return;

            using var text = new SolidBrush (colors.Annotation);
            using var back = new SolidBrush (colors.AnnotationBack);

            // All of the lines first, so that none is over a text.
            foreach (var note in layout.Annotations) {
                var color = note.Annotation.Color.Or (colors.AnnotationLine);
                using var pen = new Pen (color);
                g.DrawLine (pen, note.Start, note.Target);

                // A marker or the end of a bar is plain to see, but nothing else is.
                if (note.Mark is not (MarkerMark or BarMark)) {
                    using var dot = new SolidBrush (color);
                    g.FillEllipse (dot, note.Target.X - 2.5f, note.Target.Y - 2.5f, 5, 5);
                }
            }

            foreach (var note in layout.Annotations) {
                using var pen = new Pen (note.Annotation.Color.Or (colors.AnnotationLine));
                g.FillRectangle (back, note.Box);
                g.DrawRectangle (pen, note.Box.X, note.Box.Y, note.Box.Width, note.Box.Height);

                foreach (var line in note.Lines)
                    DrawText (g, line, font, text);
            }
        }

        private const int BandTint = 40;

        private static void DrawBacking (Graphics g, ChartText label, Color color)
        {
            using var back = new SolidBrush (Color.FromArgb (200, color));
            g.FillRectangle (back, label.Location.X - label.Size.Width / 2 - 2, label.Location.Y - label.Size.Height / 2, label.Size.Width + 4, label.Size.Height);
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
            else if (area.Lower.Length == 1)
                path.AddLine (area.Upper[^1], area.Lower[0]);   // the centre of a radar or polar chart
            else if (area.Lower.Length > 1)
                path.AddLines (area.Lower.Reverse ().ToArray ());

            path.CloseFigure ();

            // Areas that each start at zero lie over one another, so they are see-through. Stacked ones never overlap.
            using var fill = new SolidBrush (area.Stacked ? area.Color : Color.FromArgb (56, area.Color));
            g.FillPath (fill, path);

            // Its upper edge is one of the lines.
            if (area.Series.IsRange) {
                using var edge = new Pen (area.Color, area.Series.LineWidth) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLines (edge, area.Lower);
            }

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

        private static void DrawOverlay (Graphics g, ChartLayout layout, ChartColors colors, ChartOverlay overlay, HashSet<ChartPoint>? selected)
        {
            var state = g.Save ();

            if (layout.IsZoomed)
                g.SetClip (layout.Clip);

            if (overlay.Crosshair.Count > 0)
                DrawCrosshair (g, layout, colors, overlay.Crosshair);

            if (selected is not null) {
                using var pen = new Pen (colors.Text, 2) { LineJoin = LineJoin.Round };

                foreach (var mark in layout.Marks) {
                    if (!selected.Contains (mark.Point))
                        continue;

                    // It may be on a line that has no markers.
                    if (mark is MarkerMark marker && mark.Series.ChartType != ChartSeriesType.Bubble)
                        DrawMarker (g, marker, marker.Radius, marker.Color, colors.Surface);

                    Outline (g, pen, mark, 1);
                }
            }

            if (overlay.Focused is { } focused && layout.Marks.FirstOrDefault (m => ReferenceEquals (m.Point, focused)) is { } at) {
                // With a ring of background inside it, so it shows against the shape as well as around it.
                using var outer = new Pen (colors.Focus, 2) { LineJoin = LineJoin.Round };
                using var inner = new Pen (colors.Surface, 5) { LineJoin = LineJoin.Round };
                Outline (g, inner, at, 3);
                Outline (g, outer, at, 3);
            }

            if (!overlay.Region.IsEmpty) {
                using var fill = new SolidBrush (Color.FromArgb (40, colors.Crosshair));
                using var edge = new Pen (colors.Crosshair);
                g.FillRectangle (fill, overlay.Region);
                g.DrawRectangle (edge, overlay.Region);
            }

            g.Restore (state);
        }

        private static void DrawCrosshair (Graphics g, ChartLayout layout, ChartColors colors, IReadOnlyList<ChartPoint> points)
        {
            var marks = layout.Marks.Where (m => points.Contains (m.Point)).ToList ();

            if (marks.Count == 0)
                return;

            using var pen = new Pen (colors.Crosshair);
            var plot = layout.PlotArea;
            var place = Crisp (marks[0].Place);

            if (layout.Round is { } round)
                g.DrawLine (pen, round.Center, round.At (marks[0].Place - 90, round.Radius));
            else if (layout.Horizontal)
                g.DrawLine (pen, plot.Left, place, plot.Right, place);
            else
                g.DrawLine (pen, place, plot.Top, place, plot.Bottom);

            if (layout.IsScatter) {
                var across = Crisp (marks[0].Anchor.Y);
                g.DrawLine (pen, plot.Left, across, plot.Right, across);
            }

            foreach (var mark in marks) {
                if (mark is MarkerMark marker && mark.Series.ChartType != ChartSeriesType.Bubble)
                    DrawMarker (g, marker, marker.Radius + 1.5f, marker.Color, colors.Surface);
            }
        }

        // A ring of background keeps markers apart where lines cross.
        private static void DrawMarker (Graphics g, MarkerMark marker, float radius, Color color, Color surface)
        {
            using var ring = new SolidBrush (surface);
            using var fill = new SolidBrush (color);
            g.FillEllipse (ring, Circle (marker.Center, radius + ChartLayout.MarkerRing));
            g.FillEllipse (fill, Circle (marker.Center, radius));

            if (marker.Low is not null) {
                g.FillEllipse (ring, Circle (marker.LowCenter, radius + ChartLayout.MarkerRing));
                g.FillEllipse (fill, Circle (marker.LowCenter, radius));
            }
        }

        private static void Outline (Graphics g, Pen pen, ChartMark mark, float distance)
        {
            if (mark is SliceMark slice) {
                using var path = SlicePath (slice);
                g.DrawPath (pen, path);
            } else if (mark is TrapezoidMark shape) {
                g.DrawPolygon (pen, shape.Corners);
            } else if (mark is MarkerMark marker) {
                g.DrawEllipse (pen, RectangleF.Inflate (mark.Bounds, distance, distance));

                if (marker.Low is not null)
                    g.DrawEllipse (pen, Circle (marker.LowCenter, marker.Radius + distance));
            } else {
                g.DrawRectangle (pen, RectangleF.Inflate (mark.Bounds, distance / 3, distance / 3));
            }
        }

        private static void DrawSlice (Graphics g, SliceMark slice, Color color, Color backColor, bool separate)
        {
            using var path = SlicePath (slice);
            using var fill = new SolidBrush (color);
            g.FillPath (fill, path);

            if (!separate)
                return;

            // A thin gap tells neighbours apart without relying on colour.
            using var edge = new Pen (backColor, 1.5f) { LineJoin = LineJoin.Round };
            g.DrawPath (edge, path);
        }

        internal static GraphicsPath SlicePath (SliceMark slice) => ArcPath (slice.Center, slice.OuterRadius, slice.InnerRadius, slice.StartAngle, slice.SweepAngle);

        private static GraphicsPath ArcPath (PointF center, float outerRadius, float innerRadius, float start, float sweep)
        {
            var path = new GraphicsPath ();
            var outer = Circle (center, outerRadius);
            var inner = Circle (center, innerRadius);

            if (sweep >= 359.999f) {
                // The default fill mode is Alternate, so the second circle is a hole.
                path.AddEllipse (outer);

                if (innerRadius > 0)
                    path.AddEllipse (inner);
            } else if (innerRadius > 0) {
                path.AddArc (outer, start, sweep);
                path.AddArc (inner, start + sweep, -sweep);
                path.CloseFigure ();
            } else {
                path.AddPie (outer.X, outer.Y, outer.Width, outer.Height, start, sweep);
            }

            return path;
        }

        private static RectangleF Circle (PointF center, float radius)
            => new (center.X - radius, center.Y - radius, radius * 2, radius * 2);

        private static void DrawColorBar (Graphics g, ColorBar bar, Font font, ChartColors colors)
        {
            var count = bar.Colors.Length;
            var (r, length) = (bar.Bounds, bar.Vertical ? bar.Bounds.Height : bar.Bounds.Width);
            using var text = new SolidBrush (colors.Legend);

            // From the far end, each over all that is left of the strip, so that there are no seams between them.
            for (var i = count - 1; i >= 0; i--) {
                using var fill = new SolidBrush (bar.Colors[i]);
                var part = length * (i + 1) / count;
                g.FillRectangle (fill, bar.Vertical ? new RectangleF (r.X, r.Bottom - part, r.Width, part) : r with { Width = part });
            }

            foreach (var label in bar.Labels)
                DrawText (g, label, font, text);
        }

        private static void DrawLegend (Graphics g, ChartLayout layout, Font font, ChartColors colors)
        {
            if (layout.ColorBar is { } bar)
                DrawColorBar (g, bar, font, colors);

            if (layout.Legend.Count == 0)
                return;

            using var text = new SolidBrush (colors.Legend);

            if (!colors.LegendBack.IsEmpty) {
                using var back = new SolidBrush (colors.LegendBack);
                g.FillRectangle (back, RectangleF.Inflate (layout.Legend.Select (e => e.Bounds).Aggregate (RectangleF.Union), 4, 0));
            }

            using var format = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

            foreach (var entry in layout.Legend) {
                // Off: an empty box and fainter text.
                if (entry.IsOff) {
                    using var box = new Pen (entry.Color!.Value, 1.5f);
                    using var faint = new SolidBrush (Blend (colors.Legend, colors.LegendBack.Or (colors.Back), 0.4f));
                    g.DrawRectangle (box, RectangleF.Inflate (entry.Swatch, -0.75f, -0.75f));
                    g.DrawString (entry.Text, font, faint, Roomy (g, entry.TextBounds, font), format);
                    continue;
                }

                if (entry is { Trend: { } trend, Color: { } line }) {
                    using var pen = TrendPen (trend, line);
                    var y = entry.Swatch.Y + entry.Swatch.Height / 2;

                    // Long enough for a dash, a gap and some of the next.
                    g.DrawLine (pen, entry.Swatch.X - 4, y, entry.Swatch.Right + 2, y);
                } else if (entry.Color is { } color) {
                    using var fill = new SolidBrush (color);
                    g.FillRectangle (fill, entry.Swatch);
                }

                g.DrawString (entry.Text, font, text, Roomy (g, entry.TextBounds, font), format);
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

            g.DrawString (text.Text, font, own ?? brush, Roomy (g, bounds, font, format.Alignment), format);
            g.Restore (state);
        }

        // Text is measured bare but drawn a sixth of an em in from each side of its box, so the box grows by that on
        // both sides, leaving the text where its bounds put it. It grows by whole pixels, so that the text also keeps
        // the fraction of a pixel it is drawn at. The extra is for a width that rounding made too narrow.
        internal static RectangleF Roomy (Graphics g, RectangleF bounds, Font font, StringAlignment alignment = StringAlignment.Near)
        {
            const float extra = 2;
            // Asked of the surface, which knows the font's unit and its own resolution.
            var padding = MathF.Ceiling (g.LeadingPadding (font, null));
            var width = bounds.Width + 2 * padding;

            return alignment switch {
                StringAlignment.Far => new RectangleF (bounds.X - extra - 2 * padding, bounds.Y, width + extra, bounds.Height),
                StringAlignment.Center => new RectangleF (bounds.X - extra - padding, bounds.Y, width + 2 * extra, bounds.Height),
                _ => new RectangleF (bounds.X, bounds.Y, width + extra, bounds.Height),
            };
        }

        internal static Color Blend (Color from, Color to, float amount)
            => Color.FromArgb (255,
                (int) (from.R + (to.R - from.R) * amount),
                (int) (from.G + (to.G - from.G) * amount),
                (int) (from.B + (to.B - from.B) * amount));
    }
}
