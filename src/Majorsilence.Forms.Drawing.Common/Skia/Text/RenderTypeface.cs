using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>A font face without a size: the handle the core holds where it held an <c>SKTypeface</c> (#686 stage 4).</summary>
    /// <remarks>
    /// Interned: one instance per engine typeface, so the core's reference comparisons (a style's font changed or
    /// not, a cached layout's face) mean what they meant with the engine's own objects. Typefaces live for the
    /// process (they come from caches), and the table holds its entries no longer than the typeface itself.
    /// </remarks>
    internal sealed class RenderTypeface
    {
        private static readonly ConditionalWeakTable<SKTypeface, RenderTypeface> interned = new ();

        private RenderTypeface (SKTypeface typeface)
        {
            SkiaTypeface = typeface;
        }

        internal SKTypeface SkiaTypeface { get; }

        /// <summary>The handle for an engine typeface: the same instance every time for the same typeface.</summary>
        internal static RenderTypeface From (SKTypeface typeface)
            => interned.GetValue (typeface, static face => new RenderTypeface (face));

        [return: NotNullIfNotNull (nameof (typeface))]
        internal static RenderTypeface? FromNullable (SKTypeface? typeface)
            => typeface is null ? null : From (typeface);

        /// <summary>The engine's default face.</summary>
        public static RenderTypeface Default => From (SKTypeface.Default);

        public string FamilyName => SkiaTypeface.FamilyName;

        public bool IsBold => SkiaTypeface.IsBold;

        public bool IsItalic => SkiaTypeface.IsItalic;

        public RenderFontWeight Weight => (RenderFontWeight) SkiaTypeface.FontWeight;

        public RenderFontWidth Width => (RenderFontWidth) SkiaTypeface.FontWidth;

        public RenderFontSlant Slant => SkiaTypeface.FontSlant.ToRender ();

        /// <summary>Whether text laid out by this face's family name finds it: privately registered, or the font manager's.</summary>
        /// <remarks>Layout resolves a face from the family name (CachingFontMapper), so a face made from a file or bytes
        /// the app bundles is drawn only once it is registered (Theme.Register).</remarks>
        public bool IsFoundByFamilyName
        {
            get {
                if (Majorsilence.Forms.Drawing.Text.PrivateFontRegistry.Resolve (FamilyName, SkiaTypeface.FontStyle) is not null)
                    return true;

                // Not disposed: SkiaSharp hands back a shared wrapper per native face, which may be one in use.
                var match = SKFontManager.Default.MatchFamily (FamilyName, SkiaTypeface.FontStyle);
                return match is not null && string.Equals (match.FamilyName, FamilyName, System.StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <inheritdoc/>
        public override string ToString () => FamilyName;
    }
}
