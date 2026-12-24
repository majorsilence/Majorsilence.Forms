using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Drawing.Imaging;

namespace Majorsilence.Forms.Charting
{
    /// <summary>Draws column, bar, line, area, range, waterfall, dumbbell, bullet, scatter, bubble, pie, doughnut, funnel, pyramid, radar and polar charts, treemaps and gauges.</summary>
    /// <remarks>Add a <see cref="ChartSeries"/> to <see cref="Series"/>, then add points to it or bind it with
    /// <see cref="DataSource"/> and <see cref="ChartSeries.ValueMember"/>. Use it from the UI thread.</remarks>
    public partial class Chart : Control, Automation.IAutomationStateProvider
    {
        /// <summary>The style all charts inherit from. The theme selector is <c>Chart</c>.</summary>
        public new static ControlStyle DefaultStyle => ChartColors.ChartStyle;

        /// <inheritdoc/>
        public override ControlStyle Style { get; } = new ControlStyle (DefaultStyle);

        private readonly ChartDataBinder binder;
        private readonly ToolTip tool_tip = new ();
        private ChartLayout? layout;
        private Size layout_size;
        private Font? layout_font;
        private Font? title_font;
        private Font? headline_font;
        private bool sparkline;
        private IReadOnlyList<ChartMark> pointed = [];   // what the tooltip is about: one point, or all that a crosshair crosses
        private ChartPoint? focused_point;
        private bool keyboard_used;
        private object? data_source;
        private string title = string.Empty;
        private string empty_text = "No data";
        private ChartStacking stacking;
        private IReadOnlyList<Color>? palette;
        private Color[]? theme_palette;
        private Color palette_background;
        private Color layout_background;
        private bool show_tool_tips = true;
        private bool show_crosshair;
        private bool binding;
        private Point? pointer;            // where the mouse is, when it is over the chart and not dragging
        private bool pointing_again;       // about to look again at what is there, as the data has changed
        private (string Text, Point At)? shown_tip;

        /// <summary>Initializes a new instance of the <see cref="Chart"/> class.</summary>
        public Chart ()
        {
            binder = new ChartDataBinder (Rebind, () => binding || IsDisposed);
            Series = new ChartSeriesCollection (OnModelChanged, Rebind);
            CategoryAxis = new ChartCategoryAxis ();
            ValueAxis = new ChartValueAxis (ChartAxisSide.Near, showGridLines: true);
            SecondaryValueAxis = new ChartValueAxis (ChartAxisSide.Far);
            MoreValueAxes = new ChartValueAxisCollection (OnModelChanged, OnViewChanged);
            Legend = new ChartLegend ();
            Annotations = new ChartAnnotationCollection (OnModelChanged);
            ColorScale = new ChartColorScale ();
            ColorScale.Changed += OnModelChanged;
            CategoryAxis.Changed += OnModelChanged;
            CategoryAxis.BindingChanged += Rebind;
            ValueAxis.Changed += OnModelChanged;
            SecondaryValueAxis.Changed += OnModelChanged;
            Legend.Changed += OnModelChanged;
            CategoryAxis.ViewChanged += OnViewChanged;
            ValueAxis.ViewChanged += OnViewChanged;
            SecondaryValueAxis.ViewChanged += OnViewChanged;
            SetControlBehavior (ControlBehaviors.Selectable);
            TabStop = true;
            Theme.ThemeChanged += OnThemeChanged;
            Theme.StyleSheetApplied += OnThemeChanged;
        }

        /// <inheritdoc/>
        protected override Size DefaultSize => new (400, 300);

        /// <summary>Gets the series. A pie, doughnut, funnel, pyramid, treemap or radial gauge must be the only visible one.</summary>
        public ChartSeriesCollection Series { get; }

        /// <summary>Gets the axis the categories, X values or dates are on.</summary>
        public ChartCategoryAxis CategoryAxis { get; }

        /// <summary>Gets the axis the values are on.</summary>
        public ChartValueAxis ValueAxis { get; }

