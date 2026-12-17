using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Majorsilence.Forms.Drawing;

namespace Majorsilence.Forms.Charting.Layout
{
    // Turns a chart's settings and data into geometry. It draws nothing, and measures text only through the delegate
    // it is given, so it can be tested with made-up text sizes.
    internal sealed partial class ChartLayout
    {
        private const float Margin = 8;
        private const float Gap = 6;
        internal const float PlotOverhang = 5;   // how far a marker on the plot's edge is drawn past it
        internal const float MarkerRing = 1.5f;   // of background round a marker, which keeps markers apart where lines cross
        private const float MarkerRadius = 3.5f;
        private const float MaximumThickness = 56;   // two columns across a wide chart would otherwise be slabs

        private readonly Chart chart;
        private readonly Font font;
        private readonly Func<string, Font, SizeF> measure;
        private readonly float line_height;

        private List<ChartMark> marks = [];
        private List<LineRun> lines = [];
        private List<AreaRun> areas = [];
        private List<MarkerMark> bubbles = [];
        private readonly List<ReferenceShape> references = [];
        private readonly List<ChartText> value_labels = [];
        private readonly List<ChartText> category_labels = [];
        private List<ChartText> data_labels = [];
        private List<PointF[]> connectors = [];
        private List<AnnotationShape> annotations = [];
        private List<TrendShape> trends = [];
        private readonly List<LegendEntry> legend = [];
        private readonly List<AxisWindow> windows = [];
        private readonly List<ChartText> center_texts = [];
        private readonly List<(PointF From, PointF To)> more_axes = [];
        private readonly List<ChartText> more_titles = [];
        private readonly List<float> category_lines = [];

        private ChartLayout (Chart chart, Font font, Func<string, Font, SizeF> measure)
        {
            this.chart = chart;
            this.font = font;
            this.measure = measure;
            line_height = Math.Max (1, Measure ("Xg").Height);
        }

        public RectangleF PlotArea { get; private set; }
        public bool Horizontal { get; private set; }
        public bool NoAxes { get; private set; }
        public GaugeParts? Gauge { get; private set; }
        public RoundPlot? Round { get; private set; }
        public IReadOnlyList<ChartText> CenterTexts => center_texts;   // what a gauge says in its middle
        public AxisScale? Scale => primary?.Scale;
        public AxisScale? SecondaryScale => sides.Count > 1 ? sides[1].Scale : null;
        public AxisScale? XScale => x_scale;   // null for categories
        public float? ZeroLine { get; private set; }
        public string? Message { get; private set; }   // shown in place of a plot
        public ChartText? Title { get; private set; }
        public ChartText? ValueTitle { get; private set; }
        public ChartText? SecondaryTitle { get; private set; }
        public ChartText? CategoryTitle { get; private set; }
        public IReadOnlyList<ChartText> MoreTitles => more_titles;   // of the value axes after the first two
        public IReadOnlyList<(PointF From, PointF To)> MoreAxes => more_axes;   // and their lines

        public IReadOnlyList<ChartMark> Marks => marks;
        public IReadOnlyList<LineRun> Lines => lines;
        public IReadOnlyList<AreaRun> Areas => areas;
        public IReadOnlyList<MarkerMark> Bubbles => bubbles;   // the largest first, so that drawing a small one does not hide it
        public IReadOnlyList<ReferenceShape> References => references;
        public IReadOnlyList<ChartText> ValueLabels => value_labels;
        public IReadOnlyList<ChartText> CategoryLabels => category_labels;
        public IReadOnlyList<ChartText> DataLabels => data_labels;
        public IReadOnlyList<PointF[]> Connectors => connectors;   // from slices to labels that have been moved
        public IReadOnlyList<AnnotationShape> Annotations => annotations;
        public IReadOnlyList<TrendShape> Trends => trends;
        public ColorBar? ColorBar { get; private set; }
        public bool IsHeatmap { get; private set; }
        public IReadOnlyList<LegendEntry> Legend => legend;
        public IReadOnlyList<ChartSeries> Toggles { get; private set; } = [];   // the series the legend can hide and show
        public IReadOnlyList<AxisWindow> Windows => windows;
        public bool IsZoomed => windows.Exists (w => w.IsZoomed);

