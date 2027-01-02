using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Drawing.Rendering;
using Majorsilence.Forms.Drawing.Text;
using SkiaSharp;
using Topten.RichTextKit;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // A browser's font manager has one face, "Noto Mono", so character fallback found nothing for a
    // character the UI font lacks: a password box drew its black circles as empty boxes, and so did
    // arrows, although bundled faces have both. A platform without fonts now falls back to those.
    public class BundledGlyphFallbackTests
    {
        // A font manager with nothing to offer, as a browser's is for these characters.
        private sealed class NothingMatches : ICharacterMatcher
        {
            public SKTypeface? MatchCharacter (string familyName, int weight, int width, SKFontStyleSlant slant, string[]? bcp47, int character) => null;
        }

        private static SKTypeface? Match (bool platformHasFonts, int character) =>
            new CachingCharacterMatcher (new NothingMatches (), platformHasFonts)
                .MatchCharacter ("Noto Sans", 400, 5, SKFontStyleSlant.Upright, null, character);

        [Theory]
        [InlineData (TextBox.SystemPasswordChar)]
        [InlineData ('→')]
        [InlineData ('•')]
        public void A_platform_without_fonts_gets_a_bundled_face_that_has_the_character (char character)
        {
            var face = Match (platformHasFonts: false, character);

            Assert.NotNull (face);
            Assert.True (face!.ContainsGlyph (character));
        }

        [Fact]
        public void Where_the_platform_has_fonts_its_answer_stands ()
            => Assert.Null (Match (platformHasFonts: true, TextBox.SystemPasswordChar));

        [Fact]
        public void A_character_no_bundled_face_has_is_left_to_the_font_manager ()
        {
            Assert.Null (FontSubstitution.EmbeddedCovering ('中', SKFontStyle.Normal));
            Assert.Null (Match (platformHasFonts: false, '中'));
        }

        // An app in a browser downloads a font for a script when it meets text in it: after that text was drawn as boxes.
        [Fact]
        public void A_font_loaded_later_is_asked_too_until_it_is_unloaded ()
        {
            var matcher = new CachingCharacterMatcher (new NothingMatches (), platformHasFonts: false);
            string? Family () => matcher.MatchCharacter ("Noto Sans", 400, 5, SKFontStyleSlant.Upright, null, '中')?.FamilyName;
            Assert.Null (Family ());

            using (var fonts = new PrivateFontCollection ()) {
                fonts.AddMemoryFont (PrivateTestFont.Covering (PrivateTestFont.Family, '中'));
                Assert.Equal (PrivateTestFont.Family, Family ());
                Assert.NotEqual (PrivateTestFont.Family, matcher.MatchCharacter ("Noto Sans", 400, 5, SKFontStyleSlant.Upright, null, '→')?.FamilyName);
            }

            Assert.Null (Family ());
        }

        [Fact]
        public void Text_laid_out_before_a_font_is_loaded_is_laid_out_again ()
        {
            using var font = new Font ("Noto Sans", 14f);
            TextRenderer.MeasureText ("laid out before", font);
            Assert.True (TextLayoutEngine.CachedBlockCount > 0);

            using var fonts = new PrivateFontCollection ();
            fonts.AddMemoryFont (PrivateTestFont.Covering (PrivateTestFont.Family, '中'));

            Assert.Equal (0, TextLayoutEngine.CachedBlockCount);
        }
    }
}
