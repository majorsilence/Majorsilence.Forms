using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Majorsilence.Forms.Charting.Layout
{
    // Everything with axes: where each point goes along and across the plot, and the shapes made from that.
    internal sealed partial class ChartLayout
    {
        private const float MaximumBubble = 0.11f;   // radius of the largest, as a part of the plot's shorter side
        private const double SmallestView = 1e-4;    // how much of a value, number or date axis can fill the plot

        // One of the two value axes, and the range of the series on it.
        private sealed class ValueSide
        {
            public ValueSide (ChartValueAxis axis) => Axis = axis;

            public ChartValueAxis Axis { get; }
            public AxisScale? Scale { get; set; }
            public bool Percent { get; set; }
            public double Low { get; private set; } = double.MaxValue;
            public double High { get; private set; } = double.MinValue;
            public List<string> Texts { get; set; } = [];
            public List<SizeF> Sizes { get; set; } = [];

            public bool Used => Low <= High;
            public bool Shown => Used && Axis.Visible;
            public bool Titled => Shown && Axis.Title.Length > 0;
            public float Widest => Sizes.Count == 0 ? 0 : Sizes.Max (s => s.Width);

            public void Include (double value)
            {
                Low = Math.Min (Low, value);
                High = Math.Max (High, value);
            }

            // A logarithmic axis has no place for zero or less.
            public double? Usable (ChartPoint point) => point.UsableValue is { } value && (value > 0 || !Axis.Logarithmic) ? value : null;
        }

        // Series that are stacked on each other: the bars of one value axis, or its areas.
        private sealed class Stack
        {
            public Stack (int slots)
            {
                Totals = new double[slots];
                Positive = new double[slots];
                Negative = new double[slots];
                Present = new bool[slots];
            }

            public double[] Totals { get; }   // ignoring sign, so that +3 and -1 are three quarters and one quarter
            public double[] Positive { get; }
            public double[] Negative { get; }
            public bool[] Present { get; }

            // The curved pieces of the top edge so far, by the places they join: start, two control points, end.
            public Dictionary<(int From, int To), PointF[]> Curves { get; } = [];

            // Puts a value on the stack and returns where it starts and ends. Areas run on from each other whatever the sign.
            public (double From, double To) Push (int slot, double value, bool split)
            {
                var side = split && value < 0 ? Negative : Positive;
                var from = side[slot];
                return (from, side[slot] = from + value);
            }

            public void Reset ()
            {
                Array.Clear (Positive);
                Array.Clear (Negative);
            }
        }

        private ValueSide primary = null!;
        private ValueSide secondary = null!;
        private readonly Dictionary<ChartSeries, int[]> slots = [];   // the place of each point along the axis, or -1
        private readonly Dictionary<(bool Area, bool Secondary), Stack> stacks = [];
        private List<string> categories = [];
        private double[]? x_values;       // the X of each slot; null for categories
        private AxisScale? x_scale;
        private bool x_dates;
        private float first_category;     // the part of a category axis that is shown: all of it, unless zoomed
        private float shown_categories;
        private float bottom_title_y;

        private int SlotCount => x_values?.Length ?? categories.Count;

        private ValueSide SideOf (ChartSeries series) => series.UseSecondaryAxis ? secondary : primary;

        private bool IsStacked (ChartSeries series) => chart.Stacking != ChartStacking.None && (series.IsBar || series.IsArea);

        private Stack StackOf (ChartSeries series) => stacks[(series.IsArea, series.UseSecondaryAxis)];

        private void BuildCartesian (List<ChartSeries> shown, RectangleF area)
        {
            Horizontal = shown[0].ChartType == ChartSeriesType.Bar;
            primary = new ValueSide (chart.ValueAxis);
            secondary = new ValueSide (chart.SecondaryValueAxis);

            PlacePoints (shown);
            MeasureRanges (shown);

            Message = Unusable (shown);

            if (Message is not null) {
                PlotArea = BuildToggles (area);
                return;
            }

            area = BuildLegend (area, LegendSeries (Toggles.Count > 0 ? Toggles : shown));
            BuildAxes (area, shown);

            if (PlotArea.Width < 1 || PlotArea.Height < 1)
                return;

            BuildBars (shown.Where (s => s.IsBar).ToList ());

            foreach (var series in shown.Where (s => !s.IsBar))
                BuildLine (series, shown);

            bubbles.AddRange (marks.OfType<MarkerMark> ().Where (m => m.Series.ChartType == ChartSeriesType.Bubble).OrderByDescending (m => m.Radius));

            var placed = new List<RectangleF> ();

            foreach (var mark in marks) {
                if (mark.Series.ShowLabels)
                    BuildDataLabel (mark, placed);
            }
        }

        // Data an axis cannot show. As with Conflict, saying so is better than an empty or partial chart.
        private string? Unusable (List<ChartSeries> shown)
        {
            if (slots.Values.All (s => s.All (slot => slot < 0)))
                return x_dates ? "A date axis needs points with a date." : "A number axis needs points with an X value.";

            foreach (var side in new[] { primary, secondary }) {
                if (side.Axis.Logarithmic && side.Percent)
                    return "A logarithmic axis cannot show percentages.";
            }

            if (!primary.Used && !secondary.Used) {
                return shown.Any (s => SideOf (s).Axis.Logarithmic)
                    ? "A logarithmic axis needs values greater than zero."
                    : chart.EmptyText;
            }

            return null;
        }

        // ── Along the axis ─────────────────────────────────────────────────────────────────────────

        private void PlacePoints (List<ChartSeries> shown)
        {
            var kind = chart.CategoryAxis.Kind;

            if (kind == ChartAxisKind.Auto) {
                var points = shown.SelectMany (s => s.Points).Where (p => p.UsableX is not null);
                kind = !shown.All (s => s.IsScatter) || !points.Any () ? ChartAxisKind.Category
                    : points.All (p => p.XIsDate) ? ChartAxisKind.DateTime : ChartAxisKind.Number;
            }

            if (kind == ChartAxisKind.Category) {
                AssignCategories (shown);
                return;
            }

            x_dates = kind == ChartAxisKind.DateTime;
            x_values = shown.SelectMany (s => s.Points).Select (XOf).OfType<double> ().Distinct ().Order ().ToArray ();

            foreach (var series in shown)
                slots[series] = series.Points.Select (p => XOf (p) is { } x ? Array.BinarySearch (x_values, x) : -1).ToArray ();
        }

        private double? XOf (ChartPoint point)
            => point.UsableX is { } x && (!x_dates || (x >= DateScale.Earliest && x <= DateScale.Latest)) ? x : null;

        // Lines up the series by category. A category repeated within one series gets a place of its own, so no point hides another.
        private void AssignCategories (List<ChartSeries> shown)
        {
            var index = new Dictionary<(string, int), int> ();

            foreach (var series in shown) {
                var seen = new Dictionary<string, int> ();
                var assigned = new int[series.Points.Count];

                for (var i = 0; i < assigned.Length; i++) {
                    var category = series.Points[i].NameOf (chart.CategoryAxis.LabelFormat);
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
        }

        // The points of a series that can be drawn, with their place and value.
        private IEnumerable<(int Index, int Slot, double Value)> UsablePoints (ChartSeries series)
        {
            var side = SideOf (series);

            for (var i = 0; i < series.Points.Count; i++) {
                if (slots[series][i] >= 0 && side.Usable (series.Points[i]) is { } value
                    && (series.ChartType != ChartSeriesType.Bubble || series.Points[i].UsableSize is not null))
                    yield return (i, slots[series][i], value);
            }
        }

        // ── The range of each value axis ───────────────────────────────────────────────────────────

        private static double Share (double value, double total) => total > 0 ? value / total : 0;

        private double Stacked (ChartSeries series, int slot, double value)
            => chart.Stacking == ChartStacking.Percent ? Share (value, StackOf (series).Totals[slot]) : value;

        private void MeasureRanges (List<ChartSeries> shown)
        {
            foreach (var series in shown.Where (s => s.IsBar || s.IsArea)) {
                var key = (series.IsArea, series.UseSecondaryAxis);

                if (!stacks.TryGetValue (key, out var stack))
                    stacks[key] = stack = new Stack (SlotCount);

                foreach (var (_, slot, value) in UsablePoints (series)) {
                    stack.Totals[slot] += Math.Abs (value);
                    stack.Present[slot] = true;
                }
            }

            foreach (var series in shown) {
                var side = SideOf (series);
                var stacked = IsStacked (series);
                side.Percent |= stacked && chart.Stacking == ChartStacking.Percent;

                foreach (var (_, slot, value) in UsablePoints (series)) {
                    side.Include (stacked ? StackOf (series).Push (slot, Stacked (series, slot, value), series.IsBar).To : value);

                    if (!side.Axis.Logarithmic && (series.IsBar || series.IsArea || side.Axis.IncludeZero))
                        side.Include (0);
                }
            }

            foreach (var stack in stacks.Values)
                stack.Reset ();
        }

        // ── Axes ───────────────────────────────────────────────────────────────────────────────────

        private void CreateScale (ValueSide side, float length)
        {
            if (!side.Used)
                return;

            var spacing = Horizontal ? Math.Max (60, Measure ("-000,000").Width * 1.4f) : line_height * 2.4f;
            var target = Math.Clamp ((int) (length / spacing), 1, 10);

            AxisScale Create (double? minimum, double? maximum) => side.Axis.Logarithmic
                ? LogScale.Create (side.Low, side.High, target, minimum, maximum)
                : LinearScale.Create (side.Low, side.High, target, minimum, maximum);

            side.Scale = AddWindow (side.Axis, SmallestView, Create (side.Axis.Minimum, side.Axis.Maximum), (from, to) => Create (from, to));
            side.Texts = side.Scale.Ticks.Select (t => side.Scale.Format (t, side.Axis.LabelFormat, side.Percent)).ToList ();
            side.Sizes = side.Texts.Select (Measure).ToList ();
        }

        // Returns the scale for what is shown: all of the axis, or the part that is zoomed in on.
        private AxisScale AddWindow (ChartAxis axis, double smallest, AxisScale full, Func<double, double, AxisScale> create)
        {
            var scale = AxisWindow.Fit (full, smallest, axis.View) is { } view ? create (view.From, view.To) : full;
            windows.Add (new AxisWindow (axis, full, scale, smallest));
            return scale;
        }

        private void CreateCategoryScale ()
        {
            var scale = AddWindow (chart.CategoryAxis, 1.0 / categories.Count, new CategoryScale (0, categories.Count), (from, to) => new CategoryScale (from, to));
            first_category = (float) scale.Minimum;
            shown_categories = (float) (scale.Maximum - scale.Minimum);
        }

        // The X axis of numbers or dates, with as many ticks as there is room to label.
        private void CreateXScale (List<ChartSeries> shown, RectangleF area)
        {
            var length = Horizontal ? area.Height : area.Width;
            var axis = chart.CategoryAxis;
            var low = x_values![0];
            var high = x_values[^1];

            // Columns and bubbles are wider than their point, so the ends need room for half of one.
            var pad = shown.Any (s => s.IsBar) ? SmallestGap (shown) / 2 : 0;

            if (length > 0 && shown.Any (s => s.ChartType == ChartSeriesType.Bubble)) {
                // The padding is itself part of the range that the radius is measured against.
                var radius = MaximumBubble * Math.Min (area.Width, area.Height) / length;
                pad = Math.Max (pad, (high - low) * radius / (1 - 2 * radius));
            }

            var full = WithRoom (target => x_dates
                ? DateScale.Create (low - pad, high + pad, target, axis.Minimum, axis.Maximum)
                // Padding is not rounded out to a whole step as well: distances from 4 would start at -10.
                : pad > 0
                    ? LinearScale.Create (low, high, target, axis.Minimum ?? low - pad, axis.Maximum ?? high + pad)
                    : LinearScale.Create (low, high, target, axis.Minimum, axis.Maximum));

            // Dates have no ticks closer than a second.
            var smallest = x_dates ? Math.Max (SmallestView, 10 / 86400.0 / (full.Maximum - full.Minimum)) : SmallestView;

            x_scale = AddWindow (axis, smallest, full, (from, to) => WithRoom (target => x_dates
                ? DateScale.Create (low, high, target, from, to)
                : LinearScale.Create (low, high, target, from, to)));

            // How wide the labels are depends on the interval ("8 Jun" or "Jun 2026"), so it is tried, starting with the most.
            AxisScale WithRoom (Func<int, AxisScale> create)
            {
                for (var target = 12; ; target--) {
                    var scale = create (target);
                    var ticks = scale.Ticks;
                    var room = Horizontal ? line_height * 2.4f : ticks.Max (t => (float?) Measure (scale.Format (t, axis.LabelFormat, percent: false)).Width) + 3 * Gap;
                    var closest = double.MaxValue;

                    for (var i = 1; i < ticks.Count; i++)
                        closest = Math.Min (closest, (scale.Fraction (ticks[i]) - scale.Fraction (ticks[i - 1])) * length);

                    if (room is null || closest >= room || target == 1)
                        return scale;
                }
            }
        }

        // The distance between the two closest columns on a number or date axis.
        private double SmallestGap (List<ChartSeries> shown)
        {
            var used = shown.Where (s => s.IsBar).SelectMany (s => slots[s]).Where (s => s >= 0).Distinct ().Order ().ToArray ();
            var gap = double.MaxValue;

            for (var i = 1; i < used.Length; i++)
                gap = Math.Min (gap, x_values![used[i]] - x_values[used[i - 1]]);

            return gap < double.MaxValue ? gap : 1;
        }

        private void BuildAxes (RectangleF area, List<ChartSeries> shown)
        {
            var names = chart.CategoryAxis;
            var outer = area;
            var name_title = names.Visible && names.Title.Length > 0;
            var left_title = Horizontal ? name_title : primary.Titled;
            var bottom_title = Horizontal ? primary.Titled : name_title;
            var title_size = line_height + Gap;

            if (left_title)
                area = CutLeft (area, title_size);

            if (bottom_title)
                area = CutBottom (area, title_size);

            // The second axis is opposite the first: on the right, or above bars.
            if (secondary.Titled)
                area = Horizontal ? CutTop (area, title_size) : CutRight (area, title_size);

            // Room for half of the label at the end of an axis.
            area = CutTop (area, Horizontal ? 0 : line_height / 2);

            foreach (var side in new[] { primary, secondary })
                CreateScale (side, Horizontal ? area.Width : area.Height);

            if (x_values is null)
                CreateCategoryScale ();

            var angle = 0f;
            var widest = 0f;
            List<string> texts = categories;
            List<SizeF> sizes = [];

            void MeasureNames ()
            {
                if (x_scale is not null)
                    texts = x_scale.Ticks.Select (t => x_scale.Format (t, names.LabelFormat, percent: false)).ToList ();

                sizes = texts.Select (Measure).ToList ();
                widest = sizes.Count == 0 ? 0 : sizes.Max (s => s.Width);
            }

            if (Horizontal) {
                if (x_values is not null)
                    CreateXScale (shown, area);

                MeasureNames ();
                widest = Math.Min (widest, area.Width * 0.4f);

                if (names.Visible)
                    area = CutLeft (area, widest + Gap);

                if (primary.Shown)
                    area = CutBottom (area, line_height + Gap);

                if (secondary.Shown)
                    area = CutTop (area, line_height + Gap);

                area = CutRight (area, Math.Max (primary.Shown ? primary.Widest : 0, secondary.Shown ? secondary.Widest : 0) / 2);
            } else {
                if (primary.Shown)
                    area = CutLeft (area, primary.Widest + Gap);

                if (secondary.Shown)
                    area = CutRight (area, secondary.Widest + Gap);

                if (x_values is not null)
                    CreateXScale (shown, area);

                MeasureNames ();

                if (names.Visible) {
                    var fits = x_scale is not null || widest + Gap <= area.Width / shown_categories;
                    angle = names.LabelAngle ?? (fits ? 0 : 45);
                    var (sin, cos) = MathF.SinCos (angle * MathF.PI / 180);

                    // Long names are shortened, not given the whole chart.
                    var limit = area.Height * 0.4f;

                    if (angle > 0 && widest * sin + line_height * cos > limit)
                        widest = Math.Max (line_height, (limit - line_height * cos) / sin);

                    area = CutBottom (area, widest * sin + line_height * cos + Gap);

                    // A sloping label ends at its tick, so the first one reaches out to the left. A level one is centred
                    // on its tick, which on a number or date axis can be at either end of the plot.
                    var half_band = x_scale is null ? area.Width / shown_categories / 2 : 0;
                    var reach = angle > 0 ? widest * cos : x_scale is null ? 0 : widest / 2;
                    var left = reach - half_band - (area.X - outer.X - (left_title ? title_size : 0));
                    var right = angle > 0 ? 0 : reach - (outer.Right - area.Right - (secondary.Titled ? title_size : 0));

                    if (left > 0)
                        area = CutLeft (area, Math.Min (left, area.Width * 0.3f));

                    if (right > 0)
                        area = CutRight (area, Math.Min (right, area.Width * 0.3f));
                }
            }

            PlotArea = area;

            if (area.Width < 1 || area.Height < 1)
                return;

            AddValueLabels (primary, value_ticks, far: false);
            AddValueLabels (secondary, secondary_ticks, far: true);

            var zero = primary.Scale is not null ? primary : secondary;
            ZeroLine = zero.Scale is { Minimum: <= 0, Maximum: >= 0 } ? ValuePosition (zero, 0) : null;

            BuildNameLabels (texts, sizes, widest, angle);

            var middle = new PointF (area.X + area.Width / 2, area.Y + area.Height / 2);
            var down = new SizeF (area.Height, line_height);
            var across = new SizeF (area.Width, line_height);

            if (left_title)
                SetTitle (Horizontal, new ChartText (Horizontal ? names.Title : primary.Axis.Title, new PointF (outer.X + line_height / 2, middle.Y), TextAnchor.Center, down, Angle: -90));

            if (bottom_title)
                SetTitle (!Horizontal, new ChartText (Horizontal ? primary.Axis.Title : names.Title, new PointF (middle.X, bottom_title_y), TextAnchor.Center, across));

            if (secondary.Titled) {
                SecondaryTitle = Horizontal
                    ? new ChartText (secondary.Axis.Title, new PointF (middle.X, outer.Y + line_height / 2), TextAnchor.Center, across)
                    : new ChartText (secondary.Axis.Title, new PointF (outer.Right - line_height / 2, middle.Y), TextAnchor.Center, down, Angle: 90);
            }
        }

        private void AddValueLabels (ValueSide side, List<float> ticks, bool far)
        {
            if (side.Scale is null)
                return;

            for (var i = 0; i < side.Scale.Ticks.Count; i++) {
                var position = ValuePosition (side, side.Scale.Ticks[i]);
                ticks.Add (position);

                if (!side.Axis.Visible)
                    continue;

                var (location, anchor) = (Horizontal, far) switch {
                    (true, false) => (new PointF (position, PlotArea.Bottom + Gap), TextAnchor.TopCenter),
                    (true, true) => (new PointF (position, PlotArea.Top - Gap - line_height), TextAnchor.TopCenter),
                    (false, false) => (new PointF (PlotArea.X - Gap, position), TextAnchor.MiddleRight),
                    _ => (new PointF (PlotArea.Right + Gap, position), TextAnchor.MiddleLeft),
                };

                value_labels.Add (new ChartText (side.Texts[i], location, anchor, side.Sizes[i]));
            }
        }

        private void SetTitle (bool category, ChartText text)
        {
            if (category)
                CategoryTitle = text;
            else
                ValueTitle = text;
        }

        private void BuildNameLabels (List<string> texts, List<SizeF> sizes, float widest, float angle)
        {
            var positions = x_scale is null
                ? Enumerable.Range (0, categories.Count).Select (SlotPosition).ToArray ()
                : x_scale.Ticks.Select (XPosition).ToArray ();

            // The space each label has: its category, or the distance to the nearest tick.
            var band = x_scale is null ? AxisLength / shown_categories : AxisLength;

            for (var i = 1; i < positions.Length; i++)
                band = Math.Min (band, positions[i] - positions[i - 1]);

            // Labels that still would not fit are thinned out evenly.
            var needed = Horizontal ? line_height : angle == 0 ? widest + Gap : line_height / MathF.Sin (angle * MathF.PI / 180);
            var every = Math.Max (1, (int) Math.Ceiling (needed / band - 0.001f));

            for (var i = 0; i < positions.Length; i++) {
                // Between categories, but at a number or date.
                if (x_scale is not null)
                    category_lines.Add (positions[i]);
                else if (i > first_category && i < first_category + shown_categories)
                    category_lines.Add (AxisStart + (i - first_category) * band);

                if (!chart.CategoryAxis.Visible || i % every != 0 || texts[i].Length == 0 || positions[i] < AxisStart - 0.5f || positions[i] > AxisStart + AxisLength + 0.5f)
                    continue;

                var size = new SizeF (Math.Min (sizes[i].Width, widest), line_height);

                category_labels.Add (Horizontal
                    ? new ChartText (texts[i], new PointF (PlotArea.X - Gap, positions[i]), TextAnchor.MiddleRight, size)
                    : angle == 0
                        ? new ChartText (texts[i], new PointF (positions[i], PlotArea.Bottom + Gap), TextAnchor.TopCenter, size)
                        : new ChartText (texts[i], new PointF (positions[i], PlotArea.Bottom + Gap + line_height * MathF.Cos (angle * MathF.PI / 180) / 2), TextAnchor.MiddleRight, size, Angle: -angle));
            }
        }

        // ── Positions ──────────────────────────────────────────────────────────────────────────────

        private float AxisStart => Horizontal ? PlotArea.Y : PlotArea.X;

        private float AxisLength => Horizontal ? PlotArea.Height : PlotArea.Width;

        private float SlotPosition (int slot)
            => x_values is null ? AxisStart + (slot + 0.5f - first_category) * AxisLength / shown_categories : XPosition (x_values[slot]);

        // Held to within this many plots of the plot, here and below: a value far beyond a fixed limit would otherwise be a coordinate
        // too large to draw. It is further than zooming can put the rest of the data, whose lines into the plot would bend.
        private const double Furthest = 2 / SmallestView;

        private float XPosition (double x) => AxisStart + (float) Math.Clamp (x_scale!.Fraction (x), -Furthest, Furthest) * AxisLength;

        private float ValuePosition (ValueSide side, double value)
        {
            var fraction = (float) Math.Clamp (side.Scale!.Fraction (value), -Furthest, Furthest);

            return Horizontal ? PlotArea.X + fraction * PlotArea.Width : PlotArea.Bottom - fraction * PlotArea.Height;
        }

        // What a series stands on when nothing is under it: zero, or the edge of the plot nearest to it.
        public float BaseOf (ChartSeries series)
        {
            var side = SideOf (series);
            return ValuePosition (side, side.Scale is LogScale ? 0 : Math.Clamp (0, side.Scale!.Minimum, side.Scale.Maximum));
        }

        // ── Columns and bars ───────────────────────────────────────────────────────────────────────

        private void BuildBars (List<ChartSeries> bars)
        {
            if (bars.Count == 0)
                return;

            var band = x_values is null
                ? AxisLength / shown_categories
                : (float) Math.Min (AxisLength, SmallestGap (bars) / (x_scale!.Maximum - x_scale.Minimum) * AxisLength);

            // Side by side: each series, or when stacked one stack for each value axis.
            var stacked = chart.Stacking != ChartStacking.None;
            var columns = stacked ? bars.Select (s => s.UseSecondaryAxis).Distinct ().Count () : bars.Count;
            var thickness = Math.Max (1, Math.Min (MaximumThickness, band * 0.72f / columns));

            for (var s = 0; s < bars.Count; s++) {
                var series = bars[s];
                var side = SideOf (series);
                var color = SeriesColor (series);
                var stack = StackOf (series);
                var column = !stacked ? s : columns > 1 && series.UseSecondaryAxis ? 1 : 0;

                foreach (var (index, slot, value) in UsablePoints (series)) {
                    var point = series.Points[index];
                    var (from, to) = stacked ? stack.Push (slot, Stacked (series, slot, value), split: true) : (0, value);
                    var start = SlotPosition (slot) + (column - columns / 2f) * thickness;
                    var a = ValuePosition (side, from);
                    var b = ValuePosition (side, to);
                    var bounds = Horizontal
                        ? new RectangleF (Math.Min (a, b), start, Math.Abs (b - a), thickness)
                        : new RectangleF (start, Math.Min (a, b), thickness, Math.Abs (b - a));

                    marks.Add (new BarMark (series, point, value, Math.Abs (Share (value, stack.Totals[slot])), point.Color.IsEmpty ? color : point.Color, bounds, from != 0) { Place = SlotPosition (slot) });
                }
            }
        }

        // ── Lines, areas and markers ───────────────────────────────────────────────────────────────

        private void BuildLine (ChartSeries series, List<ChartSeries> shown)
        {
            var side = SideOf (series);
            var color = SeriesColor (series);
            var stack = IsStacked (series) ? StackOf (series) : null;
            var floor = BaseOf (series);
            var run = new List<(PointF Location, float Floor, int Index, double? Share)> ();
            var largest = series.ChartType == ChartSeriesType.Bubble
                ? shown.Where (s => s.ChartType == ChartSeriesType.Bubble).SelectMany (s => s.Points).Max (p => p.UsableSize ?? 0)
                : 0;

            float Radius (ChartPoint point)
                => largest > 0
                    ? Math.Max (2, MathF.Min (PlotArea.Width, PlotArea.Height) * MaximumBubble * (float) Math.Sqrt (point.UsableSize!.Value / largest))
                    : Math.Max (MarkerRadius, series.IsScatter ? 4 : series.LineWidth);

            void Finish ()
            {
                foreach (var (location, bottom, index, share) in run) {
                    var point = series.Points[index];
                    marks.Add (new MarkerMark (series, point, point.UsableValue!.Value, share, point.Color.IsEmpty ? color : point.Color, location, Radius (point),
                        series.ShowMarkers || series.IsScatter || run.Count == 1) { Place = Horizontal ? location.Y : location.X, Floor = bottom });
                }

                if (run.Count > 1 && !series.IsScatter) {
                    var points = run.Select (r => r.Location).ToArray ();
                    var smooth = series.ChartType is ChartSeriesType.Spline or ChartSeriesType.SplineArea;
                    var beziers = smooth ? Smooth (points) : null;

                    if (series.IsArea) {
                        var below = run.Select (r => new PointF (r.Location.X, r.Floor)).ToArray ();

                        var places = run.Select (r => slots[series][r.Index]).ToArray ();

                        areas.Add (new AreaRun (series, color, points, beziers, below, stack is null ? null : LowerEdge (stack, below, places), stack is not null));

                        if (stack is not null)
                            KeepUpperEdge (stack, beziers, places);
                    }

                    // A stacked area is told apart by its fill; its edge is drawn with it.
                    if (stack is null)
                        lines.Add (new LineRun (series, color, series.ChartType == ChartSeriesType.StepLine ? Steps (points) : points, beziers));
                }

                run.Clear ();
            }

            // In axis order, which differs from the order of the points when another series introduced the categories.
            var usable = UsablePoints (series).ToDictionary (p => p.Index, p => p.Value);
            var previous = -1;

            foreach (var i in Enumerable.Range (0, series.Points.Count).Where (i => slots[series][i] >= 0).OrderBy (i => slots[series][i])) {
                if (!usable.TryGetValue (i, out var value)) {
                    Finish ();
                    continue;
                }

                var slot = slots[series][i];

                if (stack is null) {
                    run.Add ((new PointF (SlotPosition (slot), ValuePosition (side, value)), floor, i, null));
                    continue;
                }

                // An area joined across a place where the ones under it have a value would not lie on them.
                for (var between = previous + 1; previous >= 0 && between < slot; between++) {
                    if (stack.Present[between]) {
                        Finish ();
                        break;
                    }
                }

                var (from, to) = stack.Push (slot, Stacked (series, slot, value), split: false);
                run.Add ((new PointF (SlotPosition (slot), ValuePosition (side, to)), ValuePosition (side, from), i, Math.Abs (Share (value, stack.Totals[slot]))));
                previous = slot;
            }

            Finish ();
        }

        // The lower edge of a stacked area is the upper edge of what is under it, piece by piece. A new curve through the same
        // points would bend differently wherever one of the two has a gap, and leave a sliver between them.
        private static PointF[]? LowerEdge (Stack stack, PointF[] below, int[] places)
        {
            var result = new PointF[3 * below.Length - 2];
            var curved = false;
            result[0] = below[0];

            for (var i = 0; i + 1 < below.Length; i++) {
                var (a, b) = (below[i], below[i + 1]);

                // A piece whose ends are elsewhere belongs to an edge that has since been covered at one end.
                if (stack.Curves.TryGetValue ((places[i], places[i + 1]), out var piece) && Near (piece[0], a) && Near (piece[3], b)) {
                    (result[3 * i + 1], result[3 * i + 2]) = (piece[1], piece[2]);
                    curved = true;
                } else {
                    result[3 * i + 1] = new PointF (a.X + (b.X - a.X) / 3, a.Y + (b.Y - a.Y) / 3);
                    result[3 * i + 2] = new PointF (b.X - (b.X - a.X) / 3, b.Y - (b.Y - a.Y) / 3);
                }

                result[3 * i + 3] = b;
            }

            return curved ? result : null;

            static bool Near (PointF p, PointF q) => Math.Abs (p.X - q.X) < 0.01f && Math.Abs (p.Y - q.Y) < 0.01f;
        }

        private static void KeepUpperEdge (Stack stack, PointF[]? beziers, int[] places)
        {
            for (var i = 0; i + 1 < places.Length; i++) {
                if (beziers is null)
                    stack.Curves.Remove ((places[i], places[i + 1]));
                else
                    stack.Curves[(places[i], places[i + 1])] = beziers[(3 * i)..(3 * i + 4)];
            }
        }

        // Null when two points are one above the other, which a curve along the axis cannot pass through.
        internal static PointF[]? Smooth (PointF[] points)
        {
            for (var i = 1; i < points.Length; i++) {
                if (!(points[i].X > points[i - 1].X))
                    return null;
            }

            return MonotoneCurve.ToBeziers (points);
        }

        internal static PointF[] Steps (PointF[] points)
        {
            var result = new PointF[points.Length * 2 - 1];
            result[0] = points[0];

            for (var i = 1; i < points.Length; i++) {
                result[2 * i - 1] = new PointF (points[i].X, points[i - 1].Y);
                result[2 * i] = points[i];
            }

            return result;
        }
    }
}