        // What marks are drawn in and can be pointed at. The allowance keeps markers on the plot's edge whole. Zoomed in, lines
        // carry on past the edge, and are cut off there.
        public RectangleF Clip => IsZoomed ? PlotArea : RectangleF.Inflate (PlotArea, PlotOverhang, PlotOverhang);
        public IReadOnlyList<float> ValueTicks => primary?.Ticks ?? [];         // Y positions, or X for bars
        public IEnumerable<float> GridLines => sides.Where (s => s.Axis.ShowGridLines).SelectMany (s => s.Ticks);
        public IReadOnlyList<float> CategoryLines => category_lines;   // X positions, or Y for bars

        public static ChartLayout Create (Chart chart, SizeF size, Font font, Font titleFont, Func<string, Font, SizeF> measure)
        {
            var layout = new ChartLayout (chart, font, measure);
            layout.Build (size, titleFont);
            return layout;
        }

        public ChartMark? HitTest (PointF location)
        {
            // What a fixed limit puts outside the plot is not drawn, so it cannot be pointed at.
            if (!NoAxes && !(Round is null ? Clip.Contains (location) : IsWithin (location, PlotOverhang)))
                return null;

            // Markers first: they are drawn over the columns.
            ChartMark? nearest = null;
            var distance = float.MaxValue;

            foreach (var mark in marks) {
                if (mark is MarkerMark marker && marker.Contains (location, 4) && marker.DistanceTo (location) is var d && d < distance) {
                    nearest = marker;
                    distance = d;
                }
            }

            return nearest
                ?? marks.FirstOrDefault (m => m is not MarkerMark && m.Contains (location, 0))
                ?? marks.FirstOrDefault (m => m is BarMark or TrapezoidMark && m.Contains (location, 3));
        }

        // Contains leaves out the right and bottom edges, where the first and last points often are.
        public bool IsInView (PointF location) => Round is null ? RectangleF.Inflate (PlotArea, 0.5f, 0.5f).Contains (location) : IsWithin (location, 0.5f);

        private bool IsWithin (PointF location, float tolerance) => MarkerMark.Distance (location, Round!.Center) <= Round.Radius + tolerance;

        // What a crosshair at a location reads: every point at the nearest place along the axis, or in a scatter chart, where no two
        // share one, the nearest point.
        public IReadOnlyList<ChartMark> MarksAlong (PointF location)
        {
            if (NoAxes || !PlotArea.Contains (location))
                return [];

            var seen = marks.Where (m => IsInView (m is BarMark ? Center (m) : m.Anchor)).ToList ();

            if (seen.Count == 0)
                return [];

            if (Round is { } round) {
                if (!IsWithin (location, PlotOverhang))
                    return [];

                // Points that are not joined do not line up with those of another series.
                if (marks.TrueForAll (m => m.Series.ChartType == ChartSeriesType.PolarPoint))
                    return [seen.MinBy (m => MarkerMark.Distance (location, m.Anchor))!];

                var turn = round.Turn (location);
                var nearest = seen.MinBy (m => RoundPlot.Apart (m.Place, turn))!.Place;
                return seen.Where (m => RoundPlot.Apart (m.Place, nearest) < 0.01f).ToList ();
            }

            if (IsScatter)
                return [seen.MinBy (m => MarkerMark.Distance (location, m.Anchor))!];

            var along = Horizontal ? location.Y : location.X;
            var place = seen.MinBy (m => Math.Abs (m.Place - along))!.Place;
            return seen.Where (m => Math.Abs (m.Place - place) < 0.01f).ToList ();

            // The middle of a bar can be out of view while the rest is in it.
            PointF Center (ChartMark bar)
            {
                var r = RectangleF.Intersect (bar.Bounds, PlotArea);
                return new PointF (r.X + r.Width / 2, r.Y + r.Height / 2);
            }
        }

        public bool IsScatter => marks.Count > 0 && marks.TrueForAll (m => m.Series.IsScatter);

        public LegendEntry? LegendAt (PointF location)
            => legend.Find (e => e.Series is not null && RectangleF.Inflate (e.Bounds, 4, 0).Contains (location));

