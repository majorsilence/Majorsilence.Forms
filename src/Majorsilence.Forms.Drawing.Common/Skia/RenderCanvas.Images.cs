using System.Drawing;
using System.Numerics;
using Majorsilence.Forms.Drawing.Imaging;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// What a <c>Graphics</c> passes with every image: antialiased edges (its <c>SmoothingMode</c>), the blend (its
    /// <c>CompositingMode</c>), the resampling (its <c>InterpolationMode</c>), and the image it draws into, if it was made
    /// by <c>FromImage</c>.
    /// </summary>
    internal readonly record struct RenderImageOptions (bool Antialias, RenderBlendMode Blend, RenderSampling Sampling, Image? Target);

    // Image draws for Graphics, moved here with their bodies unchanged so Graphics no longer handles SKImage, SKPaint or
    // colour filters itself (#686 stage 3).
    internal sealed partial class RenderCanvas
    {
        /// <summary>Draws <paramref name="image"/>'s <paramref name="source"/> (all of it when null) into <paramref name="destination"/>.</summary>
        public void DrawImage (Image image, RectangleF? source, RectangleF destination, in RenderImageOptions options)
        {
            var bitmap = SourceBitmap (image, options.Target, out var owned);
            using var owned_bitmap = owned ? bitmap : null;
            if (bitmap is null)
                return;

            using var paint = ImagePaint (null, options);
            DrawSampled (bitmap, source?.ToSkia () ?? new SKRect (0, 0, bitmap.Width, bitmap.Height), destination.ToSkia (), paint, options);
        }

        /// <summary>Draws <paramref name="image"/> at its pixel size, which can differ from <c>Image.Size</c>, at <paramref name="location"/>.</summary>
        public void DrawImageAt (Image image, PointF location, in RenderImageOptions options)
        {
            var bitmap = SourceBitmap (image, options.Target, out var owned);
            using var owned_bitmap = owned ? bitmap : null;
            if (bitmap is null)
                return;

            using var paint = ImagePaint (null, options);
            DrawSampled (bitmap, new SKRect (0, 0, bitmap.Width, bitmap.Height),
                new SKRect (location.X, location.Y, location.X + bitmap.Width, location.Y + bitmap.Height), paint, options);
        }

        /// <summary>Draws a bitmap; for the core's internal overloads that hold one already.</summary>
        public void DrawBitmap (SKBitmap bitmap, RectangleF? source, RectangleF destination, in RenderImageOptions options)
        {
            using var paint = ImagePaint (null, options);
            DrawSampled (bitmap, source?.ToSkia () ?? new SKRect (0, 0, bitmap.Width, bitmap.Height), destination.ToSkia (), paint, options);
        }

        /// <summary>
        /// Draws all of <paramref name="image"/> into <paramref name="destination"/>, averaging the pixels a shrunk one
        /// covers (linear filtering between linearly blended mipmaps).
        /// </summary>
        /// <remarks>
        /// For a finished page shown smaller: the image reads the bitmap's pixels in place rather than copying them, so
        /// the bitmap must not change while this draws.
        /// </remarks>
        public void DrawImageMipmapped (Image image, Rectangle destination, bool antialias)
        {
            if (image.GetSKBitmap () is not { } bitmap)
                return;

            using var paint = new SKPaint { IsAntialias = antialias };
            using var pixels = bitmap.PeekPixels ();
            using var skImage = pixels is null ? SKImage.FromBitmap (bitmap) : SKImage.FromPixels (pixels);

            canvas.DrawImage (skImage, SKRect.Create (bitmap.Width, bitmap.Height),
                SKRect.Create (destination.Left, destination.Top, destination.Width, destination.Height),
                new SKSamplingOptions (SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        }

        /// <summary>Draws <paramref name="image"/>'s own pixels at their size at <paramref name="rect"/>'s corner, clipped to it.</summary>
        public void DrawImageUnscaledAndClipped (Image image, Rectangle rect, in RenderImageOptions options)
        {
            if (image.GetSKBitmap () is not { } bitmap)
                return;

            canvas.Save ();
            canvas.ClipRect (rect.ToSkia ());
            using var paint = ImagePaint (null, options);
            DrawSampled (bitmap, new SKRect (0, 0, bitmap.Width, bitmap.Height),
                new SKRect (rect.Left, rect.Top, rect.Left + bitmap.Width, rect.Top + bitmap.Height), paint, options);
            canvas.Restore ();
        }

        /// <summary>Draws a copy of <paramref name="bitmap"/>, at its own size at <paramref name="location"/> or into <paramref name="destination"/>.</summary>
        /// <remarks>Icons draw this way: with no paint, so neither the blend nor antialiasing applies, as it always was.</remarks>
        public void DrawIconBitmap (Bitmap bitmap, Point location, Rectangle? destination, RenderSampling sampling)
        {
            using var skBmp = BitmapCopy.Of (bitmap.GetSKBitmap ());
            if (skBmp is null)
                return;

            var dst = destination?.ToSkia () ?? new SKRect (location.X, location.Y, location.X + skBmp.Width, location.Y + skBmp.Height);
            var options = new RenderImageOptions (false, RenderBlendMode.SrcOver, sampling, null);
            DrawSampled (skBmp, new SKRect (0, 0, skBmp.Width, skBmp.Height), dst, null, options);
        }

        /// <summary>
        /// Draws a portion of <paramref name="image"/> through <paramref name="attributes"/>: the colour matrix and gamma ride on
        /// the paint as a colour filter, the lookup-style adjustments (colour key, remap table) are baked into a copy first,
        /// and the wrap mode covers a source running past the image. With <paramref name="destinationTransform"/>, the
        /// destination is in that transform's space (the parallelogram overloads).
        /// </summary>
        public void DrawImageWithAttributes (Image image, bool fromCopy, RectangleF? source, RectangleF destination,
            ImageAttributes? attributes, Matrix3x2? destinationTransform, in RenderImageOptions options)
        {
            using var copy = fromCopy ? BitmapCopy.Of (image.GetSKBitmap ()) : null;
            var bitmap = fromCopy ? copy : image.GetSKBitmap ();
            if (bitmap is null)
                return;

            using var adjusted = attributes?.ApplyPixelAdjustments (bitmap);
            var drawn = adjusted ?? bitmap;

            using var colorFilter = attributes?.ToSKColorFilter ();
            using var paint = ImagePaint (colorFilter, options);

            var src = source?.ToSkia () ?? new SKRect (0, 0, drawn.Width, drawn.Height);
            if (destinationTransform is not { } transform) {
                DrawWrapped (drawn, src, destination.ToSkia (), paint, attributes, options);
                return;
            }

            canvas.Save ();
            var m = transform.ToSkia ();
            canvas.Concat (in m);
            DrawWrapped (drawn, src, destination.ToSkia (), paint, attributes, options);
            canvas.Restore ();
        }

        /// <summary>
        /// The paint an image draw needs, or null when the defaults do: a colour filter from <c>ImageAttributes</c>, and
        /// the blend, which images ignored while every shape honoured it -- so a <c>SourceCopy</c> stamp of a translucent
        /// image still blended over what was there.
        /// </summary>
        /// <remarks>Antialiased edges follow the smoothing mode, so an image at a fractional position covers the pixels it
        /// straddles partly rather than snapping to one (GFX-21).</remarks>
        private static SKPaint? ImagePaint (SKColorFilter? colorFilter, in RenderImageOptions options)
            => colorFilter is null && options.Blend == RenderBlendMode.SrcOver && !options.Antialias
                ? null
                : new SKPaint { ColorFilter = colorFilter, IsAntialias = colorFilter is not null || options.Antialias, BlendMode = options.Blend.ToSkia () };

        private void DrawSampled (SKBitmap bitmap, SKRect source, SKRect destination, SKPaint? paint, in RenderImageOptions options)
        {
            using var pixels = SharedPixels (bitmap, options.Target);
            using var image = pixels is null ? SKImage.FromBitmap (bitmap) : SKImage.FromPixels (pixels);
            canvas.DrawImage (image, source, destination, options.Sampling.ToSkia (), paint);
        }

        // The bitmap's own pixels to draw it from, or null to draw from a copy. SKImage.FromBitmap copies a mutable
        // bitmap's pixels so the image keeps them as they were if the bitmap changes before the canvas reads them, which
        // a PDF page (printing) or a recorded picture (the single-view host) can do. A Graphics made by FromImage draws
        // into a bitmap at once, so there the image can share the pixels: drawing an 800x600 image went from 403 to
        // 361 us and a 2000x1500 one from 3.6 to 2.4 ms (DrawImageBenchmarks). Not when the bitmap is the one being drawn
        // into: an overlapping draw onto itself must read the pixels from before it.
        private static SKPixmap? SharedPixels (SKBitmap bitmap, Image? target)
            => target?.GetSKBitmap () is { } into && !ReferenceEquals (into, bitmap) ? bitmap.PeekPixels () : null;

        // The bitmap to draw image from. On a Graphics made by FromImage the image's own bitmap is drawn from directly
        // (see SharedPixels), unless it is the bitmap being drawn into. Owned is whether the caller must dispose what it
        // gets.
        private static SKBitmap? SourceBitmap (Image image, Image? target, out bool owned)
        {
            var backing = image.GetSKBitmap ();
            owned = !(backing is not null && target?.GetSKBitmap () is { } into && !ReferenceEquals (into, backing));
            if (!owned)
                return backing;

            // Elsewhere a copy (BitmapCopy, not the slow SKBitmap.Copy), made immutable: SKImage.FromBitmap then shares its
            // pixels, by reference count, instead of copying them a second time, and a canvas that keeps the image (a
            // PDF page) keeps them alive.
            var copy = BitmapCopy.Of (backing);
            copy?.SetImmutable ();
            return copy;
        }

        /// <summary>
        /// Draws <paramref name="source"/> of <paramref name="bitmap"/> into <paramref name="destination"/>, honouring
        /// <see cref="ImageAttributes.WrapMode"/> where the source rectangle runs past the image.
        /// </summary>
        /// <remarks>
        /// GFX-43: GDI+ uses the attributes' wrap mode for the part of the source rectangle outside the image -- the tiling
        /// modes repeat or mirror the image there, and <c>Clamp</c> shows the clamp colour (transparent unless
        /// <c>SetWrapMode (mode, color)</c> gave one). The mode was stored and never read, so a texture drawn through
        /// <c>DrawImage</c> with an oversized source rectangle showed one copy and nothing beside it. A source inside the
        /// image takes the plain draw, which already samples only inside the source rectangle.
        /// </remarks>
        private void DrawWrapped (SKBitmap bitmap, SKRect source, SKRect destination, SKPaint? paint,
            ImageAttributes? attributes, in RenderImageOptions options)
        {
            var bounds = new SKRect (0, 0, bitmap.Width, bitmap.Height);
            var clampColor = attributes?.ClampColor ?? Color.Transparent;
            var plainClamp = attributes is null
                || (attributes.WrapMode == Drawing2D.WrapMode.Clamp && clampColor.A == 0);
            if (plainClamp || source.Width <= 0 || source.Height <= 0 || bounds.Contains (source)) {
                DrawSampled (bitmap, source, destination, paint, options);
                return;
            }

            // Image space onto the destination: the source rectangle lands exactly on it, and the image's own origin
            // anchors the tiling, as it does for GDI+.
            var sx = destination.Width / source.Width;
            var sy = destination.Height / source.Height;
            var toDestination = SKMatrix.CreateScaleTranslation (sx, sy, destination.Left - source.Left * sx, destination.Top - source.Top * sy);
            var blend = options.Blend.ToSkia ();

            canvas.Save ();
            canvas.ClipRect (destination, antialias: options.Antialias);

            if (attributes!.WrapMode == Drawing2D.WrapMode.Clamp) {
                canvas.Save ();
                canvas.ClipRect (toDestination.MapRect (bounds), SKClipOperation.Difference);
                using var fill = new SKPaint { Color = SystemColorPalette.ToSKColor (clampColor), BlendMode = blend };
                canvas.DrawRect (destination, fill);
                canvas.Restore ();
            }

            using var pixels = SharedPixels (bitmap, options.Target);
            using var image = pixels is null ? SKImage.FromBitmap (bitmap) : SKImage.FromPixels (pixels);
            using var shader = image.ToShader (attributes.TileModeX, attributes.TileModeY, options.Sampling.ToSkia (), toDestination);
            using var tiled = new SKPaint {
                Shader = shader,
                ColorFilter = paint?.ColorFilter,
                BlendMode = blend,
                IsAntialias = paint?.IsAntialias ?? false,
            };
            canvas.DrawRect (destination, tiled);
            canvas.Restore ();
        }
    }
}
