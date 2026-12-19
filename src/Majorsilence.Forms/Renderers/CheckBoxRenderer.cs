using Majorsilence.Forms.Layout;
using SkiaSharp;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Represents a class that can render a CheckBox.
    /// </summary>
    public class CheckBoxRenderer : Renderer<CheckBox>, IRenderGlyph, IRenderTextAndImage
    {
        // GDI parity: the classic checkbox glyph is 13px (see RadioButtonRenderer); designer
        // AutoSize widths are frozen from those metrics.
        /// <inheritdoc/>
        public int GlyphSize { get; } = 13;

        /// <inheritdoc/>
        public int GlyphTextPadding { get; } = 5;

        /// <inheritdoc/>
        public int ImageTextMargin { get; } = 4;

        /// <inheritdoc/>
        protected override void Render (CheckBox control, PaintEventArgs e)
        {
            var layout = TextImageLayoutEngine.Layout (control);

            // SMP-03: Appearance.Button draws the control as a toggle button -- no glyph, and the
            // latched state carried by the background instead (see ButtonBase.ApplyFlatAppearance).
            if (control.Appearance != Appearance.Button)
            ControlPaint.DrawCheckBox (e, layout.GlyphBounds, control.CheckState, !control.Enabled);

            // Draw the image
            if ((control as IHaveTextAndImageAlign).GetImage () is Majorsilence.Forms.Drawing.Bitmap image)
                e.Render.DrawBitmap (image, layout.ImageBounds, !control.Enabled);

            // Draw the focus rectangle
            if (control.Selected && control.ShowFocusCues)
                e.Render.DrawFocusRectangle (layout.Focus, 0);

            // Draw the text (a CheckBox always interprets the '&' mnemonic prefix).
            if (control.Text.HasValue ())
                // SMP-13: see ButtonRenderer -- upstream wraps the whole button family's captions,
                // and multi-line checkbox/radio labels are common on consent and option forms.
                {
                    // Upstream draws the button family with TextBoxControl: whole lines only (see WholeLineBox).
                    var (text_box, text_align) = SkiaTextExtensions.WholeLineBox (control, control.Text, layout.TextBounds, layout.TextAlign);
                    e.Render.DrawMnemonicText (control.Text, text_box, control, text_align, maxLines: null, ellipsis: control.AutoEllipsis);
                }
        }
    }
}
