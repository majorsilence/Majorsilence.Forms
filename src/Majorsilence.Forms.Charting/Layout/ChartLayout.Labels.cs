using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Majorsilence.Forms.Charting.Layout
{
    // The labels of a pie, and annotations.
    internal sealed partial class ChartLayout
    {
        // Where the labels of a pie go: in the slice if it fits there, and otherwise beside it. Where those beside it would overlap, all on
        // that side are moved apart, with a line from each to its slice.
        private sealed class SliceLabels
        {
            private sealed record Label (SliceMark Slice, string Text, SizeF Size, PointF Center, bool Right, PointF? Elbow = null);

            private readonly ChartLayout layout;
            private readonly RectangleF area;
            private readonly PointF center;
            private readonly float radius;
            private readonly List<Label> inside = [];
            private List<Label> beside = [];

            public SliceLabels (ChartLayout layout, RectangleF area, PointF center, float radius)
            {
                this.layout = layout;
                this.area = area;
                this.center = center;
                this.radius = radius;

                foreach (var slice in layout.marks.Cast<SliceMark> ()) {
                    var text = LabelText (slice);

                    if (text.Length == 0)
                        continue;

                    var size = layout.Measure (text);
                    var edge = slice.At (radius + 3);
                    var direction = slice.At (radius + 4);
                    var right = direction.X - center.X > -0.01f;

                    if (Fits (slice, size))
                        inside.Add (new Label (slice, text, size, slice.Anchor, right));
                    else
                        beside.Add (new Label (slice, text, size, new PointF (edge.X + (direction.X - edge.X) * size.Width / 2, edge.Y + (direction.Y - edge.Y) * size.Height / 2), right));
                }

                var crowded = Overlapping (beside);

                if (crowded.Count > 0)
                    beside = Share (beside, Settle (beside, crowded));

                Overflow = beside.Select (OverflowOf).DefaultIfEmpty ().Max ();
            }

            // How far the longest is past the side of the chart.
            public float Overflow { get; }

            private float OverflowOf (Label label) => Math.Max (area.Left - (label.Center.X - label.Size.Width / 2), label.Center.X + label.Size.Width / 2 - area.Right);

            // Which sides have a label that overlaps another.
            private static HashSet<bool> Overlapping (List<Label> labels)
            {
                var sides = new HashSet<bool> ();

                for (var i = 0; i < labels.Count; i++) {
                    for (var j = i + 1; j < labels.Count; j++) {
                        if (Around (labels[i].Center, labels[i].Size).IntersectsWith (Around (labels[j].Center, labels[j].Size))) {
                            sides.Add (labels[i].Right);
                            sides.Add (labels[j].Right);
                        }
                    }
                }

                return sides;
            }

            private List<Label> Settle (List<Label> all, HashSet<bool> crowded)
            {
                var settled = all.Where (l => !crowded.Contains (l.Right)).ToList ();

                foreach (var right in crowded)
                    settled.AddRange (Spread (all, right, settled));

                // A side that had room can still reach over the middle into what has moved.
                return crowded.Count == 1 && Overlapping (settled).Count > 0 ? Settle (all, [true, false]) : settled;
            }

            // Small slices are often all just before the top, with more labels than have room on that side. Those nearest to the top, or the
            // bottom, then go to the other: as few of them as let the most be shown.
            private List<Label> Share (List<Label> all, List<Label> settled)
            {
                foreach (var (right, top) in new[] { (false, true), (true, true), (false, false), (true, false) }) {
                    if (!all.Exists (l => IsAt (l) && !settled.Exists (s => s.Slice == l.Slice)))
                        continue;

                    var nearest = all.Where (IsAt).OrderBy (l => Math.Abs (l.Slice.At (radius).X - center.X)).Select (l => l.Slice).ToList ();
                    var from = all;

                    for (var count = 1; count <= nearest.Count && settled.Count < all.Count; count++) {
                        var moved = nearest.Take (count).ToHashSet ();
                        var shared = from.ConvertAll (l => moved.Contains (l.Slice) ? l with { Right = !right } : l);
                        var result = Settle (shared, [true, false]);

                        if (result.Count > settled.Count)
                            (all, settled) = (shared, result);
                    }

                    // Within a sixth of a turn of the top or bottom.
                    bool IsAt (Label label)
                    {
                        var at = label.Slice.At (radius);
                        return label.Right == right && at.Y < center.Y == top && Math.Abs (at.X - center.X) < radius * 0.87f;
                    }
                }

                return settled;
            }

            // How far around from the top, the way that the labels of its side go. One from the other side is before the top or after the bottom.
            private float AngleOf (Label label)
            {
                var at = label.Slice.At (radius);
                var angle = MathF.Atan2 ((at.X - center.X) * (label.Right ? 1 : -1), center.Y - at.Y);
                return angle < -MathF.PI / 2 ? angle + 2 * MathF.PI : angle;
            }

            private List<Label> Spread (List<Label> all, bool right, List<Label> others)
            {
                var height = layout.line_height;

                // When there is no room for all, the smallest slices go without.
                var labels = all.Where (l => l.Right == right).OrderByDescending (l => l.Slice.Share).Take ((int) (area.Height / height))
                    .OrderBy (AngleOf).ToList ();
                var tops = Apart (labels.Select (l => l.Center.Y - height / 2).ToArray (), height, area.Top, area.Bottom);

                // Those moved down from the last one up, and then those moved up from the first one down: each before the ones whose lines
                // go past it, which then have to go around.
                var down = Enumerable.Range (0, labels.Count).Where (i => IsDown (i)).Reverse ();
                var done = new List<Label> ();

                foreach (var i in down.Concat (Enumerable.Range (0, labels.Count).Where (i => !IsDown (i)))) {
                    if (PlaceBeside (labels[i], tops[i] + height / 2, others.Concat (done).ToList ()) is { } placed)
                        done.Add (placed);
                }

                return done;

                // At the same height above the middle of the pie is further around it, the same way as down.
                bool IsDown (int i)
                {
                    var (wanted, y) = (labels[i].Center.Y, tops[i] + height / 2);
                    return Math.Abs (y - wanted) < height / 2 ? wanted < center.Y : y > wanted;
                }
            }

            // Null when there is no way to it that is clear, which is rare: no label is better than one that cannot be told from the next.
            private Label? PlaceBeside (Label label, float y, List<Label> done)
            {
                var side = label.Right ? 1 : -1;

                // Against the circle, at the corner of the text that is nearest to it.
                var away = Math.Max (0, Math.Abs (y - center.Y) - label.Size.Height / 2);
                var reach = radius + Gap;
                var circle = (away < reach ? MathF.Sqrt (reach * reach - away * away) : 0) + Gap;

                // Bent further out, or further away, until its line is clear of the pie and of the others.
                for (var further = 0; further <= 60; further += 4) {
                    for (var bend = Gap / 2; bend <= layout.line_height + Gap; bend += 1) {
                        // Never back over its own bend.
                        var elbow = label.Slice.At (radius + bend);
                        var near = Math.Max (circle, side * (elbow.X - center.X) + Gap / 2);
                        var placed = label with { Center = new PointF (center.X + side * (near + further + label.Size.Width / 2), y), Elbow = elbow };

                        if (IsClear (placed, done))
                            return placed;
                    }
                }

                return null;
            }

            private PointF[] LineOf (Label label) => [label.Slice.At (radius), label.Elbow!.Value,
                new PointF (label.Center.X + (label.Right ? -1 : 1) * (label.Size.Width / 2 + 1), label.Center.Y)];

            private bool IsClear (Label label, List<Label> done)
            {
                var line = LineOf (label);

                if (DistanceTo (center, line[1], line[2]) < radius + 1)
                    return false;

                var box = Around (label.Center, label.Size);

                return !done.Exists (other => {
                    if (RectangleF.Inflate (box, -0.1f, -0.1f).IntersectsWith (Around (other.Center, other.Size)) || Through (line, Around (other.Center, other.Size)))
                        return true;

                    if (other.Elbow is null)
                        return false;

                    var theirs = LineOf (other);
                    return Meet (line[0], line[1], theirs[1], theirs[2]) || Meet (line[1], line[2], theirs[0], theirs[1]) || Meet (line[1], line[2], theirs[1], theirs[2])
                        || Through (theirs, box);
                });
            }

            // What goes through a rectangle, or into it at a corner, crosses one of its diagonals.
            private static bool Through (PointF[] line, RectangleF r) => r.Contains (line[1]) || Enters (line[0], line[1], r) || Enters (line[1], line[2], r);

            private static bool Enters (PointF a, PointF b, RectangleF r)
                => Meet (a, b, new PointF (r.Left, r.Top), new PointF (r.Right, r.Bottom)) || Meet (a, b, new PointF (r.Left, r.Bottom), new PointF (r.Right, r.Top));

            private static bool Meet (PointF a, PointF b, PointF c, PointF d)
            {
                return Turn (a, b, c) * Turn (a, b, d) <= 0 && Turn (c, d, a) * Turn (c, d, b) <= 0;

                static float Turn (PointF a, PointF b, PointF c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            }

            private static float DistanceTo (PointF point, PointF a, PointF b)
            {
                var (dx, dy) = (b.X - a.X, b.Y - a.Y);
                var length = dx * dx + dy * dy;
                var along = length > 0 ? Math.Clamp (((point.X - a.X) * dx + (point.Y - a.Y) * dy) / length, 0, 1) : 0;
                return MarkerMark.Distance (point, new PointF (a.X + along * dx, a.Y + along * dy));
            }

            // Adds them to the layout.
            public void Keep ()
            {
                foreach (var label in inside)
                    layout.data_labels.Add (new ChartText (label.Text, label.Center, TextAnchor.Center, label.Size, Contrast (label.Slice.Color), On: label.Slice));

                foreach (var label in beside) {
                    var (at, size) = (label.Center, label.Size);

                    if (OverflowOf (label) is > 1 and var over) {
                        // A name can be shortened, but part of a number is a wrong one.
                        if (label.Slice.Series.LabelContent != ChartLabelContent.Category || size.Width - over < layout.line_height * 2)
                            continue;

                        size.Width -= over;
                        at.X += label.Right ? -over / 2 : over / 2;
                    }

                    layout.data_labels.Add (new ChartText (label.Text, at, TextAnchor.Center, size));

                    if (label.Elbow is not null)
                        layout.connectors.Add (LineOf (label));
                }
            }
        }

        // Moves things of one height apart by as little as possible, within limits that have room for them. Those that would overlap become
        // one block, in the middle of where they wanted to be.
        internal static float[] Apart (float[] tops, float height, float least, float most)
        {
            var blocks = new List<(float Sum, int Count)> ();

            for (var i = 0; i < tops.Length; i++) {
                // Less the space of those before it, so that touching is equal.
                blocks.Add ((tops[i] - i * height, 1));

                while (blocks.Count > 1 && blocks[^2].Sum / blocks[^2].Count > blocks[^1].Sum / blocks[^1].Count) {
                    var last = blocks[^1];
                    blocks.RemoveAt (blocks.Count - 1);
                    blocks[^1] = (blocks[^1].Sum + last.Sum, blocks[^1].Count + last.Count);
                }
            }

            var highest = Math.Max (least, most - tops.Length * height);
            return blocks.SelectMany (b => Enumerable.Repeat (Math.Clamp (b.Sum / b.Count, least, highest), b.Count)).Select ((top, i) => top + i * height).ToArray ();
        }

        // ── Annotations ────────────────────────────────────────────────────────────────────────────

        private void BuildAnnotations ()
        {
            if (chart.Annotations.Count == 0 || PlotArea.Width < 1 || PlotArea.Height < 1)
                return;

            var placed = data_labels.Concat (center_texts).Concat (references.Select (r => r.Label).OfType<ChartText> ()).Select (l => Around (l.Location, l.Size)).ToList ();

            var shown = new List<(ChartAnnotation Annotation, ChartMark? Mark, PointF Target)> ();

            foreach (var annotation in chart.Annotations) {
                var mark = annotation.Point is null ? null : marks.Find (m => ReferenceEquals (m.Point, annotation.Point));

                if (annotation.Text.Length > 0 && TargetOf (annotation, mark) is { } at)
                    shown.Add ((annotation, mark, at));
            }

            // None covers what another is about.
            placed.AddRange (shown.Select (s => Around (s.Target, new SizeF (8, 8))));

            foreach (var (annotation, mark, target) in shown) {
                var lines = annotation.Text.Replace ("\r", "", StringComparison.Ordinal).Split ('\n');
                var sizes = lines.Select (l => Measure (l.Length == 0 ? " " : l)).ToArray ();
                var size = new SizeF (Math.Min (sizes.Max (s => s.Width) + 10, PlotArea.Width), lines.Length * line_height + 4);
                var box = annotation.Offset.IsEmpty ? FindRoom (target, size, placed) : Around (target + annotation.Offset, size);
                placed.Add (box);

                var texts = lines.Select ((line, i) => new ChartText (line, new PointF (box.X + box.Width / 2, box.Y + 2 + (i + 0.5f) * line_height), TextAnchor.Center,
                    new SizeF (Math.Min (sizes[i].Width, box.Width - 4), line_height))).ToArray ();
                var start = new PointF (Math.Clamp (target.X, box.Left, box.Right), Math.Clamp (target.Y, box.Top, box.Bottom));
                annotations.Add (new AnnotationShape (annotation, box, texts, target, start, mark));
            }
        }

        // What it points at, or null when that is not shown.
        private PointF? TargetOf (ChartAnnotation annotation, ChartMark? mark)
        {
            PointF target;

            if (mark is BarMark bar) {
                // The end of the bar, or where it leaves the plot.
                var seen = RectangleF.Intersect (bar.Bounds, RectangleF.Inflate (PlotArea, 0.5f, 0.5f));

                if (seen.IsEmpty && !IsInView (bar.Anchor))
                    return null;

                var r = bar.Bounds;
                target = Horizontal ? new PointF (bar.Rises ? r.Right : r.Left, r.Y + r.Height / 2) : new PointF (r.X + r.Width / 2, bar.Rises ? r.Top : r.Bottom);
                return new PointF (Math.Clamp (target.X, PlotArea.Left, PlotArea.Right), Math.Clamp (target.Y, PlotArea.Top, PlotArea.Bottom));
            }

            if (mark is SliceMark slice)
                target = slice.At (slice.OuterRadius - 4);   // near the rim, as the middle has the label
            else if (mark is not null) {
                target = mark.Anchor;

                // Beside its label, not in it.
                if (data_labels.Find (l => ReferenceEquals (l.On, mark)) is { } label && Around (label.Location, label.Size).Contains (target))
                    target.Y = label.Location.Y + label.Size.Height / 2 + 4;
            }
            else {
                var side = annotation.UseSecondaryAxis ? secondary : primary;

                if (annotation.Point is not null || NoAxes || side.Scale is null || (side.Axis.Logarithmic && annotation.Y <= 0))
                    return null;

                if (Round is { } round)
                    target = round.At (AngleAt (annotation.X), DistanceOf (annotation.Y));
                else {
                    var (along, value) = (PlaceOnCategoryAxis (annotation.X), ValuePosition (side, annotation.Y));
                    target = Horizontal ? new PointF (value, along) : new PointF (along, value);
                }
            }

            return NoAxes || IsInView (target) ? target : null;
        }

        // Around the target, nearest first: the place in the plot that covers the least, where text counts for much more than data.
        private RectangleF FindRoom (PointF target, SizeF size, List<RectangleF> placed)
        {
            RectangleF best = default;
            var least = int.MaxValue;

            foreach (var away in new[] { 12, 28, 52, 84 }) {
                foreach (var (dx, dy) in new[] { (1, -1), (-1, -1), (0, -1), (1, 0), (-1, 0), (1, 1), (-1, 1), (0, 1) }) {
                    var box = Around (new PointF (target.X + dx * (away + size.Width / 2), target.Y + dy * (away + size.Height / 2)), size);

                    if (!RectangleF.Inflate (PlotArea, 0.5f, 0.5f).Contains (box))
                        continue;

                    var covered = 10 * placed.Count (p => p.IntersectsWith (box))
                        + marks.Count (m => m.Bounds.IntersectsWith (box)) + lines.Count (l => Crosses (l.Points, box));

                    if (covered < least)
                        (best, least) = (box, covered);

                    if (covered == 0)
                        return box;
                }
            }

            if (least < int.MaxValue)
                return best;

            // Larger than the space on any side of it.
            return new RectangleF (
                Math.Clamp (target.X - size.Width / 2, PlotArea.Left, Math.Max (PlotArea.Left, PlotArea.Right - size.Width)),
                Math.Clamp (target.Y - 12 - size.Height, PlotArea.Top, Math.Max (PlotArea.Top, PlotArea.Bottom - size.Height)), size.Width, size.Height);
        }
    }
}
