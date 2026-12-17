using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace Majorsilence.Forms.Charting.Layout
{
    // Radar and polar charts: the value axis goes outwards from a centre, and the categories or angles go round it.
    internal sealed partial class ChartLayout
    {
        private (double From, double Length) circle;   // what one time round is: the categories, or 360 degrees

        // Where something is as GDI+ measures angles. As on any category axis, the first category is from 0 to 1.
        private float AngleAt (double along) => (float) ((along - circle.From) / circle.Length % 1 * 360) - 90;

        private float DistanceOf (double value) => (float) Math.Clamp (primary.Scale!.Fraction (value), 0, Furthest) * Round!.Radius;

        private void BuildRound (List<ChartSeries> shown, RectangleF area)
        {
            var polar = shown[0].IsPolar;
            var axis = chart.ValueAxis;
            var around = chart.CategoryAxis;
            primary = new ValueSide (axis, chart.Sparkline);
            secondary = new ValueSide (chart.SecondaryValueAxis, hidden: true);

            if (polar) {
                var from = around.Minimum ?? 0;
                circle = (from, around.Maximum is { } to && to > from ? to - from : 360);

                foreach (var series in shown)
                    slots[series] = series.Points.Select (p => p.UsableX is null ? -1 : 0).ToArray ();
            } else {
                AssignCategories (shown);
                circle = (0.5, categories.Count);
            }

            foreach (var series in shown) {
                foreach (var (_, _, value) in UsablePoints (series))
                    primary.Include (value);
            }

            if (!primary.Used) {
                Message = "A logarithmic axis needs values greater than zero.";
                PlotArea = BuildToggles (area);
                return;
            }

            // A filled shape starts at the centre, so that is zero.
            if (!axis.Logarithmic && (axis.IncludeZero || shown.Exists (s => s.ChartType is ChartSeriesType.RadarArea or ChartSeriesType.PolarArea)))
                primary.Include (0);

            foreach (var value in axis.References.OfType<ChartReferenceLine> ().Select (l => l.Value).Concat (PlacedNotes ().Select (n => n.Y)).Where (v => v > 0 || !axis.Logarithmic))
                primary.Include (value);

            // Before the size of the plot is known, as the legend names only what is on the axis.
            var target = Math.Clamp ((int) (Math.Min (area.Width, area.Height) * 0.35f / (line_height * 2.2f)), 1, 8);
            var scale = primary.Scale = axis.Logarithmic
                ? LogScale.Create (primary.Low, primary.High, target, axis.Minimum, axis.Maximum)
                : LinearScale.Create (primary.Low, primary.High, target, axis.Minimum, axis.Maximum);

            // There is no room round the plot for the names of lines and bands.
            var names = axis.References.Where (r => PartOf (r) is not null).Concat (around.References).Where (r => r.Text.Length > 0).Select (r => new LegendItem (r.Text, r.Color.Or (chart.ReferenceColor)));
            area = PlotArea = BuildLegend (area, LegendSeries (Toggles.Count > 0 ? Toggles : shown).Concat (names).ToList ());

            var most = Math.Min (area.Width, area.Height) / 2;

            if (most < 4)
                return;

            var spokes = polar ? AngleTicks (most) : Enumerable.Range (0, categories.Count).Select (i => (Along: i + 0.5, Text: categories[i])).ToList ();
            var center = new PointF (area.X + area.Width / 2, area.Y + area.Height / 2);
            var labelled = around.Visible && !chart.Sparkline;
            var sizes = spokes.Select (s => !labelled || s.Text.Length == 0 ? SizeF.Empty : new SizeF (Math.Min (Measure (s.Text).Width, area.Width * 0.3f), line_height)).ToList ();
            var radius = most;

            // As large as leaves room for every name.
            for (var i = 0; i < spokes.Count; i++) {
                if (sizes[i].IsEmpty)
                    continue;

                var (sin, cos) = MathF.SinCos (AngleAt (spokes[i].Along) * MathF.PI / 180);
                (sin, cos) = (Math.Abs (sin), Math.Abs (cos));
                radius = Math.Min (radius, Math.Min (Room (area.Width, sizes[i].Width, cos, Beside (cos)), Room (area.Height, sizes[i].Height, sin, sin)));
            }

            static float Room (float whole, float size, float direction, float moved) => direction < 0.01f ? float.MaxValue : (whole - size * (1 + moved)) / 2 / direction - Gap;

            // A name above or below the plot is centred on its spoke. One even a little to the side starts at it, or a long one would reach in over the rings.
            static float Beside (float direction) => Math.Clamp (direction * 2, -1, 1);

            radius = Math.Max (radius, most * 0.2f);

            // Two spokes make no corners.
            Round = new RoundPlot (center, radius, !polar && categories.Count > 2 ? categories.Count : 0, spokes.Select (s => AngleAt (s.Along)).ToArray (),
                scale.Ticks.Select (t => (float) scale.Fraction (t) * radius).ToArray ());

            var placed = new List<RectangleF> ();

            for (var i = 0; i < spokes.Count; i++) {
                if (sizes[i].IsEmpty)
                    continue;

                var direction = Round.At (Round.Spokes[i], 1);
                var at = Round.At (Round.Spokes[i], radius + Gap);
                at.X += Beside (direction.X - center.X) * sizes[i].Width / 2;
                at.Y += (direction.Y - center.Y) * line_height / 2;

                // With a great many, those that would be over another are left out.
                if (placed.Exists (p => p.IntersectsWith (Around (at, sizes[i]))))
                    continue;

                placed.Add (Around (at, sizes[i]));
                category_labels.Add (new ChartText (spokes[i].Text, at, TextAnchor.Center, sizes[i]));
            }

            // Up the first spoke, each just inside its ring.
            for (var i = 0; i < scale.Ticks.Count && primary.Shown; i++) {
                var text = scale.Format (scale.Ticks[i], axis.LabelFormat, percent: false);
                var inside = Round.Rings[i] > line_height ? line_height / 2 : 0;
                var size = Measure (text);
                var bounds = new RectangleF (center.X - 3 - size.Width, center.Y - Round.Rings[i] + inside - size.Height / 2, size.Width, size.Height);

                // Where a small chart has no room for all of them.
                if (placed.Exists (p => p.IntersectsWith (bounds)))
                    continue;

                placed.Add (bounds);
                value_labels.Add (new ChartText (text, new PointF (bounds.Right, bounds.Y + size.Height / 2), TextAnchor.MiddleRight, size));
            }

            foreach (var series in shown)
                BuildRoundSeries (series);

            BuildRoundReferences ();

            foreach (var mark in marks) {
                if (mark.Series.ShowLabels && IsInView (mark.Anchor))
                    BuildDataLabel (mark, placed);
            }
        }

        // The angles that are labelled. Degrees are not divided into tens.
        private List<(double Along, string Text)> AngleTicks (float radius)
        {
            var format = chart.CategoryAxis.LabelFormat;

            if (circle.Length == 360) {
                var step = radius < 50 ? 90 : radius < 90 ? 45 : 30;
                return Enumerable.Range (0, 360 / step).Select (i => circle.From + i * step)
                    .Select (a => (a, format is null ? a.ToString ("#,0.##°", CultureInfo.CurrentCulture) : a.ToString (format, CultureInfo.CurrentCulture))).ToList ();
            }

            var end = circle.From + circle.Length;
            var scale = LinearScale.Create (circle.From, end, radius < 90 ? 6 : 12, circle.From, end);

            // The end is in the same place as the start.
            return scale.Ticks.Where (t => end - t > scale.Step * 1e-6).Select (t => (t, scale.Format (t, format, percent: false))).ToList ();
        }

        private void BuildRoundSeries (ChartSeries series)
        {
            var round = Round!;
            var color = SeriesColor (series);
            var order = series.IsPolar ? Enumerable.Range (0, series.Points.Count).Where (i => slots[series][i] >= 0) : AlongAxis (series);
            var values = UsablePoints (series).ToDictionary (p => p.Index, p => p.Value);
            var places = order.Select (i => (Index: i, At: values.TryGetValue (i, out var value) ? round.At (AngleOf (i), DistanceOf (value)) : (PointF?) null)).ToList ();

            float AngleOf (int index) => AngleAt (series.IsPolar ? series.Points[index].UsableX!.Value : slots[series][index] + 0.5);

            // Round a radar it is one closed line. With a value missing, what is left of it starts after the gap and may go past the top.
            var gap = places.FindIndex (p => p.At is null);
            var closed = series.IsRadar && gap < 0 && places.Count > 2;
            var runs = new List<List<PointF>> { new () };
            var alone = new HashSet<int> ();
            var last = -1;

            void Finish ()
            {
                if (runs[^1].Count == 1)
                    alone.Add (last);

                runs.Add ([]);
            }

            for (var i = 0; i < places.Count; i++) {
                var (index, at) = places[series.IsRadar && gap >= 0 ? (gap + i) % places.Count : i];

                if (at is { } point) {
                    runs[^1].Add (point);
                    last = index;
                } else
                    Finish ();
            }

            Finish ();

            var dense = AreDense (runs);

            // In the order of the points, which is what the keyboard goes by.
            foreach (var (index, at) in places) {
                if (at is not { } center)
                    continue;

                var point = series.Points[index];
                marks.Add (new MarkerMark (series, point, values[index], null, point.Color.Or (color), center, series.ChartType == ChartSeriesType.PolarPoint ? 4 : Math.Max (MarkerRadius, series.LineWidth),
                    series.ChartType == ChartSeriesType.PolarPoint || alone.Contains (index) || (series.ShowMarkers && !chart.Sparkline && !dense)) {
                    Place = RoundPlot.Normal (AngleOf (index) + 90),
                });
            }

            if (series.ChartType == ChartSeriesType.PolarPoint)
                return;

            foreach (var run in runs.Where (r => r.Count > 1)) {
                if (closed)
                    run.Add (run[0]);

                PointF[] points = [.. run];
                lines.Add (new LineRun (series, color, points, null));

                // What is not closed is filled as far as the centre.
                if (series.ChartType is ChartSeriesType.RadarArea or ChartSeriesType.PolarArea)
                    areas.Add (new AreaRun (series, color, points, null, closed ? [] : [round.Center], null, Stacked: false));
            }
        }

        private static bool AreDense (List<List<PointF>> runs)
        {
            var (length, count) = (0f, 0);

            foreach (var run in runs) {
                for (var i = 1; i < run.Count; i++, count++)
                    length += MarkerMark.Distance (run[i - 1], run[i]);
            }

            return count > 0 && length / count < Closest;
        }

        // How much of the value axis a line or band marks, as fractions of it. Null when that is nothing.
        private (float From, float To)? PartOf (ChartReference reference)
        {
            float Fraction (double value) => (float) Math.Clamp (value > 0 || !primary.Axis.Logarithmic ? primary.Scale!.Fraction (value) : 0, -1, 2);

            if (reference is ChartReferenceLine line)
                return (line.Value > 0 || !primary.Axis.Logarithmic) && Fraction (line.Value) is >= -1e-4f and <= 1 + 1e-4f and var at ? (Math.Clamp (at, 0, 1), Math.Clamp (at, 0, 1)) : null;

            var band = (ChartReferenceBand) reference;
            var (a, b) = (Math.Clamp (Fraction (band.From), 0, 1), Math.Clamp (Fraction (band.To), 0, 1));
            return a == b ? null : (Math.Min (a, b), Math.Max (a, b));
        }

        // Away from the centre, where the line seldom is, and otherwise to a side or towards it: wherever there is no text or other marker.
        private void LabelOutwards (MarkerMark marker, string text, SizeF size, List<RectangleF> placed)
        {
            var away = marker.Center == Round!.Center ? Round.At (-90, 1) : Round.At (marker.Place - 90, 1);
            var (dx, dy) = (away.X - Round.Center.X, away.Y - Round.Center.Y);
            var choices = new[] { (dx, dy), (-dy, dx), (dy, -dx), (-dx, -dy) }.Select (d =>
                new PointF (marker.Center.X + d.Item1 * (marker.Radius + 2 + size.Width / 2), marker.Center.Y + d.Item2 * (marker.Radius + 1 + size.Height / 2)))
                .Where (c => !placed.Exists (p => p.IntersectsWith (Around (c, size)))).ToList ();

            if (choices.Count == 0)
                return;

            var clear = choices.FindIndex (c => !marks.Exists (m => m != marker && m is MarkerMark { Visible: true } && m.Bounds.IntersectsWith (Around (c, size))));
            Place (text, choices[Math.Max (0, clear)], size, null, placed);
        }

        private void BuildRoundReferences ()
        {
            var round = Round!;

            foreach (var reference in chart.ValueAxis.References) {
                if (PartOf (reference) is { } part)
                    Add (reference, (-90, 360), (part.From * round.Radius, part.To * round.Radius), around: false);
            }

            foreach (var reference in chart.CategoryAxis.References) {
                if (reference is ChartReferenceLine line)
                    Add (reference, (AngleAt (line.Value), 0), (0, round.Radius), around: true);
                else if (reference is ChartReferenceBand band && band.From != band.To)
                    Add (reference, (AngleAt (Math.Min (band.From, band.To)), (float) Math.Min (360, Math.Abs (band.To - band.From) / circle.Length * 360)), (0, round.Radius), around: true);
            }

            void Add (ChartReference reference, (float Start, float Sweep) arc, (float Inner, float Outer) radii, bool around)
            {
                var corners = Enumerable.Range (0, 33).Select (i => round.At (arc.Start + arc.Sweep * i / 32, radii.Outer)).Append (round.At (arc.Start, radii.Inner)).ToArray ();
                var bounds = RectangleF.FromLTRB (corners.Min (p => p.X), corners.Min (p => p.Y), corners.Max (p => p.X), corners.Max (p => p.Y));
                references.Add (new ReferenceShape (reference, bounds, around, null, arc, radii));
            }
        }
    }
}
