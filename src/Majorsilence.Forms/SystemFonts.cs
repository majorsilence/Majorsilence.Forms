using SkiaSharp;

namespace Majorsilence.Forms
{
    /// <summary>
    /// WinForms compatibility: provides default system font information.
    /// Returns cross-platform <see cref="Majorsilence.Forms.Drawing.Font"/> objects so WinForms code that assigns
    /// these to Control.Font compiles and runs on every platform.
    /// </summary>
    public static class SystemFonts
    {
        // Every one of these is a WinForms UI font, and on Windows they are all about 9pt -- the shell
        // uses one size for menus, captions, status bars and message boxes alike. They used to be built
        // at Theme.FontSize, which is the Avalonia chrome size (14 on Windows and macOS): more than half
        // again as large. That is the same mismatch DefaultFont is commented for below, and it lands on
        // any control assigned a system font -- RibbonWinForms sets Font = SystemFonts.CaptionFont, and
        // its panel and button text overflowed the slots the ribbon had measured for it.
        //
        // Elsewhere the family tracks the theme, so the text matches the rest of the UI; only the size is
        // pinned to what WinForms code was laid out against.
        private const float SystemFontSize = 9f;

        // On Windows these are the shell's font, Segoe UI, as upstream reads them from the system. The
        // theme's Windows family is Segoe UI Emoji, picked for its glyph coverage, and its line height is
        // a pixel taller at 9pt: an app that adopted SystemFonts.MessageBoxFont (ReportDesigner does) got
        // 16px list rows where WinForms' are 15. Emoji still draw: text falls back per character.
        private static readonly string system_font_family =
            OperatingSystemCompat.IsWindows () && SKTypeface.FromFamilyName ("Segoe UI") is { FamilyName: "Segoe UI" }
                ? "Segoe UI"
                : Theme.UIFont.FamilyName;

        // The caller's own property name is stamped on as SystemFontName, which is what makes
        // Font.IsSystemFont a real answer rather than a hardcoded false.
        private static Majorsilence.Forms.Drawing.Font Create ([System.Runtime.CompilerServices.CallerMemberName] string systemFontName = "")
            => new Majorsilence.Forms.Drawing.Font (system_font_family, SystemFontSize) { SystemFontName = systemFontName };

        // DefaultFont is the ambient fallback every unfonted Control.Font resolves to (see
        // Control.Font's getter). Real System.Windows.Forms.SystemFonts.DefaultFont is
        // "Microsoft Sans Serif, 8.25pt" -- NOT the active theme's chrome font. Conflating the
        // two meant any WinForms designer control that never sets Font explicitly (relying on
        // WinForms' own ambient-default behavior) rendered at Theme.FontSize (14pt "Segoe UI
        // Emoji" on Windows) instead of the classic 8.25pt default -- roughly 70% wider text
        // than the designer's AutoSize-computed Size accounted for, clipping the text of
        // fixed-Size labels whose designer files never assign a Font. "Microsoft Sans Serif" is
        // unavailable on non-Windows (see Theme's _uiFontFamily comment on the per-glyph
        // fallback cost of missing font families), so fall back to "sans-serif" there, matching
        // Theme's own platform check.
        private static readonly string _defaultFontFamily =
            System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform (System.Runtime.InteropServices.OSPlatform.Windows)
                ? "Microsoft Sans Serif"
                : "sans-serif";

        // Set by Application.SetDefaultFont. WinForms lets an app replace the ambient default that
        // every unfonted control inherits; null means "use the classic platform default below".
        private static Majorsilence.Forms.Drawing.Font? _defaultFontOverride;

        /// <summary>Gets the default font of the system.</summary>
        public static Majorsilence.Forms.Drawing.Font DefaultFont =>
            _defaultFontOverride
            ?? new Majorsilence.Forms.Drawing.Font (_defaultFontFamily, 8.25f) { SystemFontName = nameof (DefaultFont) };

        // The one font every unfonted control shares, as upstream's Control.DefaultFont is. DefaultFont above builds a
        // new font each time, as upstream's does, because its caller owns the result and may dispose it.
        private static Majorsilence.Forms.Drawing.Font? _sharedDefaultFont;

        internal static Majorsilence.Forms.Drawing.Font SharedDefaultFont =>
            _defaultFontOverride ?? (_sharedDefaultFont ??= DefaultFont);

