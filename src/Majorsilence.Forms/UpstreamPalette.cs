
namespace Majorsilence.Forms
{
    // The upstream look's colours (FieldUpstreamLook, the tab control's, the button's, the menus' and tool strips', the
    // scroll bar's) were measured from WinForms under the Windows 11 *light* theme. The look is chosen by
    // Application.SetDefaultFont, not by the theme, so an app that both chose its font and applied a dark theme drew
    // white fields and pale tabs under the dark theme's light text: unreadable. Under a dark theme (the test light-dark()
    // uses: the theme's background darker than mid-grey) each measured colour stands for the theme token in the same
    // role instead, so the look keeps upstream's geometry and takes the theme's colours. Under a light theme every
    // colour is the measured one, unchanged.
    internal static class UpstreamPalette
    {
        // The role a measured colour plays, and so the token that stands for it under a dark theme.
        internal enum Role
        {
            // SystemColors.Window: a text, list or tree field's face, and the near-white lines inside one.
            Field,

            // SystemColors.Control and the shades near it: a disabled or read-only face, a menu bar, a tool strip, a
            // scroll bar's track.
            Face,

            // A raised face: a push button, a drop-down list, spin buttons, an open menu item and its drop-down.
            Raised,

            // A raised face under the pointer or pressed.
            Hover,

            // The light outline round a field, a tab or a button.
            Outline,

            // The darker line: a field's bottom edge, a frame, a menu's border, a scroll bar's thumb.
            Edge,

            // A glyph drawn on a face: a drop-down chevron.
            Glyph,

            // A disabled glyph.
            DisabledGlyph,

            // A highlighted menu item's fill, under the item's text.
            Selection,

            // An unselected tab's face.
            Tab,

            // The selected tab's face, and the page body it opens into.
            SelectedTab,
        }

        private sealed class Cache (System.Drawing.Color background, bool dark)
        {
            internal readonly System.Drawing.Color Background = background;
            internal readonly bool Dark = dark;
        }

        // The answer for the last background seen: painting asks for every colour, and the theme rarely changes.
        private static Cache? cache;

        /// <summary>Whether the theme in effect is dark, so the upstream look takes the theme's colours.</summary>
        internal static bool IsDark {
            get {
                var background = Theme.BackgroundColor;

                if (cache is { } known && known.Background == background)
                    return known.Dark;

                var dark = ThemeCssColorFunctions.IsDarkTheme ();
                cache = new Cache (background, dark);
                return dark;
            }
        }

        /// <summary>The measured colour <paramref name="light"/>, or under a dark theme the token for its role.</summary>
        internal static System.Drawing.Color Pick (System.Drawing.Color light, Role role)
            => IsDark ? Token (role) : light;

        private static System.Drawing.Color Token (Role role) => role switch {
            Role.Field => Theme.ControlLowColor,
            Role.Face => Theme.BackgroundColor,
            Role.Raised => Theme.ControlMidColor,
            Role.Hover => Theme.ControlMidHighColor,
            Role.Outline => Theme.BorderLowColor,
            Role.Edge => Theme.BorderMidColor,
            Role.Glyph => Theme.ForegroundColor,
            Role.DisabledGlyph => Theme.ForegroundDisabledColor,
            Role.Selection => Theme.AccentColor,
            Role.Tab => TabStrip.DefaultItemStyle.TryGetBackgroundColor () ?? Theme.BackgroundColor,
            Role.SelectedTab => TabStrip.DefaultSelectedItemStyle.TryGetBackgroundColor () ?? Theme.BackgroundColor,
            _ => Theme.BackgroundColor,
        };
    }
}