        /// <summary>Gets the value axis on the other side, for series with <see cref="ChartSeries.UseSecondaryAxis"/> set. It is shown when one is.</summary>
        /// <remarks>Its gridlines are off, because two sets that do not line up are hard to read. Two scales in one chart are easily
        /// misread, so give both axes a title, and consider two charts instead.</remarks>
        public ChartValueAxis SecondaryValueAxis { get; }

        /// <summary>Gets the value axes beyond those two, for series in a third unit and more: see <see cref="ChartSeries.ValueAxis"/>.</summary>
        /// <remarks>Each takes room from the plot and is one more scale to read, so several charts above each other are often clearer.</remarks>
        public ChartValueAxisCollection MoreValueAxes { get; }

        /// <summary>Gets the legend.</summary>
        public ChartLegend Legend { get; }

        /// <summary>Gets the notes on the chart.</summary>
        public ChartAnnotationCollection Annotations { get; }

        /// <summary>Gets which colour a value has in a heatmap. The legend shows it.</summary>
        public ChartColorScale ColorScale { get; }

        /// <summary>Gets or sets the heading. It is also the name a screen reader gives the chart, unless <see cref="Control.AccessibleName"/> is set.</summary>
        public string Title {
            get => title;
            set {
                if (title == (value ?? string.Empty))
                    return;

                Set (ref title, value ?? string.Empty);
                OnTextChanged (EventArgs.Empty);
            }
        }

        /// <summary>The same as <see cref="Title"/>.</summary>
        [AllowNull]
        public override string Text { get => title; set => Title = value ?? string.Empty; }

        /// <summary>Gets or sets what is shown when there is nothing to draw.</summary>
        public string EmptyText { get => empty_text; set => Set (ref empty_text, value ?? string.Empty); }

        /// <summary>Gets or sets how column, bar and area series that share a category are arranged. Series on different value axes are not stacked on each other.</summary>
        public ChartStacking Stacking { get => stacking; set => Set (ref stacking, value); }

        /// <summary>Gets or sets the colours given to series, or to the slices of a pie. They repeat when they run out.</summary>
        /// <remarks>Null, the default, uses the theme's <c>Chart::series-1</c> to <c>series-8</c>, or where those are not set,
        /// colours chosen for a light or a dark background.</remarks>
        public IReadOnlyList<Color>? Palette {
            get => palette;
            set {
                if (value is { Count: 0 })
                    throw new ArgumentException ("The palette must have at least one colour.", nameof (value));

                Set (ref palette, value);
            }
        }

        /// <summary>Gets or sets whether pointing at a data point shows its value. While it does, changes to the data show in it too.</summary>
        public bool ShowToolTips {
            get => show_tool_tips;
            set {
                show_tool_tips = value;

                if (!value)
                    SetPointed ([]);
            }
        }

        /// <summary>Gets or sets whether a line follows the pointer from category to category, with one tooltip for every series there.</summary>
        /// <remarks>It also follows the arrow keys. In a scatter or bubble chart it crosses at the nearest point, and in a radar or polar chart it is a spoke. Pies do not have one.</remarks>
        public bool ShowCrosshair {
            get => show_crosshair;
            set {
                show_crosshair = value;
                SetPointed ([]);
                Invalidate ();
            }
        }

        /// <summary>Gets or sets whether only the data is drawn, for a chart the size of a line or two of text.</summary>
        /// <remarks>The title, axes, gridlines, legend, annotations and labels of reference lines are left out, the values fill the height, and a line has one
        /// marker, at its latest value. Set <see cref="ChartValueAxis.IncludeZero"/> to false to see small changes in a line. Tooltips, clicks and
        /// screen readers work as in any chart.</remarks>
        public bool Sparkline { get => sparkline; set => Set (ref sparkline, value); }

