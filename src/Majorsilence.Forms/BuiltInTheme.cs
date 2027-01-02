namespace Majorsilence.Forms;

/// <summary>
/// Specifies a built-in system theme.
/// </summary>
public enum BuiltInTheme
{
    /// <summary>
    /// The theme an application starts with. Currently the same as <see cref="Light"/>; it does not follow
    /// the OS setting, which <see cref="SystemInformation.PrefersDarkColorScheme"/> reports.
    /// </summary>
    Default,

    /// <summary>
    /// Uses the "Light" built-in theme.
    /// </summary>
    Light,

    /// <summary>
    /// Uses the "Dark" built-in theme.
    /// </summary>
    Dark,

    /// <summary>
    /// Uses the "Classic" built-in theme, resembling the flat 3D look of
    /// classic Windows (95/98/2000/XP Classic).
    /// </summary>
    Classic,

    /// <summary>
    /// Uses the "Aero" built-in theme, resembling the glossy glass look
    /// of Windows 7 Aero.
    /// </summary>
    Aero,

    /// <summary>
    /// Uses the "Point of Sale" built-in theme, a high-contrast dark navy
    /// and amber look suited for touchscreen retail terminals.
    /// </summary>
    PointOfSale,

    /// <summary>
    /// Uses the "Hot Dog" built-in theme, a playful bun/mustard/ketchup
    /// color scheme.
    /// </summary>
    HotDog,

    /// <summary>
    /// Uses the "Soft Light" built-in theme: light surfaces, rounded buttons and inputs, and a blue
    /// accent. Unlike the themes above it also sets control rules, so it appears in
    /// <see cref="Theme.CurrentStyleSheets"/>.
    /// </summary>
    SoftLight,

    /// <summary>
    /// Uses the "Soft Dark" built-in theme: the dark counterpart of <see cref="SoftLight"/>, with the
    /// same shapes and spacing.
    /// </summary>
    SoftDark,

    /// <summary>
    /// Uses the "Neutral Light" built-in theme: white surfaces, thin grey borders, a near-black accent and
    /// focus rings, in the style of shadcn/ui. Like <see cref="SoftLight"/> it is a stylesheet. It also styles
    /// buttons that have one of the classes <c>primary</c>, <c>secondary</c>, <c>ghost</c> or
    /// <c>destructive</c> in <see cref="Control.StyleClasses"/>.
    /// </summary>
    NeutralLight,

    /// <summary>
    /// Uses the "Neutral Dark" built-in theme: the dark counterpart of <see cref="NeutralLight"/>, with the
    /// same shapes, spacing and button classes.
    /// </summary>
    NeutralDark
}
