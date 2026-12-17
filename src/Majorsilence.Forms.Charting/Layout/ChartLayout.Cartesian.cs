using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace Majorsilence.Forms.Charting.Layout
{
    // Everything with axes: where each point goes along and across the plot, and the shapes made from that.
    internal sealed partial class ChartLayout
    {
        private const float MaximumBubble = 0.11f;   // radius of the largest, as a part of the plot's shorter side
        private const double SmallestView = 1e-4;    // how much of a value, number or date axis can fill the plot

        // One of the value axes, and the range of the series on it.
        private sealed class ValueSide
        {
            private readonly bool hidden;

            public ValueSide (ChartValueAxis axis, bool hidden = false)
            {
                Axis = axis;
                this.hidden = hidden;
            }

            public ChartValueAxis Axis { get; }
            public AxisScale? Scale { get; set; }
            public bool Far => Axis.Side == ChartAxisSide.Far;
            public float Edge { get; set; }   // what its labels are beside: the plot, or for more than one on a side a line of its own
            public float TitleAt { get; set; }
            public List<float> Ticks { get; } = [];
            public bool Percent { get; set; }
            public double Low { get; private set; } = double.MaxValue;
            public double High { get; private set; } = double.MinValue;
            public List<string> Texts { get; set; } = [];
            public List<SizeF> Sizes { get; set; } = [];

            public bool Used => Low <= High;
            public bool Shown => Used && Axis.Visible && !hidden;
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
        private List<ValueSide> sides = [];   // the first is the primary one, and the second the secondary
        private readonly Dictionary<ChartSeries, int[]> slots = [];   // the place of each point along the axis, or -1
        private readonly Dictionary<(bool Area, ValueSide Side), Stack> stacks = [];
        private readonly Dictionary<ChartSeries, (double From, double To)[]> waterfalls = [];   // where each change starts and ends
        private List<string> categories = [];
        private double[]? x_values;       // the X of each slot; null for categories
        private AxisScale? x_scale;
        private bool x_dates;
        private float first_category;     // the part of a category axis that is shown: all of it, unless zoomed
        private float shown_categories;
        private float bottom_title_y;

        private int SlotCount => x_values?.Length ?? categories.Count;

        private ChartValueAxis AxisOf (ChartSeries series) => series.ValueAxis ?? (series.UseSecondaryAxis ? chart.SecondaryValueAxis : chart.ValueAxis);

        private ValueSide SideOf (ChartSeries series) => SideOf (AxisOf (series))!;

        private ValueSide? SideOf (ChartAnnotation note) => SideOf (note.ValueAxis ?? (note.UseSecondaryAxis ? chart.SecondaryValueAxis : chart.ValueAxis));

        private ValueSide? SideOf (ChartValueAxis axis)
        {
            foreach (var side in sides) {
                if (side.Axis == axis)
                    return side;
            }

            return null;
        }

        private bool IsStacked (ChartSeries series) => chart.Stacking != ChartStacking.None && series.CanStack;

        private Stack StackOf (ChartSeries series) => stacks[(series.IsArea, SideOf (series))];

        private void BuildCartesian (List<ChartSeries> shown, RectangleF area)
        {
            Horizontal = shown[0].IsHorizontal;
            sides = chart.MoreValueAxes.Prepend (chart.SecondaryValueAxis).Prepend (chart.ValueAxis).Select (a => new ValueSide (a, chart.Sparkline)).ToList ();
            primary = sides[0];

            PlacePoints (shown);

            if (shown[0].ChartType == ChartSeriesType.Heatmap) {
                BuildHeatmap (shown, area);
                return;
            }

            foreach (var series in shown.Where (s => s.ChartType == ChartSeriesType.Waterfall))
                waterfalls[series] = AddUp (series);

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

            // A series without a value to show, on an axis of its own, has no scale to be drawn with.
            var drawn = shown.Where (s => SideOf (s).Scale is not null).ToList ();

            BuildBars (drawn.Where (s => s.IsBar).ToList ());
            HideCoveredBars ();

            foreach (var series in drawn.Where (s => s.ChartType == ChartSeriesType.Histogram))
                BuildHistogram (series);

            foreach (var series in drawn.Where (s => !s.IsBar && s.ChartType != ChartSeriesType.Histogram))
                BuildLine (series, shown);

            HideCoveredMarkers ();
            BuildTrends ();

            bubbles.AddRange (marks.OfType<MarkerMark> ().Where (m => m.Series.ChartType == ChartSeriesType.Bubble).OrderByDescending (m => m.Radius));

            // Labels of the data keep clear of those of the reference lines.
            var placed = new List<RectangleF> ();
            BuildReferences (placed);

            foreach (var mark in marks) {
                if (mark.Series.ShowLabels)
                    BuildDataLabel (mark, placed);
            }
        }

        // Data an axis cannot show. As with Conflict, saying so is better than an empty or partial chart.
        private string? Unusable (List<ChartSeries> shown)
        {
            if (x_values is null && shown.Exists (s => s.ChartType == ChartSeriesType.Histogram))
                return "A histogram needs a number or date axis.";

            if (slots.Values.All (s => s.All (slot => slot < 0)))
                return x_dates ? "A date axis needs points with a date." : "A number axis needs points with an X value.";

            if (shown.Exists (s => s.ChartType == ChartSeriesType.Waterfall && SideOf (s).Axis.Logarithmic))
                return "A waterfall cannot be on a logarithmic axis.";

            foreach (var side in sides) {
                if (side.Axis.Logarithmic && side.Percent)
                    return "A logarithmic axis cannot show percentages.";
            }

            if (!sides.Exists (s => s.Used)) {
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
                kind = !(shown.All (s => s.IsScatter) || shown.Exists (s => s.ChartType == ChartSeriesType.Histogram)) || !points.Any () ? ChartAxisKind.Category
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
            var sums = waterfalls.GetValueOrDefault (series);
            var places = slots[series];

            for (var i = 0; i < places.Length; i++) {
                var point = series.Points[i];

                if (places[i] < 0)
                    continue;

                if (sums is not null && point.IsTotal)
                    yield return (i, places[i], sums[i].To);
                else if (side.Usable (point) is { } value && (series.ChartType != ChartSeriesType.Bubble || point.UsableSize is not null)
                    && (!series.IsRange || (point.UsableLow is { } low && (low > 0 || !side.Axis.Logarithmic)))
                    && (series.ChartType != ChartSeriesType.Histogram || point.UsableXEnd is not null)
                    && (series.ChartType != ChartSeriesType.BoxPlot || (point.Box is { } box && (box.Lower > 0 || !side.Axis.Logarithmic)))
                    && (!series.IsPrice || (point.Prices is { } prices && (LowestOf (prices) > 0 || !side.Axis.Logarithmic))))
                    yield return (i, places[i], value);
            }
        }

        // A low that is not the lowest is a mistake in the data, but all of it is shown.
        private static double LowestOf ((double Open, double High, double Low, double Close) p) => Math.Min (Math.Min (p.Open, p.High), Math.Min (p.Low, p.Close));

        private static double HighestOf ((double Open, double High, double Low, double Close) p) => Math.Max (Math.Max (p.Open, p.High), Math.Max (p.Low, p.Close));

        // The order the axis shows them in, which can differ from the order of the points.
        private IEnumerable<int> AlongAxis (ChartSeries series)
        {
            var places = slots[series];
            var indices = Enumerable.Range (0, places.Length).Where (i => places[i] >= 0);

            // They nearly always are in order already.
            for (var (i, last) = (0, -1); i < places.Length; i++) {
                if (places[i] < 0)
                    continue;

                if (places[i] < last)
                    return indices.OrderBy (i => places[i]);

                last = places[i];
            }

            return indices;
        }

        private (double From, double To)[] AddUp (ChartSeries series)
        {
            var result = new (double From, double To)[series.Points.Count];
            var sum = 0.0;

            foreach (var i in AlongAxis (series)) {
                var point = series.Points[i];
                var from = point.IsTotal ? 0 : sum;
                sum = point.IsTotal ? point.UsableValue ?? sum : sum + (point.UsableValue ?? 0);
                result[i] = (from, sum);
            }

            return result;
        }

        // ── The range of each value axis ───────────────────────────────────────────────────────────

        private static double Share (double value, double total) => total > 0 ? value / total : 0;

        private double Stacked (ChartSeries series, int slot, double value)
            => chart.Stacking == ChartStacking.Percent ? Share (value, StackOf (series).Totals[slot]) : value;

        private void MeasureRanges (List<ChartSeries> shown)
        {
            foreach (var series in shown.Where (s => s.CanStack)) {
                var key = (series.IsArea, SideOf (series));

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

                foreach (var (index, slot, value) in UsablePoints (series)) {
                    side.Include (stacked ? StackOf (series).Push (slot, Stacked (series, slot, value), series.IsBar).To
                        : waterfalls.TryGetValue (series, out var sums) ? sums[index].To : value);

                    var point = series.Points[index];

                    if (series.IsRange)
                        side.Include (point.UsableLow!.Value);

                    foreach (var also in Spread (series, point, value)) {
                        if (also > 0 || !side.Axis.Logarithmic)
                            side.Include (also);
                    }

                    if (series.HasTarget) {
                        foreach (var also in RangeEnds (series, point).Append (point.UsableTarget ?? value).Where (v => v > 0 || !side.Axis.Logarithmic))
                            side.Include (also);
                    }

                    // Prices far from zero would be a flat line with it.
                    if (!side.Axis.Logarithmic && (series.StandsOnZero || (side.Axis.IncludeZero && !series.IsPrice)))
                        side.Include (0);
                }
            }

            foreach (var stack in stacks.Values)
                stack.Reset ();

            foreach (var series in shown.Where (HasTrend)) {
                var fitted = FitTrend (series);
                fits[series] = fitted;

                foreach (var (_, value) in fitted)
                    SideOf (series).Include (value);
            }

            // A target above all of the data should still be seen.
            foreach (var side in sides) {
                if (!side.Used)
                    continue;

                foreach (var line in side.Axis.References.OfType<ChartReferenceLine> ().Where (l => l.Value > 0 || !side.Axis.Logarithmic))
                    side.Include (line.Value);

                foreach (var note in PlacedNotes ().Where (n => SideOf (n) == side && (n.Y > 0 || !side.Axis.Logarithmic)))
                    side.Include (note.Y);
            }
        }

        // What else of a point has to be on the axis: the ends of its error bar, all of a box, or all of its prices.
        private double[] Spread (ChartSeries series, ChartPoint point, double value)
        {
            if (series.ChartType == ChartSeriesType.BoxPlot)
                return [.. point.Box!.Outliers, point.Box.Lower, point.Box.Upper];

            if (series.IsPrice)
                return [LowestOf (point.Prices!.Value), HighestOf (point.Prices.Value)];

            return ErrorOf (series, point) is { } error ? [value - error.Below, value + error.Above] : [];
        }

        private (double Below, double Above)? ErrorOf (ChartSeries series, ChartPoint point) => series.IsPlain && !IsStacked (series) ? point.Error : null;

        private (float Low, float High)? ErrorEnds (ChartSeries series, ChartPoint point, double value)
        {
            if (ErrorOf (series, point) is not { } error)
                return null;

            // A logarithmic axis puts zero and less at its end.
            var side = SideOf (series);
            return (ValuePosition (side, value - error.Below), ValuePosition (side, value + error.Above));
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

            // A sparkline has no labels to be round numbers, so it uses all of its height.
            var exact = chart.Sparkline && side.High > side.Low;
            side.Scale = AddWindow (side.Axis, SmallestView, Create (side.Axis.Minimum ?? (exact ? side.Low : null), side.Axis.Maximum ?? (exact ? side.High : null)), (from, to) => Create (from, to));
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
            var lines = axis.References.OfType<ChartReferenceLine> ().Select (l => l.Value).Concat (PlacedNotes ().Select (n => n.X)).Where (v => !x_dates || (v >= DateScale.Earliest && v <= DateScale.Latest));
            var low = lines.Append (x_values![0]).Min ();
            var ends = shown.Where (s => s.ChartType == ChartSeriesType.Histogram).SelectMany (s => s.Points).Select (p => p.UsableX is null ? null : p.UsableXEnd).OfType<double> ();
            var high = lines.Concat (ends).Append (x_values[^1]).Max ();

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
            var whole = area;
            var outer = area;
            var names_shown = names.Visible && !chart.Sparkline;
            var name_title = names_shown && names.Title.Length > 0;
            var left_title = Horizontal ? name_title : primary.Titled;
            var bottom_title = Horizontal ? primary.Titled : name_title;
            var title_size = line_height + Gap;
            var secondary = sides[1];
            var more = sides.Skip (2).Where (s => s.Shown).ToList ();

            // Those of bars are above and below each other, so how much room they need does not depend on their labels.
            if (Horizontal) {
                var bottom = outer.Bottom;
                (area, outer) = PlaceMore (more, area, outer);
                bottom_title_y -= bottom - outer.Bottom;
            }

            if (left_title)
                area = CutLeft (area, title_size);

            if (bottom_title)
                area = CutBottom (area, title_size);

            // The second axis is opposite the first: on the right, or above bars.
            if (secondary.Titled)
                area = Horizontal ? CutTop (area, title_size) : CutRight (area, title_size);

            // Room for half of the label at the end of an axis.
            area = CutTop (area, Horizontal || chart.Sparkline ? 0 : line_height / 2);

            foreach (var side in sides)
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

                sizes = x_scale is null ? MeasureCategories (Horizontal ? area.Height : area.Width) : texts.Select (Measure).ToList ();
                widest = sizes.Count == 0 ? 0 : sizes.Max (s => s.Width);
            }

            if (Horizontal) {
                if (x_values is not null)
                    CreateXScale (shown, area);

                MeasureNames ();
                widest = Math.Min (widest, area.Width * 0.4f);

                if (names_shown)
                    area = CutLeft (area, widest + Gap);

                if (primary.Shown)
                    area = CutBottom (area, line_height + Gap);

                if (secondary.Shown)
                    area = CutTop (area, line_height + Gap);

                area = CutRight (area, sides.Max (s => s.Shown ? s.Widest : 0) / 2);
            } else {
                (area, outer) = PlaceMore (more, area, outer);

                if (primary.Shown)
                    area = CutLeft (area, primary.Widest + Gap);

                if (secondary.Shown)
                    area = CutRight (area, secondary.Widest + Gap);

                if (x_values is not null)
                    CreateXScale (shown, area);

                MeasureNames ();

                if (names_shown) {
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
                    var left = reach - half_band - (area.X - whole.X - (left_title ? title_size : 0));
                    var right = angle > 0 ? 0 : reach - (whole.Right - area.Right - (secondary.Titled ? title_size : 0));

                    if (left > 0)
                        area = CutLeft (area, Math.Min (left, area.Width * 0.3f));

                    if (right > 0)
                        area = CutRight (area, Math.Min (right, area.Width * 0.3f));
                }
            }

            PlotArea = area;

            if (area.Width < 1 || area.Height < 1)
                return;

            primary.Edge = Horizontal ? area.Bottom : area.Left;
            secondary.Edge = Horizontal ? area.Top : area.Right;

            foreach (var side in sides)
                AddValueLabels (side);

            // A heatmap has no value axis.
            ZeroLine = sides.Find (s => s.Scale is not null) is { Scale: { Minimum: <= 0, Maximum: >= 0 } } zero ? ValuePosition (zero, 0) : null;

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

            foreach (var side in more) {
                more_axes.Add (Horizontal
                    ? (new PointF (area.Left, side.Edge), new PointF (area.Right, side.Edge))
                    : (new PointF (side.Edge, area.Top), new PointF (side.Edge, area.Bottom)));

                if (side.Titled) {
                    more_titles.Add (Horizontal
                        ? new ChartText (side.Axis.Title, new PointF (middle.X, side.TitleAt), TextAnchor.Center, across)
                        : new ChartText (side.Axis.Title, new PointF (side.TitleAt, middle.Y), TextAnchor.Center, down, Angle: side.Far ? 90 : -90));
                }
            }
        }

        // Cuts a strip from each side for the axes after the first two, the last one outermost. From the outside each has its title, its labels and a
        // line, as it is not beside the plot.
        private (RectangleF Area, RectangleF Outer) PlaceMore (List<ValueSide> more, RectangleF area, RectangleF outer)
        {
            foreach (var side in Enumerable.Reverse (more)) {
                var labels = Horizontal ? line_height : side.Widest;
                var title = side.Titled ? line_height + Gap : 0;
                var size = title + labels + 2 * Gap;
                var from = (Horizontal, side.Far) switch {
                    (true, true) => outer.Top,
                    (true, false) => outer.Bottom,
                    (false, true) => outer.Right,
                    _ => outer.Left,
                };
                var inwards = Horizontal == side.Far ? 1 : -1;
                side.Edge = from + inwards * (title + labels + Gap);
                side.TitleAt = from + inwards * line_height / 2;

                (area, outer) = (Horizontal, side.Far) switch {
                    (true, true) => (CutTop (area, size), CutTop (outer, size)),
                    (true, false) => (CutBottom (area, size), CutBottom (outer, size)),
                    (false, true) => (CutRight (area, size), CutRight (outer, size)),
                    _ => (CutLeft (area, size), CutLeft (outer, size)),
                };
            }

            return (area, outer);
        }

        private void AddValueLabels (ValueSide side)
        {
            if (side.Scale is null)
                return;

            for (var i = 0; i < side.Scale.Ticks.Count; i++) {
                var position = ValuePosition (side, side.Scale.Ticks[i]);
                side.Ticks.Add (position);

                if (!side.Shown)
                    continue;

                var (location, anchor) = (Horizontal, side.Far) switch {
                    (true, false) => (new PointF (position, side.Edge + Gap), TextAnchor.TopCenter),
                    (true, true) => (new PointF (position, side.Edge - Gap - line_height), TextAnchor.TopCenter),
                    (false, false) => (new PointF (side.Edge - Gap, position), TextAnchor.MiddleRight),
                    _ => (new PointF (side.Edge + Gap, position), TextAnchor.MiddleLeft),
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
            every = (every + measured_every - 1) / measured_every * measured_every;

            for (var i = 0; i < positions.Length; i++) {
                // Between categories, but at a number or date.
                if (x_scale is not null)
                    category_lines.Add (positions[i]);
                else if (i > first_category && i < first_category + shown_categories && (band >= 3 || i % every == 0))
                    category_lines.Add (AxisStart + (i - first_category) * band);

                if (!chart.CategoryAxis.Visible || chart.Sparkline || i % every != 0 || texts[i].Length == 0 || positions[i] < AxisStart - 0.5f || positions[i] > AxisStart + AxisLength + 0.5f)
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

            // Side by side: one stack for each value axis, then each series that is not stacked.
            var shared = sides.Where (side => bars.Exists (s => IsStacked (s) && SideOf (s) == side)).ToList ();
            var alone = bars.Where (s => !IsStacked (s)).ToList ();
            var columns = shared.Count + alone.Count;
            var thickness = Math.Max (1, Math.Min (MaximumThickness, band * 0.72f / columns));

            foreach (var series in bars) {
                var side = SideOf (series);
                var stack = IsStacked (series) ? StackOf (series) : null;
                var totals = series.CanStack ? StackOf (series).Totals : null;
                var sums = waterfalls.GetValueOrDefault (series);
                var column = stack is null ? shared.Count + alone.IndexOf (series) : shared.IndexOf (side);

                // A thinner shape than a bar, in the middle of the same space.
                var width = series.ChartType switch {
                    ChartSeriesType.Dumbbell => Math.Min (thickness, 2 * MaximumDot),
                    ChartSeriesType.Bullet => thickness * 0.4f,
                    ChartSeriesType.LinearGauge => thickness * 0.6f,
                    ChartSeriesType.BoxPlot => thickness * 0.85f,
                    ChartSeriesType.Candlestick or ChartSeriesType.Ohlc => Math.Min (thickness, MaximumCandle),
                    _ => thickness,
                };

                foreach (var (index, slot, value) in sums is null ? UsablePoints (series) : UsablePoints (series).OrderBy (p => p.Slot)) {
                    var point = series.Points[index];
                    var (from, to) = stack?.Push (slot, Stacked (series, slot, value), split: true)
                        ?? sums?[index]
                        ?? (series.ChartType == ChartSeriesType.BoxPlot ? (point.Box!.Lower, point.Box.Upper)
                            : series.IsPrice ? (LowestOf (point.Prices!.Value), HighestOf (point.Prices.Value))
                            : (series.IsRange ? point.UsableLow!.Value : 0, value));
                    var middle = SlotPosition (slot) + (column - (columns - 1) / 2f) * thickness;
                    var bounds = Across (ValuePosition (side, from), ValuePosition (side, to), middle, width);

                    // Its dots are centred on the two values.
                    if (series.ChartType == ChartSeriesType.Dumbbell)
                        bounds.Inflate (width / 2, 0);

                    marks.Add (new BarMark (series, point, value, totals is null ? null : Math.Abs (Share (value, totals[slot])), BarColor (series, point, value), bounds, stack is not null && from != 0) {
                        Place = SlotPosition (slot),
                        Low = series.IsRange ? from : null,
                        Error = ErrorEnds (series, point, value),
                        Box = BuildBox (series, point, bounds),
                        Bullet = series.HasTarget ? BuildBullet (series, point, bounds, middle, thickness) : null,
                    });
                }
            }
        }

        private const float MaximumDot = 6;
        private const float MaximumCandle = 24;

        // A rectangle between two positions on the value axis.
        private RectangleF Across (float a, float b, float middle, float thickness) => Horizontal
            ? new RectangleF (Math.Min (a, b), middle - thickness / 2, Math.Abs (b - a), thickness)
            : new RectangleF (middle - thickness / 2, Math.Min (a, b), thickness, Math.Abs (b - a));

        private Color BarColor (ChartSeries series, ChartPoint point, double value)
        {
            if (!point.Color.IsEmpty)
                return point.Color;

            if (series.IsPrice)
                return value >= point.Open ? SeriesColor (series) : FallColor (series);

            if (series.ChartType != ChartSeriesType.Waterfall || (value >= 0 && !point.IsTotal))
                return SeriesColor (series);

            return point.IsTotal
                ? series.TotalColor.Or (chart.NeutralColor)
                : FallColor (series);
        }

        private Color FallColor (ChartSeries series) => series.DecreaseColor.Or (chart.PaletteColor (chart.Series.IndexOf (series) + 1));

        private static IEnumerable<double> RangeEnds (ChartSeries series, ChartPoint point)
            => (series.ChartType != ChartSeriesType.Bullet ? [] : point.BulletRanges ?? series.BulletRanges ?? []).Where (v => v > 0 && ChartPoint.Usable (v) is not null);

        private BulletParts BuildBullet (ChartSeries series, ChartPoint point, RectangleF bar, float middle, float thickness)
        {
            var side = SideOf (series);
            var start = BaseOf (series);
            var ranges = series.ChartType == ChartSeriesType.LinearGauge
                ? [Across (PlotArea.Left, PlotArea.Right, middle, bar.Height)]
                : RangeEnds (series, point).OrderDescending ().Select (end => Across (start, ValuePosition (side, end), middle, thickness * 0.9f)).ToArray ();
            RectangleF? target = null;

            if (point.UsableTarget is { } value && (value > 0 || !side.Axis.Logarithmic)) {
                var at = ValuePosition (side, value);
                target = Across (at - 1.5f, at + 1.5f, middle, thickness * 0.7f);
            }

            var reach = ranges.Append (target ?? bar).Aggregate (bar, RectangleF.Union);
            return new BulletParts (ranges, target, reach);
        }

        // ── Reference lines and bands ──────────────────────────────────────────────────────────────

        private void BuildReferences (List<RectangleF> placed)
        {
            foreach (var side in sides) {
                if (side.Scale is not null)
                    AddReferences (side.Axis, vertical: Horizontal, v => v > 0 || side.Scale is not LogScale ? ValuePosition (side, v) : null, placed);
            }

            AddReferences (chart.CategoryAxis, vertical: !Horizontal, v => PlaceOnCategoryAxis (v), placed);
        }

        // Annotations that are somewhere on the axes and not at a point.
        private IEnumerable<ChartAnnotation> PlacedNotes () => chart.Annotations.Where (a => a.Point is null && a.Text.Length > 0 && !chart.Sparkline);

        private float PlaceOnCategoryAxis (double value) => x_scale is null
            ? AxisStart + ((float) Math.Clamp (value, -Furthest, Furthest) - first_category) * AxisLength / shown_categories
            : XPosition (value);

        // A value of a reference in words: in the axis's own format, or the category it is in.
        public string DescribePlace (ReferenceShape shape, double value)
        {
            if (shape.Vertical == Horizontal)
                return DescribeValue (sides.Find (s => s.Axis.References.Contains (shape.Reference))!, value);

            return DescribeCategory (value);
        }

        // Where a note that is not about a point is.
        public string DescribePlace (ChartAnnotation note) => $"{DescribeCategory (note.X)}, {DescribeValue (SideOf (note)!, note.Y)}";

        private static string DescribeValue (ValueSide side, double value) => Number (side.Axis, side.Percent, value);

        // Not as the axis writes its ticks, which are rounded to the distance between them.
        private static string Number (ChartAxis axis, bool percent, double value) => value.ToString (axis.LabelFormat ?? (percent ? "#,0.##%" : "#,0.####"), CultureInfo.CurrentCulture);

        private string DescribeCategory (double value)
        {
            if (x_scale is not null)
                return x_dates ? ChartPoint.DateText (DateTime.FromOADate (Math.Clamp (value, DateScale.Earliest, DateScale.Latest)), chart.CategoryAxis.LabelFormat) : Number (chart.CategoryAxis, percent: false, value);

            return categories.Count == 0 ? Number (chart.CategoryAxis, percent: false, value) : categories[(int) Math.Clamp (value, 0, categories.Count - 1)];
        }

        // Whether a line, which goes from left to right, passes through a rectangle.
        private static bool Crosses (PointF[] line, RectangleF r)
        {
            for (var i = 0; i + 1 < line.Length; i++) {
                var (a, b) = (line[i], line[i + 1]);

                if (b.X < r.Left || a.X > r.Right)
                    continue;

                var slope = b.X > a.X ? (b.Y - a.Y) / (b.X - a.X) : 0;
                var first = a.Y + slope * (Math.Max (a.X, r.Left) - a.X);
                var last = b.X > a.X ? a.Y + slope * (Math.Min (b.X, r.Right) - a.X) : b.Y;

                if (Math.Min (first, last) <= r.Bottom && Math.Max (first, last) >= r.Top)
                    return true;
            }

            return false;
        }

        // Whether a reference line runs through a label. It has no thickness, so IntersectsWith would never say so.
        public bool IsCrossed (ChartText label)
        {
            var box = Around (label.Location, label.Size);
            return references.Exists (r => r.Reference is ChartReferenceLine && r.Bounds.Left <= box.Right && r.Bounds.Right >= box.Left && r.Bounds.Top <= box.Bottom && r.Bounds.Bottom >= box.Top);
        }

        private void AddReferences (ChartAxis axis, bool vertical, Func<double, float?> position, List<RectangleF> placed)
        {
            var (low, high) = vertical ? (PlotArea.Left, PlotArea.Right) : (PlotArea.Top, PlotArea.Bottom);

            foreach (var reference in axis.References) {
                RectangleF bounds;

                if (reference is ChartReferenceLine line) {
                    // Outside the plot, when the axis has a fixed limit or is zoomed. The allowance is for rounding at its edge.
                    if (position (line.Value) is not { } at || at < low - 0.5f || at > high + 0.5f)
                        continue;

                    bounds = vertical ? new RectangleF (at, PlotArea.Y, 0, PlotArea.Height) : new RectangleF (PlotArea.X, at, PlotArea.Width, 0);
                } else {
                    var band = (ChartReferenceBand) reference;

                    // A logarithmic axis has no zero, so a band from there starts at its end.
                    var none = vertical ? low : high;
                    var (a, b) = (Math.Clamp (position (band.From) ?? none, low, high), Math.Clamp (position (band.To) ?? none, low, high));

                    if (a == b)
                        continue;

                    var (first, length) = (Math.Min (a, b), Math.Abs (b - a));
                    bounds = vertical ? new RectangleF (first, PlotArea.Y, length, PlotArea.Height) : new RectangleF (PlotArea.X, first, PlotArea.Width, length);
                }

                references.Add (new ReferenceShape (reference, bounds, vertical, ReferenceLabel (reference, bounds, vertical, placed)));
            }
        }

        // At the top of something upright, and otherwise at the right: beside a line, or in a band.
        private ChartText? ReferenceLabel (ChartReference reference, RectangleF bounds, bool vertical, List<RectangleF> placed)
        {
            if (reference.Text.Length == 0 || chart.Sparkline)
                return null;

            const float space = 4;
            var line = reference is ChartReferenceLine;
            var size = Measure (reference.Text);
            size.Width = Math.Min (size.Width, vertical && !line ? bounds.Width : PlotArea.Width - 2 * space);

            // Not enough of a narrow band to say anything in.
            if (size.Width < Math.Min (Measure (reference.Text).Width, line_height * 2) || (!vertical && !line && bounds.Height < size.Height))
                return null;

            PointF center;

            if (vertical) {
                center = new PointF (line ? bounds.X + space + size.Width / 2 : bounds.X + bounds.Width / 2, PlotArea.Y + size.Height / 2 + 1);

                if (line && center.X + size.Width / 2 > PlotArea.Right)
                    center.X = bounds.X - space - size.Width / 2;
            } else {
                var above = bounds.Y - size.Height / 2 - 1;
                var below = bounds.Y + size.Height / 2 + 1;
                center = new PointF (PlotArea.Right - space - size.Width / 2, line && above - size.Height / 2 >= PlotArea.Top ? above : below);

                // At the left when that is where there is no data to cover.
                var left = center with { X = PlotArea.Left + space + size.Width / 2 };

                if (Covers (center) && !Covers (left))
                    center = left;
            }

            bool Covers (PointF at)
            {
                var r = Around (at, size);
                return marks.Exists (m => m.Bounds.IntersectsWith (r)) || placed.Exists (p => p.IntersectsWith (r))
                    || lines.Exists (l => Crosses (l.Points, r)) || areas.Exists (a => Crosses (a.Lower, r));
            }

            var box = Around (center, size);

            if (placed.Any (p => p.IntersectsWith (box)))
                return null;

            placed.Add (box);
            return new ChartText (reference.Text, center, TextAnchor.Center, size);
        }

        // ── Lines, areas and markers ───────────────────────────────────────────────────────────────

        private void BuildLine (ChartSeries series, List<ChartSeries> shown)
        {
            var side = SideOf (series);
            var places = slots[series];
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

            // Where a sparkline has its one marker: the latest value.
            var last = AlongAxis (series).LastOrDefault (i => series.Points[i].UsableValue is not null, -1);

            void Finish ()
            {
                // Markers that run into each other say nothing, and hide the line.
                var dense = run.Count > 1 && (run[^1].Location.X - run[0].Location.X) / (run.Count - 1) < Closest;

                foreach (var (location, bottom, index, share) in run) {
                    var point = series.Points[index];
                    marks.Add (new MarkerMark (series, point, point.UsableValue!.Value, share, point.Color.IsEmpty ? color : point.Color, location, Radius (point),
                        series.IsScatter || run.Count == 1 || (series.ShowMarkers && (chart.Sparkline ? index == last : !dense))) {
                        Place = Horizontal ? location.Y : location.X, Floor = bottom, Low = series.IsRange ? point.UsableLow : null,
                        Error = ErrorEnds (series, point, point.UsableValue!.Value),
                    });
                }

                if (run.Count > 1 && !series.IsScatter) {
                    if (Thin (run.Select (r => r.Location).ToArray (), series.IsRange || stack is not null ? run.Select (r => r.Floor).ToArray () : null, PlotArea.Left, PlotArea.Right) is { } kept)
                        run = kept.Select (i => run[i]).ToList ();

                    var points = run.Select (r => r.Location).ToArray ();
                    var smooth = series.ChartType is ChartSeriesType.Spline or ChartSeriesType.SplineArea;
                    var beziers = smooth ? Smooth (points) : null;

                    if (series.IsArea || series.IsRange) {
                        var below = run.Select (r => new PointF (r.Location.X, r.Floor)).ToArray ();

                        var joined = run.Select (r => places[r.Index]).ToArray ();

                        areas.Add (new AreaRun (series, color, points, beziers, below, stack is null ? null : LowerEdge (stack, below, joined), stack is not null));

                        if (stack is not null)
                            KeepUpperEdge (stack, beziers, joined);
                    }

                    // A stacked area is told apart by its fill; its edge is drawn with it.
                    if (stack is null)
                        lines.Add (new LineRun (series, color, series.ChartType == ChartSeriesType.StepLine ? Steps (points) : points, beziers));
                }

                run.Clear ();
            }

            // In axis order, which differs from the order of the points when another series introduced the categories.
            var usable = new double?[series.Points.Count];
            var previous = -1;

            foreach (var (index, _, value) in UsablePoints (series))
                usable[index] = value;

            foreach (var i in AlongAxis (series)) {
                if (usable[i] is not { } value) {
                    Finish ();
                    continue;
                }

                var slot = places[i];

                if (stack is null) {
                    run.Add ((new PointF (SlotPosition (slot), ValuePosition (side, value)), series.IsRange ? ValuePosition (side, series.Points[i].UsableLow!.Value) : floor, i, null));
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
