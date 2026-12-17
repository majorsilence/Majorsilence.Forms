using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Animation;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Drawing;

namespace Majorsilence.Forms.Charting
{
    // Zooming, selecting, the legend's switches and animation. All of it is off until the application asks for it.
    public partial class Chart
    {
        private enum DragKind { Pan, Region }

        // A drag in progress. It is measured from the layout it began in, so the data stays under the pointer.
        private sealed record Drag (DragKind Kind, Point Start, ChartLayout From);

        private readonly List<ChartPoint> selected = [];
        private ChartSelectionMode selection_mode;
        private Drag? drag;
        private RectangleF region;
        private bool dragged;
        private bool moving_view;
        private bool view_moved;
        private double pinch = 1;

        // ── Zooming ────────────────────────────────────────────────────────────────────────────────

        /// <summary>Gets or sets which axes the user can zoom, with the wheel, a pinch, the keyboard or by dragging with Shift held.</summary>
        /// <remarks>Zoomed in, dragging moves the view, and a double-click away from the data shows everything again. Code can
        /// zoom whatever this is: see <see cref="ChartAxis.Zoom"/>.</remarks>
        public ChartZoomMode ZoomMode { get; set; }

        /// <summary>Raised when the part of the data that is shown changes.</summary>
        public event EventHandler? ZoomChanged;

        /// <summary>Gets whether a part of the data is out of view.</summary>
        public bool IsZoomed => CurrentLayout ().IsZoomed;

        /// <summary>Shows all of every axis.</summary>
        public void ResetZoom () => MoveView (() => {
            CategoryAxis.ResetZoom ();
            ValueAxis.ResetZoom ();
            SecondaryValueAxis.ResetZoom ();

            foreach (var axis in MoreValueAxes)
                axis.ResetZoom ();
        });

        /// <summary>Raises the <see cref="ZoomChanged"/> event.</summary>
        protected virtual void OnZoomChanged (EventArgs e) => ZoomChanged?.Invoke (this, e);

        // One event, however many axes it moves. Returns whether any did.
        private bool MoveView (Action move)
        {
            moving_view = true;
            view_moved = false;

            try {
                move ();
            } finally {
                moving_view = false;
            }

            if (!view_moved)
                return false;

            OnZoomChanged (EventArgs.Empty);
            return true;
        }

        private void OnViewChanged ()
        {
            view_moved = true;
            StopAnimation ();
            layout = null;
            SetPointed ([]);
            Invalidate ();

            if (!moving_view)
                OnZoomChanged (EventArgs.Empty);
        }

        // Makes a rectangle of a layout's plot fill it, along the axes the user may zoom or, for showing a point, any that are zoomed.
        private bool ShowArea (ChartLayout from, RectangleF area, bool whereZoomed = false)
        {
            var plot = from.PlotArea;

            if (from.Windows.Count == 0 || plot.Width < 1 || plot.Height < 1)
                return false;

            // Fractions of the plot in the direction each axis runs: values go up, the categories of a bar chart down.
            var across = (From: (area.Left - plot.Left) / plot.Width, To: (area.Right - plot.Left) / plot.Width);
            var down = (From: (area.Top - plot.Top) / plot.Height, To: (area.Bottom - plot.Top) / plot.Height);
            var up = (From: 1 - down.To, To: 1 - down.From);

            return MoveView (() => {
                foreach (var window in from.Windows) {
                    var category = ReferenceEquals (window.Axis, CategoryAxis);

                    if (whereZoomed ? !window.IsZoomed : ZoomMode != ChartZoomMode.Both && ZoomMode != (category ? ChartZoomMode.Category : ChartZoomMode.Value))
                        continue;

                    var (start, end) = category ? from.Horizontal ? down : across : from.Horizontal ? across : up;
                    window.Axis.SetView (window.Part (start, end));
                }
            });
        }

        // Keeps what is at the given point where it is. Below 1 is closer in.
        private bool ZoomAt (PointF center, double factor)
        {
            var current = CurrentLayout ();
            var plot = current.PlotArea;
            var f = (float) Math.Clamp (factor, 0.01, 100);

            return ShowArea (current, RectangleF.FromLTRB (
                center.X - (center.X - plot.Left) * f, center.Y - (center.Y - plot.Top) * f,
                center.X + (plot.Right - center.X) * f, center.Y + (plot.Bottom - center.Y) * f));
        }

        private bool Pan (ChartLayout from, float x, float y)
        {
            var area = from.PlotArea;
            area.Offset (-x, -y);
            return ShowArea (from, area);
        }

