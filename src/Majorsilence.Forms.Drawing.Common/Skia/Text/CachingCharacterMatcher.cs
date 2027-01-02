using System.Collections.Concurrent;
using SkiaSharp;
using Topten.RichTextKit;

namespace Majorsilence.Forms.Drawing.Rendering
{
    // RichTextKit's font fallback asks the platform font manager about every code point the run's typeface has no
    // glyph for, every time a block is laid out, and keeps no answer. A line end is such a code point in most fonts,
    // so laying out a document asked fontconfig once per line: four fifths of laying out a long TextBox's text (#683),
    // and a native call for every LF in every multi-line label. The answer for a family, style and code point does not
    // change until a font is loaded or unloaded, so it is kept here, the same way CachingFontMapper keeps the family
    // lookup.
    internal sealed class CachingCharacterMatcher : ICharacterMatcher
    {
        private readonly record struct Key (string Family, int Weight, int Width, SKFontStyleSlant Slant, int Character, int Fonts);

        // Text in a script the UI font lacks asks about each of its characters; past this many entries the cache is
        // dropped and refilled rather than growing without bound.
        private const int MaxEntries = 16384;

        private readonly ConcurrentDictionary<Key, SKTypeface?> cache = new ();
        private readonly ICharacterMatcher inner;

        // False where the platform's font manager has next to nothing to offer (browser-wasm has the one
        // face "Noto Mono"); a test passes it to take that path on a machine that has fonts.
        private readonly bool? platform_has_fonts;

        internal CachingCharacterMatcher (ICharacterMatcher inner, bool? platformHasFonts = null)
        {
            this.inner = inner;
            platform_has_fonts = platformHasFonts;
        }

        // The font manager's answer; or, where it has no real fonts and its answer cannot draw the
        // character, a bundled face that can, or one the app loaded. Without this a browser draws a box for every
        // character the UI font lacks, the black circle of a password box among them.
        private SKTypeface? Match (string familyName, int weight, int width, SKFontStyleSlant slant, string[]? bcp47, int character)
        {
            var typeface = inner.MatchCharacter (familyName, weight, width, slant, bcp47!, character);

            if (platform_has_fonts ?? Majorsilence.Forms.Drawing.FontSubstitution.PlatformHasFonts)
                return typeface;

            if (typeface is not null && typeface.ContainsGlyph (character))
                return typeface;

            return Majorsilence.Forms.Drawing.FontSubstitution.EmbeddedCovering (character, new SKFontStyle (weight, width, slant)) ?? typeface;
        }

        public SKTypeface? MatchCharacter (string familyName, int weight, int width, SKFontStyleSlant slant, string[]? bcp47, int character)
        {
            // Language-tagged queries are rare (FontFallback passes none) and their answer depends on the tags.
            if (bcp47 is { Length: > 0 })
                return Match (familyName, weight, width, slant, bcp47, character);

            var key = new Key (familyName ?? string.Empty, weight, width, slant, character, Majorsilence.Forms.Drawing.Text.PrivateFontRegistry.Version);

            if (cache.TryGetValue (key, out var typeface))
                return typeface;

            typeface = Match (familyName!, weight, width, slant, bcp47, character);

            if (cache.Count >= MaxEntries)
                cache.Clear ();

            return cache.GetOrAdd (key, typeface);
        }

        // Wraps whatever matcher is installed, RichTextKit's own unless an app replaced it. Idempotent.
        internal static void Install ()
        {
            if (FontFallback.CharacterMatcher is not CachingCharacterMatcher)
                FontFallback.CharacterMatcher = new CachingCharacterMatcher (FontFallback.CharacterMatcher);
        }
    }
}