        /// <summary>Gets or sets the list that series without their own <see cref="ChartSeries.DataSource"/> read.</summary>
        /// <remarks>Takes anything that can be enumerated, a <c>DataTable</c> or a <see cref="BindingSource"/>. The chart follows
        /// changes to a list that announces them; for any other, call <see cref="DataBind"/>.</remarks>
        [DefaultValue (null)]
        public object? DataSource {
            get => data_source;
            set {
                if (ReferenceEquals (data_source, value))
                    return;

                data_source = value;
                Rebind ();
            }
        }

        /// <summary>Raised when a data point is clicked, to drill down for example.</summary>
        public event EventHandler<ChartPointEventArgs>? PointClick;

        /// <summary>Reads the bound series from their data sources again.</summary>
        public void DataBind () => Rebind ();

        /// <summary>Returns the data point at a location in the chart, or null.</summary>
        public ChartPointEventArgs? HitTest (Point location)
            => CurrentLayout ().HitTest (location) is { } mark ? new ChartPointEventArgs (mark.Series, mark.Point) : null;

        /// <summary>Draws the chart into a new bitmap, as it is zoomed but without the selection.</summary>
        /// <param name="size">The size to lay the chart out at.</param>
        /// <param name="scale">Pixels for each unit of <paramref name="size"/>: 2 gives a sharp image at twice the size.</param>
        public Bitmap ToBitmap (Size size, float scale = 1)
        {
            if (size.Width <= 0 || size.Height <= 0)
                throw new ArgumentOutOfRangeException (nameof (size), size, "The size must be greater than zero.");

            if (!(scale > 0) || float.IsInfinity (scale))
                throw new ArgumentOutOfRangeException (nameof (scale), scale, "The scale must be greater than zero.");

            var bitmap = new Bitmap ((int) Math.Ceiling (size.Width * scale), (int) Math.Ceiling (size.Height * scale));

            using var g = Graphics.FromImage (bitmap);
            g.Clear (Background);
            g.ScaleTransform (scale, scale);
            Draw (g, new RectangleF (PointF.Empty, size));

            return bitmap;
        }

        /// <summary>Writes the chart to a stream as a PNG image.</summary>
        public void SavePng (Stream stream, Size size, float scale = 1)
        {
            ArgumentNullException.ThrowIfNull (stream);

            using var bitmap = ToBitmap (size, scale);
            bitmap.Save (stream, ImageFormat.Png);
        }

        internal Color PaletteColor (int index)
        {
            var background = Background;

            // Its colours depend on the background, which can change while the chart is never painted.
            if (palette is null && (theme_palette is null || palette_background != background)) {
                theme_palette = ChartColors.Palette (background, Themed);
                palette_background = background;
            }

            var colors = palette ?? theme_palette!;
            return colors[index % colors.Count];
        }

        // For what is neither one thing nor another, such as a waterfall's totals.
        internal Color NeutralColor => ChartPainter.Blend (Background, Foreground, 0.55f);

        // For where a colour scale starts.
        internal Color FaintColor => ChartPainter.Blend (Background, Foreground, 0.06f);

        // Of the reference lines that have no colour of their own.
        internal Color ReferenceColor => ChartColors.For (Background, Foreground, Themed).Reference;

        internal ChartLayout CurrentLayout ()
        {
            if (layout is not null && !IsStale (Font))
                return layout;

            using var g = CreateGraphics ();
            return CurrentLayout (g);
        }

        // The background counts because the default colours depend on it, and it can come from a parent.
        private bool IsStale (Font font) => layout_size != Size || !ReferenceEquals (layout_font, font) || layout_background != BackColor;

        private ChartLayout CurrentLayout (Graphics g)
        {
            var font = Font;

            if (layout is null || IsStale (font)) {
                if (!ReferenceEquals (layout_font, font)) {
                    DisposeFonts ();
                    layout_font = font;
                }

                layout_size = Size;
                layout_background = BackColor;
                theme_palette = null;
                layout = ChartLayout.Create (this, Size, font, TitleFont (), (text, f) => MeasureBare (g, text, f));
            }

            return layout;
        }

