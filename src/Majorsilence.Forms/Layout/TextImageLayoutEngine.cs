using System.Drawing;
using Majorsilence.Forms.Renderers;

namespace Majorsilence.Forms.Layout;

internal static class TextImageLayoutEngine
{
    public static TextImageLayoutData Layout (Control control)
    {
        var result = new TextImageLayoutData {
            Client = control.DeviceClientRectangle,
        };

        CalculateFace (control, result);
        CalculateInitialField (control, result);
        CalculateGlyph (control, result);
        CalculateImageAndTextBounds (control, result);

        result.Focus = Rectangle.Inflate (result.Field, control.LogicalToDeviceUnits (3), control.LogicalToDeviceUnits (3));

        return result;
    }

    // Control.ClientRectangle is already the area inside the border -- as in WinForms, where the border
    // is non-client -- so the face IS the client rectangle. This used to subtract the border a second
    // time, which cost every bordered control twice its border width off the text field: a 20px
    // Fixed3D label kept a 12px field instead of 16px, and its text lost its lower third to the clip.
    private static void CalculateFace (Control control, TextImageLayoutData layout)
        => layout.Face = layout.Client;

    private static void CalculateInitialField (Control control, TextImageLayoutData layout)
    {
        // The initial field is Control's ClientRectangle minus the border and padding.
        // In device pixels, as the face is: the padding is logical, and unscaled it shrank to a third on a phone while the
        // control was still measured with all of it.
        var padding = control.LogicalToDeviceUnits (control.Padding);
        var left_padding = padding.Left;
        var top_padding = padding.Top;
        var right_padding = padding.Right;
        var bottom_padding = padding.Bottom;

        var field = new Rectangle (
            layout.Face.X + left_padding,
            layout.Face.Y + top_padding,
            layout.Face.Width - (left_padding + right_padding),
            layout.Face.Height - (top_padding + bottom_padding)
        );

        layout.Field = field;
    }

    private static void CalculateGlyph (Control control, TextImageLayoutData layout)
    {
        if (control is not IHaveGlyph glyph_control)
            return;

        var renderer = RenderManager.GetRenderer<Renderer> (control);

        if (renderer is not IRenderGlyph glyph_renderer)
            return;

        var box_size = control.LogicalToDeviceUnits (glyph_renderer.GlyphSize);
        var glyph_padding = control.LogicalToDeviceUnits (glyph_renderer.GlyphTextPadding);
        var glyph_size_full = box_size + glyph_padding;

        if (box_size <= 0)
            return;

        layout.GlyphBounds = new Rectangle (layout.Field.X, layout.Field.Y, box_size, box_size);

        var align = RtlTranslate (control, glyph_control.GlyphAlign);
        var field = layout.Field;

        // Handle horizontal alignment of GlyphBounds
        if ((align & LayoutUtils.AnyRight) != 0)
            layout.GlyphBounds.X = (field.X + field.Width) - layout.GlyphBounds.Width;
        else if ((align & LayoutUtils.AnyCenter) != 0)
            layout.GlyphBounds.X = field.X + (field.Width - layout.GlyphBounds.Width) / 2;

        // Handle vertical alignment of GlyphBounds
        if ((align & LayoutUtils.AnyBottom) != 0)
            layout.GlyphBounds.Y = (field.Y + field.Height) - layout.GlyphBounds.Height;
        else if ((align & LayoutUtils.AnyTop) != 0)
            layout.GlyphBounds.Y = field.Y + 2; // + 2: this needs to be aligned to the text (
        else
            layout.GlyphBounds.Y = field.Y + (field.Height - layout.GlyphBounds.Height) / 2;

        // Calculate GlyphArea and Field
        switch (align) {
            case ContentAlignment.TopLeft:
            case ContentAlignment.MiddleLeft:
            case ContentAlignment.BottomLeft:
                layout.GlyphArea.X = field.X;
                layout.GlyphArea.Width = glyph_size_full + 1;

                layout.GlyphArea.Y = field.Y;
                layout.GlyphArea.Height = field.Height;

                layout.Field.X += glyph_size_full + 1;
                layout.Field.Width -= glyph_size_full + 1;
                break;
            case ContentAlignment.TopRight:
            case ContentAlignment.MiddleRight:
            case ContentAlignment.BottomRight:
                layout.GlyphArea.X = field.X + field.Width - glyph_size_full;
                layout.GlyphArea.Width = glyph_size_full + 1;

                layout.GlyphArea.Y = field.Y;
                layout.GlyphArea.Height = field.Height;

                layout.Field.Width -= glyph_size_full + 1;
                break;
            case ContentAlignment.TopCenter:
                layout.GlyphArea.X = field.X;
                layout.GlyphArea.Width = field.Width;

                layout.GlyphArea.Y = field.Y;
                layout.GlyphArea.Height = glyph_size_full;

                layout.Field.Y += glyph_size_full;
                layout.Field.Height -= glyph_size_full;
                break;

            case ContentAlignment.BottomCenter:
                layout.GlyphArea.X = field.X;
                layout.GlyphArea.Width = field.Width;

                layout.GlyphArea.Y = field.Y + field.Height - glyph_size_full;
                layout.GlyphArea.Height = glyph_size_full;

                layout.Field.Height -= glyph_size_full;
                break;

            case ContentAlignment.MiddleCenter:
                layout.GlyphArea = layout.GlyphBounds;
                break;
        }
    }

