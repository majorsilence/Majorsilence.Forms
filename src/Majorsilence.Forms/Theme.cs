using System.Collections.Concurrent;
using Majorsilence.Forms.Drawing.Rendering;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Provides a repository of color resources.
    /// </summary>
    public static partial class Theme
    {
        private static int suspend_count;
        private static bool suspended_raise_waiting;

        private static readonly object _lock = new ();
        private static readonly ConcurrentDictionary<string, object> values = new ();

        // On Linux/macOS "Segoe UI Emoji" resolves to "Noto Color Emoji" via fontconfig — an emoji-
        // only font with no Latin glyphs. Every character then triggers a per-glyph fallback search,
        // making the first text render take ~1 second. Use "sans-serif" on non-Windows so fontconfig
        // maps it directly to a proper UI font (e.g. "Noto Sans").
        private static readonly string _uiFontFamily =
            System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform (System.Runtime.InteropServices.OSPlatform.Windows)
                ? "Segoe UI Emoji"
                : "sans-serif";

        // The font defaults every built-in theme shares. Created once (typeface lookup is not free) and
        // re-applied by SetBuiltInTheme, so switching to a built-in theme also undoes a custom theme's
        // fonts and sizes -- otherwise a CSS theme's --font-size would leak into the next theme.
        // A platform with no fonts to map "sans-serif" to (browser-wasm has one built-in face, a monospace
        // one) gets a bundled face; anywhere else it is the platform font manager's answer, as before.
        private static readonly RenderTypeface default_ui_font = RenderTypeface.Substitute (_uiFontFamily);
        private static readonly RenderTypeface default_ui_font_bold = RenderTypeface.Substitute (_uiFontFamily, RenderFontWeight.Bold);
        private const int default_font_size = 14;
        private const int default_item_font_size = 12;

        // A browser's root font size, so a 'rem' copied from a web stylesheet means here what it means there.
        private const int default_root_font_size = 16;

        static Theme ()
        {
            CachingFontMapper.Install ();
            CachingCharacterMatcher.Install ();
            Majorsilence.Forms.Drawing.Graphics.DefaultFontSize = () => FontSize;

            SetBuiltInTheme (BuiltInTheme.Default);
        }

        /// <summary>
        /// Pre-loads fonts into both the fontconfig cache (via SkiaSharp) and the RichTextKit
        /// FontMapper cache (via a dummy text measure). Call once on the UI thread at startup to
        /// prevent slow first-render delays. Safe to call multiple times — subsequent calls are
        /// instant because both caches are already populated.
        /// </summary>
        internal static void WarmupFonts ()
        {
            var font = UIFont;
            var bold = UIFontBold;
            var size = FontSize;
            // Warm HarfBuzz shaping and Skia glyph atlas for the full printable ASCII range so
            // that the first render of any control using standard text costs ~5ms instead of ~20ms.
            const string warmText = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .,!?:-_()[]/'\"";
            if (font is not null) TextMeasurer.MeasureText (warmText, font, size);
            if (bold is not null) TextMeasurer.MeasureText (warmText, bold, size);
        }

        /// <summary>
        /// The primary color uses for accents.
        /// </summary>
        public static System.Drawing.Color AccentColor {
            get => GetValue<System.Drawing.Color> (nameof (AccentColor));
            set => SetValue (nameof (AccentColor), value.ToPaintColor ());
        }

        /// <summary>
        /// The secondary color uses for accents.
        /// </summary>
        public static System.Drawing.Color AccentColor2 {
            get => GetValue<System.Drawing.Color> (nameof (AccentColor2));
            set => SetValue (nameof (AccentColor2), value.ToPaintColor ());
        }

        /// <summary>
        /// The default background color of a Form and Control.
        /// </summary>
        public static System.Drawing.Color BackgroundColor {
            get => GetValue<System.Drawing.Color> (nameof (BackgroundColor));
            set => SetValue (nameof (BackgroundColor), value.ToPaintColor ());
        }

        /// <summary>
        /// Pause raising ThemeChanged for better performance if changing many Theme elements.
        /// Resume with EndUpdate ().
        /// </summary>
        public static void BeginUpdate ()
        {
            lock (_lock) {
                suspend_count++;
            }
        }

        /// <summary>
        /// The low color used for Control borders.
        /// </summary>
        public static System.Drawing.Color BorderLowColor {
            get => GetValue<System.Drawing.Color> (nameof (BorderLowColor));
            set => SetValue (nameof (BorderLowColor), value.ToPaintColor ());
        }

        /// <summary>
        /// The mid color used for Control borders.
        /// </summary>
        public static System.Drawing.Color BorderMidColor {
            get => GetValue<System.Drawing.Color> (nameof (BorderMidColor));
            set => SetValue (nameof (BorderMidColor), value.ToPaintColor ());
        }

        /// <summary>
        /// The high color used for Control borders.
        /// </summary>
        public static System.Drawing.Color BorderHighColor {
            get => GetValue<System.Drawing.Color> (nameof (BorderHighColor));
            set => SetValue (nameof (BorderHighColor), value.ToPaintColor ());
        }

        /// <summary>
        /// The low color used for Controls.
        /// </summary>
        public static System.Drawing.Color ControlLowColor {
            get => GetValue<System.Drawing.Color> (nameof (ControlLowColor));
            set => SetValue (nameof (ControlLowColor), value.ToPaintColor ());
        }

        /// <summary>
        /// The mid color used for Controls.
        /// </summary>
        public static System.Drawing.Color ControlMidColor {
            get => GetValue<System.Drawing.Color> (nameof (ControlMidColor));
            set => SetValue (nameof (ControlMidColor), value.ToPaintColor ());
        }

        /// <summary>
        /// The mid-high color used for Controls.
        /// </summary>
        public static System.Drawing.Color ControlMidHighColor {
            get => GetValue<System.Drawing.Color> (nameof (ControlMidHighColor));
            set => SetValue (nameof (ControlMidHighColor), value.ToPaintColor ());
        }

        /// <summary>
        /// The high color used for Controls.
        /// </summary>
        public static System.Drawing.Color ControlHighColor {
            get => GetValue<System.Drawing.Color> (nameof (ControlHighColor));
            set => SetValue (nameof (ControlHighColor), value.ToPaintColor ());
        }

        /// <summary>
        /// The very high color used for Controls.
        /// </summary>
        public static System.Drawing.Color ControlVeryHighColor {
            get => GetValue<System.Drawing.Color> (nameof (ControlVeryHighColor));
            set => SetValue (nameof (ControlVeryHighColor), value.ToPaintColor ());
        }

        /// <summary>
        /// The low color used for highlighted elements, like hovered tabs or buttons.
        /// </summary>
        public static System.Drawing.Color ControlHighlightLowColor {
            get => GetValue<System.Drawing.Color> (nameof (ControlHighlightLowColor));
            set => SetValue (nameof (ControlHighlightLowColor), value.ToPaintColor ());
        }

        /// <summary>
        /// The mid color used for highlighted elements, like hovered tabs or buttons.
        /// </summary>
        public static System.Drawing.Color ControlHighlightMidColor {
            get => GetValue<System.Drawing.Color> (nameof (ControlHighlightMidColor));
            set => SetValue (nameof (ControlHighlightMidColor), value.ToPaintColor ());
        }

        /// <summary>
        /// The high color used for highlighted elements, like hovered tabs or buttons.
        /// </summary>
        public static System.Drawing.Color ControlHighlightHighColor {
            get => GetValue<System.Drawing.Color> (nameof (ControlHighlightHighColor));
            set => SetValue (nameof (ControlHighlightHighColor), value.ToPaintColor ());
        }

        /// <summary>
        /// Resume raising the ThemeChanged event after pausing with BeginUpdate ().
        /// </summary>
        public static void EndUpdate ()
        {
            bool should_raise;

            lock (_lock) {
                if (suspend_count == 0)
                    throw new InvalidOperationException ("EndUpdate called without matching BeginUpdate");

                suspend_count--;
                should_raise = suspend_count == 0 && suspended_raise_waiting;

                if (should_raise)
                    suspended_raise_waiting = false;
            }

            if (should_raise)
                InvokeThemeChanged ();
        }

        /// <summary>
        /// The default font size used by control.
        /// </summary>
        public static int FontSize {
            get => GetValue<int> (nameof (FontSize));
            set => SetValue (nameof (FontSize), value);
        }

        /// <summary>
        /// The foreground color used for text.
        /// </summary>
        public static System.Drawing.Color ForegroundColor {
            get => GetValue<System.Drawing.Color> (nameof (ForegroundColor));
            set => SetValue (nameof (ForegroundColor), value.ToPaintColor ());
        }

        /// <summary>
        /// A text color that is visible on an AccentColor background.
        /// </summary>
        public static System.Drawing.Color ForegroundColorOnAccent {
            get => GetValue<System.Drawing.Color> (nameof (ForegroundColorOnAccent));
            set => SetValue (nameof (ForegroundColorOnAccent), value.ToPaintColor ());
        }

        /// <summary>
        /// The color used for disabled text.
        /// </summary>
        public static System.Drawing.Color ForegroundDisabledColor {
            get => GetValue<System.Drawing.Color> (nameof (ForegroundDisabledColor));
            set => SetValue (nameof (ForegroundDisabledColor), value.ToPaintColor ());
        }

        // A ThemeScope made current by the control tree being painted, laid out or handling input wins
        // over the application theme for the tokens it sets (see ThemeScope).
        private static T GetValue<T> (string name)
            => ThemeScope.Current is { } scope && scope.TryGetValue (name, out var scoped) ? (T)scoped : (T)values[name];

        // The application theme's value, ignoring any current ThemeScope.
        internal static object GetGlobalValue (string name) => values[name];

        /// <summary>
        /// A smaller font size generally used for lists of items.
        /// </summary>
        public static int ItemFontSize {
            get => GetValue<int> (nameof (ItemFontSize));
            set => SetValue (nameof (ItemFontSize), value);
        }

        /// <summary>
        /// The size, in pixels, that one CSS <c>rem</c> stands for in a theme: <c>1.5rem</c> is one and a half times it. 16 by default, a
        /// browser's root font size, so a value copied from a web stylesheet keeps its size. It does not change any control's font.
        /// </summary>
        public static int RootFontSize {
            get => GetValue<int> (nameof (RootFontSize));
            set => SetValue (nameof (RootFontSize), value);
        }

        /// <summary>
        /// The color used as the background for selected text.
        /// </summary>
        public static System.Drawing.Color TextSelectionBackgroundColor {
            get => GetValue<System.Drawing.Color> (nameof (TextSelectionBackgroundColor));
            set => SetValue (nameof (TextSelectionBackgroundColor), value.ToPaintColor ());
        }

        /// <summary>
        /// The color used to highlight a potentially destructive action.
        /// </summary>
        public static System.Drawing.Color WarningHighlightColor {
            get => GetValue<System.Drawing.Color> (nameof (WarningHighlightColor));
            set => SetValue (nameof (WarningHighlightColor), value.ToPaintColor ());
        }

        /// <summary>
        /// Changes or resets the application theme to a set of built-in defaults.
        /// </summary>
        /// <param name="theme"></param>
        public static void SetBuiltInTheme (BuiltInTheme theme)
        {
            // We always reset the colors, even if we were already using the current theme.
            // This resets any modification the user made, which feels like the expected behavior.

            // The flat themes are stylesheets: each extends Light or Dark, which comes back here for the reset.
            if (FlatThemes.For (theme) is { } sheet) {
                ApplyStyleSheet (sheet);
                return;
            }

            BeginUpdate ();
            try {

            FillBuiltInTheme (values, theme);

            // A built-in theme resets everything a theme can set, and a CSS theme's control rules are
            // part of that (Theme.Css.cs). Runs after the colors so the re-run type defaults read them.
            ClearStyleSheetRules ();

            RaiseThemeChanged ();
            } finally {
                // Always balance BeginUpdate even if a ThemeChanged subscriber threw while resuming --
                // a leaked suspend count silently suppresses every later theme broadcast in the process.
                EndUpdate ();
            }
        }

        // The values a built-in theme sets: into the global table, or a ThemeScope's (whose `values`
        // parameter deliberately shadows the global one, so the palette below is written once).
        internal static void FillBuiltInTheme (IDictionary<string, object> values, BuiltInTheme theme)
        {
            values[nameof (UIFont)] = default_ui_font;
            values[nameof (UIFontBold)] = default_ui_font_bold;
            values[nameof (FontSize)] = default_font_size;
            values[nameof (ItemFontSize)] = default_item_font_size;
            values[nameof (RootFontSize)] = default_root_font_size;

            // TODO: BuiltInTheme.Default should detect the OS setting. Currently it just uses Light.
            switch (theme) {
                case BuiltInTheme.Dark:
                    values[nameof (BackgroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF282828));
                    values[nameof (BorderLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF505050));
                    values[nameof (BorderMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF808080));
                    values[nameof (BorderHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFA0A0A0));
                    values[nameof (ControlLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF282828));
                    values[nameof (ControlMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF505050));
                    values[nameof (ControlMidHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF686868));
                    values[nameof (ControlHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF808080));
                    values[nameof (ControlVeryHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFEFEBEF));
                    values[nameof (ControlHighlightLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFA8A8A8));
                    values[nameof (ControlHighlightMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF828282));
                    values[nameof (ControlHighlightHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF505050));
                    values[nameof (ForegroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFDEDEDE));
                    values[nameof (ForegroundDisabledColor)] = System.Drawing.Color.FromArgb (150, 150, 150);
                    values[nameof (ForegroundColorOnAccent)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFFFFF));
                    values[nameof (AccentColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF096085));
                    values[nameof (AccentColor2)] = System.Drawing.Color.FromArgb (0, 120, 212);
                    values[nameof (TextSelectionBackgroundColor)] = System.Drawing.Color.FromArgb (153, 201, 239);
                    values[nameof (WarningHighlightColor)] = System.Drawing.Color.FromArgb (232, 17, 35);
                    break;
                case BuiltInTheme.Classic:
                    values[nameof (BackgroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFC0C0C0));
                    values[nameof (BorderLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF808080));
                    values[nameof (BorderMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF404040));
                    values[nameof (BorderHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF000000));
                    values[nameof (ControlLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFFFFF));
                    values[nameof (ControlMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFC0C0C0));
                    values[nameof (ControlMidHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFDFDFDF));
                    values[nameof (ControlHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF808080));
                    values[nameof (ControlVeryHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF404040));
                    values[nameof (ControlHighlightLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFFFFF));
                    values[nameof (ControlHighlightMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFC0C0C0));
                    values[nameof (ControlHighlightHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF808080));
                    values[nameof (ForegroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF000000));
                    values[nameof (ForegroundDisabledColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF808080));
                    values[nameof (ForegroundColorOnAccent)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFFFFF));
                    values[nameof (AccentColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF000080));
                    values[nameof (AccentColor2)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF0000FF));
                    values[nameof (TextSelectionBackgroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF000080));
                    values[nameof (WarningHighlightColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFF0000));
                    break;
                case BuiltInTheme.Aero:
                    values[nameof (BackgroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFE8EEF4));
                    values[nameof (BorderLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF9EB6CE));
                    values[nameof (BorderMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF5A7EA8));
                    values[nameof (BorderHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF3C556E));
                    values[nameof (ControlLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFFFFF));
                    values[nameof (ControlMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFDCE9F7));
                    values[nameof (ControlMidHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFBFD8F2));
                    values[nameof (ControlHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF9AC0E8));
                    values[nameof (ControlVeryHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF5A7EA8));
                    values[nameof (ControlHighlightLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFDDF0FE));
                    values[nameof (ControlHighlightMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFB8E0FB));
                    values[nameof (ControlHighlightHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF3C7FB1));
                    values[nameof (ForegroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF000000));
                    values[nameof (ForegroundDisabledColor)] = System.Drawing.Color.FromArgb (160, 160, 160);
                    values[nameof (ForegroundColorOnAccent)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFFFFF));
                    values[nameof (AccentColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF1C7CC7));
                    values[nameof (AccentColor2)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF0058A8));
                    values[nameof (TextSelectionBackgroundColor)] = System.Drawing.Color.FromArgb (153, 201, 239);
                    values[nameof (WarningHighlightColor)] = System.Drawing.Color.FromArgb (232, 17, 35);
                    break;
                case BuiltInTheme.PointOfSale:
                    values[nameof (BackgroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF002147));
                    values[nameof (BorderLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF0059B3));
                    values[nameof (BorderMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF3385FF));
                    values[nameof (BorderHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFFFFF));
                    values[nameof (ControlLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF002147));
                    values[nameof (ControlMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF0059B3));
                    values[nameof (ControlMidHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF0072C6));
                    values[nameof (ControlHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF3385FF));
                    values[nameof (ControlVeryHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFFFFF));
                    values[nameof (ControlHighlightLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFC107));
                    values[nameof (ControlHighlightMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFA000));
                    values[nameof (ControlHighlightHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFF6F00));
                    values[nameof (ForegroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFFFFF));
                    values[nameof (ForegroundDisabledColor)] = System.Drawing.Color.FromArgb (140, 160, 190);
                    values[nameof (ForegroundColorOnAccent)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF000000));
                    values[nameof (AccentColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFC107));
                    values[nameof (AccentColor2)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF43A047));
                    values[nameof (TextSelectionBackgroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFC107));
                    values[nameof (WarningHighlightColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFE53935));
                    break;
                case BuiltInTheme.HotDog:
                    values[nameof (BackgroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFF3D18B));
                    values[nameof (BorderLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFC72C));
                    values[nameof (BorderMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFD62828));
                    values[nameof (BorderHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF7B3F00));
                    values[nameof (ControlLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFF3D6));
                    values[nameof (ControlMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFF3D18B));
                    values[nameof (ControlMidHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFE8B04B));
                    values[nameof (ControlHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFC0722A));
                    values[nameof (ControlVeryHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF7B3F00));
                    values[nameof (ControlHighlightLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFDD57));
                    values[nameof (ControlHighlightMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFC72C));
                    values[nameof (ControlHighlightHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFD62828));
                    values[nameof (ForegroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF4A2C0F));
                    values[nameof (ForegroundDisabledColor)] = System.Drawing.Color.FromArgb (180, 150, 110);
                    values[nameof (ForegroundColorOnAccent)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFFFFF));
                    values[nameof (AccentColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFD62828));
                    values[nameof (AccentColor2)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFC72C));
                    values[nameof (TextSelectionBackgroundColor)] = System.Drawing.Color.FromArgb (124, 181, 24);
                    values[nameof (WarningHighlightColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFB00020));
                    break;
                default:
                    values[nameof (BackgroundColor)] = System.Drawing.Color.FromArgb (240, 240, 240);
                    values[nameof (BorderLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFABABAB));
                    values[nameof (BorderMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF808080));
                    values[nameof (BorderHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF333333));
                    values[nameof (ControlLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFBFBFB));
                    values[nameof (ControlMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFF3F3F3));
                    values[nameof (ControlMidHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFE1E1E1));
                    values[nameof (ControlHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFC2C3C9));
                    values[nameof (ControlVeryHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF686868));
                    values[nameof (ControlHighlightLowColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFC6C6C6));
                    values[nameof (ControlHighlightMidColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFB0B0B0));
                    values[nameof (ControlHighlightHighColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF808080));
                    values[nameof (ForegroundColor)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFF000000));
                    values[nameof (ForegroundDisabledColor)] = System.Drawing.Color.FromArgb (170, 170, 170);
                    values[nameof (ForegroundColorOnAccent)] = System.Drawing.Color.FromArgb (unchecked ((int) 0xFFFFFFFF));
                    values[nameof (AccentColor)] = System.Drawing.Color.FromArgb (42, 138, 208);
                    values[nameof (AccentColor2)] = System.Drawing.Color.FromArgb (0, 120, 212);
                    values[nameof (TextSelectionBackgroundColor)] = System.Drawing.Color.FromArgb (153, 201, 239);
                    values[nameof (WarningHighlightColor)] = System.Drawing.Color.FromArgb (232, 17, 35);
                    break;
            }
        }

        private static void InvokeThemeChanged ()
        {
            InvalidateSelectorCascades ();
            TextMeasurer.ClearTextBlockCache ();
            // A scope inherits every token it does not set, so its controls' styles follow this change too.
            ThemeScope.RefreshAll ();
            ThemeChanged?.Invoke (null, EventArgs.Empty);
            Application.DoThemeChanged ();
            RaiseStyleSheetApplied ();
        }

        private static void RaiseThemeChanged ()
        {
            bool should_raise;

            lock (_lock) {
                if (suspend_count > 0) {
                    suspended_raise_waiting = true;
                    should_raise = false;
                } else {
                    suspended_raise_waiting = false;
                    should_raise = true;
                }
            }

            if (should_raise)
                InvokeThemeChanged ();
        }

        private static void SetValue (string key, object value)
        {
            values[key] = value;

            RaiseThemeChanged ();
        }

        /// <summary>
        /// Raised when a theme color is changed. Controls listen
        /// for this event to know when to repaint themselves.
        /// </summary>
        public static event EventHandler? ThemeChanged;

        // The family of a typeface token's current face (UIFont, UIFontBold), or null for any other token: for the
        // theme hosts (Theming.Avalonia, Theming.WinForms), which cannot see the engine's typeface type (#686).
        internal static string? TypefaceTokenFamily (string propertyName)
            => typeof (Theme).GetProperty (propertyName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                ?.GetValue (null) is RenderTypeface face ? face.FamilyName : null;

        /// <summary>
        /// The default font used by controls.
        /// </summary>
        /// <remarks>A typeface the system font manager cannot find by its family name -- one created from
        /// a file, stream or bytes the app bundles -- is registered privately, as
        /// <c>PrivateFontCollection</c> would, so text laid out by family name uses it.</remarks>
        internal static RenderTypeface UIFont {
            get => GetValue<RenderTypeface> (nameof (UIFont));
            set => SetValue (nameof (UIFont), Register (value, ref registered_ui_font));
        }

        /// <summary>
        /// The default bold font used by controls.
        /// </summary>
        /// <remarks>Registered privately when the system cannot find it, as <see cref="UIFont"/>.</remarks>
        internal static RenderTypeface UIFontBold {
            get => GetValue<RenderTypeface> (nameof (UIFontBold));
            set => SetValue (nameof (UIFontBold), Register (value, ref registered_ui_font_bold));
        }

        private static RenderTypeface? registered_ui_font, registered_ui_font_bold;

        // Text layout resolves a face from the style's family *name* (CachingFontMapper): first the private
        // font registry, then the platform font manager. A typeface made with SKTypeface.FromData/FromStream
        // was therefore never used where its family is not installed -- text drew in the system UI font
        // (Helvetica on macOS, Segoe UI on Windows) with no sign anything was wrong. Found by Recital, which
        // bundles its UI font (FRAMEWORK_GAPS GAP-004). A face the manager does find is left alone, so the
        // common case keeps the registry empty.
        private static RenderTypeface Register (RenderTypeface value, ref RenderTypeface? registered)
        {
            if (registered is not null && !ReferenceEquals (registered, value)) {
                Drawing.Text.PrivateFontRegistry.Remove (registered);
                registered = null;
            }

            if (value is null || registered is not null || IsInstalled (value))
                return value!;

            Drawing.Text.PrivateFontRegistry.Add (value);
            registered = value;
            return value;
        }

        // A ThemeScope's font: registered privately like UIFont's, but never removed, since any number of
        // scopes may use it.
        internal static RenderTypeface RegisterScopedFont (RenderTypeface value)
        {
            if (value is not null && !IsInstalled (value))
                Drawing.Text.PrivateFontRegistry.Add (value);
            return value!;
        }

        private static bool IsInstalled (RenderTypeface typeface) => typeface.IsFoundByFamilyName;
    }
}