        // Without the padding text is drawn with: the painter makes room for that itself (Roomy).
        private static SizeF MeasureBare (Graphics g, string text, Font font)
        {
            using var typographic = StringFormat.GenericTypographic;
            return g.MeasureString (text, font, PointF.Empty, typographic);
        }

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            ArgumentNullException.ThrowIfNull (e);
            var current = CurrentLayout (e.Graphics);
            var show_focus = Focused && keyboard_used;
            PaintChart (e.Graphics, Moving (current), new ChartOverlay (show_focus ? focused_point : null, selected,
                show_crosshair ? pointed.Select (m => m.Point).ToArray () : [], region));

            // Focus with no point chosen yet is on the chart itself.
            if (Focused && FocusedMark is null && ShowFocusCues)
                e.Graphics.DrawFocusRectangle (new Rectangle (1, 1, Width - 2, Height - 2), ForeColor, Opaque (BackColor));

            // Last, so a Paint handler draws over the chart.
            base.OnPaint (e);
        }

        /// <inheritdoc/>
        protected override void OnMouseMove (MouseEventArgs e)
        {
            ArgumentNullException.ThrowIfNull (e);
            base.OnMouseMove (e);

            pointer = MoveDrag (e.Location) ? null : e.Location;

            if (pointer is not null)
                SetPointed (PointedAt (e.Location));
        }

        private IReadOnlyList<ChartMark> PointedAt (Point location)
        {
            var current = CurrentLayout ();

            if (show_crosshair && !current.NoAxes)
                return current.MarksAlong (location);

            return show_tool_tips && current.HitTest (location) is { } mark ? [mark] : [];
        }

        /// <inheritdoc/>
        protected override void OnMouseLeave (EventArgs e)
        {
            base.OnMouseLeave (e);
            pointer = null;
            SetPointed ([]);
        }

        /// <inheritdoc/>
        protected override void OnMouseClick (MouseEventArgs e)
        {
            ArgumentNullException.ThrowIfNull (e);
            base.OnMouseClick (e);

            // The end of a drag is not a click.
            if (e.Button != MouseButtons.Left || dragged)
                return;

            var current = CurrentLayout ();

            if (current.LegendAt (e.Location) is { } entry) {
                Toggle (entry.Series!);
                return;
            }

            var mark = current.HitTest (e.Location);

            if (mark is not null) {
                // The keyboard carries on from the point that was clicked.
                keyboard_used = false;
                focused_point = mark.Point;
            }

            SelectByUser (mark?.Point, (e.Modifiers & Keys.Control) != 0);

            if (mark is not null)
                OnPointClick (new ChartPointEventArgs (mark.Series, mark.Point));
        }

        // ── Keyboard ───────────────────────────────────────────────────────────────────────────────

        internal ChartMark? FocusedMark
            => focused_point is null ? null : CurrentLayout ().Marks.FirstOrDefault (m => ReferenceEquals (m.Point, focused_point));

        /// <inheritdoc/>
        protected override bool IsInputKey (Keys keyData) => keyData switch {
            Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End => true,
            // Only with a point to act on: otherwise Enter and Escape belong to the form's buttons.
            Keys.Enter or Keys.Space or Keys.Escape or (Keys.Control | Keys.Space) => keyboard_used && FocusedMark is not null,
            (Keys.Control | Keys.Left) or (Keys.Control | Keys.Right) or (Keys.Control | Keys.Up) or (Keys.Control | Keys.Down) => ZoomMode != ChartZoomMode.None,
            _ => base.IsInputKey (keyData),
        };

