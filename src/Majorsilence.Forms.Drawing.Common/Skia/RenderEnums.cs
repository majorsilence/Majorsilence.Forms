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
}
