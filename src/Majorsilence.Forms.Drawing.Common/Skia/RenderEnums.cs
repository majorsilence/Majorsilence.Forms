namespace Majorsilence.Forms.Drawing.Rendering
{
    // Skia-free vocabulary for the render seam. Each enum keeps exactly the numeric layout of its SkiaSharp
    // counterpart, so converting one is a cast the JIT erases rather than a switch or a table lookup; the
    // RenderEnumLayoutTests fail if either side ever reorders. That is the point of the spike's question
    // "can neutral types convert without per-call cost" -- see RenderSeamBenchmarks.EnumCast / EnumSwitch.

    /// <summary>How a shape is painted. Same values as <c>SKPaintStyle</c>.</summary>
    internal enum RenderPaintStyle
    {
        Fill = 0,
        Stroke = 1,
        StrokeAndFill = 2,
    }

    /// <summary>How a clip combines with the current one. Same values as <c>SKClipOperation</c>.</summary>
    internal enum RenderClipOp
    {
        Difference = 0,
        Intersect = 1,
    }

    /// <summary>How source pixels combine with the destination. Same values as <c>SKBlendMode</c>.</summary>
    internal enum RenderBlendMode
    {
        Clear = 0,
        Src,
        Dst,
        SrcOver,
        DstOver,
        SrcIn,
        DstIn,
        SrcOut,
        DstOut,
        SrcATop,
        DstATop,
        Xor,
        Plus,
        Modulate,
        Screen,
        Overlay,
        Darken,
        Lighten,
        ColorDodge,
        ColorBurn,
        HardLight,
        SoftLight,
        Difference,
        Exclusion,
        Multiply,
        Hue,
        Saturation,
        Color,
        Luminosity,
    }

    /// <summary>How a shader fills outside its own range. Same values as <c>SKShaderTileMode</c>.</summary>
    internal enum RenderTileMode
    {
        Clamp = 0,
        Repeat = 1,
        Mirror = 2,
        Decal = 3,
    }

    /// <summary>How a stroke ends. Same values as <c>SKStrokeCap</c>.</summary>
    internal enum RenderStrokeCap
    {
        Butt = 0,
        Round = 1,
        Square = 2,
    }

    /// <summary>How two stroke segments meet. Same values as <c>SKStrokeJoin</c>.</summary>
    internal enum RenderStrokeJoin
    {
        Miter = 0,
        Round = 1,
        Bevel = 2,
    }

    /// <summary>Which points a path encloses. Same values as <c>SKPathFillType</c>.</summary>
    internal enum RenderFillRule
    {
        Winding = 0,
        EvenOdd = 1,
        InverseWinding = 2,
        InverseEvenOdd = 3,
    }

    /// <summary>
    /// How pixels are laid out in memory. The members are the formats this library reads or writes; each has
    /// the number of its <c>SKColorType</c> twin, which has many more.
    /// </summary>
    internal enum RenderPixelFormat
    {
        Unknown = 0,
        Alpha8 = 1,
        Rgb565 = 2,
        Rgba8888 = 4,
        Rgb888x = 5,
        Bgra8888 = 6,
        Gray8 = 9,
        RgbaF16 = 10,
    }

    /// <summary>How colour channels relate to alpha. Same values as <c>SKAlphaType</c>.</summary>
    internal enum RenderAlphaType
    {
        Unknown = 0,
        Opaque = 1,
        Premul = 2,
        Unpremul = 3,
    }

    /// <summary>
    /// An encoded image file format. The members are the formats this library decodes or encodes; each has the
    /// number of its <c>SKEncodedImageFormat</c> twin.
    /// </summary>
    internal enum RenderImageFormat
    {
        Bmp = 0,
        Gif = 1,
        Ico = 2,
        Jpeg = 3,
        Png = 4,
        Webp = 6,
        Heif = 11,
    }

    /// <summary>Where text sits relative to its anchor point. Same values as <c>SKTextAlign</c>.</summary>
    internal enum RenderTextAlign
    {
        Left = 0,
        Center = 1,
        Right = 2,
    }

    /// <summary>A typeface weight. Same values as <c>SKFontStyleWeight</c> (CSS weights).</summary>
    internal enum RenderFontWeight
    {
        Invisible = 0,
        Thin = 100,
        ExtraLight = 200,
        Light = 300,
        Normal = 400,
        Medium = 500,
        SemiBold = 600,
        Bold = 700,
        ExtraBold = 800,
        Black = 900,
        ExtraBlack = 1000,
    }

    /// <summary>A typeface slant. Same values as <c>SKFontStyleSlant</c>.</summary>
    internal enum RenderFontSlant
    {
        Upright = 0,
        Italic = 1,
        Oblique = 2,
    }

    /// <summary>A typeface width. Same values as <c>SKFontStyleWidth</c>.</summary>
    internal enum RenderFontWidth
    {
        UltraCondensed = 1,
        ExtraCondensed = 2,
        Condensed = 3,
        SemiCondensed = 4,
        Normal = 5,
        SemiExpanded = 6,
        Expanded = 7,
        ExtraExpanded = 8,
        UltraExpanded = 9,
    }

    /// <summary>How glyph edges are smoothed. Same values as <c>SKFontEdging</c>.</summary>
    internal enum RenderFontEdging
    {
        Alias = 0,
        Antialias = 1,
        SubpixelAntialias = 2,
    }

    /// <summary>How far glyph outlines are fitted to the pixel grid. Same values as <c>SKFontHinting</c>.</summary>
    internal enum RenderFontHinting
    {
        None = 0,
        Slight = 1,
        Normal = 2,
        Full = 3,
    }

    /// <summary>Which part of a shape a blur covers. Same values as <c>SKBlurStyle</c>.</summary>
    internal enum RenderBlurStyle
    {
        Normal = 0,
        Solid = 1,
        Outer = 2,
        Inner = 3,
    }

    /// <summary>How an image is sampled between pixels. Same values as <c>SKFilterMode</c>.</summary>
    internal enum RenderFilterMode
    {
        Nearest = 0,
        Linear = 1,
    }

    /// <summary>Whether and how mipmaps are used when an image is drawn smaller. Same values as <c>SKMipmapMode</c>.</summary>
    internal enum RenderMipmapMode
    {
        None = 0,
        Nearest = 1,
        Linear = 2,
    }
}
