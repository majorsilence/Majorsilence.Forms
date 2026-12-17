using System;
using System.Drawing;

namespace Majorsilence.Forms.Charting.Layout
{
    // The drawn shape of one data point, in logical units from the chart's top left corner. Painting, hit-testing
    // and tests all read these, so what is clicked cannot disagree with what is drawn.
    internal abstract class ChartMark
    {
        protected ChartMark (ChartSeries series, ChartPoint point, double value, double? share, Color color)
        {
            Series = series;
            Point = point;
            Value = value;
            Share = share;
            Color = color;
        }

        public ChartSeries Series { get; }
        public ChartPoint Point { get; }
        public double Value { get; }
        public double? Share { get; }   // 0 to 1; null for a line or marker, which is not a part of anything
        public Color Color { get; }
        public float Place { get; init; }   // along the axis, the same for every series; unused by slices
        public double? Low { get; init; }   // the other end, for a range
        public bool Hidden { get; set; }   // not drawn, because others that are cover it; it can still be pointed at
        public (float Low, float High)? Error { get; init; }   // the ends of its error bar, along the value axis

        // Which way it goes from where it starts.
        public virtual bool Rises => Low is { } low ? Value >= low : Value >= 0;

        // Where a tooltip points.
        public abstract PointF Anchor { get; }

        // The box around the shape.
        public abstract RectangleF Bounds { get; }

        public abstract bool Contains (PointF location, float tolerance);
    }

    internal sealed class BarMark : ChartMark
    {
        public BarMark (ChartSeries series, ChartPoint point, double value, double? share, Color color, RectangleF bounds, bool onAnother)
            : base (series, point, value, share, color)
        {
            Bounds = bounds;
            OnAnother = onAnother;
        }

        // The same bar somewhere else.
        public BarMark (BarMark bar, RectangleF bounds) : this (bar.Series, bar.Point, bar.Value, bar.Share, bar.Color, bounds, bar.OnAnother)
        {
            Place = bar.Place;
            Low = bar.Low;
            Bullet = bar.Bullet;
            Box = bar.Box;
        }

        public override RectangleF Bounds { get; }

        public BulletParts? Bullet { get; init; }

        public BoxParts? Box { get; init; }

        // Labels go above it, whatever is in it.
        public override bool Rises => Box is not null || base.Rises;

        // From the top of the bar, which can be shorter while it grows.
        public float PlaceOf (float distance) => Bounds.Y + (Box!.Length > 0 ? distance * Bounds.Height / Box.Length : 0);

        // Stacked on another segment and not on the axis.
        public bool OnAnother { get; }

        public override PointF Anchor => new (Bounds.X + Bounds.Width / 2, Bounds.Y + Bounds.Height / 2);

        // The tolerance makes a zero or nearly zero bar, which has no area, possible to point at.
        public override bool Contains (PointF location, float tolerance)
            => Within (Reach, location, tolerance) || (Bullet is { } bullet && Within (bullet.Reach, location, tolerance));

        // With what sticks out of it.
        public RectangleF Reach {
            get {
                var reach = Bounds;

                foreach (var at in Box?.Outliers ?? [])
                    reach = RectangleF.Union (reach, new RectangleF (Bounds.X, PlaceOf (at), Bounds.Width, 0));

                return reach;
            }
        }

        private static bool Within (RectangleF r, PointF location, float tolerance)
            => location.X >= r.Left - tolerance && location.X <= r.Right + tolerance && location.Y >= r.Top - tolerance && location.Y <= r.Bottom + tolerance;
    }

    // What is around a bullet's bar: the shaded ranges, the widest first, its target, and the box around all of it.
    internal sealed record BulletParts (RectangleF[] Ranges, RectangleF? Target, RectangleF Reach);

    // What is drawn within the bar of a box plot or a price, as distances down from its top: the ends of the box, and the median or, for prices, none. Rose is
    // whether the price did. Length is that of the whole bar.
    internal sealed record BoxParts (float Length, float Top, float Bottom, float? Middle, float[] Outliers, bool Rose = false);