        /// <inheritdoc/>
        protected override void OnKeyDown (KeyEventArgs e)
        {
            ArgumentNullException.ThrowIfNull (e);
            base.OnKeyDown (e);

            if (e.Handled || e.Alt)
                return;

            if (ZoomByKey (e)) {
                e.Handled = true;
                return;
            }

            if (e.KeyData == (Keys.Control | Keys.Space) && keyboard_used && FocusedMark is { } focused) {
                SelectByUser (focused.Point, add: true);
                e.Handled = true;
                return;
            }

            if (e.Modifiers != Keys.None)
                return;

            if (ToggleByKey (e.KeyCode)) {
                e.Handled = true;
                return;
            }

            switch (e.KeyCode) {
                case Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End:
                    e.Handled = MoveFocus (e.KeyCode);
                    break;
                case Keys.Enter or Keys.Space when keyboard_used && FocusedMark is { } mark:
                    ActivatePoint (mark);
                    e.Handled = true;
                    break;
                case Keys.Escape when keyboard_used && FocusedMark is not null:
                    FocusPoint (null);
                    e.Handled = true;
                    break;
            }
        }

        // Along the categories within a series, and across to the same category of another series. The keys follow the
        // picture: a bar chart's categories run down it, so there Up and Down move along them.
        private bool MoveFocus (Keys key)
        {
            var current = CurrentLayout ();

            if (current.Marks.Count == 0)
                return false;

            var series = current.NoAxes
                ? [current.Marks.ToList ()]
                : current.Marks.GroupBy (m => m.Series).OrderBy (g => Series.IndexOf (g.Key)).Select (g => (current.Round is null ? g.OrderBy (Along) : g.AsEnumerable ()).ToList ()).ToList ();
            var endless = current.NoAxes || current.Round is not null;   // the first comes after the last

            float Along (ChartMark mark) => current.Horizontal ? mark.Anchor.Y : mark.Anchor.X;

            float Apart (ChartMark a, ChartMark b) => current.Round is null ? Math.Abs (Along (a) - Along (b)) : RoundPlot.Apart (a.Place, b.Place);

            var focused = FocusedMark;

            if (focused is null) {
                FocusPoint (key == Keys.End ? series[0][^1] : series[0][0]);
                return true;
            }

            var row = series.FindIndex (s => s.Contains (focused));
            var column = series[row].IndexOf (focused);
            var (back, forward) = current.Horizontal ? (Keys.Up, Keys.Down) : (Keys.Left, Keys.Right);

            if (key == Keys.Home)
                column = 0;
            else if (key == Keys.End)
                column = series[row].Count - 1;
            else if (key == back || (current.NoAxes && key == Keys.Up))
                column = endless && column == 0 ? series[row].Count - 1 : Math.Max (0, column - 1);
            else if (key == forward || (current.NoAxes && key == Keys.Down))
                column = endless && column == series[row].Count - 1 ? 0 : Math.Min (series[row].Count - 1, column + 1);
            else {
                row = Math.Clamp (row + (key is Keys.Down or Keys.Right ? 1 : -1), 0, series.Count - 1);
                column = Enumerable.Range (0, series[row].Count).MinBy (i => Apart (series[row][i], focused));
            }

            FocusPoint (series[row][column]);
            return true;
        }

        private void FocusPoint (ChartMark? mark)
        {
            keyboard_used = true;
            focused_point = mark?.Point;
            mark = mark is null ? null : Reveal (mark);
            pointer = null;   // until it moves again
            SetPointed (mark is null ? [] : PointedBy (mark));
            Invalidate ();

            if (mark is null)
                return;

            AccessibilityNotifyClients (AccessibleEvents.ValueChange, -1);
            AccessibilityObject.RaiseAutomationNotification (AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent, Describe (mark));
        }

        private IReadOnlyList<ChartMark> PointedBy (ChartMark focused)
            => show_crosshair && CurrentLayout ().MarksAlong (focused.Anchor) is { Count: > 0 } along ? along : show_tool_tips ? [focused] : [];

        internal void ActivatePoint (ChartMark mark)
        {
            SelectByUser (mark.Point, add: false);
            OnPointClick (new ChartPointEventArgs (mark.Series, mark.Point));
        }

        /// <inheritdoc/>
        protected override void OnGotFocus (EventArgs e)
        {
            base.OnGotFocus (e);
            Invalidate ();
        }

        /// <inheritdoc/>
        protected override void OnLostFocus (EventArgs e)
        {
            base.OnLostFocus (e);
            SetPointed ([]);
            Invalidate ();
        }