        // The same chart with its shapes somewhere else, for one moment of an animation. Labels would not be where they point.
        public ChartLayout With (List<ChartMark> newMarks, List<LineRun> newLines, List<AreaRun> newAreas, List<MarkerMark> newBubbles)
        {
            var copy = (ChartLayout) MemberwiseClone ();
            copy.marks = newMarks;
            copy.lines = newLines;
            copy.areas = newAreas;
            copy.bubbles = newBubbles;
            copy.data_labels = [];
            copy.connectors = [];
            copy.annotations = [];
            copy.trends = [];
            return copy;
        }

        private SizeF Measure (string text) => measure (text, font);

        private void Build (SizeF size, Font titleFont)
        {
            // A sparkline has only room for a marker at its edge.
            var margin = chart.Sparkline ? PlotOverhang : Margin;
            var area = new RectangleF (margin, margin, Math.Max (0, size.Width - 2 * margin), Math.Max (0, size.Height - 2 * margin));

            if (chart.Title.Length > 0 && !chart.Sparkline) {
                var title = measure (chart.Title, titleFont);
                title.Width = Math.Min (title.Width, area.Width);
                Title = new ChartText (chart.Title, new PointF (area.X + area.Width / 2, area.Y + title.Height / 2), TextAnchor.Center, title);
                area = CutTop (area, title.Height + Gap);
            }

            var shown = chart.Series.Where (s => s.Visible).ToList ();

            if (chart.Legend.AllowToggle && !shown.Any (s => s.IsAlone || s.ChartType == ChartSeriesType.Heatmap))
                Toggles = chart.Series.Where (s => !s.IsAlone && s.Name.Length > 0).ToList ();

            Message = Conflict (shown);

            if (Message is null && !shown.Any (s => s.Points.Any (p => p.UsableValue is not null)))
                Message = chart.EmptyText;

            if (Message is not null) {
                PlotArea = BuildToggles (area);
                return;
            }

            NoAxes = shown[0].IsAlone;

            switch (shown[0].ChartType) {
                case ChartSeriesType.Pie or ChartSeriesType.Doughnut:
                    BuildPie (shown[0], area);
                    break;
                case ChartSeriesType.Funnel:
                    BuildFunnel (shown[0], area);
                    break;
                case ChartSeriesType.Pyramid:
                    BuildPyramid (shown[0], area);
                    break;
                case ChartSeriesType.Treemap:
                    BuildTreemap (shown[0], area);
                    break;
                case ChartSeriesType.RadialGauge:
                    BuildGauge (shown[0], area);
                    break;
                default:
                    if (shown[0].IsRound)
                        BuildRound (shown, area);
                    else
                        BuildCartesian (shown, area);

                    break;
            }

            if (Message is null && !chart.Sparkline)
                BuildAnnotations ();
        }

        // With nothing to draw, the legend is still there to bring a series back with.
        private RectangleF BuildToggles (RectangleF area) => Toggles.Count == 0 ? area : BuildLegend (area, LegendSeries (Toggles));

        private List<LegendItem> LegendSeries (IEnumerable<ChartSeries> series)
            => series.SelectMany (LegendOf).ToList ();

        private IEnumerable<LegendItem> LegendOf (ChartSeries series)
        {
            if (series.Name.Length > 0)
                yield return new LegendItem (series.Name, SeriesColor (series), Toggles.Count > 0 ? series : null);

            if (series.Visible && series.Trend is { Name.Length: > 0 } trend && HasTrend (series))
                yield return new LegendItem (trend.Name, TrendColor (series), Trend: trend);
        }

        private bool HasTrend (ChartSeries series) => series.Trend is not null && (series.IsPlain || series.IsPrice) && !IsStacked (series);

        private Color TrendColor (ChartSeries series) => series.Trend!.Color.Or (SeriesColor (series));