    internal sealed class MarkerMark : ChartMark
    {
        public MarkerMark (ChartSeries series, ChartPoint point, double value, double? share, Color color, PointF center, float radius, bool visible)
            : base (series, point, value, share, color)
        {
            Center = center;
            Radius = radius;
            Visible = visible;
        }

        public PointF Center { get; }
        public float Radius { get; }
        public bool Visible { get; }
        public float Floor { get; init; }   // what an area stands on here; for a range, its low end

        public PointF LowCenter => new (Center.X, Floor);

        public override PointF Anchor => Center;

        public override RectangleF Bounds => new (Center.X - Radius, Center.Y - Radius, Radius * 2, Radius * 2);

        public override bool Contains (PointF location, float tolerance)
            => DistanceTo (location) <= Radius + tolerance;

        public float DistanceTo (PointF location)
            => Low is null ? Distance (location, Center) : Math.Min (Distance (location, Center), Distance (location, LowCenter));

        public static float Distance (PointF a, PointF b) => MathF.Sqrt ((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    internal sealed class SliceMark : ChartMark
    {
        public SliceMark (ChartSeries series, ChartPoint point, double value, double? share, Color color, PointF center, float outerRadius, float innerRadius, float startAngle, float sweepAngle)
            : base (series, point, value, share, color)
        {
            Center = center;
            OuterRadius = outerRadius;
            InnerRadius = innerRadius;
            StartAngle = startAngle;
            SweepAngle = sweepAngle;
        }

        public PointF Center { get; }
        public float OuterRadius { get; }
        public float InnerRadius { get; }
        public float StartAngle { get; }   // as GDI+ measures it: degrees clockwise from three o'clock
        public float SweepAngle { get; }
        public (float Start, float Sweep)? Track { get; init; }   // what a gauge could fill, all of which can be pointed at

        public override PointF Anchor => At (InnerRadius > 0 ? (InnerRadius + OuterRadius) / 2 : OuterRadius * 0.62f);

        public override RectangleF Bounds {
            get {
                using var path = ChartPainter.SlicePath (this);
                return path.GetBounds ();
            }
        }

        // The point at the given distance from the centre, along the middle of the slice.
        public PointF At (float distance)
        {
            var angle = (StartAngle + SweepAngle / 2) * MathF.PI / 180;
            return new PointF (Center.X + distance * MathF.Cos (angle), Center.Y + distance * MathF.Sin (angle));
        }

        public override bool Contains (PointF location, float tolerance)
        {
            var distance = MarkerMark.Distance (location, Center);

            if (distance > OuterRadius || distance < InnerRadius)
                return false;

            var angle = MathF.Atan2 (location.Y - Center.Y, location.X - Center.X) * 180 / MathF.PI;
            var (start, sweep) = Track ?? (StartAngle, SweepAngle);
            var offset = (angle - start) % 360;

            return (offset < 0 ? offset + 360 : offset) <= sweep;
        }
    }

    // A level top and bottom, each as wide as it likes, about one middle: a stage of a funnel, a layer of a pyramid, or a rectangle.
    internal sealed class TrapezoidMark : ChartMark
    {
        private readonly RectangleF box;

        public TrapezoidMark (ChartSeries series, ChartPoint point, double value, double? share, Color color, RectangleF box, float topWidth, float bottomWidth)
            : base (series, point, value, share, color)
        {
            this.box = box;
            TopWidth = topWidth;
            BottomWidth = bottomWidth;
        }

        public float TopWidth { get; }
        public float BottomWidth { get; }

        private float Middle => box.X + box.Width / 2;

        public PointF[] Corners => [
            new (Middle - TopWidth / 2, box.Top), new (Middle + TopWidth / 2, box.Top),
            new (Middle + BottomWidth / 2, box.Bottom), new (Middle - BottomWidth / 2, box.Bottom),
        ];

        public override PointF Anchor => new (Middle, box.Y + box.Height / 2);

        public override RectangleF Bounds {
            get {
                var width = Math.Max (TopWidth, BottomWidth);
                return new RectangleF (Middle - width / 2, box.Y, width, box.Height);
            }
        }

        public float WidthAt (float y) => box.Height > 0 ? TopWidth + (BottomWidth - TopWidth) * (y - box.Y) / box.Height : TopWidth;

        public override bool Contains (PointF location, float tolerance)
            => location.Y >= box.Top && location.Y <= box.Bottom && Math.Abs (location.X - Middle) <= WidthAt (location.Y) / 2 + tolerance;
    }

    // A note: its box, each line of its text, what it points at, and where on the box the line to that starts. Mark is the point it is about.
    internal sealed record AnnotationShape (ChartAnnotation Annotation, RectangleF Box, ChartText[] Lines, PointF Target, PointF Start, ChartMark? Mark);

    // The unfilled arcs of a radial gauge, and where its scale is.
    internal sealed record GaugeParts (PointF Center, float Start, float Sweep, float Radius, float ZoneWidth, (float Outer, float Inner)[] Rings);

    // The grid of a radar or polar chart. Angles are as GDI+ measures them. Sides is how many corners a ring has, or 0 for a circle.
    internal sealed record RoundPlot (PointF Center, float Radius, int Sides, float[] Spokes, float[] Rings)
    {
        public PointF At (float angle, float distance)
        {
            var (sin, cos) = MathF.SinCos (angle * MathF.PI / 180);
            return new PointF (Center.X + distance * cos, Center.Y + distance * sin);
        }

        // In degrees from the top, which is where the first category and an angle of zero are.
        public float Turn (PointF location) => Normal (MathF.Atan2 (location.Y - Center.Y, location.X - Center.X) * 180 / MathF.PI + 90);

        public static float Normal (float turn) => (turn % 360 + 360) % 360;

        public static float Apart (float a, float b) => Math.Abs (Normal (a - b + 180) - 180);
    }

    // A trend, and the values at its ends.
    internal sealed record TrendShape (ChartSeries Series, Color Color, PointF[] Points, double First, double Last);

    // What the colours of a heatmap mean: a strip of them, and the values along it.
    internal sealed record ColorBar (RectangleF Bounds, bool Vertical, Color[] Colors, ChartText[] Labels);

    // An unbroken run of a line series. Beziers is null unless it is a spline.
    internal sealed record LineRun (ChartSeries Series, Color Color, PointF[] Points, PointF[]? Beziers);

    // An unbroken run of an area series: the edge along its values, and the one it stands on.
    internal sealed record AreaRun (ChartSeries Series, Color Color, PointF[] Upper, PointF[]? UpperBeziers, PointF[] Lower, PointF[]? LowerBeziers, bool Stacked);

    // A reference line, or a band, in the plot. A line has no size in one direction.
    // On a radial gauge it is an arc, which for a line has no length. On a radar or polar chart it is that between two distances from the centre.
    internal sealed record ReferenceShape (ChartReference Reference, RectangleF Bounds, bool Vertical, ChartText? Label, (float Start, float Sweep)? Arc = null, (float Inner, float Outer)? Radii = null);

    internal enum TextAnchor { Center, MiddleLeft, MiddleRight, TopCenter }

    // Headline is for the large font. Text and where it goes: which point of the text sits at Location, and how it slopes there. On is the shape it is
    // written on, when its colour was chosen for that.
    internal sealed record ChartText (string Text, PointF Location, TextAnchor Anchor, SizeF Size, Color? Color = null, float Angle = 0, ChartMark? On = null, bool Headline = false);

    internal readonly record struct LegendItem (string Text, Color Color, ChartSeries? Series = null, ChartTrend? Trend = null);

    // Series is set when clicking the entry hides or shows it, and Trend when it is for one, whose swatch is a line.
    internal sealed record LegendEntry (string Text, Color? Color, RectangleF Swatch, RectangleF TextBounds, ChartSeries? Series = null, ChartTrend? Trend = null)
    {
        public bool IsOff => Series is { Visible: false };

        public RectangleF Bounds => Swatch.IsEmpty ? TextBounds : RectangleF.Union (Swatch, TextBounds);
    }
}