        // ── Accessibility ──────────────────────────────────────────────────────────────────────────

        /// <inheritdoc/>
        protected override AccessibleObject CreateAccessibilityInstance () => new ChartAccessibleObject (this);

        string? Automation.IAutomationStateProvider.AutomationValue => AccessibilityObject.Value;

        IReadOnlyDictionary<string, string> Automation.IAutomationStateProvider.AutomationState => ReadOnlyDictionary<string, string>.Empty;

        // One line that makes sense without seeing the chart.
        internal static string Describe (ChartMark mark) => ToolTipText (mark).Replace ("\n", ", ", StringComparison.Ordinal);

        /// <summary>Raises the <see cref="PointClick"/> event.</summary>
        protected virtual void OnPointClick (ChartPointEventArgs e) => PointClick?.Invoke (this, e);

        /// <inheritdoc/>
        protected override void Dispose (bool disposing)
        {
            if (disposing) {
                // Static events: a chart left on them would never be collected.
                Theme.ThemeChanged -= OnThemeChanged;
                Theme.StyleSheetApplied -= OnThemeChanged;
                StopAnimation ();
                binder.Dispose ();
                tool_tip.Dispose ();
                DisposeFonts ();
            }

            base.Dispose (disposing);
        }

        internal static string ToolTipText (ChartMark mark) => ToolTipText ([mark]);

        internal static string ToolTipText (IReadOnlyList<ChartMark> marks)
        {
            const int most = 15;
            var lines = marks.Take (most).Select (ValueText);

            if (marks.Count > most)
                lines = lines.Append (string.Format (CultureInfo.CurrentCulture, "+{0}", marks.Count - most));

            var category = ChartLayout.NameOf (marks[0]);
            return string.Join ('\n', category.Length == 0 ? lines : lines.Prepend (category));
        }

        private static string ValueText (ChartMark mark)
        {
            var value = mark.Point switch {
                { Box: { } box } when mark.Series.ChartType == ChartSeriesType.BoxPlot => BoxText (mark.Series, box),
                { Prices: { } p } when mark.Series.IsPrice => $"{Number (p.Close)} (open {Number (p.Open)}, high {Number (p.High)}, low {Number (p.Low)})",
                _ => ChartLayout.FormatValue (mark),
            };

            if (mark.Error is not null && mark.Point.Error is { } error)
                value += error.Below == error.Above ? $" ± {Number (error.Above)}" : $" (+{Number (error.Above)}, −{Number (error.Below)})";

            if (mark is SliceMark or TrapezoidMark && mark.Share is { } share)
                value += $" ({share:P0})";

            var name = mark is SliceMark or TrapezoidMark { Series.IsAlone: true } || mark.Series.Name.Length == 0 ? value : $"{mark.Series.Name}: {value}";

            if (mark.Series.ChartType == ChartSeriesType.Bubble)
                name += $" ({mark.Point.Size!.Value.ToString ("#,0.##", CultureInfo.CurrentCulture)})";

            if (mark.Series.HasTarget && mark.Point.UsableTarget is { } target)
                name += mark.Series.TargetName.Length == 0 ? $" ({ChartLayout.FormatNumber (mark.Series, target)})" : $" ({mark.Series.TargetName}: {ChartLayout.FormatNumber (mark.Series, target)})";

            return name;

            string Number (double number) => ChartLayout.FormatNumber (mark.Series, number);
        }

        private static string BoxText (ChartSeries series, ChartBox box)
        {
            string Number (double number) => ChartLayout.FormatNumber (series, number);
            var text = $"median {Number (box.Median)}, middle half {Number (box.FirstQuartile)} – {Number (box.ThirdQuartile)}, whiskers {Number (box.Lower)} – {Number (box.Upper)}";
            return box.Outliers.Count == 0 ? text : $"{text}, outliers {string.Join ("; ", box.Outliers.Take (5).Select (Number))}{(box.Outliers.Count > 5 ? "…" : "")}";
        }