        /// <summary>
        /// Replaces the ambient default font, or restores the platform default when passed null.
        /// </summary>
        internal static void SetDefaultFont (Majorsilence.Forms.Drawing.Font? font)
        {
            var was_ported = _defaultFontOverride is not null;
            _defaultFontOverride = font;
            Majorsilence.Forms.Drawing.Rendering.GdiTextLayout.Applies = font is not null;

            // Text laid out before is on the other grid (GdiTextLayout): drop it rather than draw a ported app's
            // captions at the theme's widths, or the reverse.
            if (was_ported != font is not null)
                TextMeasurer.ClearTextBlockCache ();
        }

        /// <summary>The font chosen with Application.SetDefaultFont, or null.</summary>
        internal static Majorsilence.Forms.Drawing.Font? DefaultFontOverride => _defaultFontOverride;

        /// <summary>Whether the app chose its default font with Application.SetDefaultFont.</summary>
        internal static bool HasDefaultFontOverride => _defaultFontOverride is not null;

        // GFX-46. Every other system font is Segoe UI 9pt on Windows 10/11 -- NONCLIENTMETRICS gives the same
        // face for caption, small caption, menu, status and message alike, so they are rightly the same. The
        // one upstream sets apart is DialogFont, which System.Drawing.SystemFonts maps to the shell dialog
        // font, Tahoma 8pt, whenever the system is not DBCS (real GDI+ on Windows 11 reports exactly that).
        private static readonly bool dialog_font_is_tahoma =
            OperatingSystemCompat.IsWindows () && SKTypeface.FromFamilyName ("Tahoma") is { FamilyName: "Tahoma" };

        /// <summary>Gets the dialog box font.</summary>
        /// <remarks>Tahoma 8pt on Windows, as in WinForms, where it is the one system font that differs from the rest;
        /// elsewhere, or where Tahoma is not installed, the same font as the others.</remarks>
        public static Majorsilence.Forms.Drawing.Font DialogFont => dialog_font_is_tahoma
            ? new Majorsilence.Forms.Drawing.Font ("Tahoma", 8f) { SystemFontName = nameof (DialogFont) }
            : Create ();

        /// <summary>Gets the icon title font.</summary>
        public static Majorsilence.Forms.Drawing.Font IconTitleFont => Create ();

        /// <summary>Gets the menu font.</summary>
        public static Majorsilence.Forms.Drawing.Font MenuFont => Create ();

        /// <summary>Gets the message box font.</summary>
        public static Majorsilence.Forms.Drawing.Font MessageBoxFont => Create ();

        /// <summary>Gets the small caption font.</summary>
        public static Majorsilence.Forms.Drawing.Font SmallCaptionFont => Create ();

        /// <summary>Gets the status bar font.</summary>
        public static Majorsilence.Forms.Drawing.Font StatusFont => Create ();

        /// <summary>Gets the caption font.</summary>
        public static Majorsilence.Forms.Drawing.Font CaptionFont => Create ();

        // Lazily built once: SKTypeface.FromFamilyName involves a font-manager lookup, and
        // GetEffectiveFont() (Control.cs) calls this on every ambient-font resolution that
        // reaches the root of the parent chain.
        private static readonly RenderTypeface _defaultTypeface =
            RenderTypeface.From (Majorsilence.Forms.Drawing.FontSubstitution.ResolveWhereNoSystemFonts (_defaultFontFamily, SKFontStyle.Normal));

        /// <summary>Gets the default font as an SKTypeface (for internal Majorsilence.Forms use).</summary>
        /// <remarks>The font chosen with Application.SetDefaultFont when there is one. This returned the
        /// built-in face regardless, so Control.Font reported the app's default while every control that
        /// draws through GetEffectiveFont (TreeView, ListView, ...) still drew in the system font.</remarks>
        internal static RenderTypeface DefaultTypeface => _defaultFontOverride?.GetTypeface () ?? _defaultTypeface;

        /// <summary>Gets the default font size in points.</summary>
        /// <summary>
        /// Returns the system font with the given name (e.g. "MenuFont", "CaptionFont"), or null when
        /// the name is not one of them — matching System.Drawing.SystemFonts.GetFontByName.
        /// </summary>
        public static Majorsilence.Forms.Drawing.Font? GetFontByName (string systemFontName) => systemFontName switch {
            "DefaultFont" => DefaultFont,
            "DialogFont" => DialogFont,
            "IconTitleFont" => IconTitleFont,
            "MenuFont" => MenuFont,
            "MessageBoxFont" => MessageBoxFont,
            "SmallCaptionFont" => SmallCaptionFont,
            "StatusFont" => StatusFont,
            "CaptionFont" => CaptionFont,
            _ => null,
        };

        /// <summary>Gets the default font size, in points.</summary>
        public static float DefaultFontSize => 8.25f;
    }
}
