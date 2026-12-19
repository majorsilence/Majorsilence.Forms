namespace Majorsilence.Forms
{
    /// <summary>
    /// Whether back buffers are painted with subpixel text. The buffers themselves are Drawing.Common's
    /// <c>RenderBuffer</c> (#686 stage 3), which keeps a canvas of each kind.
    /// </summary>
    /// <remarks>
    /// Text is drawn with subpixel edging, but Skia only renders subpixel (LCD) text into a surface that
    /// declares its pixel geometry: a canvas over a bare bitmap has none, so every glyph fell back to
    /// grey antialiasing and read lighter and softer than upstream's ClearType -- ReportDesigner's menu
    /// "File" had a third of WinForms' solid stem pixels. On Windows, once the app has chosen a font
    /// (Application.SetDefaultFont, as a ported WinForms app does), buffers declare the usual RGB
    /// horizontal stripe so text matches. Apps that have not keep the theme's look. Only an opaque buffer
    /// can: subpixel coverage over transparent pixels fringes.
    /// </remarks>
    internal static class BufferCanvas
    {
        /// <summary>Whether back buffers get subpixel text.</summary>
        internal static bool UsesSubpixelText => OperatingSystemCompat.IsWindows () && SystemFonts.HasDefaultFontOverride;

        /// <summary>Whether a paint of a buffer, opaque or not, gets subpixel text.</summary>
        internal static bool Subpixel (bool opaque) => opaque && UsesSubpixelText;
    }
}