        // Combinations that have no meaning are explained in the chart. Drawing only part of the data would look right and be wrong.
        private string? Conflict (List<ChartSeries> shown)
        {
            if (shown.Count > 1 && shown.Any (s => s.IsAlone))
                return shown.Any (s => s.IsPie)
                    ? "A pie or doughnut series must be the only visible series."
                    : "A funnel, pyramid, treemap or radial gauge must be the only visible series.";

            if (shown.Any (s => !s.IsAlone && !IsInChart (AxisOf (s))))
                return "A series is on a value axis that is not in this chart.";

            if (shown.Any (s => s.IsRound)) {
                if (shown.Any (s => !s.IsRadar) && shown.Any (s => !s.IsPolar))
                    return shown.Any (s => s.IsRadar) ? "Radar series cannot be combined with other types." : "Polar series cannot be combined with other types.";

                if (shown.Any (s => AxisOf (s) != chart.ValueAxis))
                    return "A radar or polar chart has only one value axis.";

                return Lacks (ChartSeriesType.PolarLine, p => p.UsableX is not null) || Lacks (ChartSeriesType.PolarArea, p => p.UsableX is not null) || Lacks (ChartSeriesType.PolarPoint, p => p.UsableX is not null)
                    ? "A polar series needs points with an X, which is their angle."
                    : null;
            }

            if (shown.Any (s => s.IsHorizontal) && shown.Any (s => !s.IsHorizontal)) {
                return shown.Any (s => s.ChartType == ChartSeriesType.Bar)
                    ? "Bar series cannot be combined with vertical types. Use Column instead."
                    : "Range bar, dumbbell, bullet and linear gauge series cannot be combined with vertical types.";
            }

            if (shown.Find (s => s.IsRange && s.Points.Any (p => p.UsableValue is not null) && !s.Points.Any (p => p.UsableLow is not null)) is not null)
                return "A range or dumbbell series needs points with a Low value.";

            if (shown.Any (s => s.ChartType == ChartSeriesType.Heatmap) && shown.Any (s => s.ChartType != ChartSeriesType.Heatmap))
                return "Heatmap series cannot be combined with other types.";

            if (Lacks (ChartSeriesType.Histogram, p => p.UsableX is not null && p.UsableXEnd is not null))
                return "A histogram needs points with an X and an XEnd. Points.AddBins makes them.";

            if (Lacks (ChartSeriesType.BoxPlot, p => p.Box is not null))
                return "A box plot needs points with a Box. Points.AddBox makes them.";

            if (Lacks (ChartSeriesType.Candlestick, p => p.Prices is not null) || Lacks (ChartSeriesType.Ohlc, p => p.Prices is not null))
                return "A candlestick or OHLC series needs points with Open, High, Low and Value.";

            bool Lacks (ChartSeriesType type, Func<ChartPoint, bool> has)
                => shown.Exists (s => s.ChartType == type && s.Points.Any (p => p.UsableValue is not null) && !s.Points.Any (has));

            return null;
        }

        private bool IsInChart (ChartValueAxis axis) => axis == chart.ValueAxis || axis == chart.SecondaryValueAxis || chart.MoreValueAxes.Contains (axis);

        private Color SeriesColor (ChartSeries series)
            => series.Color.IsEmpty ? chart.PaletteColor (chart.Series.IndexOf (series)) : series.Color;

        // ── Data labels ────────────────────────────────────────────────────────────────────────────

