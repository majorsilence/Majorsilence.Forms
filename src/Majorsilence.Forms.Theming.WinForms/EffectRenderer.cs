using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Majorsilence.Forms.Drawing.Rendering;

namespace Majorsilence.Forms.Theming.WinForms
{
    /// <summary>One shadow of a <c>box-shadow</c> list.</summary>
    internal readonly record struct ShadowSpec (int OffsetX, int OffsetY, int Blur, int Spread, bool Inset, uint Argb);

    /// <summary>A resolved <c>outline</c>: a ring drawn outside a control by its parent.</summary>
    internal readonly record struct OutlineSpec (int Width, bool Dashed, Color Color, int Offset);

    /// <summary>
    /// Draws what System.Windows.Forms has no property for -- blurred shadows, gradients -- through the Majorsilence.Forms
    /// render seam (the one its controls paint with, so the result matches theirs) and hands it over as a <see cref="Bitmap"/> the
    /// control or its parent can paint. A bitmap is rebuilt only when what it shows changes, never per paint.
    /// </summary>
    internal static class EffectRenderer
    {
        public static IReadOnlyList<ShadowSpec> ReadShadows (ThemeCssValue? value)
        {
            var list = new List<ShadowSpec> ();

            if (value is null)
                return list;

            void Add (ThemeCssValue v)
            {
                if (v.Kind == ThemeCssValueKind.BoxShadow)
                    list.Add (new ShadowSpec (v.Pixels, v.OffsetY, v.Blur, v.Spread, v.Inset, v.Argb));
            }

            if (value.Kind == ThemeCssValueKind.List)
                foreach (var item in value.Items)
                    Add (item);
            else
                Add (value);

            return list;
        }

        // Negative radii are square corners, as Box's "radius <= 0 ? 0" made them; clamped first, Grow keeps a square
        // corner square and floors a grown one at zero, the same rule.
        private static RenderCornerRadii Radii ((int TopLeft, int TopRight, int BottomRight, int BottomLeft) corners)
            => new (Math.Max (0, corners.TopLeft), Math.Max (0, corners.TopRight), Math.Max (0, corners.BottomRight), Math.Max (0, corners.BottomLeft));

        // A transparent buffer, as the erased SKBitmap was: transparent white premultiplies to all zeros.
        private static RenderBuffer Transparent (int width, int height, out RenderCanvas canvas, out RenderBuffer.Paint paint)
        {
            var buffer = new RenderBuffer (width, height, RenderPixelFormat.Bgra8888);
            paint = buffer.Open (subpixelText: false);
            canvas = paint.Render;
            canvas.Clear (Color.FromArgb (0, 255, 255, 255));
            return buffer;
        }

        /// <summary>
        /// The outer shadows of a control, behind it: a bitmap larger than the control by <paramref name="pad"/> on every side, with
        /// the control's own shape cut out (a translucent face must not show its shadow through it). Null when none is outer.
        /// </summary>
        public static Bitmap? OuterShadow (Size size, (int, int, int, int) corners, IReadOnlyList<ShadowSpec> shadows, out int pad)
        {
            pad = 0;
            var outer = new List<ShadowSpec> ();
            foreach (var shadow in shadows)
                if (!shadow.Inset)
                    outer.Add (shadow);

            if (outer.Count == 0 || size.Width <= 0 || size.Height <= 0)
                return null;

            foreach (var s in outer)
                pad = Math.Max (pad, Math.Max (Math.Abs (s.OffsetX), Math.Abs (s.OffsetY)) + Math.Max (0, s.Spread) + s.Blur);
            pad += 2;

            using var buffer = Transparent (size.Width + pad * 2, size.Height + pad * 2, out var canvas, out var paint);
            using (paint) {
                var rect = new RectangleF (pad, pad, size.Width, size.Height);
                var radii = Radii (corners);
                canvas.ClipRoundRectangle (rect.Left, rect.Top, rect.Right, rect.Bottom, radii, RenderClipOp.Difference);

                // The first shadow of the list is on top, so paint from the last.
                for (var i = outer.Count - 1; i >= 0; i--) {
                    var s = outer[i];
                    float left = rect.Left + s.OffsetX - s.Spread, top = rect.Top + s.OffsetY - s.Spread;
                    float right = rect.Right + s.OffsetX + s.Spread, bottom = rect.Bottom + s.OffsetY + s.Spread;
                    if (right - left <= 0 || bottom - top <= 0)
                        continue;

                    canvas.FillRoundRectangleBlurred (Color.FromArgb ((int) s.Argb), left, top, right, bottom, radii.Grow (s.Spread), s.Blur);
                }
            }

            return ToBitmap (buffer);
        }

