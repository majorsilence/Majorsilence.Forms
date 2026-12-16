using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace Majorsilence.Forms.Charting
{
    // The colours of one paint: what the theme's Chart rules say, and otherwise shades worked out from the chart's own text
    // and background, so a chart is readable in any theme that never mentions charts.
    internal readonly struct ChartColors
    {
        // On paper the theme is left out when it is for a dark screen: its white text would be lost.
        private ChartColors (Color back, Color fore, bool themed)
        {
            ControlStyle Part (string name) => themed ? ChartColors.Part (name) : no_style;

            Back = back;
            Title = Part ("title").ForeColor.Or (fore);
            Plot = Part ("plot").BackColor;
            Axis = Part ("axis").ForeColor.Or (fore);
            AxisLine = Part ("axis-line").ForeColor.Or (ChartPainter.Blend (back, fore, 0.5f));
            Grid = Part ("grid").ForeColor.Or (ChartPainter.Blend (back, fore, 0.15f));
            Stripe = Part ("grid").BackColor.Or (ChartPainter.Blend (back, fore, 0.05f));
            Legend = Part ("legend").ForeColor.Or (fore);
            LegendBack = Part ("legend").BackColor;
            Focus = Part ("focus").ForeColor.Or (fore);
            Crosshair = Part ("crosshair").ForeColor.Or (ChartPainter.Blend (back, fore, 0.65f));
            Reference = Part ("reference").ForeColor.Or (ChartPainter.Blend (back, fore, 0.75f));
            Annotation = Part ("annotation").ForeColor.Or (fore);
            AnnotationBack = Part ("annotation").BackColor.Or (Surface);
            AnnotationLine = ChartPainter.Blend (AnnotationBack, Annotation, 0.5f);
            Text = fore;
        }

        public static ChartColors For (Color back, Color fore, bool themed = true) => new (back, fore, themed);

        public Color Back { get; }
        public Color Text { get; }
        public Color Title { get; }
        public Color Plot { get; }         // Empty: nothing is painted behind the data
        public Color Axis { get; }
        public Color AxisLine { get; }
        public Color Grid { get; }
        public Color Stripe { get; }
        public Color Legend { get; }
        public Color LegendBack { get; }   // Empty, as Plot
        public Color Focus { get; }
        public Color Crosshair { get; }
        public Color Reference { get; }
        public Color Annotation { get; }
        public Color AnnotationBack { get; }
        public Color AnnotationLine { get; }

        // What the marks are drawn on.
        public Color Surface => Plot.IsEmpty ? Back : Plot;

        private static readonly ThemeCssSelector selector = ThemeCssReference.FindSelector ("Chart")!;
        private static readonly Dictionary<string, ThemeCssPart> parts = selector.Parts.ToDictionary (p => p.Name);
        private static readonly ThemeCssPart[] series = Enumerable.Range (1, 8).Select (n => parts["series-" + n.ToString (CultureInfo.InvariantCulture)]).ToArray ();

        internal static ControlStyle ChartStyle => selector.Style;

        private static readonly ControlStyle no_style = new (null, _ => { });

        private static ControlStyle Part (string name) => parts[name].Style;

        // Both sets were checked with a palette validator on this library's light (#F0F0F0) and dark (#282828) backgrounds: neighbouring
        // colours stay apart with the common kinds of colour blindness, and every colour has 3:1 contrast. The order is part of that.
        private static readonly Color[] light = Hex (0x1F6FD0, 0xCF5210, 0x00917A, 0xA87400, 0xC9437F, 0x2C7D1E, 0x6A4CE2, 0xCC3038);
        private static readonly Color[] dark = Hex (0x338CED, 0xE76624, 0x00A888, 0xD28E05, 0xE24D8B, 0x0AAC23, 0x9887EF, 0xEB6263);

        internal static Color[] Palette (Color background, bool themed = true)
        {
            var defaults = IsDark (background) ? dark : light;
            return themed ? series.Select ((part, i) => part.Style.ForeColor.Or (defaults[i])).ToArray () : defaults;
        }

        internal static bool IsDark (Color background) => Layout.ChartLayout.Contrast (background) == Color.White;

        private static Color[] Hex (params int[] values) => Array.ConvertAll (values, v => Color.FromArgb (255, Color.FromArgb (v)));
    }

    internal static class ColorExtensions
    {
        public static Color Or (this Color color, Color fallback) => color.IsEmpty ? fallback : color;
    }
}
