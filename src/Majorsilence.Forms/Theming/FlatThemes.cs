namespace Majorsilence.Forms
{
    // The two built-in themes that are more than a palette. The other built-ins set only tokens
    // (Theme.FillBuiltInTheme); rounded corners, tinted selections and a focus ring need control rules, so
    // these are stylesheets, applied through the same path as an application's own CSS theme. That also
    // means the WinForms and Avalonia theme appliers follow them.
    //
    // Both share one set of rules, which name tokens only, so switching between them changes no shape or
    // spacing, and setting a token (Theme.AccentColor) afterwards still reaches every control. Neither sets a
    // font: like the other built-ins they use the platform's.
    internal static class FlatThemes
    {
        private static readonly Lazy<ThemeStyleSheet> light = new (() => Parse (LightTokens));
        private static readonly Lazy<ThemeStyleSheet> dark = new (() => Parse (DarkTokens));

        /// <summary>The stylesheet of a built-in theme that has one, else null.</summary>
        internal static ThemeStyleSheet? For (BuiltInTheme theme) => theme switch {
            BuiltInTheme.FlatLight => light.Value,
            BuiltInTheme.FlatDark => dark.Value,
            _ => null
        };

        private static ThemeStyleSheet Parse (string tokens)
        {
            var sheet = ThemeStyleSheet.Parse (tokens + Rules);

            return sheet.HasErrors ? throw new ThemeCssException (sheet.Diagnostics) : sheet;
        }

        private const string LightTokens = @"
@theme ""FlatLight"" extends Light;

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

        private const string DarkTokens = @"
@theme ""FlatDark"" extends Dark;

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

        private const string Rules = @"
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
  background-color: var(--control-highlight-low-color);
  border-color: var(--accent-color);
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
