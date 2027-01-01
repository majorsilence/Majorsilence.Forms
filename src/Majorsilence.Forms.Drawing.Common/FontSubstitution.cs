using SkiaSharp;

namespace Majorsilence.Forms.Drawing
{
    internal static class FontSubstitution
    {
        // Maps common Windows/macOS font names to ordered cross-platform alternatives.
        // Alternatives are tried in order; first one whose FamilyName round-trips correctly wins.
        private static readonly Dictionary<string, string[]> Table = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Arial"]                = ["Liberation Sans", "DejaVu Sans", "Helvetica", "FreeSans", "Noto Sans"],
            ["Times New Roman"]      = ["Liberation Serif", "DejaVu Serif", "FreeSerif", "Noto Serif"],
            ["Courier New"]          = ["Liberation Mono", "DejaVu Sans Mono", "FreeMono", "Noto Sans Mono", "Menlo"],
            ["Comic Sans MS"]        = ["DejaVu Sans", "Liberation Sans", "Noto Sans"],
            ["Impact"]               = ["DejaVu Sans Condensed", "DejaVu Sans", "Liberation Sans", "Noto Sans"],
            ["Tahoma"]               = ["DejaVu Sans", "Liberation Sans", "Noto Sans"],
            ["Verdana"]              = ["DejaVu Sans", "Liberation Sans", "Noto Sans"],
            ["Georgia"]              = ["DejaVu Serif", "Liberation Serif", "Noto Serif"],
            ["Trebuchet MS"]         = ["DejaVu Sans", "Liberation Sans", "Noto Sans"],
            ["Calibri"]              = ["Carlito", "DejaVu Sans", "Liberation Sans", "Noto Sans"],
            ["Cambria"]              = ["Caladea", "DejaVu Serif", "Liberation Serif", "Noto Serif"],
            ["Helvetica"]            = ["Liberation Sans", "DejaVu Sans", "Arial", "Noto Sans"],
            ["Palatino Linotype"]    = ["FreeSerif", "Noto Serif", "DejaVu Serif"],
            ["Book Antiqua"]         = ["FreeSerif", "Noto Serif", "DejaVu Serif"],
            ["Century Gothic"]       = ["DejaVu Sans", "Liberation Sans", "Noto Sans"],
            ["Lucida Console"]       = ["DejaVu Sans Mono", "Liberation Mono", "Noto Sans Mono"],
            ["Lucida Sans Unicode"]  = ["DejaVu Sans", "Liberation Sans", "Noto Sans"],
            ["Microsoft Sans Serif"] = ["Liberation Sans", "DejaVu Sans", "Noto Sans"],
            ["MS Sans Serif"]        = ["Liberation Sans", "DejaVu Sans", "Noto Sans"],
            ["Wingdings"]            = ["DejaVu Sans", "Liberation Sans", "Noto Sans"],
            ["Symbol"]               = ["DejaVu Sans", "Liberation Sans", "Noto Sans"],

            // CSS-style generic names and the Windows shell font. Majorsilence.Forms asks for "sans-serif"
            // as its UI family off Windows and expects the platform's font manager to map it; where there
            // is no such mapping (browser-wasm) it must still land on a real face, not the font manager's
            // single built-in one. Noto Sans first because that is what those platforms resolve it to.
            ["sans-serif"]           = ["Noto Sans", "Liberation Sans", "DejaVu Sans"],
            ["system-ui"]            = ["Noto Sans", "Liberation Sans", "DejaVu Sans"],
            ["Segoe UI"]             = ["Noto Sans", "Liberation Sans", "DejaVu Sans"],
            ["serif"]                = ["Noto Serif", "Liberation Serif", "DejaVu Serif"],
            ["monospace"]            = ["Liberation Mono", "DejaVu Sans Mono", "Noto Sans Mono"],

