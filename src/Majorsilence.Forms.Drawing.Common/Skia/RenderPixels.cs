using System;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>
    /// Image files as plain pixel arrays: RGBA, unpremultiplied, row after row with no padding. For code that compares
    /// or builds pixels itself (the headless backend's golden-image check) without holding an engine bitmap.
    /// </summary>
    internal static class RenderPixels
    {
        /// <summary>
        /// Decodes an image file (PNG, or any format the engine reads) to RGBA pixels; null when it cannot. Whatever the
        /// file was encoded as, the result has the one layout.
        /// </summary>
        public static byte[]? DecodeRgba (byte[] file, out int width, out int height)
        {
            width = height = 0;
            using var decoded = SKBitmap.Decode (file);

            if (decoded is null)
                return null;

            using var bitmap = new SKBitmap (new SKImageInfo (decoded.Width, decoded.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));

            if (!decoded.CopyTo (bitmap, SKColorType.Rgba8888))
                using (var canvas = new SKCanvas (bitmap))
                    canvas.DrawBitmap (decoded, 0, 0);

            width = bitmap.Width;
            height = bitmap.Height;
            return bitmap.GetPixelSpan ().ToArray ();
        }

        /// <summary>Encodes RGBA pixels (the <see cref="DecodeRgba"/> layout) as a PNG file at quality 100.</summary>
        public static byte[] EncodeRgbaPng (ReadOnlySpan<byte> rgba, int width, int height)
        {
            using var bitmap = new SKBitmap (new SKImageInfo (width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
            rgba.CopyTo (bitmap.GetPixelSpan ());

            using var image = SKImage.FromBitmap (bitmap);
            using var data = image.Encode (SKEncodedImageFormat.Png, 100);
            return data.ToArray ();
        }
    }
}