        private void PaintChart (Graphics g, ChartLayout chartLayout, ChartOverlay overlay)
            => ChartPainter.Paint (g, chartLayout, Font, TitleFont (), ChartColors.For (Background, Foreground, Themed), this, overlay);

        private void OnThemeChanged (object? sender, EventArgs e) => OnModelChanged ();

        private Font TitleFont () => title_font ??= new Font (Font.FontFamily, Font.Size * 1.25f, FontStyle.Bold, Font.Unit);

        // What a gauge says in its middle.
        internal Font HeadlineFont () => headline_font ??= new Font (Font.FontFamily, Font.Size * 2, FontStyle.Bold, Font.Unit);

        private void DisposeFonts ()
        {
            title_font?.Dispose ();
            headline_font?.Dispose ();
            title_font = headline_font = null;
        }

        internal static Color Opaque (Color color) => color.A == 255 ? color : color.A == 0 ? Color.White : Color.FromArgb (255, color);

        internal string? ShownTip => shown_tip?.Text;

        private void SetPointed (IReadOnlyList<ChartMark> marks)
        {
            if (pointed.SequenceEqual (marks))
                return;

            pointed = marks;

            if (show_crosshair)
                Invalidate ();

            if (marks.Count == 0 || !show_tool_tips) {
                shown_tip = null;
                tool_tip.Hide (this);
                return;
            }

            // Beside the highest point. Zoomed in, the middle of a shape can be out of view.
            var current = CurrentLayout ();
            var at = marks.MinBy (m => m.Anchor.Y)!.Anchor;

            if (!current.NoAxes)
                at = new PointF (Math.Clamp (at.X, current.PlotArea.Left, current.PlotArea.Right), Math.Clamp (at.Y, current.PlotArea.Top, current.PlotArea.Bottom));

            var tip = (ToolTipText (marks), new Point ((int) at.X + 12, (int) at.Y + 12));

            if (shown_tip == tip)
                return;

            shown_tip = tip;
            tool_tip.Show (tip.Item1, this, tip.Item2);
        }

        // With data that keeps coming, a tooltip that went away at each change could not be read. It is looked at again once for any number of
        // changes, and not while painting, as the tooltip is a window.
        private void PointAgain ()
        {
            if (pointed.Count == 0 && pointer is null)
                return;

            if (!IsHandleCreated) {
                SetPointed ([]);
                return;
            }

            if (pointing_again)
                return;

            pointing_again = true;
            BeginInvoke (() => {
                pointing_again = false;

                if (!IsDisposed)
                    SetPointed (pointer is { } at ? PointedAt (at) : Focused && keyboard_used && FocusedMark is { } mark ? PointedBy (mark) : []);
            });
        }

        private void Set<T> (ref T field, T value)
        {
            if (EqualityComparer<T>.Default.Equals (field, value))
                return;

            field = value;
            OnModelChanged ();
        }

        private void OnModelChanged ()
        {
            StopAnimation ();
            data_changed = true;
            layout = null;
            theme_palette = null;
            PointAgain ();

            if (!binding)
                PruneSelection ();

            Invalidate ();
        }

        private void Rebind ()
        {
            if (binding || IsDisposed)
                return;

            binding = true;

            try {
                KeepPlaces (() => binder.Bind (this));
            } finally {
                binding = false;
            }
        }
    }

    /// <summary>Identifies a data point.</summary>
    public sealed class ChartPointEventArgs : EventArgs
    {
        /// <summary>Initializes a new instance of the <see cref="ChartPointEventArgs"/> class.</summary>
        public ChartPointEventArgs (ChartSeries series, ChartPoint point)
        {
            Series = series;
            Point = point;
        }

        /// <summary>Gets the series the point is in.</summary>
        public ChartSeries Series { get; }

        /// <summary>Gets the point. <see cref="ChartPoint.Tag"/> is the data item when the series is bound.</summary>
        public ChartPoint Point { get; }
    }
}