        private void BuildDataLabel (ChartMark mark, List<RectangleF> placed)
        {
            var text = LabelText (mark);

            if (text.Length == 0)
                return;

            var size = Measure (text);
            PointF center;
            Color? color = null;

            if (mark is BarMark bar) {
                var inside = Contrast (mark.Color);
                var length = Horizontal ? bar.Bounds.Width : bar.Bounds.Height;
                var need = Horizontal ? size.Width : size.Height;

                if (IsStacked (mark.Series)) {
                    if (length < need || (!Horizontal && bar.Bounds.Width < size.Width))
                        return;

                    center = bar.Anchor;
                    color = inside;
                } else {
                    // Past the end of the bar, or just inside it when that is off the plot.
                    var direction = !mark.Rises ^ !Horizontal ? -1 : 1;
                    var reach = bar.Reach;
                    var end = Horizontal
                        ? direction > 0 ? reach.Right : reach.Left
                        : direction > 0 ? reach.Bottom : reach.Top;

                    // Screen positions go the other way up.
                    if (bar.Error is { } error)
                        end = direction > 0 ? Math.Max (error.Low, error.High) : Math.Min (error.Low, error.High);

                    var offset = direction * (need / 2 + 2);
                    center = At (end + offset);

                    if (!PlotArea.Contains (Around (center, size)) && (mark.Series.ChartType == ChartSeriesType.Dumbbell || bar.Box is not null)) {
                        // There is nothing inside it to write on, so past the other end.
                        center = At (Horizontal ? reach.Left + reach.Right - end - offset : reach.Top + reach.Bottom - end - offset);

                        if (!PlotArea.Contains (Around (center, size)))
                            return;
                    } else if (!PlotArea.Contains (Around (center, size))) {
                        center = At (end - offset);

                        if (length < need)
                            return;

                        color = inside;
                    }

                    PointF At (float along) => Horizontal ? new PointF (along, bar.Anchor.Y) : new PointF (bar.Anchor.X, along);
                }
            } else {
                var marker = (MarkerMark) mark;

                // Above a stacked area is the next one, so its label goes inside, where there is room.
                if (mark.Share is not null) {
                    if (InsideArea (marker, size) is { } inside)
                        Place (text, inside, size, Contrast (SeriesColor (mark.Series)), placed);

                    return;
                }

                // In a bubble that is big enough for it.
                if (mark.Series.ChartType == ChartSeriesType.Bubble && Math.Max (size.Width, size.Height) < marker.Radius * 1.7f) {
                    Place (text, marker.Center, size, null, placed);
                    return;
                }

                if (Round is not null) {
                    LabelOutwards (marker, text, size, placed);
                    return;
                }

                center = new PointF (marker.Center.X, Math.Min (marker.Center.Y - marker.Radius, marker.Error?.High ?? float.MaxValue) - size.Height / 2 - 1);

                if (center.Y - size.Height / 2 < PlotArea.Top)
                    center.Y = Math.Max (marker.Center.Y + marker.Radius, marker.Error?.Low ?? float.MinValue) + size.Height / 2 + 1;
            }

            Place (text, center, size, color, placed, color is null ? null : mark);
        }

        // Where a label fits wholly within its stacked area: under the marker, moved in from the ends. Null when it does not.
        private PointF? InsideArea (MarkerMark marker, SizeF size)
        {
            var area = areas.Find (a => ReferenceEquals (a.Series, marker.Series) && a.Upper[0].X <= marker.Center.X && a.Upper[^1].X >= marker.Center.X);

            if (area is null || area.Upper[^1].X - area.Upper[0].X < size.Width + 4)
                return null;

            var x = Math.Clamp (marker.Center.X, area.Upper[0].X + size.Width / 2 + 2, area.Upper[^1].X - size.Width / 2 - 2);
            var top = marker.Center.Y + marker.Radius;
            var bottom = float.MaxValue;

            foreach (var at in new[] { x - size.Width / 2, x, x + size.Width / 2 }) {
                top = Math.Max (top, HeightAt (area.Upper, at));
                bottom = Math.Min (bottom, HeightAt (area.Lower, at));
            }

            return bottom - top >= size.Height + 2 ? new PointF (x, top + 1 + size.Height / 2) : null;

            static float HeightAt (PointF[] edge, float x)
            {
                var i = 1;

                while (i < edge.Length - 1 && edge[i].X < x)
                    i++;

                var (a, b) = (edge[i - 1], edge[i]);
                return b.X > a.X ? a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X) : Math.Max (a.Y, b.Y);
            }
        }

        private void Place (string text, PointF center, SizeF size, Color? color, List<RectangleF> placed, ChartMark? on = null)
        {
            var bounds = Around (center, size);

            // A point that a fixed limit puts outside the plot is not drawn, so its label would belong to nothing.
            if (!NoAxes && (center.X < PlotArea.Left || center.X > PlotArea.Right || (IsZoomed && !PlotArea.Contains (center))))
                return;

            if (placed.Any (p => p.IntersectsWith (bounds)))
                return;

            placed.Add (bounds);
            data_labels.Add (new ChartText (text, center, TextAnchor.Center, size, color, On: on));
        }

