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

        public override RectangleF Bounds { get; }

        // Stacked on another segment and not on the axis.
        public bool OnAnother { get; }

        public override PointF Anchor => new (Bounds.X + Bounds.Width / 2, Bounds.Y + Bounds.Height / 2);

        // The tolerance makes a zero or nearly zero bar, which has no area, possible to point at.
        public override bool Contains (PointF location, float tolerance)
            => location.X >= Bounds.Left - tolerance && location.X <= Bounds.Right + tolerance
                && location.Y >= Bounds.Top - tolerance && location.Y <= Bounds.Bottom + tolerance;
    }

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
        public float Floor { get; init; }   // what an area stands on here

        public override PointF Anchor => Center;

        public override RectangleF Bounds => new (Center.X - Radius, Center.Y - Radius, Radius * 2, Radius * 2);

        public override bool Contains (PointF location, float tolerance)
            => Distance (location, Center) <= Radius + tolerance;

        public static float Distance (PointF a, PointF b) => MathF.Sqrt ((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    internal sealed class SliceMark : ChartMark
    {
        public SliceMark (ChartSeries series, ChartPoint point, double value, double share, Color color, PointF center, float outerRadius, float innerRadius, float startAngle, float sweepAngle)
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
            var offset = (angle - StartAngle) % 360;

            return (offset < 0 ? offset + 360 : offset) <= SweepAngle;
        }
    }

    // An unbroken run of a line series. Beziers is null unless it is a spline.
    internal sealed record LineRun (ChartSeries Series, Color Color, PointF[] Points, PointF[]? Beziers);

    // An unbroken run of an area series: the edge along its values, and the one it stands on.
    internal sealed record AreaRun (ChartSeries Series, Color Color, PointF[] Upper, PointF[]? UpperBeziers, PointF[] Lower, PointF[]? LowerBeziers, bool Stacked);

    internal enum TextAnchor { Center, MiddleLeft, MiddleRight, TopCenter }

    // Text and where it goes: which point of the text sits at Location, and how it slopes there. On is the shape it is
    // written on, when its colour was chosen for that.
    internal sealed record ChartText (string Text, PointF Location, TextAnchor Anchor, SizeF Size, Color? Color = null, float Angle = 0, ChartMark? On = null);

    // Series is set when clicking the entry hides or shows it.
    internal sealed record LegendEntry (string Text, Color? Color, RectangleF Swatch, RectangleF TextBounds, ChartSeries? Series = null)
    {
        public bool IsOff => Series is { Visible: false };

        public RectangleF Bounds => Swatch.IsEmpty ? TextBounds : RectangleF.Union (Swatch, TextBounds);
    }
}
