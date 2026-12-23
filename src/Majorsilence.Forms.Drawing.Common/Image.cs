using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Majorsilence.Forms.Drawing.Imaging;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing
{
    /// <summary>
    /// Cross-platform, SkiaSharp-backed replacement for <c>System.Drawing.Image</c>. Holds decoded
    /// pixel data as an <see cref="SKBitmap"/> so it works identically on Windows, macOS and Linux
    /// (unlike System.Drawing.Common, which requires GDI+ and throws on non-Windows platforms).
    /// </summary>
    public abstract partial class Image : IDisposable, ICloneable
    {
        // Backing pixel store. Owned by this Image; disposed with it.
        private protected SKBitmap? backing;

        /// <summary>
        /// Wraps an <see cref="SKBitmap"/> as an <see cref="Image"/>.
        /// </summary>
        /// <remarks>
        /// A few APIs here are typed in terms of the underlying Skia bitmap where WinForms types them as
        /// <c>Image</c>, so ported code assigning one to an <c>Image</c> had nothing to convert through.
        /// (<c>ImageList.Images</c> was the most visible until SMP-55 gave it upstream's <c>Image</c> indexer.) The wrapper takes ownership of
        /// <paramref name="bitmap"/>, exactly as the internal constructor it forwards to does.
        /// </remarks>
        public static implicit operator Image? (SKBitmap? bitmap) => bitmap is null ? null : new Bitmap (bitmap);

        /// <summary>Gets the width, in pixels, of this image.</summary>
        public int Width {
            [MethodImpl (MethodImplOptions.NoInlining)]
            get => backing?.Width ?? 0;
        }

        /// <summary>Gets the height, in pixels, of this image.</summary>
        public int Height {
            [MethodImpl (MethodImplOptions.NoInlining)]
            get => backing?.Height ?? 0;
        }

        /// <summary>Gets the size, in pixels, of this image.</summary>
        public System.Drawing.Size Size => new System.Drawing.Size (Width, Height);

        /// <summary>Gets the width and height of this image.</summary>
        public System.Drawing.SizeF PhysicalDimension => new System.Drawing.SizeF (Width, Height);

        /// <summary>Gets the pixel format of this image.</summary>
        /// <remarks>
        /// GFX-31: this was the constant <see cref="PixelFormat.Format32bppArgb"/>, so image-processing
        /// code that branches on the format (3-byte stride arithmetic for 24bpp, "can I save this as
        /// JPEG" via <see cref="IsAlphaPixelFormat"/>) always took the 32bpp-with-alpha branch. It is the
        /// format the image was created in when that was stated -- a constructor taking a
        /// <see cref="PixelFormat"/>, or upstream's fixed 32bpp ARGB for a blank or copied bitmap -- and
        /// otherwise what the decoded surface holds: no alpha channel reads as 24bpp RGB (a JPEG, an RGB
        /// PNG), as GDI+ reports them.
        /// </remarks>
        public PixelFormat PixelFormat => pixelFormat ?? FormatOf (backing);

        // The format a constructor was asked for; null where it is read off the decoded surface.
        private protected PixelFormat? pixelFormat;

        private static PixelFormat FormatOf (SKBitmap? bitmap) => bitmap switch {
            null => PixelFormat.Format32bppArgb,
            { AlphaType: SKAlphaType.Opaque, ColorType: SKColorType.Rgb565 } => PixelFormat.Format16bppRgb565,
            { AlphaType: SKAlphaType.Opaque } => PixelFormat.Format24bppRgb,
            _ => PixelFormat.Format32bppArgb,
        };

        /// <summary>Gets the file format of this image.</summary>
        public ImageFormat RawFormat { get; internal set; } = ImageFormat.Png;

        /// <summary>Gets the horizontal resolution, in DPI, of this image.</summary>
        public float HorizontalResolution { get; internal set; } = 96f;

        /// <summary>Gets the vertical resolution, in DPI, of this image.</summary>
        public float VerticalResolution { get; internal set; } = 96f;

        /// <summary>Gets the backing SkiaSharp bitmap (for renderer use).</summary>
        internal SKBitmap? GetSKBitmap () => backing;

        // Called before a scaled draw with the size about to be drawn at. A raster image ignores it;
        // a vector-backed one (Metafile) re-renders, which is what keeps it sharp when scaled up
        // instead of enlarging the pixels of an earlier rasterisation.
        internal virtual void PrepareForDraw (int width, int height) { }

        // The bytes this image was decoded from, retained only when they are still needed afterwards:
        // to decode further frames, or to answer metadata queries. A single-frame image with no EXIF
        // drops them, so the common case does not pay to hold its source twice. See RetainSource.
        private protected byte[]? encodedSource;

        private List<PropertyItem>? propertyItems;
        private int frameCount = 1;

        /// <summary>
        /// Each frame's display time in milliseconds, as the file stores it (a GIF's delay, which may be
        /// zero), or null for a single-frame image. Read by <see cref="ImageAnimator"/>.
        /// </summary>
        internal int[]? FrameDurations { get; private set; }

        /// <summary>
        /// How many times the animation repeats after its first play, as Skia reports the file's loop
        /// count: -1 for forever, 0 when the file says nothing (or once).
        /// </summary>
        internal int RepetitionCount { get; private set; }

        /// <summary>
        /// Records the encoded bytes an image was decoded from, keeping them only if they will still be
        /// useful: a multi-frame image needs them to select another frame, and any image with metadata
        /// needs them to answer property queries.
        /// </summary>
        private protected void RetainSource (byte[]? data)
        {
            if (data is null || data.Length == 0)
                return;

            try {
                using var codec = SKCodec.Create (new SKMemoryStream (data));
                frameCount = Math.Max (1, codec?.FrameCount ?? 1);
                if (codec is not null && frameCount > 1) {
                    FrameDurations = Array.ConvertAll (codec.FrameInfo, f => f.Duration);
                    RepetitionCount = codec.RepetitionCount;
                }

                // The container the bytes came in, as GDI+ reports it: a loaded JPEG's RawFormat is Jpeg,
                // which is what image.Save (path, image.RawFormat) relies on to round-trip. It stayed Png.
                if (codec is not null)
                    RawFormat = ImageFormat.FromSKEncodedImageFormat (codec.EncodedFormat) ?? RawFormat;
            } catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) {
                frameCount = 1;
            }

            propertyItems = ExifReader.Read (data);
            if (frameCount > 1 || propertyItems.Count > 0)
                encodedSource = data;
        }

        /// <summary>Gets attribute flags for the pixel data of this image.</summary>
        /// <remarks>
        /// Reports the handful of <see cref="ImageFlags"/> that are knowable here: every surface is a
        /// readable, writable, 32bpp color bitmap. GDI+'s colorimetry flags are not modelled.
        /// </remarks>
        public int Flags => (int)((IsAlphaPixelFormat (PixelFormat) ? ImageFlags.HasAlpha : ImageFlags.None) | ImageFlags.ColorSpaceRgb);

        /// <summary>Gets or sets an arbitrary object associated with this image.</summary>
        public object? Tag { get; set; }

        /// <summary>Gets the bounds of this image in the specified unit of measure.</summary>
        /// <param name="pageUnit">
        /// Set to <see cref="GraphicsUnit.Pixel"/> on return: the bounds are always reported in pixels,
        /// which is the unit the whole drawing layer works in.
        /// </param>
        public System.Drawing.RectangleF GetBounds (ref GraphicsUnit pageUnit)
        {
            pageUnit = GraphicsUnit.Pixel;
            return new System.Drawing.RectangleF (0, 0, Width, Height);
        }

        /// <summary>
        /// Gets or sets the color palette associated with this image. See <see cref="ColorPalette"/> for
        /// why assigning one does not re-quantize the pixels.
        /// </summary>
        public ColorPalette Palette { get; set; } = new ColorPalette (0);

        // ---- Frames ----

        /// <summary>
        /// Gets the GUIDs of the dimensions along which this image holds multiple frames — the time
        /// dimension for an animation, otherwise the page dimension.
        /// </summary>
        public Guid[] FrameDimensionsList =>
            frameCount > 1 ? [FrameDimension.Time.Guid] : [FrameDimension.Page.Guid];

        /// <summary>Gets the number of frames this image holds along the specified dimension.</summary>
        public int GetFrameCount (FrameDimension dimension) => frameCount;

        /// <summary>
        /// Selects the frame that subsequent drawing and pixel access will use, decoding it in place.
        /// </summary>
        /// <returns>The zero-based index of the frame now active.</returns>
        /// <remarks>
        /// Backed by a real <c>SKCodec</c> decode of that frame, so animated GIF playback works. An
        /// index outside the frame range, or an image whose source bytes were not retained (a
        /// single-frame image), leaves the current frame in place.
        /// </remarks>
        public int SelectActiveFrame (FrameDimension dimension, int frameIndex)
        {
            if (encodedSource is null || frameIndex < 0 || frameIndex >= frameCount)
                return 0;

            try {
                using var codec = SKCodec.Create (new SKMemoryStream (encodedSource));
                if (codec is null)
                    return 0;

                var info = new SKImageInfo (codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                var decoded = new SKBitmap (info);
                var options = new SKCodecOptions (frameIndex);
                if (codec.GetPixels (info, decoded.GetPixels (), options) is SKCodecResult.Success or SKCodecResult.IncompleteInput) {
                    backing?.Dispose ();
                    backing = decoded;
                    return frameIndex;
                }
                decoded.Dispose ();
            } catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) {
                // A codec that cannot seek leaves the current frame showing.
            }

            return 0;
        }

        /// <summary>
        /// Adds a frame to a multi-frame file being written. Not supported: the Skia encoders here write
        /// a single image per file, so this is a documented no-op rather than a silent partial write.
        /// </summary>
        public void SaveAdd (EncoderParameters? encoderParams) { }

        /// <inheritdoc cref="SaveAdd(EncoderParameters)"/>
        public void SaveAdd (Image image, EncoderParameters? encoderParams) { }

        // ---- Metadata ----

        /// <summary>Gets the IDs of the metadata properties stored in this image.</summary>
        public int[] PropertyIdList => (propertyItems ?? []).Select (p => p.Id).ToArray ();

        /// <summary>Gets all metadata properties stored in this image.</summary>
        public PropertyItem[] PropertyItems => (propertyItems ?? []).ToArray ();

        /// <summary>Gets the metadata property with the specified ID.</summary>
        /// <exception cref="ArgumentException">No property with that ID is present.</exception>
        public PropertyItem GetPropertyItem (int propid)
            => (propertyItems ?? []).FirstOrDefault (p => p.Id == propid)
               ?? throw new ArgumentException ($"The image has no property with id {propid}.", nameof (propid));

        /// <summary>Adds or replaces a metadata property on this image.</summary>
        public void SetPropertyItem (PropertyItem item)
        {
            if (item is null)
                return;
            propertyItems ??= [];
            propertyItems.RemoveAll (p => p.Id == item.Id);
            propertyItems.Add (item);
        }

        /// <summary>Removes the metadata property with the specified ID.</summary>
        public void RemovePropertyItem (int propid) => propertyItems?.RemoveAll (p => p.Id == propid);

        /// <summary>Gets the encoder parameters supported by the encoder for the specified format.</summary>
        public EncoderParameters GetEncoderParameterList (Guid encoder) => new (0);

        // ---- PixelFormat helpers (pure bit math over the enum's encoding) ----

        /// <summary>Returns the color depth, in bits per pixel, of the specified pixel format.</summary>
        public static int GetPixelFormatSize (PixelFormat pixfmt) => ((int)pixfmt >> 8) & 0xFF;

        /// <summary>Returns whether the specified pixel format contains alpha information.</summary>
        public static bool IsAlphaPixelFormat (PixelFormat pixfmt) => ((int)pixfmt & (int)PixelFormat.Alpha) != 0;

        /// <summary>Returns whether the specified pixel format is one of the canonical formats.</summary>
        public static bool IsCanonicalPixelFormat (PixelFormat pixfmt) => ((int)pixfmt & (int)PixelFormat.Canonical) != 0;

        /// <summary>Returns whether the specified pixel format is an extended (16-bits-per-channel) format.</summary>
        public static bool IsExtendedPixelFormat (PixelFormat pixfmt) => ((int)pixfmt & (int)PixelFormat.Extended) != 0;

        /// <summary>Callback invoked during <c>GetThumbnailImage</c> to allow cancellation.</summary>
        public delegate bool GetThumbnailImageAbort ();

        /// <summary>Loads an image from the specified file.</summary>
        /// <remarks>An EMF or placeable WMF file gives a <see cref="Imaging.Metafile"/>, anything else a <see cref="Bitmap"/>.</remarks>
        public static Image FromFile (string filename)
            => File.Exists (filename) && IsMetafile (ReadStart (filename)) ? new Imaging.Metafile (filename) : new Bitmap (filename);

        /// <summary>Loads an image from the specified file.</summary>
        public static Image FromFile (string filename, bool useEmbeddedColorManagement) => FromFile (filename);

        /// <summary>Loads an image from the specified data stream.</summary>
        /// <remarks>EMF or placeable WMF data gives a <see cref="Imaging.Metafile"/>, anything else a <see cref="Bitmap"/>.</remarks>
        public static Image FromStream (Stream stream)
        {
            if (stream is null)
                return new Bitmap (stream!);

            // The stream may not seek, so look at a copy.
            var buffer = new MemoryStream ();
            stream.CopyTo (buffer);
            var metafile = IsMetafile (buffer.GetBuffer ().AsSpan (0, (int) buffer.Length));
            buffer.Position = 0;

            return metafile ? new Imaging.Metafile (buffer) : new Bitmap (buffer);
        }

        /// <summary>Loads an image from the specified data stream.</summary>
        public static Image FromStream (Stream stream, bool useEmbeddedColorManagement) => FromStream (stream);

        /// <summary>Loads an image from the specified data stream.</summary>
        public static Image FromStream (Stream stream, bool useEmbeddedColorManagement, bool validateImageData) => FromStream (stream);

        // The placeable-WMF magic number, or an EMF header record with its " EMF" signature.
        private static bool IsMetafile (ReadOnlySpan<byte> data)
            => data.Length >= 22 && data[0] == 0xD7 && data[1] == 0xCD && data[2] == 0xC6 && data[3] == 0x9A
                || data.Length >= 88 && data[0] == 1 && data[1] == 0 && data[2] == 0 && data[3] == 0
                    && data[40] == 0x20 && data[41] == 0x45 && data[42] == 0x4D && data[43] == 0x46;

        private static byte[] ReadStart (string filename)
        {
            using var file = File.OpenRead (filename);
            var start = new byte[88];
            var read = 0;
            int n;

            while (read < start.Length && (n = file.Read (start, read, start.Length - read)) > 0)
                read += n;

            Array.Resize (ref start, read);
            return start;
        }

        /// <summary>Creates an Image from a byte array of encoded image data.</summary>
        public static Image FromBytes (byte[] data) => new Bitmap (new MemoryStream (data ?? []));

        /// <summary>Saves this image to the specified file, inferring the format from the extension.</summary>
        public void Save (string filename) => Save (filename, ImageFormat.FromFileName (filename));

        /// <summary>Saves this image to the specified file in the specified format.</summary>
        /// <summary>Saves this image to a file using the specified codec and encoder parameters.</summary>
        public void Save (string filename, ImageCodecInfo? codec, EncoderParameters? encoderParams)
        {
            using var stream = File.Create (filename);
            Save (stream, codec, encoderParams);
        }

        /// <summary>Saves this image to a file in the specified format.</summary>
        public void Save (string filename, ImageFormat format)
        {
            using var stream = File.Create (filename);
            Save (stream, format);
        }

        /// <summary>Saves this image to the specified stream in the specified format.</summary>
        public void Save (Stream stream, ImageFormat format) => Save (stream, format, 100);

        /// <summary>
        /// Saves this image to the specified stream using the format and quality described by an
        /// ImageCodecInfo/EncoderParameters pair -- WinForms compatibility for code that picks a
        /// codec via ImageCodecInfo.GetImageEncoders() and sets Encoder.Quality explicitly.
        /// </summary>
        public void Save (Stream stream, ImageCodecInfo? codec, EncoderParameters? encoderParams)
        {
            var format = codec?.Format ?? ImageFormat.Png;
            var quality = 100;
            if (encoderParams is not null) {
                foreach (var p in encoderParams.GetParameters ()) {
                    if (ReferenceEquals (p.Encoder, Encoder.Quality) && p.Value is long q)
                        quality = (int)q;
                }
            }
            Save (stream, format, quality);
        }

        private void Save (Stream stream, ImageFormat format, int quality)
        {
            if (backing is null)
                return;

            // Skia encodes PNG, JPEG and WebP only. The other containers fall back to PNG -- what the
            // ImageFormat members document -- rather than a null-reference from the failed encode, which
            // matters now that a loaded GIF, BMP or icon reports its own RawFormat and the idiom
            // image.Save (stream, image.RawFormat) asks for exactly that container. Chosen up front rather
            // than by trying the unsupported encoder first.
            var encoded = format.ToSKEncodedImageFormat () switch {
                SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Webp => format.ToSKEncodedImageFormat (),
                _ => SKEncodedImageFormat.Png,
            };

            // Encoded straight from the bitmap's pixels. This went through SKImage.FromBitmap, which copies
            // a mutable bitmap's pixels into a snapshot first (12 MB for a 2000x1500 page) to encode the same
            // bytes (ImageSaveParityTests).
            using var pixmap = backing.PeekPixels ();
            using var data = pixmap?.Encode (encoded, quality) ?? EncodeSnapshot (backing, encoded, quality);
            data?.SaveTo (stream);
        }

        // A bitmap whose pixels cannot be peeked (none allocated) is encoded the old way, through an image.
        private static SKData? EncodeSnapshot (SKBitmap bitmap, SKEncodedImageFormat format, int quality)
        {
            using var image = SKImage.FromBitmap (bitmap);
            return image?.Encode (format, quality);
        }

        /// <summary>Returns a thumbnail of this image at the requested size.</summary>
        /// <remarks>
        /// The abort callback is accepted for API compatibility; scaling here is not interruptible.
        /// This is the only overload, matching WinForms: a second one taking <c>Func&lt;bool&gt;</c>
        /// made the WinForms spelling <c>GetThumbnailImage (w, h, null, IntPtr.Zero)</c> ambiguous,
        /// because a null literal fits both delegate types.
        /// </remarks>
        public Image GetThumbnailImage (int thumbWidth, int thumbHeight, GetThumbnailImageAbort? callback = null, IntPtr callbackData = default)
            => new Bitmap (this, thumbWidth, thumbHeight);

        /// <summary>Rotates and/or flips this image.</summary>
        public void RotateFlip (RotateFlipType rotateFlipType)
        {
            if (backing is null || rotateFlipType == RotateFlipType.RotateNoneFlipNone)
                return;

            backing = SkiaImageOps.RotateFlip (backing, rotateFlipType);
        }

        /// <summary>Creates an exact copy of this image.</summary>
        /// <remarks>
        /// GFX-32: the copy used to carry only the pixels, so the "clone, modify, save" pattern reset a
        /// 300-DPI scan to 96 DPI, turned a JPEG's <see cref="RawFormat"/> into PNG and dropped the EXIF
        /// property items. GDI+'s <c>GdipCloneImage</c> copies the whole native image: resolution, raw
        /// format, palette, pixel format, frames and property items. <see cref="Tag"/> is not part of the
        /// native image -- it is a managed field upstream's <c>Clone</c> does not copy -- so it stays
        /// behind here too.
        /// </remarks>
        public object Clone ()
        {
            var copy = new Bitmap (BitmapCopy.Of (backing)) {
                RawFormat = RawFormat,
                HorizontalResolution = HorizontalResolution,
                VerticalResolution = VerticalResolution,
                Palette = new ColorPalette ((System.Drawing.Color[])Palette.Entries.Clone ()) { Flags = Palette.Flags },
            };

            copy.pixelFormat = pixelFormat;
            copy.encodedSource = encodedSource;
            copy.frameCount = frameCount;
            copy.FrameDurations = FrameDurations;
            copy.RepetitionCount = RepetitionCount;
            copy.propertyItems = propertyItems?.Select (p => new PropertyItem { Id = p.Id, Len = p.Len, Type = p.Type, Value = (byte[]?)p.Value?.Clone () }).ToList ();
            return copy;
        }

        /// <summary>Releases the resources used by this image.</summary>
        public virtual void Dispose ()
        {
            backing?.Dispose ();
            backing = null;
            GC.SuppressFinalize (this);
        }
    }

    /// <summary>
    /// Cross-platform, SkiaSharp-backed replacement for <c>System.Drawing.Bitmap</c>.
    /// </summary>
    public sealed partial class Bitmap : Image
    {
        /// <summary>Initializes a new bitmap from the specified file.</summary>
        public Bitmap (string filename)
        {
            var data = File.Exists (filename) ? File.ReadAllBytes (filename) : null;
            backing = DecodeOrPlaceholder (data);
            RetainSource (data);
        }

        /// <summary>Initializes a new bitmap from the specified file.</summary>
        public Bitmap (string filename, bool useIcm) : this (filename) { }

        /// <summary>Initializes a new bitmap from the specified stream.</summary>
        public Bitmap (Stream stream)
        {
            byte[]? data = null;
            if (stream is not null) {
                using var buffer = new MemoryStream ();
                stream.CopyTo (buffer);
                data = buffer.ToArray ();
            }
            backing = DecodeOrPlaceholder (data);
            RetainSource (data);
        }

        // SKBitmap.Decode throws (rather than returning null) when it cannot create a codec for the
        // data, so undecodable or truncated bytes must not be allowed to escape as an exception from a
        // constructor: System.Drawing.Bitmap surfaces that as an ArgumentException at most, and callers
        // here have always been able to rely on getting *an* image back.
        private static SKBitmap DecodeOrPlaceholder (byte[]? data)
        {
            if (data is null || data.Length == 0)
                return new SKBitmap (1, 1);
            try {
                return SKBitmap.Decode (data) ?? new SKBitmap (1, 1);
            } catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) {
                return new SKBitmap (1, 1);
            }
        }

        /// <summary>Initializes a new bitmap from the specified stream.</summary>
        public Bitmap (Stream stream, bool useIcm) : this (stream) { }

        /// <summary>Initializes a new blank bitmap with the specified dimensions.</summary>
        public Bitmap (int width, int height) : this (width, height, PixelFormat.Format32bppArgb) { }

        /// <summary>Initializes a new blank bitmap with the specified dimensions and pixel format.</summary>
        /// <remarks>
        /// GFX-31: the format used to be thrown away. It is recorded and reported by
        /// <see cref="Image.PixelFormat"/>, and the surface is allocated to match where Skia can draw to
        /// one: formats without alpha get an opaque surface, the rest a premultiplied one (a Skia canvas
        /// cannot target an unpremultiplied raster, and GDI+ composites premultiplied internally anyway).
        /// Indexed and 16-bit-per-channel formats are stored at 32bpp and still report the format asked
        /// for; as in GDI+, <c>Graphics.FromImage</c> refuses an indexed one.
        /// </remarks>
        /// <exception cref="ArgumentException"><paramref name="format"/> is not a pixel format (a flag such as <see cref="PixelFormat.Indexed"/>, or <see cref="PixelFormat.Undefined"/>).</exception>
        public Bitmap (int width, int height, PixelFormat format)
        {
            // GDI+'s GdipCreateBitmapFromScan0 rejects the non-format members with InvalidParameter.
            if (GetPixelFormatSize (format) == 0)
                throw new ArgumentException ($"{format} is not a pixel format.", nameof (format));

            var alpha = IsAlphaPixelFormat (format) || (format & PixelFormat.Indexed) != 0
                ? SKAlphaType.Premul
                : SKAlphaType.Opaque;

            backing = new SKBitmap (Math.Max (1, width), Math.Max (1, height), SKColorType.Bgra8888, alpha);
            pixelFormat = format;

            // A fresh Skia bitmap's pixels are uninitialised; GDI+'s are zero (transparent, or black for
            // an opaque format).
            backing.Erase (alpha == SKAlphaType.Opaque ? SKColors.Black : SKColors.Transparent);
        }

        /// <summary>
        /// Initializes a new bitmap from caller-owned, already-allocated pixel memory (typically pinned
        /// managed memory or a native buffer), as <c>System.Drawing.Bitmap</c>'s scan0 constructor does.
        /// </summary>
        /// <remarks>
        /// Wraps <paramref name="scan0"/> directly via <see cref="SKBitmap.InstallPixels(SKImageInfo, IntPtr, int)"/>
        /// -- a live view, not a copy, exactly matching GDI+ semantics: subsequent writes into the
        /// caller's buffer are visible the next time this bitmap is drawn, and the caller remains
        /// responsible for keeping the memory alive and freeing it (this type never frees it). Only the
        /// 32-bit formats are supported, since those are what a bitmap constructed this way is for --
        /// direct scan0 pixel manipulation, which only exists for 4-bytes-per-pixel formats in practice
        /// here; <see cref="PixelFormat.Format24bppRgb"/> would need Skia's odd-stride packed-888 path,
        /// unused by any ported code so far.
        /// </remarks>
        public Bitmap (int width, int height, int stride, PixelFormat format, IntPtr scan0)
        {
            var (colorType, alphaType) = format switch {
                PixelFormat.Format32bppArgb => (SKColorType.Bgra8888, SKAlphaType.Unpremul),
                PixelFormat.Format32bppPArgb => (SKColorType.Bgra8888, SKAlphaType.Premul),
                PixelFormat.Format32bppRgb => (SKColorType.Bgra8888, SKAlphaType.Opaque),
                _ => throw new NotSupportedException ($"Bitmap(int, int, int, PixelFormat, IntPtr) does not support {format}; only the 32bpp formats are backed by a scan0 view.")
            };

            var info = new SKImageInfo (width, height, colorType, alphaType);
            backing = new SKBitmap ();
            backing.InstallPixels (info, scan0, stride);
            pixelFormat = format;
        }

        /// <summary>
        /// Initializes a new blank bitmap with the specified dimensions, taking its resolution from the
        /// given device context.
        /// </summary>
        /// <remarks>
        /// WinForms declares this as <c>Bitmap(int, int, Graphics)</c>, and this is the same constructor
        /// reached through the interface <c>Graphics</c> implements -- a call written the WinForms way binds
        /// to it, which is what matters, and <c>Graphics</c> lives in the assembly above this one so it
        /// cannot be named here. The pattern it serves is the common one: measure a cell, make an
        /// off-screen bitmap matching the surface you will blit it onto, draw into that, blit once.
        ///
        /// The resolution is not read off the context, because every surface here is at 96 DPI and scaling
        /// is applied by the backend rather than baked into bitmaps. So the argument is accepted and the
        /// bitmap is the requested size in pixels -- which is the size the caller asked for.
        /// </remarks>
        public Bitmap (int width, int height, IDeviceContext deviceContext) : this (width, height) { }

        /// <summary>Initializes a new bitmap as a copy of an existing image.</summary>
        /// <remarks>
        /// Upstream draws the original into a new 32bpp ARGB bitmap, so the copy reports that format
        /// whatever the original's was; unlike <see cref="Image.Clone"/> it does not carry the resolution
        /// or metadata across either.
        /// </remarks>
        public Bitmap (Image original)
        {
            backing = BitmapCopy.Of (original?.GetSKBitmap ()) ?? new SKBitmap (1, 1);
            pixelFormat = PixelFormat.Format32bppArgb;
        }

        /// <summary>Initializes a new bitmap by resizing an existing image to the specified size.</summary>
        public Bitmap (Image original, System.Drawing.Size size) : this (original, size.Width, size.Height) { }

        /// <summary>Initializes a new bitmap by resizing an existing image to the specified dimensions.</summary>
        public Bitmap (Image original, int width, int height)
        {
            var source = original?.GetSKBitmap ();
            width = Math.Max (1, width);
            height = Math.Max (1, height);

            pixelFormat = PixelFormat.Format32bppArgb;

            if (source is null) {
                backing = new SKBitmap (width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
                return;
            }

            backing = source.Resize (new SKImageInfo (width, height), new SKSamplingOptions (SKCubicResampler.Mitchell)) ?? source.Copy ();
        }

        // Wraps an existing SKBitmap (takes ownership). Used by conversion helpers.
        internal Bitmap (SKBitmap? bitmap)
        {
            backing = bitmap ?? new SKBitmap (1, 1);
        }

        // Takes ownership of an engine bitmap the core made (a copy, a decode, a resize), keeping null as null where the
        // constructor above would make a 1x1 bitmap (#686 stage 4).
        [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull (nameof (bitmap))]
        internal static Bitmap? Own (SKBitmap? bitmap) => bitmap is null ? null : new Bitmap (bitmap);

        // A bitmap with no pixels (0x0), which the public constructors refuse.
        internal static Bitmap Empty () => new (new SKBitmap ());

        // The image file in data or stream, decoded as SKBitmap.Decode decodes it; null when it is not one it reads.
        internal static Bitmap? Decode (byte[] data) => Own (SKBitmap.Decode (data));

        internal static Bitmap? Decode (Stream stream) => Own (SKBitmap.Decode (stream));

        // Writes the pixels to stream as a PNG file at quality 100.
        internal void WritePng (Stream stream) => GetSKBitmap ()!.Encode (stream, SKEncodedImageFormat.Png, 100);

        // A copy of source in which every pixel of key's RGB (whatever its alpha) is transparent, unpremultiplied RGBA:
        // an image list's or a cursor's colour key. Read pixel by pixel through SkiaCalls, which keeps a 32-bit
        // process's stack flat.
        internal static Bitmap ColorKeyed (Image source, System.Drawing.Color key)
        {
            int width = source.Width, height = source.Height;
            var result = new SKBitmap (width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);

            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++) {
                    var pixel = SkiaCalls.GetPixel (source.GetSKBitmap ()!, x, y);
                    SkiaCalls.SetPixel (result, x, y, pixel.Red == key.R && pixel.Green == key.G && pixel.Blue == key.B ? SKColors.Transparent : pixel);
                }

            return new Bitmap (result);
        }

        // A copy of source at width x height in source's own pixel format, Mitchell-resampled; null when it has no
        // pixels or the resize fails (#686 stage 4: the core's resizes, moved here unchanged).
        internal static Bitmap? ResizedCopy (Image source, int width, int height)
            => Own (source.GetSKBitmap ()?.Resize (new SKSizeI (width, height), new SKSamplingOptions (SKCubicResampler.Mitchell)));

        // The section of source at (x, y) as a new width x height bitmap in the platform's format, drawn unscaled:
        // one frame of an image strip.
        internal static Bitmap FrameOf (Image source, int x, int y, int width, int height)
        {
            var frame = new SKBitmap (width, height);

            if (source.GetSKBitmap () is { } pixels) {
                using var canvas = new SKCanvas (frame);
                canvas.DrawBitmap (pixels, new SKRect (x, y, x + width, y + height), new SKRect (0, 0, width, height));
            }

            return new Bitmap (frame);
        }

        /// <summary>Creates a copy of the section of this bitmap defined by the rectangle.</summary>
        /// <remarks>
        /// The pixels stay 32bpp; <paramref name="format"/> is what the copy reports as its
        /// <see cref="Image.PixelFormat"/> (see the <c>Bitmap (int, int, PixelFormat)</c> constructor).
        /// </remarks>
        public Bitmap Clone (System.Drawing.Rectangle rect, PixelFormat format)
        {
            var copy = CloneArea (rect);
            copy.pixelFormat = GetPixelFormatSize (format) == 0 ? PixelFormat : format;
            return copy;
        }

        private Bitmap CloneArea (System.Drawing.Rectangle rect)
        {
            if (backing is null || rect.Width <= 0 || rect.Height <= 0)
                return new Bitmap (Math.Max (1, rect.Width), Math.Max (1, rect.Height));

            var cropped = new SKBitmap (rect.Width, rect.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            // ExtractSubset writes into the destination without copying pixel storage, so take an
            // explicit copy: the caller owns a bitmap independent of this one.
            using var subset = new SKBitmap ();
            if (backing.ExtractSubset (subset, new SKRectI (rect.Left, rect.Top, rect.Right, rect.Bottom))) {
                using var canvas = new SKCanvas (cropped);
                canvas.DrawBitmap (subset, 0, 0);
            }
            return new Bitmap (cropped);
        }

        /// <inheritdoc cref="Clone(System.Drawing.Rectangle, PixelFormat)"/>
        public Bitmap Clone (System.Drawing.RectangleF rect, PixelFormat format)
            => Clone (System.Drawing.Rectangle.Round (rect), format);

        /// <summary>Gets the color of the specified pixel.</summary>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public System.Drawing.Color GetPixel (int x, int y)
        {
            if (backing is null)
                return System.Drawing.Color.Empty;

            var c = backing.GetPixel (x, y);
            return System.Drawing.Color.FromArgb (c.Alpha, c.Red, c.Green, c.Blue);
        }

        /// <summary>Sets the color of the specified pixel.</summary>
        /// <remarks>A format without alpha stores the colour opaque, as GDI+ does for 24bpp RGB.</remarks>
        [MethodImpl (MethodImplOptions.NoInlining)]
        public void SetPixel (int x, int y, System.Drawing.Color color)
            => backing?.SetPixel (x, y, SystemColorPalette.ToSKColor (color)
                .WithAlpha (backing.AlphaType == SKAlphaType.Opaque ? (byte)255 : color.A));

        /// <summary>
        /// Makes the default transparent color transparent for this image.
        /// </summary>
        /// <remarks>
        /// GDI+ takes the key from the bottom-left pixel, falling back to LightGray for an empty
        /// image, and does nothing unless that pixel is fully opaque.
        /// </remarks>
        public void MakeTransparent ()
        {
            var key = System.Drawing.Color.LightGray;

            if (Width > 0 && Height > 0)
                key = GetPixel (0, Height - 1);

            if (key.A < 255)
                return;

            MakeTransparent (key);
        }

        /// <summary>
        /// Makes every pixel matching <paramref name="transparentColor"/> fully transparent, the
        /// colour-key idiom used for sprite sheets that predate per-pixel alpha.
        /// </summary>
        public void MakeTransparent (System.Drawing.Color transparentColor)
        {
            if (backing is null || backing.Width == 0 || backing.Height == 0)
                return;

            // Matched against pixels, so a system colour is keyed by the value it was painted with.
            transparentColor = SystemColorPalette.Resolve (transparentColor);

            // GDI+ does this on a 32bpp ARGB copy, so a source decoded without an alpha channel still
            // ends up transparent instead of silently keeping its key colour.
            if (backing.ColorType != SKColorType.Bgra8888 || backing.AlphaType != SKAlphaType.Premul) {
                var converted = new SKBitmap (backing.Width, backing.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                using (var canvas = new SKCanvas (converted))
                    canvas.DrawBitmap (backing, 0, 0);

                backing.Dispose ();
                backing = converted;
            }

            // Whole-buffer get/set: a GetPixel/SetPixel pair per pixel re-validates the surface on
            // every call, which is measurable on the sprite-sheet-sized images this is used for.
            var pixels = backing.Pixels;

            for (var i = 0; i < pixels.Length; i++) {
                var p = pixels[i];

                // Match on the full ARGB, as GDI+ does -- not just RGB.
                if (p.Alpha == transparentColor.A && p.Red == transparentColor.R &&
                    p.Green == transparentColor.G && p.Blue == transparentColor.B)
                    pixels[i] = SKColors.Transparent;
            }

            backing.Pixels = pixels;
        }

        /// <summary>Sets the resolution for this bitmap.</summary>
        public void SetResolution (float xDpi, float yDpi)
        {
            HorizontalResolution = xDpi;
            VerticalResolution = yDpi;
        }

        /// <summary>Returns a GDI icon handle. Returns IntPtr.Zero in Majorsilence.Forms.Drawing.</summary>
        public IntPtr GetHicon () => IntPtr.Zero;

        // Outstanding LockBits buffer, if any. GDI+ allows only one lock at a time per bitmap.
        private BitmapData? locked;

        /// <summary>
        /// Locks a rectangular region of this bitmap into a contiguous pixel buffer for bulk access,
        /// the cross-platform equivalent of <c>System.Drawing.Bitmap.LockBits</c>. Read or write the
        /// buffer through <see cref="BitmapData.Scan0"/>/<see cref="BitmapData.Stride"/>, then call
        /// <see cref="UnlockBits"/> to release it (and, unless the lock was
        /// <see cref="ImageLockMode.ReadOnly"/>, write the pixels back into the bitmap).
        /// </summary>
        /// <param name="rect">The region of this bitmap to lock.</param>
        /// <param name="flags">Whether the buffer will be read, written, or both.</param>
        /// <param name="format">
        /// The layout to present the pixels in. <see cref="PixelFormat.Format32bppArgb"/>,
        /// <see cref="PixelFormat.Format32bppPArgb"/>, <see cref="PixelFormat.Format32bppRgb"/> and
        /// <see cref="PixelFormat.Format24bppRgb"/> are laid out directly; anything narrower widens
        /// to <see cref="PixelFormat.Format32bppArgb"/> (the backing store is always 32bpp), and the
        /// returned <see cref="BitmapData.PixelFormat"/> reports what was actually produced.
        /// </param>
        /// <inheritdoc cref="LockBits(System.Drawing.Rectangle, ImageLockMode)"/>
        public BitmapData LockBits (System.Drawing.Rectangle rect, ImageLockMode flags, PixelFormat format)
        {
            Guard.ThrowIfDisposed (backing is null, this);
            if (locked is not null)
                throw new InvalidOperationException ("The bitmap region is already locked. Call UnlockBits first.");

            var region = System.Drawing.Rectangle.Intersect (rect, new System.Drawing.Rectangle (0, 0, Width, Height));
            if (region.Width <= 0 || region.Height <= 0)
                throw new ArgumentException ("The lock rectangle does not intersect the bitmap.", nameof (rect));

            var actual = BitmapDataMarshal.Normalize (format);
            var stride = BitmapDataMarshal.StrideFor (region.Width, actual);
            var scan0 = BitmapDataMarshal.CopyOut (backing!, region, actual, stride, out var byteCount);

            locked = new BitmapData {
                Scan0 = scan0,
                Stride = stride,
                Width = region.Width,
                Height = region.Height,
                PixelFormat = actual,
                LockedRegion = region,
                LockMode = flags,
                BufferLength = byteCount,
                Owner = this,
            };
            return locked;
        }

        /// <summary>Locks the whole bitmap. Convenience overload matching System.Drawing.</summary>
        public BitmapData LockBits (System.Drawing.Rectangle rect, ImageLockMode flags)
            => LockBits (rect, flags, PixelFormat.Format32bppArgb);

        /// <summary>
        /// Locks the bitmap into memory, writing the layout into the supplied <see cref="BitmapData"/>
        /// rather than allocating a new one. GDI+ uses this shape to let the caller own the instance.
        /// </summary>
        /// <param name="rect">The portion of the bitmap to lock.</param>
        /// <param name="flags">Whether the locked pixels are read, written, or both.</param>
        /// <param name="format">The pixel layout to present the locked data in.</param>
        /// <param name="bitmapData">The instance to populate; returned as-is when non-null.</param>
        public BitmapData LockBits (System.Drawing.Rectangle rect, ImageLockMode flags, PixelFormat format, BitmapData bitmapData)
        {
            var locked = LockBits (rect, flags, format);
            if (bitmapData is null)
                return locked;

            bitmapData.Width = locked.Width;
            bitmapData.Height = locked.Height;
            bitmapData.Stride = locked.Stride;
            bitmapData.PixelFormat = locked.PixelFormat;
            bitmapData.Scan0 = locked.Scan0;
            bitmapData.Reserved = locked.Reserved;
            return bitmapData;
        }
        /// <summary>
        /// Releases a buffer previously returned by <see cref="LockBits(System.Drawing.Rectangle, ImageLockMode, PixelFormat)"/>,
        /// copying it back into the bitmap unless the lock was <see cref="ImageLockMode.ReadOnly"/>.
        /// </summary>
        public void UnlockBits (BitmapData bitmapData)
        {
            Guard.ThrowIfNull (bitmapData);
            if (!ReferenceEquals (bitmapData, locked))
                throw new ArgumentException ("The BitmapData was not produced by a LockBits call on this bitmap.", nameof (bitmapData));

            try {
                if (backing is not null && bitmapData.LockMode != ImageLockMode.ReadOnly && bitmapData.Scan0 != IntPtr.Zero) {
                    BitmapDataMarshal.CopyIn (backing, bitmapData.Scan0, bitmapData.BufferLength,
                        bitmapData.LockedRegion, bitmapData.PixelFormat, bitmapData.Stride);
                }
            } finally {
                ReleaseLock ();
            }
        }

        private void ReleaseLock ()
        {
            if (locked is null)
                return;
            if (locked.Scan0 != IntPtr.Zero)
                System.Runtime.InteropServices.Marshal.FreeHGlobal (locked.Scan0);
            locked.Scan0 = IntPtr.Zero;
            locked.Owner = null;
            locked = null;
        }

        /// <summary>
        /// Releases the resources used by this bitmap, including any pixel buffer still held by an
        /// unbalanced <see cref="LockBits(System.Drawing.Rectangle, ImageLockMode, PixelFormat)"/>
        /// (those pixels are discarded, not written back).
        /// </summary>
        public override void Dispose ()
        {
            ReleaseLock ();
            base.Dispose ();
        }
    }

    // Skia helpers for image operations that need a fresh bitmap.
    internal static class SkiaImageOps
    {
        public static SKBitmap RotateFlip (SKBitmap source, RotateFlipType type)
        {
            var rotate90 = type is RotateFlipType.Rotate90FlipNone or RotateFlipType.Rotate270FlipNone
                or RotateFlipType.Rotate90FlipX or RotateFlipType.Rotate270FlipX;

            var dest = rotate90
                ? new SKBitmap (source.Height, source.Width, source.ColorType, source.AlphaType)
                : new SKBitmap (source.Width, source.Height, source.ColorType, source.AlphaType);

            using var surface = new SKCanvas (dest);
            var degrees = type switch {
                RotateFlipType.Rotate90FlipNone or RotateFlipType.Rotate90FlipX => 90,
                RotateFlipType.Rotate180FlipNone or RotateFlipType.Rotate180FlipX => 180,
                RotateFlipType.Rotate270FlipNone or RotateFlipType.Rotate270FlipX => 270,
                _ => 0
            };

            surface.Translate (dest.Width / 2f, dest.Height / 2f);
            surface.RotateDegrees (degrees);
            surface.Translate (-source.Width / 2f, -source.Height / 2f);
            surface.DrawBitmap (source, 0, 0);

            return dest;
        }
    }
}
