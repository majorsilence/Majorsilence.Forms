namespace Majorsilence.Forms
{
    // The built-in themes that are written as CSS: all of them but Light, which is in Theme.FillBuiltInTheme.
    // Each is parsed the first time it is used.
    //
    // Most are palettes: only their token values are read, so like Light they are not reported by
    // Theme.CurrentStyleSheets. That matters beyond tidiness -- a sheet listed there is applied again over the
    // host's light or dark variant (MajorsilenceFormsTheme), which would stop Dark giving way to Light.
    //
    // SoftLight and SoftDark are whole stylesheets, because rounded corners and tinted selections need control
    // rules. They are applied through the same path as an application's own CSS theme, so the WinForms and
    // Avalonia theme appliers follow them. Both share one set of rules, which name tokens only, so switching
    // between them changes no shape or spacing, and setting a token (Theme.AccentColor) afterwards still reaches
    // every control. None of these sets a font: they use the platform's.
    internal static class BuiltInThemes
    {
        private static readonly Lazy<ThemeStyleSheet> dark = new (() => Parse (DarkPalette));
        private static readonly Lazy<ThemeStyleSheet> classic = new (() => Parse (ClassicPalette));
        private static readonly Lazy<ThemeStyleSheet> aero = new (() => Parse (AeroPalette));
        private static readonly Lazy<ThemeStyleSheet> point_of_sale = new (() => Parse (PointOfSalePalette));
        private static readonly Lazy<ThemeStyleSheet> hot_dog = new (() => Parse (HotDogPalette));
        private static readonly Lazy<ThemeStyleSheet> soft_light = new (() => Parse (SoftLightTokens + SoftRules));
        private static readonly Lazy<ThemeStyleSheet> soft_dark = new (() => Parse (SoftDarkTokens + SoftRules));

        /// <summary>The CSS palette of a built-in theme that sets tokens only, else null.</summary>
        internal static ThemeStyleSheet? Palette (BuiltInTheme theme) => theme switch {
            BuiltInTheme.Dark => dark.Value,
            BuiltInTheme.Classic => classic.Value,
            BuiltInTheme.Aero => aero.Value,
            BuiltInTheme.PointOfSale => point_of_sale.Value,
            BuiltInTheme.HotDog => hot_dog.Value,
            _ => null
        };

        /// <summary>The stylesheet of a built-in theme that has control rules, else null.</summary>
        internal static ThemeStyleSheet? For (BuiltInTheme theme) => theme switch {
            BuiltInTheme.SoftLight => soft_light.Value,
            BuiltInTheme.SoftDark => soft_dark.Value,
            _ => null
        };

        private static ThemeStyleSheet Parse (string css)
        {
            var sheet = ThemeStyleSheet.Parse (css);

            return sheet.HasErrors ? throw new ThemeCssException (sheet.Diagnostics) : sheet;
        }

        private const string DarkPalette = @"
:root {
  --accent-color: #096085;
  --accent-color-2: #0078d4;
  --background-color: #282828;
  --border-low-color: #505050;
  --border-mid-color: #808080;
  --border-high-color: #a0a0a0;
  --control-low-color: #282828;
  --control-mid-color: #505050;
  --control-mid-high-color: #686868;
  --control-high-color: #808080;
  --control-very-high-color: #efebef;
  --control-highlight-low-color: #a8a8a8;
  --control-highlight-mid-color: #828282;
  --control-highlight-high-color: #505050;
  --foreground-color: #dedede;
  --foreground-color-on-accent: #ffffff;
  --foreground-disabled-color: #969696;
  --text-selection-background-color: #99c9ef;
  --warning-highlight-color: #e81123;
}
";

        private const string ClassicPalette = @"
:root {
  --accent-color: #000080;
  --accent-color-2: #0000ff;
  --background-color: #c0c0c0;
  --border-low-color: #808080;
  --border-mid-color: #404040;
  --border-high-color: #000000;
  --control-low-color: #ffffff;
  --control-mid-color: #c0c0c0;
  --control-mid-high-color: #dfdfdf;
  --control-high-color: #808080;
  --control-very-high-color: #404040;
  --control-highlight-low-color: #ffffff;
  --control-highlight-mid-color: #c0c0c0;
  --control-highlight-high-color: #808080;
  --foreground-color: #000000;
  --foreground-color-on-accent: #ffffff;
  --foreground-disabled-color: #808080;
  --text-selection-background-color: #000080;
  --warning-highlight-color: #ff0000;
}
";

        private const string AeroPalette = @"
:root {
  --accent-color: #1c7cc7;
  --accent-color-2: #0058a8;
  --background-color: #e8eef4;
  --border-low-color: #9eb6ce;
  --border-mid-color: #5a7ea8;
  --border-high-color: #3c556e;
  --control-low-color: #ffffff;
  --control-mid-color: #dce9f7;
  --control-mid-high-color: #bfd8f2;
  --control-high-color: #9ac0e8;
  --control-very-high-color: #5a7ea8;
  --control-highlight-low-color: #ddf0fe;
  --control-highlight-mid-color: #b8e0fb;
  --control-highlight-high-color: #3c7fb1;
  --foreground-color: #000000;
  --foreground-color-on-accent: #ffffff;
  --foreground-disabled-color: #a0a0a0;
  --text-selection-background-color: #99c9ef;
  --warning-highlight-color: #e81123;
}
";

        private const string PointOfSalePalette = @"
:root {
  --accent-color: #ffc107;
  --accent-color-2: #43a047;
  --background-color: #002147;
  --border-low-color: #0059b3;
  --border-mid-color: #3385ff;
  --border-high-color: #ffffff;
  --control-low-color: #002147;
  --control-mid-color: #0059b3;
  --control-mid-high-color: #0072c6;
  --control-high-color: #3385ff;
  --control-very-high-color: #ffffff;
  --control-highlight-low-color: #ffc107;
  --control-highlight-mid-color: #ffa000;
  --control-highlight-high-color: #ff6f00;
  --foreground-color: #ffffff;
  --foreground-color-on-accent: #000000;
  --foreground-disabled-color: #8ca0be;
  --text-selection-background-color: #ffc107;
  --warning-highlight-color: #e53935;
}
";

        private const string HotDogPalette = @"
:root {
  --accent-color: #d62828;
  --accent-color-2: #ffc72c;
  --background-color: #f3d18b;
  --border-low-color: #ffc72c;
  --border-mid-color: #d62828;
  --border-high-color: #7b3f00;
  --control-low-color: #fff3d6;
  --control-mid-color: #f3d18b;
  --control-mid-high-color: #e8b04b;
  --control-high-color: #c0722a;
  --control-very-high-color: #7b3f00;
  --control-highlight-low-color: #ffdd57;
  --control-highlight-mid-color: #ffc72c;
  --control-highlight-high-color: #d62828;
  --foreground-color: #4a2c0f;
  --foreground-color-on-accent: #ffffff;
  --foreground-disabled-color: #b4966e;
  --text-selection-background-color: #7cb518;
  --warning-highlight-color: #b00020;
}
";

        private const string SoftLightTokens = @"
@theme ""SoftLight"" extends Light;

:root {
  --accent-color: #1a6fd4;
  --accent-color-2: #1257a8;
  --background-color: #f5f6f8;
  --control-low-color: #ffffff;
  --control-mid-color: #eceef2;
  --control-mid-high-color: #dfe2e8;
  --control-high-color: #c4c9d2;
  --control-very-high-color: #6b7280;
  --control-highlight-low-color: #e2ecfa;
  --control-highlight-mid-color: #c6dbf7;
  --control-highlight-high-color: #1a6fd4;
  --border-low-color: #d0d4dc;
  --border-mid-color: #a3aab6;
  --border-high-color: #5b6270;
  --foreground-color: #1f2328;
  --foreground-color-on-accent: #ffffff;
  --foreground-disabled-color: #9aa1ad;
  --text-selection-background-color: rgba(26, 111, 212, 0.3);
  --warning-highlight-color: #d93025;
}
";

        private const string SoftDarkTokens = @"
@theme ""SoftDark"" extends Dark;

:root {
  --accent-color: #4c9aff;
  --accent-color-2: #7ab4ff;
  --background-color: #1e1f22;
  --control-low-color: #2a2b2f;
  --control-mid-color: #34363b;
  --control-mid-high-color: #40434a;
  --control-high-color: #565a63;
  --control-very-high-color: #c9ccd3;
  --control-highlight-low-color: #333d4d;
  --control-highlight-mid-color: #3f5472;
  --control-highlight-high-color: #4c9aff;
  --border-low-color: #45484f;
  --border-mid-color: #62666f;
  --border-high-color: #9aa0ab;
  --foreground-color: #e6e7ea;
  --foreground-color-on-accent: #0b1a2e;
  --foreground-disabled-color: #7d828c;
  --text-selection-background-color: rgba(76, 154, 255, 0.35);
  --warning-highlight-color: #ff6b62;
}
";

        private const string SoftRules = @"
Form {
  border-color: var(--border-mid-color);
}

FormTitleBar {
  background-color: var(--control-mid-color);
  color: var(--foreground-color);
}

Button {
  background-color: var(--control-low-color);
  border: 1px solid var(--border-low-color);
  border-radius: 6px;
}

Button:hover {
  background-color: var(--control-mid-color);
  border-color: var(--border-mid-color);
  color: var(--foreground-color);
}

Button:active {
  background-color: var(--accent-color);
  border-color: var(--accent-color);
  color: var(--foreground-color-on-accent);
}

Button:focus-visible {
  border-color: var(--accent-color);
}

TextBox, ComboBox, NumericUpDown, DateTimePicker {
  background-color: var(--control-low-color);
  border: 1px solid var(--border-low-color);
  border-radius: 4px;
}

TextBox:focus {
  border-color: var(--accent-color);
}

ListBox, ListView, TreeView, DataGridView, PropertyGrid {
  background-color: var(--control-low-color);
  border-color: var(--border-low-color);
}

ListBox::selection, ListView::selection, TreeView::selection, DataGridView::selection {
  background-color: var(--control-highlight-mid-color);
  color: var(--foreground-color);
}

DataGridView::header {
  background-color: var(--control-mid-color);
  color: var(--foreground-color);
  border-color: var(--border-low-color);
}

GroupBox {
  border-color: var(--border-low-color);
}

CheckBox::indicator {
  background-color: var(--accent-color);
  color: var(--foreground-color-on-accent);
  border-color: var(--border-high-color);
  border-radius: 3px;
}

RadioButton::indicator {
  background-color: var(--accent-color);
  color: var(--foreground-color-on-accent);
  border-color: var(--border-high-color);
}

ProgressBar {
  background-color: var(--control-mid-high-color);
  border-color: transparent;
  border-radius: 4px;
}

ProgressBar::fill {
  background-color: var(--accent-color);
  border-radius: 4px;
}

LinkLabel {
  color: var(--accent-color);
}

TabStrip::selected {
  color: var(--accent-color);
  border-bottom-color: var(--accent-color);
  border-bottom-width: 2px;
}

ScrollBar::thumb {
  background-color: var(--control-high-color);
  border-color: transparent;
  border-radius: 4px;
}
";
    }
}
