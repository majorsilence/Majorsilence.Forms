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

        // --- Looking faces up. Each is a font-manager query (fontconfig on Linux, milliseconds), so callers cache. ---

        /// <summary>The font manager's face for a family and style; null when it has none. A null family is its default.</summary>
        public static RenderTypeface? FromFamilyName (string? family, RenderFontWeight weight = RenderFontWeight.Normal,
            RenderFontWidth width = RenderFontWidth.Normal, RenderFontSlant slant = RenderFontSlant.Upright)
            => FromNullable (SKTypeface.FromFamilyName (family, weight.ToSkia (), width.ToSkia (), slant.ToSkia ()));

        /// <summary>A face for the family through <c>FontSubstitution</c>: a substitute or bundled face where the platform
        /// lacks the family, rather than the font manager's own default.</summary>
        public static RenderTypeface Substitute (string family, RenderFontWeight weight = RenderFontWeight.Normal,
            RenderFontWidth width = RenderFontWidth.Normal, RenderFontSlant slant = RenderFontSlant.Upright)
            => From (FontSubstitution.ResolveWhereNoSystemFonts (family, new SKFontStyle (weight.ToSkia (), width.ToSkia (), slant.ToSkia ())));

        /// <summary>Whether the font manager has the family itself (not a fallback) in this style. The face it looks up is
        /// released at once.</summary>
        public static bool SystemHasFamily (string family, RenderFontWeight weight = RenderFontWeight.Normal,
            RenderFontSlant slant = RenderFontSlant.Upright)
        {
            using var typeface = SKTypeface.FromFamilyName (family, weight.ToSkia (), SKFontStyleWidth.Normal, slant.ToSkia ());
            return typeface is not null && string.Equals (typeface.FamilyName, family, System.StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Whether the font manager's face for the family is fixed-pitch. The face is released at once.</summary>
        public static bool IsFixedPitchFamily (string family)
        {
            using var typeface = SKTypeface.FromFamilyName (family);
            return typeface?.IsFixedPitch == true;
        }

        /// <summary>The faces of a family this library bundles (Drawing.Common's embedded fonts).</summary>
        public static System.Collections.Generic.IReadOnlyList<RenderTypeface> EmbeddedFaces (string family)
        {
            var faces = FontSubstitution.EmbeddedFaces (family);
            var handles = new RenderTypeface[faces.Count];
            for (var i = 0; i < handles.Length; i++)
                handles[i] = From (faces[i]);
            return handles;
        }

        /// <summary>The face's ascent (negative, up) and descent at a pixel size, from its font metrics.</summary>
        public (float Ascent, float Descent) GetVerticalMetrics (float pixelSize)
        {
            using var font = new SKFont (SkiaTypeface, pixelSize);
            font.GetFontMetrics (out var metrics);
            return (metrics.Ascent, metrics.Descent);
        }

        public bool IsFixedPitch => SkiaTypeface.IsFixedPitch;

        /// <summary>The families the font manager lists.</summary>
        public static System.Collections.Generic.IEnumerable<string> SystemFamilies => SKFontManager.Default.FontFamilies;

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