    // Upstream lays the button family and Label out mirrored when the control reads right-to-left
    // (ButtonBaseAdapter.CommonLayout runs CheckAlign, ImageAlign and TextAlign through
    // RtlTranslateContent): a RightToLeft = Yes check box puts its box at the right with the caption
    // before it. Every alignment here was taken as written, so such a check box drew box-then-caption.
    internal static ContentAlignment RtlTranslate (Control control, ContentAlignment align)
    {
        if (control.RightToLeft != RightToLeft.Yes)
            return align;

        return align switch {
            ContentAlignment.TopLeft => ContentAlignment.TopRight,
            ContentAlignment.TopRight => ContentAlignment.TopLeft,
            ContentAlignment.MiddleLeft => ContentAlignment.MiddleRight,
            ContentAlignment.MiddleRight => ContentAlignment.MiddleLeft,
            ContentAlignment.BottomLeft => ContentAlignment.BottomRight,
            ContentAlignment.BottomRight => ContentAlignment.BottomLeft,
            _ => align,
        };
    }

    private static void CalculateImageAndTextBounds (Control control, TextImageLayoutData layout)
    {
        if (control is not IHaveTextAndImageAlign text_image_control)
            return;

        var image_align = RtlTranslate (control, text_image_control.ImageAlign);
        var text_align = RtlTranslate (control, text_image_control.TextAlign);
        layout.TextAlign = text_align;
        var text_image_relation = text_image_control.TextImageRelation;
        // An image's pixels are logical units -- the preferred size counts them that way, as upstream
        // does at 96 DPI -- while this layout is in device pixels. Taken as device pixels, a button's
        // image drew at half its size on a Retina display while the button itself scaled (#735).
        var image_size = text_image_control.GetImage ()?.GetSize () is { } pixels
            ? control.LogicalToDeviceUnits (pixels)
            : Size.Empty;
        var maxBounds = layout.Field;
        Rectangle? image_field = null;

        // Upstream's push button lays its text and image out inside its border size (2px) and a further 2px
        // TextImageInset (ButtonBaseAdapter.CommonLayout, LayoutOptions). Under the
        // upstream look the field here was the whole client area, so a TopLeft caption sat in the corner and a
        // caption a few pixels too wide for upstream's narrower field stayed on one line where upstream wraps it.
        // A FlatStyle.System button is the native control, which lays its caption out 3px inside its bounds whether or
        // not it is the default, with DrawText's unpadded measure: "Show Emails" in Segoe UI 9pt stays on one line down
        // to a 72px button. Given the themed adapter's field it wrapped below 78px, showing "Show" alone on a 75px one.
        // Measured from the bounds: the client area here is already inside a border, a default button's thicker.
        if (control is Button { PaintsUpstreamLook: true, FlatStyle: FlatStyle.System }) {
            var native = Rectangle.Inflate (new Rectangle (0, 0, control.ScaledWidth, control.ScaledHeight), -control.LogicalToDeviceUnits (3), -control.LogicalToDeviceUnits (3));
            maxBounds = Rectangle.Intersect (maxBounds, native);
        } else if (control is Button { PaintsUpstreamLook: true } button) {
            // The themed (Standard) button's field is 4px inside its bounds -- its 2px border and 2px TextImageInset --
            // and, across, a further sixth of the line height either side for the padding TextRenderer measures and
            // draws its caption with. Taken from the client area, already a pixel inside the bounds, it was a pixel in
            // too far each way: a 12pt caption overflowing a 23px button was drawn 2px low and clipped 2px early, and
            // with no room for GDI's padding a caption wrapped later than upstream's.
            //
            // The default button -- the focused one, or the AcceptButton while no button has focus -- has a pixel more
            // each way (upstream's OnePixExtraBorder). Measured (.NET 10), 12pt on 97 x 28: the field ran 3..94 for the
            // default button and 4..93 for the others, so "Cancel Add" showed whole on the focused button only.
            var font = control.Font;
            var edge = button.IsDefault ? 3 : 4;
            var across = control.LogicalToDeviceUnits (edge + (int) Math.Ceiling (font.Height / 6.0));
            var down = control.LogicalToDeviceUnits (edge);
            var padding = control.LogicalToDeviceUnits (control.Padding);
            maxBounds = new Rectangle (across + padding.Left, down + padding.Top,
                Math.Max (0, control.ScaledWidth - 2 * across - padding.Horizontal), Math.Max (0, control.ScaledHeight - 2 * down - padding.Vertical));

            // GDI's padding is the caption's: upstream's image is aligned in the field without it.
            var inset = control.LogicalToDeviceUnits (edge);
            image_field = new Rectangle (inset + padding.Left, down + padding.Top,
                Math.Max (0, control.ScaledWidth - 2 * inset - padding.Horizontal), maxBounds.Height);
        }

        var text_size = GetTextSize (control).ToSize ();
        text_size.Height++;

        // The text cannot be bigger than max bounds. The image can: upstream draws it at its own size and the
        // control clips it (ButtonBaseAdapter.LayoutOptions.LayoutTextAndImage). Clamped, it was drawn scaled
        // down to the field -- a 23x21 search glyph on a 25x25 button squeezed into a sliver.
        text_size = text_size.Clamp (maxBounds.Size);
        layout.ImageClip = image_field ?? maxBounds;

        // We only have one thing to layout, or it's overlay so position doesn't matter
        if (text_image_relation == TextImageRelation.Overlay || image_size.IsEmpty || !control.Text.HasValue ()) {

            layout.TextBounds = text_image_control.Multiline ? maxBounds : LayoutUtils.Align (text_size, maxBounds, text_align);
            layout.ImageBounds = LayoutUtils.Align (image_size, image_field ?? maxBounds, image_align);

            return;
        }

        var max_combined_bounds = maxBounds;

        // Combine text & image into one rectangle that we center within maxBounds.
        var combined_size = LayoutUtils.AddAlignedRegion (text_size, image_size, text_image_relation);
        max_combined_bounds.Size = LayoutUtils.UnionSizes (max_combined_bounds.Size, combined_size);
        var combined_bounds = LayoutUtils.Align (combined_size, max_combined_bounds, ContentAlignment.MiddleCenter);

        // ImageEdge indicates whether the combination of ImageAlign and TextImageRelation place
        // the image along the edge of the control.  If so, we can increase the space for text.
        var image_edge = (AnchorStyles)(ImageAlignToRelation (image_align) & text_image_relation) != AnchorStyles.None;

        // TextEdge indicates whether the combination of TextAlign and TextImageRelation place
        // the text along the edge of the control.  If so, we can increase the space for image.
        var text_edge = (AnchorStyles)(TextAlignToRelation (text_align) & text_image_relation) != AnchorStyles.None;

        var renderer = RenderManager.GetRenderer<Renderer> (control);
        var margin = 0;

        if (renderer is IRenderTextAndImage text_image_renderer)
            margin = control.LogicalToDeviceUnits (text_image_renderer.ImageTextMargin);

        Rectangle text_bounds;
        Rectangle image_bounds;

        if (image_edge) {
            // Just split imageSize off of maxCombinedBounds.
            LayoutUtils.SplitRegion (
                max_combined_bounds,
                image_size,
                (AnchorStyles)text_image_relation,
                margin,
                out image_bounds,
                out text_bounds);
        } else if (text_edge) {
            // Just split textSize off of maxCombinedBounds.
            LayoutUtils.SplitRegion (
                max_combined_bounds,
                text_size,
                (AnchorStyles)LayoutUtils.GetOppositeTextImageRelation (text_image_relation),
                margin,
                out text_bounds,
                out image_bounds);
        } else {
            // Expand the adjacent regions to maxCombinedBounds (centered) and split the rectangle into
            // imageBounds and textBounds.
            LayoutUtils.SplitRegion (
                combined_bounds,
                image_size,
                (AnchorStyles)text_image_relation,
                margin,
                out image_bounds,
                out text_bounds);
            LayoutUtils.ExpandRegionsToFillBounds (
                max_combined_bounds,
                (AnchorStyles)text_image_relation,
                ref image_bounds,
                ref text_bounds);
        }

        // Align text/image within their regions.
        layout.ImageBounds = LayoutUtils.Align (image_size, image_bounds, image_align);
        layout.TextBounds = text_image_control.Multiline ? text_bounds : LayoutUtils.Align (text_size, text_bounds, text_align);
    }

