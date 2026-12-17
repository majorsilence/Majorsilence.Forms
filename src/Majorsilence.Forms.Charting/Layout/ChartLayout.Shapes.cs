using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Majorsilence.Forms.Charting.Layout
{
    // Funnels, pyramids, treemaps and radial gauges: one series and no axes around it.
    internal sealed partial class ChartLayout
    {
        // The points with a value that has a size, and a colour for each as for the slices of a pie.
        private List<(ChartPoint Point, double Value, Color Color)> Parts (ChartSeries series, bool zero = false)
            => series.Points
                .Select ((point, index) => (Point: point, Value: point.UsableValue ?? -1, Color: point.Color.IsEmpty ? chart.PaletteColor (index) : point.Color))
                .Where (p => p.Value > 0 || (zero && p.Value == 0))
                .ToList ();

        private bool IsNothing (int count, RectangleF area)
        {
            PlotArea = area;

            if (count == 0)
                Message = chart.EmptyText;

            return count == 0;
        }

        private RectangleF BuildPartsLegend (RectangleF area, IEnumerable<(ChartPoint Point, double Value, Color Color)> parts)
            => PlotArea = BuildLegend (area, parts.Where (p => p.Point.Category.Length > 0).Select (p => new LegendItem (p.Point.Category, p.Color)).ToList ());

        // ── Funnels and pyramids ───────────────────────────────────────────────────────────────────

        private void BuildFunnel (ChartSeries series, RectangleF area)
        {
            // A stage that nobody reached is part of the story, so zero has a place.
            var stages = Parts (series, zero: true);
            var largest = stages.Count == 0 ? 0 : stages.Max (s => s.Value);

            if (IsNothing (largest > 0 ? stages.Count : 0, area))
                return;

            area = BuildPartsLegend (area, stages);

            var width = Math.Min (area.Width - 2 * LabelRoom (series), area.Height * 1.6f);
            var height = area.Height / stages.Count;

            if (width < 1 || height < 1)
                return;

            float WidthOf (int i) => (float) (stages[i].Value / largest) * width;

            for (var i = 0; i < stages.Count; i++) {
                var (point, value, color) = stages[i];
                double? share = stages[0].Value > 0 ? value / stages[0].Value : null;

                // It narrows to the width of the next. One that is wider starts with a step, as a slope would look like a loss.
                var bottom = Math.Min (WidthOf (i), WidthOf (Math.Min (i + 1, stages.Count - 1)));
                marks.Add (new TrapezoidMark (series, point, value, share, color, new RectangleF (area.X, area.Y + i * height, area.Width, height), WidthOf (i), bottom));
            }

            LabelShapes (series);
        }

        private void BuildPyramid (ChartSeries series, RectangleF area)
        {
            var layers = Parts (series);

            if (IsNothing (layers.Count, area))
                return;

            area = BuildPartsLegend (area, layers);

            var width = Math.Min (area.Width - 2 * LabelRoom (series), area.Height * 1.2f);

            if (width < 1 || area.Height < 1)
                return;

            var largest = layers.Max (l => l.Value);
            var total = layers.Sum (l => l.Value / largest);
            var before = 0.0;

            foreach (var (point, value, color) in layers) {
                var share = value / largest / total;

                // The area of a triangle grows with the square of its height.
                var top = (float) Math.Sqrt (before);
                before = Math.Min (1, before + share);
                var bottom = (float) Math.Sqrt (before);
                marks.Add (new TrapezoidMark (series, point, value, share, color, new RectangleF (area.X, area.Y + top * area.Height, area.Width, (bottom - top) * area.Height), top * width, bottom * width));
            }

            LabelShapes (series);
        }

        // Beside the shape on each side, so that it stays in the middle, for the labels that do not fit in it.
        private float LabelRoom (ChartSeries series)
            => !series.ShowLabels ? 0 : Gap + series.Points.Where (p => p.UsableValue is not null).Max (p => Measure (LabelContentOf (series, p)).Width);

        // The longest a label can be: which share it is, is not known yet.
        private static string LabelContentOf (ChartSeries series, ChartPoint point) => series.LabelContent switch {
            ChartLabelContent.Category => point.NameOf (null),
            ChartLabelContent.Percent => 1.0.ToString (series.LabelFormat ?? "P0", System.Globalization.CultureInfo.CurrentCulture),
            _ => FormatNumber (series, point.UsableValue!.Value),
        };

        private void LabelShapes (ChartSeries series)
        {
            if (!series.ShowLabels)
                return;

            var placed = new List<RectangleF> ();

            foreach (var mark in marks.Cast<TrapezoidMark> ()) {
                var text = LabelText (mark);

                if (text.Length == 0)
                    continue;

                var size = Measure (text);
                var narrowest = Math.Min (mark.WidthAt (mark.Anchor.Y - size.Height / 2), mark.WidthAt (mark.Anchor.Y + size.Height / 2));

                if (mark.Bounds.Height >= size.Height && narrowest >= size.Width + 4)
                    Place (text, mark.Anchor, size, Contrast (mark.Color), placed, mark);
                else {
                    // Clear of the widest part of the slope beside it.
                    var half = Math.Min (size.Height, mark.Bounds.Height) / 2;
                    var widest = Math.Max (mark.WidthAt (mark.Anchor.Y - half), mark.WidthAt (mark.Anchor.Y + half));
                    Place (text, new PointF (mark.Anchor.X + widest / 2 + Gap + size.Width / 2, mark.Anchor.Y), size, null, placed);
                }
            }
        }

        // ── Treemaps ───────────────────────────────────────────────────────────────────────────────

        private void BuildTreemap (ChartSeries series, RectangleF area)
        {
            // One colour: there are usually more rectangles than colours that can be told apart, and each has its name on it.
            var cells = Parts (series).Select (p => p with { Color = p.Point.Color.IsEmpty ? SeriesColor (series) : p.Point.Color }).OrderByDescending (p => p.Value).ToList ();

            if (IsNothing (cells.Count, area) || area.Width < 1 || area.Height < 1)
                return;

            var largest = cells[0].Value;
            var total = cells.Sum (c => c.Value / largest);
            var places = Squarify (cells.Select (c => c.Value / largest / total).ToArray (), area);

            for (var i = 0; i < cells.Count; i++)
                marks.Add (new TrapezoidMark (series, cells[i].Point, cells[i].Value, cells[i].Value / largest / total, cells[i].Color, places[i], places[i].Width, places[i].Width));

            foreach (var mark in marks)
                LabelCell (mark);
        }

        private void LabelCell (ChartMark mark)
        {
            var lines = new List<string> { NameOf (mark) };

            if (mark.Series.ShowLabels && mark.Series.LabelContent != ChartLabelContent.Category)
                lines.Add (LabelText (mark));

            lines.RemoveAll (l => l.Length == 0);

            var r = RectangleF.Inflate (mark.Bounds, -4, -2);

            // The name matters most, so the value is the one to go.
            while (lines.Count > 0 && lines.Count * line_height > r.Height)
                lines.RemoveAt (lines.Count - 1);

            for (var i = 0; i < lines.Count; i++) {
                var size = Measure (lines[i]);

                // A name can be shortened, but half a number is a wrong one.
                if (size.Width > r.Width && (i > 0 || r.Width < line_height * 2))
                    continue;

                size.Width = Math.Min (size.Width, r.Width);
                var y = mark.Anchor.Y + (i - (lines.Count - 1) / 2f) * line_height;
                data_labels.Add (new ChartText (lines[i], new PointF (mark.Anchor.X, y), TextAnchor.Center, size, Contrast (mark.Color), On: mark));
            }
        }

        // Divides an area into rectangles as near to square as it can, which makes their sizes easy to compare. Rows are laid along
        // the shorter side of what is left, each taking shares for as long as that improves the worst of them. The method is from
        // Bruls, Huizing and van Wijk, "Squarified Treemaps" (2000). The shares are in descending order and add up to 1.
        internal static RectangleF[] Squarify (double[] shares, RectangleF area)
        {
            var result = new RectangleF[shares.Length];
            var (x, y, width, height) = ((double) area.X, (double) area.Y, (double) area.Width, (double) area.Height);
            var whole = width * height;
            var first = 0;

            while (first < shares.Length) {
                var side = Math.Min (width, height);
                var sum = 0.0;
                var count = 0;
                var worst = double.MaxValue;

                while (first + count < shares.Length) {
                    var next = sum + shares[first + count] * whole;
                    var ratio = Worst (shares[first] * whole, shares[first + count] * whole, next, side);

                    if (count > 0 && ratio > worst)
                        break;

                    (sum, worst) = (next, ratio);
                    count++;
                }

                // The last row takes exactly what is left, whatever rounding has done.
                var across = width >= height;
                var thickness = first + count == shares.Length ? Math.Max (width, height) : sum / side;
                var along = 0.0;

                for (var i = first; i < first + count; i++) {
                    var length = shares[i] * whole / sum * side;
                    result[i] = across
                        ? new RectangleF ((float) x, (float) (y + along), (float) thickness, (float) length)
                        : new RectangleF ((float) (x + along), (float) y, (float) length, (float) thickness);
                    along += length;
                }

                if (across)
                    (x, width) = (x + thickness, width - thickness);
                else
                    (y, height) = (y + thickness, height - thickness);

                first += count;
            }

            return result;

            // How far from square the least square one in a row is: of the largest and the smallest, one is.
            static double Worst (double largest, double smallest, double sum, double side)
                => Math.Max (side * side * largest / (sum * sum), sum * sum / (side * side * smallest));
        }

        // ── Radial gauges ──────────────────────────────────────────────────────────────────────────

        private const float GaugeStart = 150;   // degrees clockwise from three o'clock: the lower left
        private const float GaugeSweep = 240;

        private void BuildGauge (ChartSeries series, RectangleF area)
        {
            var axis = chart.ValueAxis;
            var points = series.Points.Select ((p, i) => (Point: p, Index: i)).Where (p => p.Point.UsableValue is not null).ToList ();

            if (axis.Logarithmic) {
                Message = "A gauge cannot be on a logarithmic axis.";
                PlotArea = area;
                return;
            }

            Color ColorOf (ChartPoint point, int index)
                => !point.Color.IsEmpty ? point.Color : points.Count == 1 ? SeriesColor (series) : chart.PaletteColor (index);

            primary = new ValueSide (axis, chart.Sparkline);
            sides = [primary];
            primary.Include (0);

            foreach (var (point, _) in points)
                primary.Include (point.UsableValue!.Value);

            foreach (var line in axis.References.OfType<ChartReferenceLine> ())
                primary.Include (line.Value);

            var scale = primary.Scale = LinearScale.Create (primary.Low, primary.High, 5, axis.Minimum, axis.Maximum);
            primary.Texts = scale.Ticks.Select (t => scale.Format (t, axis.LabelFormat, percent: false)).ToList ();
            primary.Sizes = primary.Texts.Select (Measure).ToList ();

            static (double From, double To) Ends (ChartReference reference)
                => reference is ChartReferenceBand band ? (Math.Min (band.From, band.To), Math.Max (band.From, band.To)) : (((ChartReferenceLine) reference).Value, ((ChartReferenceLine) reference).Value);

            // A band needs to have a part on the scale that is longer than nothing.
            var shown = axis.References.Where (r => Ends (r) is var (from, to)
                && (r is ChartReferenceBand ? Math.Min (to, scale.Maximum) > Math.Max (from, scale.Minimum) : from >= scale.Minimum && to <= scale.Maximum)).ToList ();

            // One value is named in the middle. There is no room along the arc for the names of bands and lines.
            var names = (points.Count == 1 ? [] : points.Select (p => (p.Point.Category, Color: ColorOf (p.Point, p.Index))))
                .Concat (shown.Select (r => (Category: r.Text, Color: r.Color.Or (chart.ReferenceColor))))
                .Where (n => n.Category.Length > 0);
            area = PlotArea = BuildLegend (area, names.Select (n => new LegendItem (n.Category, n.Color)).ToList ());

            // The arc reaches half as far below its centre as above it.
            var beside = primary.Shown ? primary.Widest + Gap : 0;
            var above = primary.Shown ? line_height + Gap : 0;
            var below = primary.Shown ? line_height * 0.75f + Gap / 4 : 0;   // the first and last labels, which go down as well as out
            var radius = Math.Min (area.Width / 2 - beside, (area.Height - above - below) / 1.5f);

            if (radius < 4)
                return;

            var center = new PointF (area.X + area.Width / 2, area.Y + above + (area.Height - above - below - radius * 1.5f) / 2 + radius);
            var zones = shown.Any (r => r is ChartReferenceBand) ? radius * 0.07f : 0;
            var outside = radius - (zones > 0 ? zones + 2 : 0);
            var thickness = Math.Min (radius * 0.22f, radius * 0.6f / points.Count);
            var rings = points.Select ((_, i) => (Outer: outside - i * thickness, Inner: outside - (i + 1) * thickness + (points.Count > 1 ? 2 : 0))).ToArray ();

            Gauge = new GaugeParts (center, GaugeStart, GaugeSweep, radius, zones, rings);

            float AngleOf (double value) => GaugeStart + (float) Math.Clamp (scale.Fraction (value), 0, 1) * GaugeSweep;

            PointF At (float angle, float distance)
            {
                var (sin, cos) = MathF.SinCos (angle * MathF.PI / 180);
                return new PointF (center.X + distance * cos, center.Y + distance * sin);
            }

            for (var i = 0; i < points.Count; i++) {
                var (point, index) = points[i];
                var value = point.UsableValue!.Value;
                var (from, to) = (AngleOf (0), AngleOf (value));
                marks.Add (new SliceMark (series, point, value, null, ColorOf (point, index), center, rings[i].Outer, rings[i].Inner, Math.Min (from, to), Math.Abs (to - from)) {
                    Track = (GaugeStart, GaugeSweep),
                });
            }

            for (var i = 0; i < scale.Ticks.Count && primary.Shown; i++) {
                // Moved out by half of its own size in the direction it is in, so all are as far from the arc.
                var direction = At (AngleOf (scale.Ticks[i]), 1);
                var at = At (AngleOf (scale.Ticks[i]), radius + Gap / 2);
                at.X += (direction.X - center.X) * primary.Sizes[i].Width / 2;
                at.Y += (direction.Y - center.Y) * line_height / 2;
                value_labels.Add (new ChartText (primary.Texts[i], at, TextAnchor.Center, primary.Sizes[i]));
            }

            foreach (var reference in shown) {
                var (from, to) = (AngleOf (Ends (reference).From), AngleOf (Ends (reference).To));
                var ends = Enumerable.Range (0, 9).Select (i => At (from + (to - from) * i / 8, radius)).ToArray ();
                references.Add (new ReferenceShape (reference, RectangleF.FromLTRB (ends.Min (p => p.X), ends.Min (p => p.Y), ends.Max (p => p.X), ends.Max (p => p.Y)), false, null, (from, to - from)));
            }

            if (points.Count == 1 && !chart.Sparkline)
                BuildGaugeText (marks[0], center, rings[0].Inner);
        }

        private void BuildGaugeText (ChartMark mark, PointF center, float radius)
        {
            var text = FormatValue (mark);
            var size = measure (text, chart.HeadlineFont ());
            var large = size.Width <= radius * 1.6f && size.Height <= radius;

            if (!large)
                size = Measure (text);

            // Not even the small font: the tooltip still has it.
            if (size.Width > radius * 1.9f)
                return;

            center_texts.Add (new ChartText (text, center, TextAnchor.Center, size, Headline: large));

            var name = NameOf (mark);
            var below = size.Height / 2 + line_height / 2 + 2;

            if (name.Length > 0 && below + line_height / 2 < radius)
                center_texts.Add (new ChartText (name, new PointF (center.X, center.Y + below), TextAnchor.Center, new SizeF (Math.Min (Measure (name).Width, radius * 1.6f), line_height)));
        }
    }
}
