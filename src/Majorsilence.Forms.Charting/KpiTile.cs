using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Drawing.Drawing2D;

namespace Majorsilence.Forms.Charting
{
    /// <summary>Shows one number in large type, how it compares with an earlier one, and optionally a small chart of how it got there.</summary>
    public class KpiTile : Control, Automation.IAutomationStateProvider
    {
        private const int Edge = 10;
        private const int LeastTrend = 16;   // lower than this, a line says nothing

        private static readonly ThemeCssSelector selector = ThemeCssReference.FindSelector ("KpiTile")!;
        private static readonly Dictionary<string, ThemeCssPart> parts = selector.Parts.ToDictionary (p => p.Name);

        private readonly TrendChart chart = new () { Sparkline = true, Visible = false };
        private string title = string.Empty;
        private string comparison_text = string.Empty;
        private string? value_format;
        private double? value;
        private double? previous_value;
        private bool higher_is_better = true;
        private double[] trend = [];

        /// <summary>The style all tiles inherit from. The theme selector is <c>KpiTile</c>.</summary>
        public new static ControlStyle DefaultStyle => selector.Style;

        /// <inheritdoc/>
        public override ControlStyle Style { get; } = new ControlStyle (DefaultStyle);

        /// <summary>Initializes a new instance of the <see cref="KpiTile"/> class.</summary>
        public KpiTile ()
        {
            chart.ValueAxis.IncludeZero = false;
            chart.Series.Add (string.Empty, ChartSeriesType.Line);
            Controls.Add (chart);
            SetControlBehavior (ControlBehaviors.Selectable, false);
            TabStop = false;
        }

        /// <inheritdoc/>
        protected override Size DefaultSize => new (200, 120);

        /// <summary>Gets or sets what the number is. It is also the name a screen reader gives the tile, unless <see cref="Control.AccessibleName"/> is set.</summary>
        public string Title {
            get => title;
            set {
                if (title == (value ?? string.Empty))
                    return;

                chart.Title = title = value ?? string.Empty;
                Invalidate ();
                OnTextChanged (EventArgs.Empty);
            }
        }

        /// <summary>The same as <see cref="Title"/>.</summary>
        [AllowNull]
        public override string Text { get => title; set => Title = value ?? string.Empty; }

        /// <summary>Gets or sets the number. Null shows a dash.</summary>
        public double? Value { get => value; set => Set (ref this.value, value); }

        /// <summary>Gets or sets the .NET format of the number, such as <c>C0</c> or <c>0.0 "ms"</c>.</summary>
        public string? ValueFormat {
            get => value_format;
            set {
                Set (ref value_format, value);
                chart.Series[0].LabelFormat = value;
            }
        }

        /// <summary>Gets or sets an earlier number. The change since is shown as a percentage, or as an amount if this is zero.</summary>
        public double? PreviousValue { get => previous_value; set => Set (ref previous_value, value); }

        /// <summary>Gets or sets what follows the change, such as "since last month".</summary>
        public string ComparisonText { get => comparison_text; set => Set (ref comparison_text, value ?? string.Empty); }

        /// <summary>Gets or sets whether an increase is good, which decides the colour of the arrow. Set it to false for costs or errors. The default is true.</summary>
        public bool HigherIsBetter { get => higher_is_better; set => Set (ref higher_is_better, value); }

        /// <summary>Gets or sets earlier values, oldest first, for a small chart under the number. It is left out if the tile is too low for it.</summary>
        /// <remarks>The values are copied, so set this again after changing the list.</remarks>
        public IReadOnlyList<double> Trend {
            get => trend;
            set {
                trend = value?.ToArray () ?? [];
                var points = chart.Series[0].Points;
                points.Clear ();

                foreach (var v in trend)
                    points.Add (string.Empty, v);

                PlaceTrend ();
            }
        }

        /// <summary>Gets or sets how <see cref="Trend"/> is drawn: as a line, spline, step line, area or columns. The default is a line.</summary>
        /// <remarks>Areas and columns start at zero, and lines do not, so that small changes show.</remarks>
        public ChartSeriesType TrendType {
            get => chart.Series[0].ChartType;
            set {
                if (value is not (ChartSeriesType.Line or ChartSeriesType.Spline or ChartSeriesType.StepLine or ChartSeriesType.Area or ChartSeriesType.SplineArea or ChartSeriesType.Column))
                    throw new ArgumentOutOfRangeException (nameof (value), value, "A trend is a line, spline, step line, area or column.");

                chart.Series[0].ChartType = value;
                chart.ValueAxis.IncludeZero = value is ChartSeriesType.Area or ChartSeriesType.SplineArea or ChartSeriesType.Column;
            }
        }

        internal Chart TrendView => chart;

        internal string ValueText => value is { } v && double.IsFinite (v) ? v.ToString (value_format ?? "#,0.##", CultureInfo.CurrentCulture) : "–";

        // The change and which way it goes, as far as the text shows: what rounds to nothing has no arrow.
        internal (string Text, int Direction)? Change {
            get {
                if (value is not { } now || previous_value is not { } before || !double.IsFinite (now - before))
                    return null;

                var change = now - before;

                if (before == 0)
                    return (Signed (change.ToString (value_format ?? "#,0.##", CultureInfo.CurrentCulture), change), Math.Sign (change));

                var part = Math.Round (change / Math.Abs (before), 3, MidpointRounding.AwayFromZero);
                return (Signed (part.ToString ("#,0.#%", CultureInfo.CurrentCulture), part), Math.Sign (part));
            }
        }