        private bool CanZoomAt (Point location) => ZoomMode != ChartZoomMode.None && CurrentLayout () is { NoAxes: false, Windows.Count: > 0 } current && current.PlotArea.Contains (location);

        /// <inheritdoc/>
        protected override void OnMouseWheel (MouseEventArgs e)
        {
            ArgumentNullException.ThrowIfNull (e);
            base.OnMouseWheel (e);

            if (e.Delta == 0 || e is HandledMouseEventArgs { Handled: true } || !CanZoomAt (e.Location))
                return;

            // Once everything is shown, turning the wheel further scrolls what the chart is in.
            if ((ZoomAt (e.Location, Math.Pow (1.25, -e.Delta / 120.0)) || e.Delta > 0) && e is HandledMouseEventArgs handled)
                handled.Handled = true;
        }

        /// <inheritdoc/>
        protected override void OnPinch (PinchGestureEventArgs e)
        {
            ArgumentNullException.ThrowIfNull (e);
            base.OnPinch (e);

            if (!(e.Scale > 0) || !CanZoomAt (e.Location))
                return;

            // The scale is since the pinch began, and nothing says when one does. It starts at 1, so a scale that is nearer to 1
            // than to the last one is a new pinch.
            if (Math.Abs (Math.Log (e.Scale)) < Math.Abs (Math.Log (e.Scale / pinch)))
                pinch = 1;

            ZoomAt (e.Location, pinch / e.Scale);
            pinch = e.Scale;
        }

        /// <inheritdoc/>
        protected override void OnScrollGesture (ScrollGestureEventArgs e)
        {
            ArgumentNullException.ThrowIfNull (e);
            base.OnScrollGesture (e);
            EndDrag ();

            if (!e.Handled && CanZoomAt (e.Location) && CurrentLayout () is { IsZoomed: true } current)
                e.Handled = Pan (current, e.Delta.X, e.Delta.Y);
        }

        /// <inheritdoc/>
        protected override void OnMouseDown (MouseEventArgs e)
        {
            ArgumentNullException.ThrowIfNull (e);
            base.OnMouseDown (e);
            EndDrag ();
            dragged = false;

            if (e.Button != MouseButtons.Left || !CanZoomAt (e.Location))
                return;

            var current = CurrentLayout ();

            if ((e.Modifiers & Keys.Shift) != 0)
                drag = new Drag (DragKind.Region, e.Location, current);
            else if (current.IsZoomed)
                drag = new Drag (DragKind.Pan, e.Location, current);
        }

        // Returns whether the mouse is dragging, and so not pointing at anything.
        private bool MoveDrag (Point location)
        {
            if (drag is null)
                return false;

            if (!Capture) {
                EndDrag ();
                return false;
            }

            var (x, y) = (location.X - drag.Start.X, location.Y - drag.Start.Y);

            if (!dragged && Math.Abs (x) < SystemInformation.DragSize.Width && Math.Abs (y) < SystemInformation.DragSize.Height)
                return true;

            dragged = true;
            SetPointed ([]);

            if (drag.Kind == DragKind.Pan) {
                Pan (drag.From, x, y);
                return true;
            }

            // An axis that is not zoomed is taken whole.
            var plot = drag.From.PlotArea;
            var both = ZoomMode == ChartZoomMode.Both;
            var category = ZoomMode == ChartZoomMode.Category;
            region = RectangleF.FromLTRB (Math.Min (drag.Start.X, location.X), Math.Min (drag.Start.Y, location.Y), Math.Max (drag.Start.X, location.X), Math.Max (drag.Start.Y, location.Y));

            if (!both && category == drag.From.Horizontal)
                (region.X, region.Width) = (plot.X, plot.Width);

            if (!both && category != drag.From.Horizontal)
                (region.Y, region.Height) = (plot.Y, plot.Height);

            region.Intersect (plot);
            Invalidate ();
            return true;
        }

        /// <inheritdoc/>
        protected override void OnMouseUp (MouseEventArgs e)
        {
            ArgumentNullException.ThrowIfNull (e);
            base.OnMouseUp (e);

            var (kind, from, area) = (drag?.Kind, drag?.From, region);
            EndDrag ();

            if (kind == DragKind.Region && area.Width >= 1 && area.Height >= 1)
                ShowArea (from!, area);
        }

        private void EndDrag ()
        {
            drag = null;

            if (region.IsEmpty)
                return;

            region = RectangleF.Empty;
            Invalidate ();
        }

