using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Majorsilence.Forms.Charting.Layout
{
    // Moves the shapes of one layout to where they are in the next. Axes and text are those of the next from the start, and so is
    // everything that is not painting: what is clicked or read out is never halfway.
    internal sealed class ChartTransition
    {
        // Where a shape starts from. Which members mean something depends on the shape.
        private readonly record struct Start (RectangleF Bounds, PointF Center, float Floor, float Radius, float Angle, float Sweep);

        private readonly record struct Run<T> (T Final, PointF[] Points, PointF[]? Beziers, PointF[] Lower, PointF[]? LowerBeziers);

        private readonly Start[] starts;
        private readonly List<Run<LineRun>> lines = [];
        private readonly List<Run<AreaRun>> areas = [];
        private readonly int[] bubbles;

        // Null when nothing moves. Without a layout to come from, everything grows from its axis.
        public static ChartTransition? Create (ChartLayout? from, ChartLayout to)
        {
            // Each moment has every shape of its own, so with very many the picture would fall behind.
            if (to.Marks.Count > ChartLayout.Many || from?.Marks.Count > ChartLayout.Many)
                return null;

            var transition = new ChartTransition (from, to, out var moves);
            return moves ? transition : null;
        }

        private ChartTransition (ChartLayout? from, ChartLayout to, out bool moves)
        {
            To = to;
            starts = new Start[to.Marks.Count];

            // Points are matched by name and not by object, because binding makes new ones each time.
            var before = from is null || from.NoAxes != to.NoAxes || from.Round is null != to.Round is null || from.Horizontal != to.Horizontal ? [] : Named (from).ToDictionary (n => n.Key, n => n.Mark);
            var joints = new Dictionary<(ChartSeries, PointF), Start> ();
            var index = new Dictionary<ChartMark, int> ();
            var angle = to.Marks.Count > 0 && to.Marks[0] is SliceMark first ? first.StartAngle : 0;
            ChartSeries? series = null;
            Start? previous = null;
            moves = false;

            foreach (var (key, mark) in Named (to)) {
                if (!ReferenceEquals (series, mark.Series)) {
                    series = mark.Series;
                    previous = null;
                }

                var i = index.Count;
                index[mark] = i;
                var end = Of (mark);

                if (before.TryGetValue (key, out var old) && old.GetType () == mark.GetType ())
                    previous = starts[i] = Of (old);
                else if (mark is MarkerMark && !series.IsScatter && series.ChartType != ChartSeriesType.PolarPoint && previous is { } last)
                    starts[i] = last with { Radius = end.Radius };   // a line gets longer from the end it had
                else
                    starts[i] = New (mark, end, to, all: before.Count == 0, angle);

                moves |= starts[i] != end;

                if (mark is MarkerMark marker)
                    joints[(series, marker.Center)] = starts[i];
            }

            bubbles = to.Bubbles.Select (b => index[b]).ToArray ();

            foreach (var line in to.Lines) {
                var stepped = line.Series.ChartType == ChartSeriesType.StepLine;
                var points = Starts (line.Series, stepped ? line.Points.Where ((_, i) => i % 2 == 0) : line.Points);
                lines.Add (new (line, stepped ? ChartLayout.Steps (points) : points, line.Beziers is null ? null : Curve (points), [], null));
            }

            foreach (var area in to.Areas) {
                var points = Starts (area.Series, area.Upper);
                var lower = to.Round is not null ? area.Lower : area.Upper.Select ((p, i) => new PointF (points[i].X, joints[(area.Series, p)].Floor)).ToArray ();
                areas.Add (new (area, points, area.UpperBeziers is null ? null : Curve (points), lower, area.LowerBeziers is null ? null : Curve (lower)));
            }

            PointF[] Starts (ChartSeries of, IEnumerable<PointF> ends) => ends.Select (p => joints[(of, p)].Center).ToArray ();
        }

        public ChartLayout To { get; }

        // 0 is where everything starts, 1 where it ends.
        public ChartLayout At (float t)
        {
            if (t >= 1)
                return To;

            var marks = To.Marks.Select ((mark, i) => Between (starts[i], mark, t)).ToList ();

            return To.With (
                marks,
                lines.Select (l => l.Final with { Points = Between (l.Points, l.Final.Points, t), Beziers = BetweenCurves (l.Beziers, l.Final.Beziers, t) }).ToList (),
                areas.Select (a => a.Final with {
                    Upper = Between (a.Points, a.Final.Upper, t),
                    UpperBeziers = BetweenCurves (a.Beziers, a.Final.UpperBeziers, t),
                    Lower = Between (a.Lower, a.Final.Lower, t),
                    LowerBeziers = BetweenCurves (a.LowerBeziers, a.Final.LowerBeziers, t),
                }).ToList (),
                bubbles.Select (i => (MarkerMark) marks[i]).ToList ());
        }

        // The points of a scatter chart have no names, so they are matched by their order.
        private static IEnumerable<((ChartSeries, string, int) Key, ChartMark Mark)> Named (ChartLayout layout)
        {
            var seen = new Dictionary<(ChartSeries, string), int> ();

            foreach (var mark in layout.Marks) {
                var name = mark.Series.IsScatter ? string.Empty : ChartLayout.NameOf (mark);
                var count = seen.GetValueOrDefault ((mark.Series, name));
                seen[(mark.Series, name)] = count + 1;
                yield return ((mark.Series, name, count), mark);
            }
        }

        private static Start Of (ChartMark mark) => mark switch {
            BarMark bar => new Start (bar.Bounds, default, 0, 0, 0, 0),
            MarkerMark marker => new Start (default, marker.Center, marker.Floor, marker.Radius, 0, 0),
            SliceMark slice => new Start (default, slice.Center, slice.InnerRadius, slice.OuterRadius, slice.StartAngle, slice.SweepAngle),
            TrapezoidMark shape => new Start (shape.Bounds, default, shape.TopWidth, shape.BottomWidth, 0, 0),
            _ => default,
        };

        // Bars and lines grow from what they stand on, circles from their centre, and slices open like a fan. When everything is
        // new, a stack grows as a whole: each part from its own place would leave gaps between them.
        private static Start New (ChartMark mark, Start end, ChartLayout to, bool all, float angle)
        {
            var r = end.Bounds;

            switch (mark) {
                case BarMark when to.Horizontal:
                    // A dumbbell is never shorter than its dots.
                    var least = mark.Series.ChartType == ChartSeriesType.Dumbbell ? r.Height : 0;
                    return end with { Bounds = new RectangleF (all && !mark.Series.IsFloating ? to.BaseOf (mark.Series) : mark.Rises ? r.X : r.Right - least, r.Y, least, r.Height) };
                case BarMark:
                    return end with { Bounds = new RectangleF (r.X, all && !mark.Series.IsFloating ? to.BaseOf (mark.Series) : mark.Rises ? r.Bottom : r.Y, r.Width, 0) };
                case TrapezoidMark:
                    return end with { Floor = 0, Radius = 0 };
                case MarkerMark when mark.Series.IsScatter || mark.Series.ChartType == ChartSeriesType.PolarPoint:
                    return end with { Radius = 0 };
                case MarkerMark when to.Round is { } round:
                    return end with { Center = round.Center };
                case MarkerMark:
                    var floor = all && !mark.Series.IsFloating ? to.BaseOf (mark.Series) : end.Floor;
                    return end with { Center = new PointF (end.Center.X, floor), Floor = floor };
                default:
                    return end with { Angle = all ? angle : end.Angle, Sweep = 0 };
            }
        }

        private static ChartMark Between (Start start, ChartMark mark, float t) => mark switch {
            BarMark bar => new BarMark (bar, Between (start.Bounds, bar.Bounds, t)),
            MarkerMark marker => new MarkerMark (marker.Series, marker.Point, marker.Value, marker.Share, marker.Color, Between (start.Center, marker.Center, t), Between (start.Radius, marker.Radius, t), marker.Visible) {
                Place = marker.Place, Floor = Between (start.Floor, marker.Floor, t), Low = marker.Low,
            },
            SliceMark slice => new SliceMark (slice.Series, slice.Point, slice.Value, slice.Share, slice.Color, slice.Center, slice.OuterRadius, slice.InnerRadius,
                Between (start.Angle, slice.StartAngle, t), Between (start.Sweep, slice.SweepAngle, t)) { Track = slice.Track },
            TrapezoidMark shape => new TrapezoidMark (shape.Series, shape.Point, shape.Value, shape.Share, shape.Color, Between (start.Bounds, shape.Bounds, t),
                Between (start.Floor, shape.TopWidth, t), Between (start.Radius, shape.BottomWidth, t)),
            _ => mark,
        };

        private static float Between (float a, float b, float t) => a + (b - a) * t;

        private static PointF Between (PointF a, PointF b, float t) => new (Between (a.X, b.X, t), Between (a.Y, b.Y, t));

        private static RectangleF Between (RectangleF a, RectangleF b, float t)
            => new (Between (a.X, b.X, t), Between (a.Y, b.Y, t), Between (a.Width, b.Width, t), Between (a.Height, b.Height, t));

        private static PointF[] Between (PointF[] a, PointF[] b, float t) => b.Select ((p, i) => Between (a[i], p, t)).ToArray ();

        private static PointF[]? BetweenCurves (PointF[]? a, PointF[]? b, float t) => a is null || b is null ? null : Between (a, b, t);

        // Where points start at one place a curve cannot pass through them, so it starts as straight pieces.
        private static PointF[] Curve (PointF[] points)
        {
            if (ChartLayout.Smooth (points) is { } curve)
                return curve;

            var result = new PointF[3 * points.Length - 2];
            result[0] = points[0];

            for (var i = 0; i + 1 < points.Length; i++) {
                result[3 * i + 1] = Between (points[i], points[i + 1], 1 / 3f);
                result[3 * i + 2] = Between (points[i], points[i + 1], 2 / 3f);
                result[3 * i + 3] = points[i + 1];
            }

            return result;
        }
    }
}