        internal static string NameOf (ChartMark mark) => mark.Point.NameOf (null);

        private static string LabelText (ChartMark mark) => mark.Series.LabelContent switch {
            ChartLabelContent.Category => NameOf (mark),
            ChartLabelContent.Percent when mark.Share is { } share => share.ToString (mark.Series.LabelFormat ?? "P0", CultureInfo.CurrentCulture),
            _ => FormatValue (mark),
        };

        // A label set to Percent on a line falls back to the value, so the percentage format must not be applied to it.
        internal static string FormatValue (ChartMark mark)
        {
            var text = FormatNumber (mark.Series, mark.Value);

            if (mark.Low is { } low)
                return $"{FormatNumber (mark.Series, low)} – {text}";

            // A change says which way it goes, so that does not depend on the colour.
            return mark.Series.ChartType == ChartSeriesType.Waterfall && !mark.Point.IsTotal && mark.Value > 0 ? CultureInfo.CurrentCulture.NumberFormat.PositiveSign + text : text;
        }

        internal static string FormatNumber (ChartSeries series, double value)
            => value.ToString (series.LabelContent == ChartLabelContent.Value && series.LabelFormat is { } format ? format : "#,0.##", CultureInfo.CurrentCulture);

        // ── Pies ───────────────────────────────────────────────────────────────────────────────────

        private void BuildPie (ChartSeries series, RectangleF area)
        {
            // Zero, negative and missing values have no slice: there is no such thing as a negative part of a circle.
            var slices = series.Points
                .Select ((point, index) => (Point: point, Value: point.UsableValue ?? 0, Color: point.Color.IsEmpty ? chart.PaletteColor (index) : point.Color))
                .Where (s => s.Value > 0)
                .ToList ();

            if (slices.Count == 0) {
                Message = chart.EmptyText;
                PlotArea = area;
                return;
            }

            area = BuildLegend (area, slices.Where (s => s.Point.Category.Length > 0).Select (s => new LegendItem (s.Point.Category, s.Color)).ToList ());
            PlotArea = area;

            // Scaled first, so that adding very large values cannot overflow.
            var largest = slices.Max (s => s.Value);
            var total = slices.Sum (s => s.Value / largest);
            var radius = Math.Min (area.Width, area.Height) / 2;

            if (series.ShowLabels)
                radius -= line_height + Gap;

            if (radius < 1)
                return;

            var center = new PointF (area.X + area.Width / 2, area.Y + area.Height / 2);
            var least = radius * 0.6f;

            while (true) {
                var inner = series.ChartType == ChartSeriesType.Doughnut ? radius * series.InnerRadius : 0;
                var before = 0.0;
                marks.Clear ();

                foreach (var (point, value, color) in slices) {
                    var share = value / largest / total;

                    // Each start comes from the running total, so rounding does not add up to a gap at the end.
                    var start = (float) (series.StartAngle % 360 - 90 + before * 360);
                    before += share;
                    marks.Add (new SliceMark (series, point, value, share, color, center, radius, inner, start, (float) (share * 360)));
                }

                if (!series.ShowLabels)
                    return;

                // Long labels beside the pie need more room than was left for a line of text, and a smaller pie gives it.
                var labels = new SliceLabels (this, area, center, radius);

                if (labels.Overflow <= 1 || radius <= least) {
                    labels.Keep ();
                    return;
                }

                radius = Math.Max (least, radius - labels.Overflow);
            }
        }

        private static bool Fits (SliceMark slice, SizeF size)
        {
            var box = Around (slice.Anchor, size);

            return slice.Contains (new PointF (box.Left, box.Top), 0) && slice.Contains (new PointF (box.Right, box.Top), 0)
                && slice.Contains (new PointF (box.Left, box.Bottom), 0) && slice.Contains (new PointF (box.Right, box.Bottom), 0);
        }

        // ── Legend ─────────────────────────────────────────────────────────────────────────────────

