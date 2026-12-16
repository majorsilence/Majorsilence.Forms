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
    internal sealed class ChartLayout
    {
        private const float Margin = 8;
        private const float Gap = 6;
        private const float MarkerRadius = 3.5f;
        private const float MaximumThickness = 56;   // two columns across a wide chart would otherwise be slabs

        private readonly Chart chart;
        private readonly Font font;
        private readonly Func<string, Font, SizeF> measure;
        private readonly float line_height;

        private readonly List<ChartMark> marks = [];
        private readonly List<LineRun> lines = [];
        private readonly List<ChartText> value_labels = [];
        private readonly List<ChartText> category_labels = [];
        private readonly List<ChartText> data_labels = [];
        private readonly List<LegendEntry> legend = [];
        private readonly List<float> value_ticks = [];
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
        public bool IsPie { get; private set; }
        public LinearScale? Scale { get; private set; }
        public float? ZeroLine { get; private set; }
        public string? Message { get; private set; }   // shown in place of a plot
        public ChartText? Title { get; private set; }
        public ChartText? ValueTitle { get; private set; }
        public ChartText? CategoryTitle { get; private set; }

        public IReadOnlyList<ChartMark> Marks => marks;
        public IReadOnlyList<LineRun> Lines => lines;
        public IReadOnlyList<ChartText> ValueLabels => value_labels;
        public IReadOnlyList<ChartText> CategoryLabels => category_labels;
        public IReadOnlyList<ChartText> DataLabels => data_labels;
        public IReadOnlyList<LegendEntry> Legend => legend;
        public IReadOnlyList<float> ValueTicks => value_ticks;         // Y positions, or X for bars
        public IReadOnlyList<float> CategoryLines => category_lines;   // X positions, or Y for bars

        public static ChartLayout Create (Chart chart, SizeF size, Font font, Font titleFont, Func<string, Font, SizeF> measure)
        {
            var layout = new ChartLayout (chart, font, measure);
            layout.Build (size, titleFont);
            return layout;
        }

        public ChartMark? HitTest (PointF location)
        {
            // Markers first: they are drawn over the columns.
            ChartMark? nearest = null;
            var distance = float.MaxValue;

            foreach (var mark in marks) {
                if (mark is MarkerMark marker && marker.Contains (location, 4) && MarkerMark.Distance (location, marker.Center) is var d && d < distance) {
                    nearest = marker;
                    distance = d;
                }
            }

            return nearest
                ?? marks.FirstOrDefault (m => m is not MarkerMark && m.Contains (location, 0))
                ?? marks.FirstOrDefault (m => m is BarMark && m.Contains (location, 3));
        }

        private SizeF Measure (string text) => measure (text, font);

        private void Build (SizeF size, Font titleFont)
        {
            var area = new RectangleF (Margin, Margin, Math.Max (0, size.Width - 2 * Margin), Math.Max (0, size.Height - 2 * Margin));

            if (chart.Title.Length > 0) {
                var title = measure (chart.Title, titleFont);
                title.Width = Math.Min (title.Width, area.Width);
                Title = new ChartText (chart.Title, new PointF (area.X + area.Width / 2, area.Y + title.Height / 2), TextAnchor.Center, title);
                area = CutTop (area, title.Height + Gap);
            }

            var shown = chart.Series.Where (s => s.Visible).ToList ();

            Message = Conflict (shown);

            if (Message is null && !shown.Any (s => s.Points.Any (p => p.UsableValue is not null)))
                Message = chart.EmptyText;

            if (Message is not null) {
                PlotArea = area;
                return;
            }

            IsPie = shown[0].IsPie;

            if (IsPie)
                BuildPie (shown[0], area);
            else
                BuildCartesian (shown, area);
        }

        // Combinations that have no meaning are explained in the chart. Drawing only part of the data would look right and be wrong.
        private static string? Conflict (List<ChartSeries> shown)
        {
            if (shown.Count > 1 && shown.Any (s => s.IsPie))
                return "A pie or doughnut series must be the only visible series.";

            if (shown.Any (s => s.ChartType == ChartSeriesType.Bar) && shown.Any (s => s.ChartType != ChartSeriesType.Bar))
                return "Bar series cannot be combined with other types. Use Column instead.";

            return null;
        }

        private Color SeriesColor (ChartSeries series)
            => series.Color.IsEmpty ? chart.PaletteColor (chart.Series.IndexOf (series)) : series.Color;

        // ── Columns, bars and lines ────────────────────────────────────────────────────────────────

        private void BuildCartesian (List<ChartSeries> shown, RectangleF area)
        {
            Horizontal = shown[0].ChartType == ChartSeriesType.Bar;
            area = BuildLegend (area, shown.Where (s => s.Name.Length > 0).Select (s => (s.Name, SeriesColor (s))).ToList ());

            var (categories, slots) = AssignSlots (shown);
            var bars = shown.Where (s => s.IsBar).ToList ();
            var stacking = bars.Count > 0 ? chart.Stacking : ChartStacking.None;
            var totals = CategoryTotals (bars, slots, categories.Count);
            var (low, high) = DataRange (shown, bars, slots, totals, stacking);

            BuildAxes (area, categories, low, high, stacking == ChartStacking.Percent);

            if (PlotArea.Width < 1 || PlotArea.Height < 1)
                return;

            BuildBars (bars, slots, totals, categories.Count, stacking);

            foreach (var series in shown.Where (s => !s.IsBar))
                BuildLine (series, slots[series], categories.Count);

            var placed = new List<RectangleF> ();

            foreach (var mark in marks) {
                if (mark.Series.ShowLabels)
                    BuildDataLabel (mark, stacking != ChartStacking.None, placed);
            }
        }

        // Lines up the series by category. A category repeated within one series gets a place of its own, so no point hides another.
        private static (List<string> Categories, Dictionary<ChartSeries, int[]> Slots) AssignSlots (List<ChartSeries> shown)
        {
            var categories = new List<string> ();
            var index = new Dictionary<(string, int), int> ();
            var slots = new Dictionary<ChartSeries, int[]> ();

            foreach (var series in shown) {
                var seen = new Dictionary<string, int> ();
                var assigned = new int[series.Points.Count];

                for (var i = 0; i < assigned.Length; i++) {
                    var category = series.Points[i].Category;
                    var occurrence = seen.TryGetValue (category, out var count) ? count : 0;
                    seen[category] = occurrence + 1;

                    if (!index.TryGetValue ((category, occurrence), out var slot)) {
                        index[(category, occurrence)] = slot = categories.Count;
                        categories.Add (category);
                    }

                    assigned[i] = slot;
                }

                slots[series] = assigned;
            }

            return (categories, slots);
        }

        // The size of each category ignoring sign, so that +3 and -1 are three quarters and one quarter.
        private static double[] CategoryTotals (List<ChartSeries> bars, Dictionary<ChartSeries, int[]> slots, int count)
        {
            var totals = new double[count];

            foreach (var series in bars) {
                for (var i = 0; i < series.Points.Count; i++)
                    totals[slots[series][i]] += Math.Abs (series.Points[i].UsableValue ?? 0);
            }

            return totals;
        }

        private static double Share (double value, double total) => total > 0 ? value / total : 0;

        private (double Low, double High) DataRange (List<ChartSeries> shown, List<ChartSeries> bars, Dictionary<ChartSeries, int[]> slots, double[] totals, ChartStacking stacking)
        {
            var low = double.MaxValue;
            var high = double.MinValue;

            void Include (double value)
            {
                low = Math.Min (low, value);
                high = Math.Max (high, value);
            }

            if (bars.Count > 0 || chart.ValueAxis.IncludeZero)
                Include (0);

            var positive = new double[totals.Length];
            var negative = new double[totals.Length];

            foreach (var series in shown) {
                for (var i = 0; i < series.Points.Count; i++) {
                    if (series.Points[i].UsableValue is not { } value)
                        continue;

                    if (!series.IsBar || stacking == ChartStacking.None) {
                        Include (value);
                        continue;
                    }

                    var slot = slots[series][i];
                    var stack = value < 0 ? negative : positive;
                    stack[slot] += stacking == ChartStacking.Percent ? Share (value, totals[slot]) : value;
                    Include (stack[slot]);
                }
            }

            return (low, high);
        }

        private void BuildAxes (RectangleF area, List<string> categories, double low, double high, bool percent)
        {
            var values = chart.ValueAxis;
            var names = chart.CategoryAxis;
            var value_title = values.Visible && values.Title.Length > 0;
            var category_title = names.Visible && names.Title.Length > 0;
            var left_title = Horizontal ? category_title : value_title;
            var bottom_title = Horizontal ? value_title : category_title;
            var title_size = line_height + Gap;
            var left_edge = area.X;

            if (left_title)
                area = CutLeft (area, title_size);

            if (bottom_title)
                area = CutBottom (area, title_size);

            // Room for half of the label at the end of an axis.
            area = CutTop (area, Horizontal ? 0 : line_height / 2);

            var length = Horizontal ? area.Width : area.Height;
            var spacing = Horizontal ? Math.Max (60, Measure ("-000,000").Width * 1.4f) : line_height * 2.4f;
            Scale = LinearScale.Create (low, high, Math.Clamp ((int) (length / spacing), 1, 10), values.Minimum, values.Maximum);

            var tick_texts = Scale.Ticks.Select (t => Scale.Format (t, values.LabelFormat, percent)).ToList ();
            var tick_sizes = tick_texts.Select (Measure).ToList ();
            var widest_tick = tick_sizes.Count == 0 ? 0 : tick_sizes.Max (s => s.Width);
            var name_sizes = categories.Select (Measure).ToList ();
            var widest_name = name_sizes.Max (s => s.Width);
            var angle = 0f;

            if (Horizontal) {
                widest_name = Math.Min (widest_name, area.Width * 0.4f);

                if (names.Visible)
                    area = CutLeft (area, widest_name + Gap);

                area = values.Visible ? CutBottom (area, line_height + Gap) : area;
                area.Width = Math.Max (0, area.Width - (values.Visible ? widest_tick / 2 : 0));
            } else {
                if (values.Visible)
                    area = CutLeft (area, widest_tick + Gap);

                if (names.Visible) {
                    var fits = widest_name + Gap <= area.Width / categories.Count;
                    angle = names.LabelAngle ?? (fits ? 0 : 45);
                    var (sin, cos) = MathF.SinCos (angle * MathF.PI / 180);

                    // Long names are shortened, not given the whole chart.
                    var limit = area.Height * 0.4f;

                    if (angle > 0 && widest_name * sin + line_height * cos > limit)
                        widest_name = Math.Max (line_height, (limit - line_height * cos) / sin);

                    area = CutBottom (area, widest_name * sin + line_height * cos + Gap);

                    // A sloping label ends at its tick, so the first one reaches out to the left.
                    if (angle > 0) {
                        var overhang = widest_name * cos - area.Width / categories.Count / 2 - (area.X - left_edge - (left_title ? title_size : 0));

                        if (overhang > 0)
                            area = CutLeft (area, Math.Min (overhang, area.Width * 0.3f));
                    }
                }
            }

            PlotArea = area;

            if (area.Width < 1 || area.Height < 1)
                return;

            for (var i = 0; i < Scale.Ticks.Count; i++) {
                var position = ValuePosition (Scale.Ticks[i]);
                value_ticks.Add (position);

                if (!values.Visible)
                    continue;

                value_labels.Add (Horizontal
                    ? new ChartText (tick_texts[i], new PointF (position, area.Bottom + Gap), TextAnchor.TopCenter, tick_sizes[i])
                    : new ChartText (tick_texts[i], new PointF (area.X - Gap, position), TextAnchor.MiddleRight, tick_sizes[i]));
            }

            ZeroLine = Scale.Minimum <= 0 && Scale.Maximum >= 0 ? ValuePosition (0) : null;

            BuildCategoryLabels (categories, name_sizes, widest_name, angle);

            if (left_title)
                SetTitle (Horizontal, new ChartText (Horizontal ? names.Title : values.Title, new PointF (left_edge + line_height / 2, area.Y + area.Height / 2), TextAnchor.Center, new SizeF (area.Height, line_height), Angle: -90));

            if (bottom_title)
                SetTitle (!Horizontal, new ChartText (Horizontal ? values.Title : names.Title, new PointF (area.X + area.Width / 2, bottom_title_y), TextAnchor.Center, new SizeF (area.Width, line_height)));
        }

        private float bottom_title_y;

        private void SetTitle (bool category, ChartText text)
        {
            if (category)
                CategoryTitle = text;
            else
                ValueTitle = text;
        }

        private void BuildCategoryLabels (List<string> categories, List<SizeF> sizes, float widest, float angle)
        {
            var band = (Horizontal ? PlotArea.Height : PlotArea.Width) / categories.Count;

            // Labels that still would not fit are thinned out evenly.
            var needed = Horizontal ? line_height : angle == 0 ? widest + Gap : line_height / MathF.Sin (angle * MathF.PI / 180);
            var every = Math.Max (1, (int) Math.Ceiling (needed / band - 0.001f));

            for (var i = 0; i < categories.Count; i++) {
                if (i > 0)
                    category_lines.Add ((Horizontal ? PlotArea.Y : PlotArea.X) + i * band);

                if (!chart.CategoryAxis.Visible || i % every != 0 || categories[i].Length == 0)
                    continue;

                var center = CategoryPosition (i, categories.Count);
                var size = new SizeF (Math.Min (sizes[i].Width, widest), line_height);

                category_labels.Add (Horizontal
                    ? new ChartText (categories[i], new PointF (PlotArea.X - Gap, center), TextAnchor.MiddleRight, size)
                    : angle == 0
                        ? new ChartText (categories[i], new PointF (center, PlotArea.Bottom + Gap), TextAnchor.TopCenter, size)
                        : new ChartText (categories[i], new PointF (center, PlotArea.Bottom + Gap + line_height * MathF.Cos (angle * MathF.PI / 180) / 2), TextAnchor.MiddleRight, size, Angle: -angle));
            }
        }

        private float CategoryPosition (int slot, int count)
            => Horizontal
                ? PlotArea.Y + (slot + 0.5f) * PlotArea.Height / count
                : PlotArea.X + (slot + 0.5f) * PlotArea.Width / count;

        private float ValuePosition (double value)
        {
            // Held to a little outside the plot: a value far beyond a fixed limit would otherwise be a coordinate too large to draw.
            var fraction = (float) Math.Clamp (Scale!.Fraction (value), -10, 10);

            return Horizontal ? PlotArea.X + fraction * PlotArea.Width : PlotArea.Bottom - fraction * PlotArea.Height;
        }

        private void BuildBars (List<ChartSeries> bars, Dictionary<ChartSeries, int[]> slots, double[] totals, int count, ChartStacking stacking)
        {
            if (bars.Count == 0)
                return;

            var band = (Horizontal ? PlotArea.Height : PlotArea.Width) / count;
            var group = band * 0.72f;
            var thickness = Math.Min (MaximumThickness, stacking == ChartStacking.None ? group / bars.Count : group);
            var positive = new double[count];
            var negative = new double[count];

            group = stacking == ChartStacking.None ? thickness * bars.Count : thickness;

            for (var s = 0; s < bars.Count; s++) {
                var series = bars[s];
                var color = SeriesColor (series);

                for (var i = 0; i < series.Points.Count; i++) {
                    var point = series.Points[i];

                    if (point.UsableValue is not { } value)
                        continue;

                    var slot = slots[series][i];
                    var share = Share (value, totals[slot]);
                    double from = 0, to = value;

                    if (stacking != ChartStacking.None) {
                        var stack = value < 0 ? negative : positive;
                        from = stack[slot];
                        to = stack[slot] = from + (stacking == ChartStacking.Percent ? share : value);
                    }

                    var start = CategoryPosition (slot, count) - group / 2 + (stacking == ChartStacking.None ? s * thickness : 0);
                    var a = ValuePosition (from);
                    var b = ValuePosition (to);
                    var bounds = Horizontal
                        ? new RectangleF (Math.Min (a, b), start, Math.Abs (b - a), thickness)
                        : new RectangleF (start, Math.Min (a, b), thickness, Math.Abs (b - a));

                    marks.Add (new BarMark (series, point, value, Math.Abs (share), point.Color.IsEmpty ? color : point.Color, bounds, from != 0));
                }
            }
        }

        private void BuildLine (ChartSeries series, int[] slots, int count)
        {
            var color = SeriesColor (series);
            var run = new List<(PointF Location, int Index)> ();

            void Finish ()
            {
                foreach (var (location, index) in run) {
                    var point = series.Points[index];
                    marks.Add (new MarkerMark (series, point, point.UsableValue!.Value, point.Color.IsEmpty ? color : point.Color, location,
                        Math.Max (MarkerRadius, series.LineWidth), series.ShowMarkers || run.Count == 1));
                }

                if (run.Count > 1) {
                    var points = run.Select (r => r.Location).ToArray ();

                    lines.Add (series.ChartType switch {
                        ChartSeriesType.Spline => new LineRun (series, color, points, MonotoneCurve.ToBeziers (points)),
                        ChartSeriesType.StepLine => new LineRun (series, color, Steps (points), null),
                        _ => new LineRun (series, color, points, null),
                    });
                }

                run.Clear ();
            }

            // In axis order, which differs from the order of the points when another series introduced the categories.
            foreach (var i in Enumerable.Range (0, slots.Length).OrderBy (i => slots[i])) {
                if (series.Points[i].UsableValue is { } value)
                    run.Add ((new PointF (CategoryPosition (slots[i], count), ValuePosition (value)), i));
                else
                    Finish ();
            }

            Finish ();
        }

        private static PointF[] Steps (PointF[] points)
        {
            var result = new PointF[points.Length * 2 - 1];
            result[0] = points[0];

            for (var i = 1; i < points.Length; i++) {
                result[2 * i - 1] = new PointF (points[i].X, points[i - 1].Y);
                result[2 * i] = points[i];
            }

            return result;
        }

        private void BuildDataLabel (ChartMark mark, bool stacked, List<RectangleF> placed)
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

                if (stacked) {
                    if (length < need || (!Horizontal && bar.Bounds.Width < size.Width))
                        return;

                    center = bar.Anchor;
                    color = inside;
                } else {
                    // Past the end of the bar, or just inside it when that is off the plot.
                    var direction = (mark.Value < 0) ^ !Horizontal ? -1 : 1;
                    var end = Horizontal
                        ? direction > 0 ? bar.Bounds.Right : bar.Bounds.Left
                        : direction > 0 ? bar.Bounds.Bottom : bar.Bounds.Top;
                    var offset = direction * (need / 2 + 2);
                    center = At (end + offset);

                    if (!PlotArea.Contains (Around (center, size))) {
                        center = At (end - offset);

                        if (length < need)
                            return;

                        color = inside;
                    }

                    PointF At (float along) => Horizontal ? new PointF (along, bar.Anchor.Y) : new PointF (bar.Anchor.X, along);
                }
            } else {
                var marker = (MarkerMark) mark;
                center = new PointF (marker.Center.X, marker.Center.Y - marker.Radius - size.Height / 2 - 1);

                if (center.Y - size.Height / 2 < PlotArea.Top)
                    center.Y = marker.Center.Y + marker.Radius + size.Height / 2 + 1;
            }

            Place (text, center, size, color, placed);
        }

        private void Place (string text, PointF center, SizeF size, Color? color, List<RectangleF> placed)
        {
            var bounds = Around (center, size);

            if (placed.Any (p => p.IntersectsWith (bounds)))
                return;

            placed.Add (bounds);
            data_labels.Add (new ChartText (text, center, TextAnchor.Center, size, color));
        }

        private static string LabelText (ChartMark mark) => mark.Series.LabelContent switch {
            ChartLabelContent.Category => mark.Point.Category,
            ChartLabelContent.Percent when mark.Share is { } share => share.ToString (mark.Series.LabelFormat ?? "P0", CultureInfo.CurrentCulture),
            _ => FormatValue (mark),
        };

        // A label set to Percent on a line falls back to the value, so the percentage format must not be applied to it.
        internal static string FormatValue (ChartMark mark)
            => mark.Value.ToString (mark.Series.LabelContent == ChartLabelContent.Value && mark.Series.LabelFormat is { } format ? format : "#,0.##", CultureInfo.CurrentCulture);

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

            area = BuildLegend (area, slices.Where (s => s.Point.Category.Length > 0).Select (s => (s.Point.Category, s.Color)).ToList ());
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
            var inner = series.ChartType == ChartSeriesType.Doughnut ? radius * series.InnerRadius : 0;
            var before = 0.0;

            foreach (var (point, value, color) in slices) {
                var share = value / largest / total;

                // Each start comes from the running total, so rounding does not add up to a gap at the end.
                var start = (float) (series.StartAngle % 360 - 90 + before * 360);
                before += share;
                marks.Add (new SliceMark (series, point, value, share, color, center, radius, inner, start, (float) (share * 360)));
            }

            if (!series.ShowLabels)
                return;

            var placed = new List<RectangleF> ();

            foreach (var slice in marks.Cast<SliceMark> ()) {
                var text = LabelText (slice);

                if (text.Length == 0)
                    continue;

                var size = Measure (text);

                if (Fits (slice, size))
                    Place (text, slice.Anchor, size, Contrast (slice.Color), placed);
                else {
                    var edge = slice.At (radius + 3);
                    var direction = slice.At (radius + 4);
                    Place (text, new PointF (edge.X + (direction.X - edge.X) * size.Width / 2, edge.Y + (direction.Y - edge.Y) * size.Height / 2), size, null, placed);
                }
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
        private RectangleF BuildLegend (RectangleF area, List<(string Text, Color Color)> entries)
        {
            if (!chart.Legend.Visible || entries.Count == 0) {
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
                        new RectangleF (x + swatch + 5, top, widths[i] - swatch - 5, row)));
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

        private static RectangleF CutLeft (RectangleF r, float amount) => new (r.X + amount, r.Y, Math.Max (0, r.Width - amount), r.Height);
    }
}
