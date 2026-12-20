using Majorsilence.Forms.Drawing.Rendering;
using SkiaSharp;

using Majorsilence.Forms.Drawing;

namespace Majorsilence.Forms
{
    // The SkiaSharp members the core's paint events used to carry (#686 stage 4). Inside the core they are internal
    // members of the same name, which an assembly that sees them binds to before it would consider these.

    /// <summary>
    /// The SkiaSharp surface of <see cref="PaintEventArgs"/>: the canvas a control is painted onto.
    /// </summary>
    public static class PaintEventArgsSkiaExtensions
    {
        extension (PaintEventArgs e)
        {
            /// <summary>Gets the SkiaSharp canvas the control is being painted onto, in device pixels.</summary>
            /// <remarks>Prefer <see cref="PaintEventArgs.Graphics"/>, which draws in the control's own units on any backend.</remarks>
            public SKCanvas Canvas => GetCanvas (e);

            /// <summary>Gets the size and pixel format of the surface being painted.</summary>
            public SKImageInfo Info => GetInfo (e);
        }

        /// <summary>Gets the SkiaSharp canvas a control is being painted onto. For callers before C# 14.</summary>
        public static SKCanvas GetCanvas (PaintEventArgs e)
        {
            Guard.ThrowIfNull (e);
            return e.Render.SkiaCanvas;
        }

        /// <summary>Gets the size and pixel format of the surface being painted. For callers before C# 14.</summary>
        public static SKImageInfo GetInfo (PaintEventArgs e)
        {
            Guard.ThrowIfNull (e);
            return e.Info.ToSkia ();
        }
    }

    /// <summary>
    /// The SkiaSharp surface of <see cref="DrawTreeNodeEventArgs"/>.
    /// </summary>
    public static class DrawTreeNodeEventArgsSkiaExtensions
    {
        extension (DrawTreeNodeEventArgs e)
        {
            /// <summary>Gets the canvas the tree is being painted onto, when raised from a paint pass.</summary>
            public SKCanvas? Canvas => GetCanvas (e);
        }

        /// <summary>Gets the canvas the tree is being painted onto, when raised from a paint pass. For callers before C# 14.</summary>
        public static SKCanvas? GetCanvas (DrawTreeNodeEventArgs e)
        {
            Guard.ThrowIfNull (e);
            return e.Render?.SkiaCanvas;
        }
    }

    /// <summary>
    /// The typefaces of a <see cref="ThemeScope"/> and a <see cref="ControlStyle"/>, as <see cref="SKTypeface"/>.
    /// </summary>
    public static class StyleSkiaExtensions
    {
        extension (ThemeScope scope)
        {
            /// <summary>Gets or sets the scope's default font. A typeface the system cannot find by name is registered privately.</summary>
            public SKTypeface UIFont { get => GetUIFont (scope); set => SetUIFont (scope, value); }

            /// <summary>Gets or sets the scope's default bold font.</summary>
            public SKTypeface UIFontBold { get => GetUIFontBold (scope); set => SetUIFontBold (scope, value); }
        }

        extension (ControlStyle style)
        {
            /// <summary>Gets or sets the typeface this style uses, or null to inherit it.</summary>
            public SKTypeface? Font { get => GetFont (style); set => SetFont (style, value); }
        }

        /// <summary>Gets the scope's default font. For callers before C# 14.</summary>
        public static SKTypeface GetUIFont (ThemeScope scope) { Guard.ThrowIfNull (scope); return scope.UIFont.SkiaTypeface; }

        /// <summary>Sets the scope's default font. For callers before C# 14.</summary>
        public static void SetUIFont (ThemeScope scope, SKTypeface value) { Guard.ThrowIfNull (scope); scope.UIFont = RenderTypeface.From (value); }

        /// <summary>Gets the scope's default bold font. For callers before C# 14.</summary>
        public static SKTypeface GetUIFontBold (ThemeScope scope) { Guard.ThrowIfNull (scope); return scope.UIFontBold.SkiaTypeface; }

        /// <summary>Sets the scope's default bold font. For callers before C# 14.</summary>
        public static void SetUIFontBold (ThemeScope scope, SKTypeface value) { Guard.ThrowIfNull (scope); scope.UIFontBold = RenderTypeface.From (value); }

        /// <summary>Gets the typeface a style uses, or null to inherit it. For callers before C# 14.</summary>
        public static SKTypeface? GetFont (ControlStyle style) { Guard.ThrowIfNull (style); return style.Font?.SkiaTypeface; }

        /// <summary>Sets the typeface a style uses, or null to inherit it. For callers before C# 14.</summary>
        public static void SetFont (ControlStyle style, SKTypeface? value) { Guard.ThrowIfNull (style); style.Font = RenderTypeface.FromNullable (value); }
    }
}

namespace Majorsilence.Forms.Skia
{
    // Conversions are ordinary extension methods, so they live in their own namespace: an assembly that sees the
    // core's internal ones (its backends, its tests) would otherwise find two equally good candidates.

    /// <summary>
    /// Conversions between the System.Drawing types Majorsilence.Forms exposes and their SkiaSharp counterparts.
    /// </summary>
    public static class SkiaConversions
    {
        /// <summary>Converts a <see cref="System.Drawing.Color"/> to an <see cref="SKColor"/>.</summary>
        /// <remarks>A system colour (<c>SystemColors.Control</c>) converts to this library's palette value for it.</remarks>
        public static SKColor ToSKColor (this System.Drawing.Color color) => SystemColorPalette.ToSKColor (color);

        /// <summary>Converts an <see cref="SKColor"/> to a <see cref="System.Drawing.Color"/>.</summary>
        public static System.Drawing.Color ToDrawingColor (this SKColor color)
            => System.Drawing.Color.FromArgb (color.Alpha, color.Red, color.Green, color.Blue);

        /// <summary>Returns a copy of the SkiaSharp bitmap behind an <see cref="Image"/>, or null when it has none.</summary>
        public static SKBitmap? ToSKBitmap (this Image image) => BitmapCopy.Of (image?.GetSKBitmap ());

        /// <summary>Wraps a copy of a SkiaSharp bitmap as a <see cref="Bitmap"/>.</summary>
        public static Bitmap ToBitmap (this SKBitmap bitmap)
        {
            Guard.ThrowIfNull (bitmap);
            return new Bitmap (BitmapCopy.Of (bitmap)!);
        }

        /// <summary>Converts a SkiaSharp image to a <see cref="Bitmap"/>.</summary>
        public static Bitmap ToBitmap (this SKImage image)
        {
            Guard.ThrowIfNull (image);
            return new Bitmap (SKBitmap.FromImage (image));
        }
    }

    /// <summary>
    /// The typefaces of the theme, which the core no longer exposes as <see cref="SKTypeface"/>. A CSS theme's
    /// <c>font-family</c> sets the same values without SkiaSharp.
    /// </summary>
    public static class ThemeSkia
    {
        /// <summary>Gets or sets the default font used by controls. A typeface the system cannot find by name is registered privately.</summary>
        public static SKTypeface UIFont { get => Theme.UIFont.SkiaTypeface; set => Theme.UIFont = RenderTypeface.From (value); }

        /// <summary>Gets or sets the default bold font used by controls.</summary>
        public static SKTypeface UIFontBold { get => Theme.UIFontBold.SkiaTypeface; set => Theme.UIFontBold = RenderTypeface.From (value); }
    }
}