            // Merged in from the Majorsilence.Forms-side substitution table during the drawing
            // consolidation: CJK and a few legacy Windows families this table was missing.
            ["Arial Narrow"]         = ["Liberation Sans Narrow", "FreeSans", "DejaVu Sans Condensed"],
            ["Times"]                = ["Liberation Serif", "FreeSerif", "DejaVu Serif"],
            ["Courier"]              = ["Liberation Mono", "FreeMono", "DejaVu Sans Mono"],
            ["Marlett"]              = ["DejaVu Sans", "Liberation Sans", "Noto Sans"],
            ["Arial Unicode MS"]     = ["Noto Sans", "DejaVu Sans", "Liberation Sans"],
            ["MS Gothic"]            = ["Noto Sans CJK JP", "VL Gothic", "Noto Sans"],
            ["MS Mincho"]            = ["Noto Serif CJK JP", "IPAMincho", "Noto Serif"],
            ["SimSun"]               = ["Noto Serif CJK SC", "WenQuanYi Bitmap Song", "Noto Serif"],
            ["SimHei"]               = ["Noto Sans CJK SC", "WenQuanYi Zen Hei", "Noto Sans"],
            ["Microsoft YaHei"]      = ["Noto Sans CJK SC", "WenQuanYi Micro Hei", "Noto Sans"],
        };

        // Generic and shell family names a platform maps itself; see Resolve.
        private static readonly HashSet<string> PlatformMapped = new(StringComparer.OrdinalIgnoreCase)
        {
            "sans-serif", "system-ui", "serif", "monospace", "Segoe UI",
        };

        // A font manager with at most one family (browser-wasm: "Noto Mono") has nothing to map names to.
        private static readonly Lazy<bool> _platformHasFonts = new(() => SKFontManager.Default.FontFamilyCount > 1);

        internal static bool PlatformHasFonts => _platformHasFonts.Value;

        /// <summary>
        /// Resolves through <see cref="Resolve"/> only on a platform with no fonts of its own (browser-wasm); anywhere
        /// else it is the platform's own answer, exactly as a direct <c>SKTypeface.FromFamilyName</c> call gives.
        /// For callers that predate the substitution table and whose desktop behaviour (and tests) depend on the
        /// platform's mapping of a missing family.
        /// </summary>
        internal static SKTypeface ResolveWhereNoSystemFonts(string familyName, SKFontStyle style)
            => PlatformHasFonts
                ? SKTypeface.FromFamilyName(familyName, style) ?? SKTypeface.Default
                : Resolve(familyName, style);

        // Fonts loaded from embedded resources, keyed by (FamilyName, SKFontStyle).
        private static readonly Dictionary<(string, SKFontStyle), SKTypeface> _embedded;
        // Held to prevent GC of the underlying native buffers.
        private static readonly List<SKData> _embeddedData = [];

        static FontSubstitution()
        {
            _embedded = LoadEmbeddedFonts();
        }

        private static Dictionary<(string, SKFontStyle), SKTypeface> LoadEmbeddedFonts()
        {
            var result = new Dictionary<(string, SKFontStyle), SKTypeface>();
            var assembly = typeof(FontSubstitution).Assembly;

            foreach (var resourceName in assembly.GetManifestResourceNames())
            {
                if (!resourceName.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) &&
                    !resourceName.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    using var stream = assembly.GetManifestResourceStream(resourceName);
                    if (stream == null) continue;

                    // SKData.Create reads the stream; we keep the SKData alive so the
                    // native buffer remains valid for the lifetime of the typeface.
                    var data = SKData.Create(stream);
                    _embeddedData.Add(data);

                    var typeface = SKTypeface.FromData(data);
                    if (typeface == null) continue;

                    result[(typeface.FamilyName, StyleOf(typeface))] = typeface;
                }
                catch { /* skip any malformed resource */ }
            }