        /// <inheritdoc/>
        protected override void OnMouseDoubleClick (MouseEventArgs e)
        {
            ArgumentNullException.ThrowIfNull (e);
            base.OnMouseDoubleClick (e);

            if (e.Button != MouseButtons.Left || dragged)
                return;

            // Two quick clicks on a name are off and on again, not once.
            if (CurrentLayout ().LegendAt (e.Location) is { } entry)
                Toggle (entry.Series!);
            else if (CanZoomAt (e.Location) && CurrentLayout ().HitTest (e.Location) is null)
                ResetZoom ();
        }

        private bool ZoomByKey (KeyEventArgs e)
        {
            if (ZoomMode == ChartZoomMode.None || CurrentLayout () is not { NoAxes: false, Windows.Count: > 0 } current)
                return false;

            var plot = current.PlotArea;

            if (e.Control) {
                var (x, y) = e.KeyCode switch { Keys.Left => (1, 0), Keys.Right => (-1, 0), Keys.Up => (0, 1), Keys.Down => (0, -1), _ => (0, 0) };
                return (x, y) != (0, 0) && Pan (current, x * plot.Width / 10, y * plot.Height / 10);
            }

            var center = FocusedMark is { } mark && plot.Contains (mark.Anchor) ? mark.Anchor : new PointF (plot.X + plot.Width / 2, plot.Y + plot.Height / 2);

            switch (e.KeyCode) {
                case Keys.Add or Keys.Oemplus:
                    ZoomAt (center, 1 / 1.5);
                    return true;
                case Keys.Subtract or Keys.OemMinus:
                    ZoomAt (center, 1.5);
                    return true;
                case Keys.D0 or Keys.NumPad0 when !e.Shift:
                    ResetZoom ();
                    return true;
                default:
                    return false;
            }
        }

        // The keyboard can move to a point that is out of view, which then has to be brought in.
        private ChartMark Reveal (ChartMark mark)
        {
            var current = CurrentLayout ();
            var plot = current.PlotArea;

            if (!current.IsZoomed || current.IsInView (mark.Anchor))
                return mark;

            var x = mark.Anchor.X < plot.Left || mark.Anchor.X > plot.Right ? mark.Anchor.X - (plot.X + plot.Width / 2) : 0;
            var y = mark.Anchor.Y < plot.Top || mark.Anchor.Y > plot.Bottom ? mark.Anchor.Y - (plot.Y + plot.Height / 2) : 0;
            plot.Offset (x, y);
            ShowArea (current, plot, whereZoomed: true);

            return CurrentLayout ().Marks.First (m => ReferenceEquals (m.Point, mark.Point));
        }

        // ── Selecting ──────────────────────────────────────────────────────────────────────────────

        /// <summary>Gets or sets how many points the user can select, by clicking or with Enter. The others are faded.</summary>
        public ChartSelectionMode SelectionMode {
            get => selection_mode;
            set {
                selection_mode = value;

                if (value != ChartSelectionMode.Multiple)
                    Select (value == ChartSelectionMode.One ? selected.Take (1).ToArray () : []);
            }
        }

        /// <summary>Gets the selected points, in the order they were selected.</summary>
        /// <remarks>When a bound chart reads its source again, a point stays selected if its item is still there.</remarks>
        public IReadOnlyList<ChartPoint> SelectedPoints => selected.ToArray ();

        /// <summary>Raised when <see cref="SelectedPoints"/> changes.</summary>
        public event EventHandler? SelectionChanged;

        /// <summary>Adds a point to the selection or takes it out.</summary>
        /// <remarks>Unless <see cref="SelectionMode"/> is <see cref="ChartSelectionMode.Multiple"/> it replaces the one that was selected.</remarks>
        public void SetSelected (ChartPoint point, bool value)
        {
            ArgumentNullException.ThrowIfNull (point);

            if (!Series.Any (s => s.Points.Contains (point)))
                throw new ArgumentException ("The point is not in this chart.", nameof (point));

            if (IsSelected (point) == value)
                return;

            if (!value)
                Select (selected.Where (p => p != point).ToArray ());
            else
                Select (selection_mode == ChartSelectionMode.Multiple ? [.. selected, point] : [point]);
        }

        /// <summary>Selects nothing.</summary>
        public void ClearSelection () => Select ([]);

        /// <summary>Raises the <see cref="SelectionChanged"/> event.</summary>
        protected virtual void OnSelectionChanged (EventArgs e) => SelectionChanged?.Invoke (this, e);

        internal bool IsSelected (ChartPoint point) => selected.Contains (point);