        // Places the legend and returns what is left for the plot.
        private RectangleF BuildLegend (RectangleF area, List<LegendItem> entries)
        {
            if (!chart.Legend.Visible || chart.Sparkline || entries.Count == 0) {
                bottom_title_y = area.Bottom - line_height / 2;
                return area;
            }

            var position = chart.Legend.Position;
            var side = position is ChartLegendPosition.Left or ChartLegendPosition.Right;
            var swatch = line_height * 0.6f;
            var row = line_height + 4;
            var width_limit = side ? area.Width * 0.35f : area.Width;
            var widths = entries.Select (e => Math.Min (swatch + 5 + Measure (e.Text).Width, width_limit)).ToList ();
            var rows = new List<List<int>> ();
            var used = 0f;

            for (var i = 0; i < entries.Count; i++) {
                if (rows.Count == 0 || side || used + widths[i] > width_limit) {
                    rows.Add ([]);
                    used = 0;
                }

                rows[^1].Add (i);
                used += widths[i] + 14;
            }

            // At most the full height at the side, or a third of it above or below. The last row says how many are not listed.
            var most = Math.Max (1, (int) ((side ? area.Height : area.Height / 3) / row));
            string? more = null;

            if (rows.Count > most) {
                var hidden = rows.Skip (most - 1).Sum (r => r.Count);
                more = string.Format (CultureInfo.CurrentCulture, "+{0}", hidden);
                rows.RemoveRange (most - 1, rows.Count - most + 1);
            }

            var height = (rows.Count + (more is null ? 0 : 1)) * row;
            var width = side ? widths.Max () : width_limit;
            var left = position == ChartLegendPosition.Right ? area.Right - width : area.X;
            var top = position switch {
                ChartLegendPosition.Top => area.Y,
                ChartLegendPosition.Bottom => area.Bottom - height,
                _ => area.Y + (area.Height - height) / 2,
            };

            foreach (var indices in rows) {
                var row_width = indices.Sum (i => widths[i]) + 14 * (indices.Count - 1);
                var x = side ? left : left + (width - row_width) / 2;

                foreach (var i in indices) {
                    legend.Add (new LegendEntry (entries[i].Text, entries[i].Color,
                        new RectangleF (x, top + (row - swatch) / 2, swatch, swatch),
                        new RectangleF (x + swatch + 5, top, widths[i] - swatch - 5, row), entries[i].Series, entries[i].Trend));
                    x += widths[i] + 14;
                }

                top += row;
            }

            if (more is not null) {
                var more_width = Measure (more).Width;
                legend.Add (new LegendEntry (more, null, RectangleF.Empty, new RectangleF (side ? left : left + (width - more_width) / 2, top, more_width, row)));
            }

            area = position switch {
                ChartLegendPosition.Left => CutLeft (area, width + 2 * Gap),
                ChartLegendPosition.Right => new RectangleF (area.X, area.Y, Math.Max (0, area.Width - width - 2 * Gap), area.Height),
                ChartLegendPosition.Top => CutTop (area, height + Gap),
                _ => CutBottom (area, height + Gap),
            };

            bottom_title_y = area.Bottom - line_height / 2;
            return area;
        }

        // Black or white, whichever is easier to read on the colour (WCAG relative luminance).
        internal static Color Contrast (Color background)
        {
            static double Linear (byte channel)
            {
                var c = channel / 255.0;
                return c <= 0.04045 ? c / 12.92 : Math.Pow ((c + 0.055) / 1.055, 2.4);
            }

            var luminance = 0.2126 * Linear (background.R) + 0.7152 * Linear (background.G) + 0.0722 * Linear (background.B);
            return luminance > 0.179 ? Color.Black : Color.White;
        }

        private static RectangleF Around (PointF center, SizeF size)
            => new (center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height);

        private static RectangleF CutTop (RectangleF r, float amount) => new (r.X, r.Y + amount, r.Width, Math.Max (0, r.Height - amount));

        private static RectangleF CutBottom (RectangleF r, float amount) => new (r.X, r.Y, r.Width, Math.Max (0, r.Height - amount));

        private static RectangleF CutRight (RectangleF r, float amount) => new (r.X, r.Y, Math.Max (0, r.Width - amount), r.Height);

        private static RectangleF CutLeft (RectangleF r, float amount) => new (r.X + amount, r.Y, Math.Max (0, r.Width - amount), r.Height);
    }
}