        private static string Signed (string text, double number) => number > 0 ? "+" + text : text;

        private string ChangeText => Change is { } change ? comparison_text.Length > 0 ? $"{change.Text} {comparison_text}" : change.Text : string.Empty;

        // What a screen reader says after the title.
        internal string Description => ChangeText.Length > 0 ? $"{ValueText}, {ChangeText}" : ValueText;

        private int LineHeight => (int) Math.Ceiling (Font.GetHeight ());

        private void PlaceTrend ()
        {
            var top = Edge + LineHeight * 4 + Edge / 2;   // the title, the number at twice the size, and the change
            var height = Height - Edge - top;
            chart.Visible = trend.Length > 1 && height >= LeastTrend && Width > 4 * Edge;

            if (chart.Visible)
                chart.SetBounds (Edge, top, Width - 2 * Edge, height);
        }

        /// <inheritdoc/>
        protected override void OnLayout (LayoutEventArgs e)
        {
            base.OnLayout (e);
            PlaceTrend ();
        }

        /// <inheritdoc/>
        protected override void OnFontChanged (EventArgs e)
        {
            base.OnFontChanged (e);
            PlaceTrend ();
        }

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            ArgumentNullException.ThrowIfNull (e);

            var g = e.Graphics;
            var width = Width - 2 * Edge;
            var line = LineHeight;

            if (width > 0) {
                using var one_line = new StringFormat (StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };

                void Draw (string text, Font font, Color color, float x, float y, float height)
                {
                    using var brush = new SolidBrush (color);
                    g.DrawString (text, font, brush, new RectangleF (x, y, Edge + width - x, height), one_line);
                }

                Draw (title, Font, PartColor ("title").Or (ForeColor), Edge, Edge, line);

                // Made smaller to fit: part of a number would be a wrong number.
                using var large = new Font (Font.FontFamily, Font.Size * 2, FontStyle.Bold, Font.Unit);
                // Text is drawn a sixth of its height in from its box, which would put large text further in than small.
                using var whole = StringFormat.GenericTypographic;
                var needed = g.MeasureString (ValueText, large, PointF.Empty, whole).Width + Font.Size / 3;
                using var fitted = needed > width ? new Font (Font.FontFamily, Math.Max (1, Font.Size * 2 * width / needed * 0.98f), FontStyle.Bold, Font.Unit) : null;
                whole.FormatFlags |= StringFormatFlags.NoWrap;
                whole.LineAlignment = StringAlignment.Center;
                var inset = Font.SizeInPoints * 96 / 72 / 6;
                using (var brush = new SolidBrush (PartColor ("value").Or (ForeColor)))
                    g.DrawString (ValueText, fitted ?? large, brush, new RectangleF (Edge + inset, Edge + line, width + Edge, line * 2), whole);

                if (Change is { } change) {
                    float x = Edge, y = Edge + line * 3;

                    if (change.Direction != 0) {
                        DrawArrow (g, new RectangleF (x, y + line * 0.25f, line * 0.6f, line * 0.5f), change.Direction > 0);
                        x += line * 0.8f;
                    }

                    Draw (ChangeText, Font, ForeColor, x, y, line);
                }
            }

            // Last, so a Paint handler draws over the tile.
            base.OnPaint (e);
        }

        private void DrawArrow (Graphics g, RectangleF r, bool up)
        {
            // The colours were chosen with those of the series, to have 3:1 contrast on a light and on a dark background.
            var good = up == higher_is_better;
            var dark = ChartColors.IsDark (Chart.Opaque (BackColor));
            var color = PartColor (good ? "good" : "bad").Or (good ? dark ? Color.FromArgb (0x0A, 0xAC, 0x23) : Color.FromArgb (0x2C, 0x7D, 0x1E)
                : dark ? Color.FromArgb (0xEB, 0x62, 0x63) : Color.FromArgb (0xCC, 0x30, 0x38));
            var (point, foot) = up ? (r.Top, r.Bottom) : (r.Bottom, r.Top);
            var before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var fill = new SolidBrush (color);
            g.FillPolygon (fill, [new PointF (r.Left, foot), new PointF (r.Left + r.Width / 2, point), new PointF (r.Right, foot)]);
            g.SmoothingMode = before;
        }

        private static Color PartColor (string part) => parts[part].Style.ForeColor;

        private void Set<T> (ref T field, T value)
        {
            if (EqualityComparer<T>.Default.Equals (field, value))
                return;

            field = value;
            Invalidate ();
            AccessibilityNotifyClients (AccessibleEvents.ValueChange, -1);
        }

        /// <inheritdoc/>
        protected override AccessibleObject CreateAccessibilityInstance () => new TileAccessibleObject (this);

        string? Automation.IAutomationStateProvider.AutomationValue => Description;

        IReadOnlyDictionary<string, string> Automation.IAutomationStateProvider.AutomationState => ReadOnlyDictionary<string, string>.Empty;

        // On the tile's background, whatever a theme says that charts have.
        private sealed class TrendChart : Chart
        {
            public override ControlStyle Style { get; } = new ControlStyle (Control.DefaultStyle);
        }

        private sealed class TileAccessibleObject : ControlAccessibleObject
        {
            private readonly KpiTile tile;

            public TileAccessibleObject (KpiTile tile) : base (tile) => this.tile = tile;

            public override AccessibleRole Role => tile.AccessibleRole == AccessibleRole.Default ? AccessibleRole.StaticText : tile.AccessibleRole;

            public override string? Value => tile.Description;
        }
    }
}