            return result;
        }

        /// <summary>The bundled faces of a family (any style), whatever the platform has installed.</summary>
        internal static IReadOnlyList<SKTypeface> EmbeddedFaces(string familyName)
            => _embedded.Where(e => string.Equals(e.Key.Item1, familyName, StringComparison.OrdinalIgnoreCase)).Select(e => e.Value).ToList();

        /// <summary>
        /// Resolves a font family name to an SKTypeface, trying cross-platform substitutes
        /// and finally bundled embedded fonts when the requested font is not installed.
        /// </summary>
        public static SKTypeface Resolve(string familyName, SKFontStyle style)
        {
            // Every uncached call asks the platform font manager (fontconfig on Linux) for the family and then for
            // each substitute: about 8 ms a call, paid by every FontFamily metric, IsStyleAvailable and
            // GraphicsPath.AddString (FontBenchmarks). The answer for a name and style does not change while the
            // process runs, and the typefaces handed out were already shared (callers must not dispose them).
            // Bounded crudely: past the limit the map is dropped and refilled.
            var key = (familyName ?? string.Empty, style.Weight, style.Width, (int)style.Slant);
            if (_resolved.TryGetValue(key, out var cached))
                return cached;

            System.Threading.Interlocked.Increment(ref _uncachedResolves);
            var typeface = ResolveUncached(key.Item1, style);
            if (_resolved.Count >= ResolvedLimit)
                _resolved.Clear();
            return _resolved.GetOrAdd(key, typeface);
        }

        // For tests: how many lookups have gone to the platform font manager.
        private static int _uncachedResolves;
        internal static int UncachedResolves => System.Threading.Volatile.Read(ref _uncachedResolves);

        private const int ResolvedLimit = 512;
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int, int, int), SKTypeface> _resolved = new();

        private static SKTypeface ResolveUncached(string familyName, SKFontStyle style)
        {
            // Names the platform's own font manager maps ("sans-serif", the shell font). Where the platform
            // has real fonts its answer is the right one and callers (the theme's font-family matching, the
            // ambient default font) depend on it being a family the system really has, so leave it alone.
            // Only a platform with no fonts to map to (browser-wasm) needs the bundled ones.
            if (PlatformMapped.Contains(familyName.Trim()) && PlatformHasFonts)
                return SKTypeface.FromFamilyName(familyName, style) ?? SKTypeface.Default;

            // 1. Try system font — if it actually matched, use it.
            var typeface = SKTypeface.FromFamilyName(familyName, style);
            if (IsMatch(typeface, familyName))
                return typeface!;

            // 2. Walk the substitution table: prefer system-installed, then embedded.
            if (Table.TryGetValue(familyName, out var alternatives))
            {
                foreach (var alt in alternatives)
                {
                    var sys = SKTypeface.FromFamilyName(alt, style);
                    if (IsMatch(sys, alt))
                        return sys!;

                    var emb = GetEmbedded(alt, style);
                    if (emb != null)
                        return emb;
                }
            }

            // 3. Try an embedded version of the originally requested family.
            var direct = GetEmbedded(familyName, style);
            if (direct != null)
                return direct;

            // 4. Accept whatever the OS gave us (its own substitute) or fall back to default.
            return typeface ?? SKTypeface.Default;
        }

        // The embedded table is keyed by the four shared SKFontStyle instances (StyleOf), and
        // SKFontStyle compares by reference. A style built from a weight and slant (as Font's typeface
        // cache does) is never one of them, so map it to the matching shared instance first.
        private static SKFontStyle Canonical(SKFontStyle style)
        {
            bool bold = style.Weight >= (int)SKFontStyleWeight.SemiBold;
            bool italic = style.Slant != SKFontStyleSlant.Upright;
            if (bold && italic) return SKFontStyle.BoldItalic;
            if (bold) return SKFontStyle.Bold;
            if (italic) return SKFontStyle.Italic;
            return SKFontStyle.Normal;
        }

        private static SKTypeface? GetEmbedded(string familyName, SKFontStyle style)
        {
            style = Canonical(style);
            if (_embedded.TryGetValue((familyName, style), out var exact))
                return exact;
            // If the exact weight/slant isn't embedded, fall back to Regular so at least
            // the right family is used (SkiaSharp will synthesize bold/italic as needed).
            if (_embedded.TryGetValue((familyName, SKFontStyle.Normal), out var regular))
                return regular;
            return null;
        }

        private static SKFontStyle StyleOf(SKTypeface typeface)
        {
            if (typeface.IsBold && typeface.IsItalic) return SKFontStyle.BoldItalic;
            if (typeface.IsBold) return SKFontStyle.Bold;
            if (typeface.IsItalic) return SKFontStyle.Italic;
            return SKFontStyle.Normal;
        }

        private static bool IsMatch(SKTypeface? typeface, string requestedFamily) =>
            typeface != null &&
            string.Equals(typeface.FamilyName, requestedFamily.Trim(), StringComparison.OrdinalIgnoreCase);
    
        // The bundled faces asked, in this order, for a character the font manager of a platform without
        // fonts has no face for. Noto Sans first because it is what the UI font resolves to there; the
        // Liberation faces next because they carry the symbols Noto Sans leaves to other fonts (the black
        // circle of a password box, arrows). Any other bundled family comes after these.
        private static readonly string[] BundledFallbackFamilies = [
            "Noto Sans", "Liberation Sans", "Liberation Serif", "Liberation Mono",
            "Noto Sans Symbols", "Noto Sans Hebrew", "Noto Sans Arabic",
        ];

        /// <summary>
        /// A bundled face with a glyph for <paramref name="codepoint"/>, else one an app loaded with
        /// <see cref="Text.PrivateFontCollection"/>, or null when none has one.
        /// </summary>
        internal static SKTypeface? EmbeddedCovering (int codepoint, SKFontStyle style)
        {
            var families = BundledFallbackFamilies.Concat (_embedded.Keys.Select (k => k.Item1).Distinct ());

            foreach (var family in families) {
                var face = GetEmbedded (family, style);
                if (face is not null && face.ContainsGlyph (codepoint))
                    return face;
            }

            return Text.PrivateFontRegistry.Covering (codepoint, style);
        }

        // Resolved fallback faces, keyed by codepoint and the fonts there were (PrivateFontRegistry.Version).
        // Font matching is a real lookup through the platform's font manager, and text is laid out on every
        // paint -- doing it per character per frame is far too slow to leave uncached.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int Codepoint, int Fonts), SKTypeface?> fallbackByCodepoint = new ();

        // Same, but for VARIATION SELECTOR-16 (below): a character asking specifically for its emoji
        // presentation needs a face found through the "give me the emoji one" hint, kept apart from the
        // plain fallback cache above because the two can legitimately disagree for the same codepoint
        // (a warning sign's plain-text face and its emoji face are two different fonts).
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, SKTypeface?> emojiFallbackByCodepoint = new ();

        private const char EmojiPresentation = '️'; // VARIATION SELECTOR-16: draw the preceding character as an emoji.
        private const char TextPresentation = '︎';  // VARIATION SELECTOR-15: draw the preceding character as plain text.

        // Each platform's own colour emoji face, tried by name before falling back to a hinted font-manager
        // search. SKFontManager.Default.MatchCharacter (null, ["und-Zsye"], codepoint) -- the "give me the
        // emoji one" hint -- works as documented through fontconfig on Linux, but CoreText on macOS silently
        // ignored the und-Zsye script subtag under SkiaSharp 3 and returned its ordinary text-fallback face
        // instead (confirmed against a real macOS CI runner: it resolved "Hiragino Sans", a CJK text font,
        // while "Apple Color Emoji" sat installed and untried in the same font list; SkiaSharp 4.159.0 answers
        // "Apple Color Emoji" there, and the names are still tried first). Naming the face directly is exactly the
        // approach FontSubstitution.Table above already takes for the same reason -- a platform API that
        // does not reliably answer "which face has X" is worked around with a known-name list instead.
        private static readonly string[] KnownEmojiFontFamilies = [
            "Apple Color Emoji",  // macOS, iOS
            "Segoe UI Emoji",     // Windows
            "Noto Color Emoji",   // Linux, Android
        ];

        /// <summary>
        /// Splits <paramref name="text"/> into the longest possible runs that a single typeface can
        /// actually render, substituting a face that has the glyph wherever
        /// <paramref name="primary"/> does not.
        /// </summary>
        /// <remarks>
        /// Needed by every path that works one <see cref="SKFont"/> at a time -- glyph outlines in
        /// particular. A bare SKFont renders any codepoint its typeface lacks as tofu, so a string
        /// mixing scripts (or any CJK/emoji text drawn with a Latin UI font) came out as a row of
        /// boxes. Whitespace stays in the current run rather than forcing a split, which keeps runs
        /// long and the advance widths consistent with how the text was measured.
        ///
        /// A character followed by VARIATION SELECTOR-16 (U+FE0F) asks explicitly for its emoji
        /// presentation, which a plain UI font commonly cannot draw even when it has some glyph for the
        /// bare character -- WARNING SIGN (U+26A0) is exactly this: most text fonts include its
        /// monochrome triangle, so <paramref name="primary"/> looked like it already covered "⚠" and the
        /// following, invisible U+FE0F was resolved on its own, achieving nothing. The selector is
        /// resolved together with the character it modifies, through a font-manager query that asks for
        /// the emoji-presentation face specifically, and both codepoints stay in one run either way, so
        /// the selector is never measured as a glyph of its own (found and filed as #271/#281).
        /// </remarks>
        public static List<(string Text, SKTypeface Typeface)> SplitByCoverage (string text, SKTypeface primary)
        {
            var runs = new List<(string, SKTypeface)> ();

            if (string.IsNullOrEmpty (text) || primary is null)
                return runs;

            var builder = new System.Text.StringBuilder ();
            var current = primary;

            // Walked by codepoint rather than by char: a surrogate pair is one glyph, and asking
            // whether a typeface covers half of one is meaningless. Hand-rolled because this assembly
            // also targets netstandard2.0, where System.Text.Rune does not exist.
            for (var i = 0; i < text.Length;) {
                var isPair = char.IsHighSurrogate (text[i]) && i + 1 < text.Length && char.IsLowSurrogate (text[i + 1]);
                var codepoint = isPair ? char.ConvertToUtf32 (text[i], text[i + 1]) : text[i];
                var length = isPair ? 2 : 1;

                // A following presentation selector is consumed here, with its base character, rather than
                // walked to on the next iteration: on its own it is invisible and covered by nothing in
                // particular, and it must land in the same run as the character it modifies regardless.
                var selectorAt = i + length;
                var hasSelector = selectorAt < text.Length && (text[selectorAt] == EmojiPresentation || text[selectorAt] == TextPresentation);
                var wantsEmoji = hasSelector && text[selectorAt] == EmojiPresentation;

                var face = wantsEmoji ? EmojiCovering (codepoint, primary) : Covering (codepoint, primary);

                if (hasSelector)
                    length += 1;

                // Whitespace and anything the run's face already covers extend the current run.
                if (builder.Length > 0 && !ReferenceEquals (face, current)
                    && !(length == 1 && char.IsWhiteSpace (text[i]))) {
                    runs.Add ((builder.ToString (), current));
                    builder.Clear ();
                    current = face;
                } else if (builder.Length == 0) {
                    current = face;
                }

                builder.Append (text, i, length);
                i += length;
            }

            if (builder.Length > 0)
                runs.Add ((builder.ToString (), current));

            return runs;
        }

        // Whether some character of the run has no glyph in primary. ASCII is taken as covered, so plain text costs a scan
        // and nothing else.
        private static bool NeedsFallback (ReadOnlySpan<char> text, SKTypeface primary)
        {
            for (var i = 0; i < text.Length; i++) {
                if (text[i] < 0x80)
                    continue;

                var isPair = char.IsHighSurrogate (text[i]) && i + 1 < text.Length && char.IsLowSurrogate (text[i + 1]);
                var codepoint = isPair ? char.ConvertToUtf32 (text[i], text[i + 1]) : text[i];
                if (isPair)
                    i++;

                // Spaces, joiners and variation selectors draw nothing, so a face without them loses nothing.
                if (!char.IsWhiteSpace (text[i]) && codepoint is not (>= 0x200B and <= 0x200F or >= 0xFE00 and <= 0xFE0F)
                    && !primary.ContainsGlyph (codepoint))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// The advance of a run in <paramref name="font"/>, taking characters it lacks from the faces
        /// <see cref="DrawRun"/> draws them with.
        /// </summary>
        public static float MeasureRun (ReadOnlySpan<char> text, Text.RunFont font)
            => NeedsFallback (text, font.Font.Typeface) ? Runs (text.ToString (), font.Font, null) : font.Measure (text);

        /// <summary>
        /// Draws a run from its left edge on <paramref name="baseline"/>, each character in the font's own face or, where
        /// that has no glyph for it, in one that does.
        /// </summary>
        public static void DrawRun (SKCanvas canvas, string text, float x, float baseline, SKFont font, SKPaint paint)
        {
            if (NeedsFallback (text.AsSpan (), font.Typeface))
                Runs (text, font, (run, face, at) => canvas.DrawText (run, x + at, baseline, SKTextAlign.Left, face, paint));
            else
                canvas.DrawText (text, x, baseline, SKTextAlign.Left, font, paint);
        }

        private static float Runs (string text, SKFont font, Action<string, SKFont, float>? draw)
        {
            var width = 0f;

            foreach (var (runText, runFace) in SplitByCoverage (text, font.Typeface)) {
                using var fallback = ReferenceEquals (runFace, font.Typeface)
                    ? null
                    : new SKFont (runFace, font.Size) { Subpixel = font.Subpixel, Edging = font.Edging, Hinting = font.Hinting };
                draw?.Invoke (runText, fallback ?? font, width);
                width += (fallback ?? font).MeasureText (runText);
            }

            return width;
        }

        // VARIATION SELECTOR-16 asks for the emoji presentation explicitly, so this looks for one even when
        // primary already has some (typically plain-text) glyph for the bare codepoint -- unlike Covering,
        // which only looks elsewhere once primary has nothing at all.
        private static SKTypeface EmojiCovering (int codepoint, SKTypeface primary)
        {
            var emoji = emojiFallbackByCodepoint.GetOrAdd (codepoint, FindEmojiFace);

            // No emoji-capable face on the system either: fall back to the ordinary rule rather than lose
            // the character, the same way Covering falls back to primary when nothing at all covers it.
            return emoji ?? Covering (codepoint, primary);
        }

        private static SKTypeface? FindEmojiFace (int codepoint)
        {
            foreach (var name in KnownEmojiFontFamilies) {
                var typeface = SKTypeface.FromFamilyName (name);
                if (!string.Equals (typeface.FamilyName, name, StringComparison.OrdinalIgnoreCase))
                    continue; // FromFamilyName fell back to something else -- this name isn't really installed
                if (typeface.ContainsGlyph (codepoint))
                    return typeface;
            }

            // None of the known names are installed (a Linux box with a different emoji font, say): fall
            // back to the hinted search, which is at least correct wherever the hint is honoured. Where there
            // are no fonts (browser-wasm) it answers with a face that cannot draw the character: no answer.
            var hinted = SKFontManager.Default.MatchCharacter (null, ["und-Zsye"], codepoint);
            return hinted?.ContainsGlyph (codepoint) == true ? hinted : null;
        }

        private static SKTypeface Covering (int codepoint, SKTypeface primary)
        {
            if (primary.ContainsGlyph (codepoint))
                return primary;

            var fallback = fallbackByCodepoint.GetOrAdd ((codepoint, Text.PrivateFontRegistry.Version), key => {
                var cp = key.Codepoint;
                var system = SKFontManager.Default.MatchCharacter (cp);

                // A platform without fonts (browser-wasm) has one face to offer, so ask the bundled ones.
                if (!PlatformHasFonts && (system is null || !system.ContainsGlyph (cp)))
                    return EmbeddedCovering (cp, SKFontStyle.Normal) ?? system;

                return system;
            });

            // No face on the system has it either: keep the primary so the caller still advances by a
            // sensible width rather than dropping the character.
            return fallback ?? primary;
        }
}
}