    // Maps an image align to the set of TextImageRelations that represent the same edge.
    // For example, imageAlign = TopLeft maps to TextImageRelations ImageAboveText (top)
    // and ImageBeforeText (left).
    private static readonly TextImageRelation[] _imageAlignToRelation =
    [
                /* TopLeft = */       TextImageRelation.ImageAboveText | TextImageRelation.ImageBeforeText,
                /* TopCenter = */     TextImageRelation.ImageAboveText,
                /* TopRight = */      TextImageRelation.ImageAboveText | TextImageRelation.TextBeforeImage,
                /* Invalid */         0,
                /* MiddleLeft = */    TextImageRelation.ImageBeforeText,
                /* MiddleCenter = */  0,
                /* MiddleRight = */   TextImageRelation.TextBeforeImage,
                /* Invalid */         0,
                /* BottomLeft = */    TextImageRelation.TextAboveImage | TextImageRelation.ImageBeforeText,
                /* BottomCenter = */  TextImageRelation.TextAboveImage,
                /* BottomRight = */   TextImageRelation.TextAboveImage | TextImageRelation.TextBeforeImage
    ];

    internal static TextImageRelation ImageAlignToRelation (ContentAlignment alignment)
        => _imageAlignToRelation[LayoutUtils.ContentAlignmentToIndex (alignment)];

    internal static TextImageRelation TextAlignToRelation (ContentAlignment alignment)
        => LayoutUtils.GetOppositeTextImageRelation (ImageAlignToRelation (alignment));

    private static SizeF GetTextSize (Control control)
    {
        if (control.Text is null)
            return SizeF.Empty;

        // Mnemonic-bearing controls (Button/CheckBox/RadioButton, and Label unless UseMnemonic is off)
        // draw the display text with the '&' prefix removed, so it must not inflate the measured size.
        var text = control is Label { UseMnemonic: false } ? control.Text : Mnemonics.Strip (control.Text);

        return TextMeasurer.MeasureText (text, control.GetEffectiveFont (), control.LogicalToDeviceUnits (control.GetEffectiveFontSize ()));
    }
}