        private void Select (IReadOnlyList<ChartPoint> points)
        {
            if (selected.SequenceEqual (points))
                return;

            selected.Clear ();
            selected.AddRange (points);
            Invalidate ();
            OnSelectionChanged (EventArgs.Empty);
        }

        // A click on nothing clears the selection, except while adding to it.
        private void SelectByUser (ChartPoint? point, bool add)
        {
            if (selection_mode == ChartSelectionMode.None)
                return;

            add &= selection_mode == ChartSelectionMode.Multiple;

            if (point is null) {
                if (!add)
                    ClearSelection ();
            } else if (add)
                SetSelected (point, !IsSelected (point));
            else
                Select ([point]);
        }

        // Points that have been removed cannot stay selected.
        private void PruneSelection ()
        {
            if (selected.Count > 0)
                Select (selected.Where (p => Series.Any (s => s.Points.Contains (p))).ToArray ());
        }

        // Binding replaces every point, so the selection, the keyboard's place and annotations are carried over by the item each was read from.
        private void KeepPlaces (Action bind)
        {
            if (selected.Count == 0 && focused_point is null && Annotations.All (a => a.Point is null)) {
                bind ();
                return;
            }

            var before = Series.Select (s => (Series: s, Points: s.Points.ToArray ())).ToArray ();
            bind ();

            ChartPoint? Now (ChartPoint point)
            {
                var series = Array.Find (before, b => b.Points.Contains (point)).Series;

                return series is null ? null
                    : series.Points.Contains (point) ? point
                    : point.Tag is null ? null
                    : series.Points.FirstOrDefault (p => ReferenceEquals (p.Tag, point.Tag)) ?? series.Points.FirstOrDefault (p => Equals (p.Tag, point.Tag));
            }

            focused_point = focused_point is null ? null : Now (focused_point);
            Select (selected.Select (Now).OfType<ChartPoint> ().Distinct ().ToArray ());

            foreach (var annotation in Annotations)
                annotation.Point = annotation.Point is { } about ? Now (about) ?? about : null;
        }

        // ── The legend ─────────────────────────────────────────────────────────────────────────────

        internal void Toggle (ChartSeries series)
        {
            series.Visible = !series.Visible;
            AccessibilityObject.RaiseAutomationNotification (AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent,
                series.Name + (series.Visible ? ": shown" : ": hidden"));
        }

        private bool ToggleByKey (Keys key)
        {
            var index = key switch {
                >= Keys.D1 and <= Keys.D9 => key - Keys.D1,
                >= Keys.NumPad1 and <= Keys.NumPad9 => key - Keys.NumPad1,
                _ => -1,
            };
            var toggles = CurrentLayout ().Toggles;

            if (index < 0 || index >= toggles.Count)
                return false;

            Toggle (toggles[index]);
            return true;
        }

        // ── Animation ──────────────────────────────────────────────────────────────────────────────

        private TimeSpan animation_duration;
        private ChartTransition? transition;
        private AnimationHandle? animation;
        private float progress;
        private ChartLayout? painted;       // what is on screen, halfway or not
        private Size painted_size;
        private bool data_changed = true;   // since it was painted

        /// <summary>Gets or sets how long a change to the data takes to show. Zero, the default, shows it at once, and so does a
        /// system that is set to reduce motion.</summary>
        /// <remarks>Zooming and resizing are never animated, nor is a chart of more than 5,000 points. Clicks, keys and screen readers work with the new data from the start.</remarks>
        public TimeSpan AnimationDuration {
            get => animation_duration;
            set {
                ArgumentOutOfRangeException.ThrowIfLessThan (value, TimeSpan.Zero);
                animation_duration = value;
            }
        }

        // What to draw now for a layout: the layout, or a moment on the way to it.
        private ChartLayout Moving (ChartLayout current)
        {
            if (transition is not null && !ReferenceEquals (transition.To, current))
                StopAnimation ();

            if (data_changed && animation_duration > TimeSpan.Zero && !SystemInformation.PrefersReducedMotion && (painted is null || painted_size == Size)) {
                transition = ChartTransition.Create (painted, current);
                progress = 0;

                if (transition is not null) {
                    animation = this.Animate (Tween.Of (0f, 1f, animation_duration, Easing.CubicOut), value => {
                        progress = value;
                        Invalidate ();
                    }, StopAnimation);
                }
            }

            data_changed = false;
            painted_size = Size;
            return painted = transition?.At (progress) ?? current;
        }

        private void StopAnimation ()
        {
            animation?.Cancel ();
            animation = null;
            transition = null;
        }
    }
}