        /// <summary>The inset shadows of a control, as a bitmap the size of the control to paint over its face. Null when none is inset.</summary>
        public static Bitmap? InsetShadow (Size size, (int, int, int, int) corners, IReadOnlyList<ShadowSpec> shadows)
        {
            var inset = new List<ShadowSpec> ();
            foreach (var shadow in shadows)
                if (shadow.Inset)
                    inset.Add (shadow);

            if (inset.Count == 0 || size.Width <= 0 || size.Height <= 0)
                return null;

            using var buffer = Transparent (size.Width, size.Height, out var canvas, out var paint);
            using (paint) {
                var rect = new RectangleF (0, 0, size.Width, size.Height);
                var radii = Radii (corners);
                canvas.ClipRoundRectangle (0, 0, size.Width, size.Height, radii, RenderClipOp.Intersect);

                for (var i = inset.Count - 1; i >= 0; i--) {
                    var s = inset[i];

                    // The shadow is cast by everything outside the (offset, shrunk) box: a frame with the box cut out of it.
                    var reach = s.Blur * 3 + Math.Abs (s.OffsetX) + Math.Abs (s.OffsetY) + s.Spread + 8;
                    float left = rect.Left + s.OffsetX + s.Spread, top = rect.Top + s.OffsetY + s.Spread;
                    float right = rect.Right + s.OffsetX - s.Spread, bottom = rect.Bottom + s.OffsetY - s.Spread;
                    // Collapsed to the middle, as SKRect.MidX/MidY put it.
                    if (right - left < 0)
                        left = right = left + (right - left) / 2;
                    if (bottom - top < 0)
                        top = bottom = top + (bottom - top) / 2;

                    var frame = RectangleF.FromLTRB (rect.Left - reach, rect.Top - reach, rect.Right + reach, rect.Bottom + reach);
                    canvas.FillFrameBlurred (Color.FromArgb ((int) s.Argb), frame, left, top, right, bottom, radii.Grow (-s.Spread), s.Blur);
                }
            }

            return ToBitmap (buffer);
        }

        /// <summary>The background colour with the gradient layers over it (the first layer on top), at the given size.</summary>
        public static Bitmap Gradient (Size size, Color back, IReadOnlyList<ThemeCssGradient> layers)
        {
            using var buffer = new RenderBuffer (Math.Max (1, size.Width), Math.Max (1, size.Height), RenderPixelFormat.Bgra8888);
            using (var paint = buffer.Open (subpixelText: false)) {
                // By value: the colour System.Windows.Forms resolved, not this library's palette.
                paint.Render.Clear (Color.FromArgb (back.ToArgb ()));

                for (var i = layers.Count - 1; i >= 0; i--) {
                    using var layer = layers[i].Render (buffer.Width, buffer.Height);
                    if (layer.Width > 0)
                        paint.Render.DrawBitmap (layer, 0, 0);
                }
            }

            return ToBitmap (buffer);
        }

        // Bgra8888 premultiplied pixels are System.Drawing's Format32bppPArgb, byte for byte.
        private static Bitmap ToBitmap (RenderBuffer source)
        {
            var bitmap = new Bitmap (source.Width, source.Height, PixelFormat.Format32bppPArgb);
            var data = bitmap.LockBits (new Rectangle (0, 0, source.Width, source.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);

            try {
                var row = new byte[source.Width * 4];
                var pixels = source.Pixels;

                for (var y = 0; y < source.Height; y++) {
                    Marshal.Copy (pixels + y * source.RowBytes, row, 0, row.Length);
                    Marshal.Copy (row, 0, data.Scan0 + y * data.Stride, row.Length);
                }
            } finally {
                bitmap.UnlockBits (data);
            }

            return bitmap;
        }
    }
}
