using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Majorsilence.Forms.Charting.Layout
{
    // Histograms, the parts of boxes and prices, trends and heatmaps.
    internal sealed partial class ChartLayout
    {
        private readonly Dictionary<ChartSeries, List<(double Along, double Value)>> fits = [];

        private void BuildHistogram (ChartSeries series)
        {
            var side = SideOf (series);
            var floor = BaseOf (series);

            foreach (var (index, _, value) in UsablePoints (series)) {
                var point = series.Points[index];
                var (left, right, end) = (XPosition (point.UsableX!.Value), XPosition (point.UsableXEnd!.Value), ValuePosition (side, value));
                var bounds = new RectangleF (left, Math.Min (floor, end), right - left, Math.Abs (end - floor));
                marks.Add (new BarMark (series, point, value, null, point.Color.Or (SeriesColor (series)), bounds, onAnother: false) { Place = (left + right) / 2 });
            }
        }

        private BoxParts? BuildBox (ChartSeries series, ChartPoint point, RectangleF bounds)
        {
            float Down (double value) => ValuePosition (SideOf (series), value) - bounds.Y;

            if (series.ChartType == ChartSeriesType.BoxPlot) {
                var box = point.Box!;
                var outliers = box.Outliers.Where (v => v > 0 || SideOf (series).Scale is not LogScale).Select (Down).ToArray ();
                return new BoxParts (bounds.Height, Down (box.ThirdQuartile), Down (box.FirstQuartile), Down (box.Median), outliers);
            }

            if (!series.IsPrice)
                return null;

            var (open, _, _, close) = point.Prices!.Value;
            return new BoxParts (bounds.Height, Down (Math.Max (open, close)), Down (Math.Min (open, close)), null, [], Rose: close >= open);
        }

        // ── Trends ─────────────────────────────────────────────────────────────────────────────────

        // Places along the axis, as a reference line counts them, with the value of the trend at each.
        private List<(double Along, double Value)> FitTrend (ChartSeries series)
        {
            var points = UsablePoints (series).Select (p => (Along: x_values is null ? p.Slot + 0.5 : x_values[p.Slot], p.Value)).OrderBy (p => p.Along).ToList ();
            var trend = series.Trend!;
            List<(double Along, double Value)> result = [];

            if (trend.Type == ChartTrendType.MovingAverage) {
                for (var i = trend.Period - 1; i < points.Count; i++)
                    result.Add ((points[i].Along, points.GetRange (i - trend.Period + 1, trend.Period).Sum (p => p.Value / trend.Period)));
            } else if (FitLine (trend.Type == ChartTrendType.Exponential ? points.Where (p => p.Value > 0).Select (p => (p.Along, Math.Log (p.Value))).ToList () : points) is { } line) {
                // It bends when its values or the axis are not evenly spaced.
                var pieces = trend.Type == ChartTrendType.Exponential || SideOf (series).Axis.Logarithmic ? 40 : 1;

                for (var i = 0; i <= pieces; i++) {
                    var along = points[0].Along + (points[^1].Along - points[0].Along) * i / pieces;
                    var value = line.Middle + line.Slope * (along - line.Center);
                    result.Add ((along, trend.Type == ChartTrendType.Exponential ? Math.Exp (value) : value));
                }
            }

            result.RemoveAll (p => ChartPoint.Usable (p.Value) is null || (p.Value <= 0 && SideOf (series).Axis.Logarithmic));
            return result.Count > 1 ? result : [];
        }

        // By least squares, from the middle of the points: dates are large numbers, whose squares leave little precision for the differences.
        private static (double Center, double Middle, double Slope)? FitLine (List<(double Along, double Value)> points)
        {
            if (points.Count < 2)
                return null;

            var center = points.Average (p => p.Along);
            var middle = points.Sum (p => p.Value / points.Count);
            var spread = points.Sum (p => (p.Along - center) * (p.Along - center));

            return spread > 0 ? (center, middle, points.Sum (p => (p.Along - center) / spread * (p.Value - middle))) : null;
        }

        private void BuildTrends ()
        {
            foreach (var (series, points) in fits) {
                if (points.Count == 0)
                    continue;

                var side = SideOf (series);
                var line = points.Select (p => {
                    var (along, value) = (PlaceOnCategoryAxis (p.Along), ValuePosition (side, p.Value));
                    return Horizontal ? new PointF (value, along) : new PointF (along, value);
                }).ToArray ();

                trends.Add (new TrendShape (series, TrendColor (series), line, points[0].Value, points[^1].Value));
            }
        }

        // ── Heatmaps ───────────────────────────────────────────────────────────────────────────────

        private void BuildHeatmap (List<ChartSeries> rows, RectangleF area)
        {
            IsHeatmap = true;

            if (x_values is not null) {
                Message = "A heatmap needs a category axis.";
                PlotArea = area;
                return;
            }

            var values = rows.SelectMany (r => r.Points).Select (p => p.UsableValue).OfType<double> ().ToList ();
            var colors = new HeatColors (chart, LinearScale.Create (values.Min (), values.Max (), 4, chart.ColorScale.Minimum, chart.ColorScale.Maximum));
            area = BuildColorBar (area, colors);

            var outer = area;
            var names = chart.ValueAxis.Visible && !chart.Sparkline;
            var titled = names && chart.ValueAxis.Title.Length > 0;
            var sizes = rows.Select (r => Measure (r.Name)).ToList ();
            var widest = Math.Min (sizes.Max (s => s.Width), area.Width * 0.3f);

            if (titled)
                area = CutLeft (area, line_height + Gap);

            if (names && widest > 0)
                area = CutLeft (area, widest + Gap);

            BuildAxes (area, rows);

            if (PlotArea.Width < 1 || PlotArea.Height < 1)
                return;

            if (titled)
                ValueTitle = new ChartText (chart.ValueAxis.Title, new PointF (outer.X + line_height / 2, PlotArea.Y + PlotArea.Height / 2), TextAnchor.Center, new SizeF (PlotArea.Height, line_height), Angle: -90);

            var height = PlotArea.Height / rows.Count;
            var width = AxisLength / shown_categories;
            var every = (int) Math.Ceiling (line_height / height);

            for (var row = 0; row < rows.Count; row++) {
                var series = rows[row];
                var top = PlotArea.Y + row * height;

                if (names && row % every == 0 && series.Name.Length > 0)
                    value_labels.Add (new ChartText (series.Name, new PointF (PlotArea.X - Gap, top + height / 2), TextAnchor.MiddleRight, new SizeF (Math.Min (sizes[row].Width, widest), line_height)));

                for (var i = 0; i < series.Points.Count; i++) {
                    if (series.Points[i].UsableValue is not { } value)
                        continue;

                    var middle = SlotPosition (slots[series][i]);
                    var cell = new TrapezoidMark (series, series.Points[i], value, null, series.Points[i].Color.Or (colors.At (value)), new RectangleF (middle - width / 2, top, width, height), width, width) { Place = middle };
                    marks.Add (cell);

                    if (series.ShowLabels && LabelText (cell) is { Length: > 0 } text && Measure (text) is var size && size.Width + 4 <= width && size.Height <= height && PlotArea.Contains (Around (cell.Anchor, size)))
                        data_labels.Add (new ChartText (text, cell.Anchor, TextAnchor.Center, size, Contrast (cell.Color), On: cell));
                }
            }
        }

        // Which colour each value has.
        private sealed class HeatColors
        {
            private readonly Color low;
            private readonly Color middle;
            private readonly Color high;
            private readonly double? center;

            public HeatColors (Chart chart, AxisScale scale)
            {
                var chosen = chart.ColorScale;
                Scale = scale;
                center = chosen.Middle is { } m && ChartPoint.Usable (m) is not null ? m : null;
                high = chosen.HighColor.Or (chart.PaletteColor (0));
                middle = chosen.MiddleColor.Or (chart.FaintColor);
                low = chosen.LowColor.Or (center is null ? ChartPainter.Blend (chart.FaintColor, high, 0.08f) : chart.PaletteColor (1));
            }

            public AxisScale Scale { get; }

            public Color At (double value)
            {
                if (center is not { } from)
                    return ChartPainter.Blend (low, high, (float) Math.Clamp (Scale.Fraction (value), 0, 1));

                // As strong on one side as at the same distance on the other.
                var reach = Math.Max (Scale.Maximum - from, from - Scale.Minimum);
                return ChartPainter.Blend (middle, value < from ? low : high, reach > 0 ? (float) Math.Clamp (Math.Abs (value - from) / reach, 0, 1) : 0);
            }
        }

        // In place of the legend: what the colours mean.
        private RectangleF BuildColorBar (RectangleF area, HeatColors colors)
        {
            bottom_title_y = area.Bottom - line_height / 2;

            if (!chart.Legend.Visible || chart.Sparkline)
                return area;

            var scale = colors.Scale;
            var position = chart.Legend.Position;
            var vertical = position is ChartLegendPosition.Left or ChartLegendPosition.Right;
            var texts = scale.Ticks.Select (t => scale.Format (t, chart.ValueAxis.LabelFormat, percent: false)).ToArray ();
            var sizes = texts.Select (Measure).ToArray ();
            var widest = sizes.Select (s => s.Width).DefaultIfEmpty ().Max ();
            var thick = line_height * 0.7f;
            var length = Math.Min (240, (vertical ? area.Height : area.Width) * 0.7f);
            var across = vertical ? thick + Gap / 2 + widest : thick + 2 + line_height;

            var bar = position switch {
                ChartLegendPosition.Left => new RectangleF (area.X, area.Y + (area.Height - length) / 2, thick, length),
                ChartLegendPosition.Right => new RectangleF (area.Right - across, area.Y + (area.Height - length) / 2, thick, length),
                ChartLegendPosition.Top => new RectangleF (area.X + (area.Width - length) / 2, area.Y, length, thick),
                _ => new RectangleF (area.X + (area.Width - length) / 2, area.Bottom - across, length, thick),
            };

            // Every second one, or fewer, where they would run into each other.
            var room = length / Math.Max (1, texts.Length - 1);
            var every = Math.Max (1, (int) Math.Ceiling ((vertical ? line_height : widest + Gap) / room));
            var labels = new List<ChartText> ();

            for (var i = 0; i < texts.Length; i += every) {
                var along = (float) scale.Fraction (scale.Ticks[i]);
                labels.Add (vertical
                    ? new ChartText (texts[i], new PointF (bar.Right + Gap / 2, bar.Bottom - along * length), TextAnchor.MiddleLeft, sizes[i])
                    : new ChartText (texts[i], new PointF (bar.X + along * length, bar.Bottom + 2), TextAnchor.TopCenter, sizes[i]));
            }

            const int steps = 48;
            var shades = Enumerable.Range (0, steps).Select (i => colors.At (scale.ValueAt (i / (steps - 1.0)))).ToArray ();
            ColorBar = new ColorBar (bar, vertical, shades, [.. labels]);

            area = position switch {
                ChartLegendPosition.Left => CutLeft (area, across + 2 * Gap),
                ChartLegendPosition.Right => CutRight (area, across + 2 * Gap),
                ChartLegendPosition.Top => CutTop (area, across + Gap),
                _ => CutBottom (area, across + Gap),
            };

            bottom_title_y = area.Bottom - line_height / 2;
            return area;
        }
    }
}
