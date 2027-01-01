using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Text
{
    /// <summary>
    /// Base class for the font-family collections. Cross-platform replacement for
    /// <c>System.Drawing.Text.FontCollection</c>.
    /// </summary>
    public abstract class FontCollection : IDisposable
    {
        /// <summary>Gets the font families in this collection.</summary>
        public abstract FontFamily[] Families { get; }

        /// <summary>Releases the resources used by this collection.</summary>
        public virtual void Dispose () => GC.SuppressFinalize (this);
    }

    /// <summary>
    /// Enumerates the fonts installed on the host system. Cross-platform replacement for
    /// <c>System.Drawing.Text.InstalledFontCollection</c>, backed by SkiaSharp's own
    /// <see cref="SKFontManager"/> font enumeration (which is fully cross-platform: it wraps
    /// DirectWrite on Windows, CoreText on macOS and fontconfig on Linux).
    /// </summary>
    public sealed class InstalledFontCollection : FontCollection
    {
        /// <summary>Initializes a new InstalledFontCollection.</summary>
        public InstalledFontCollection () { }

        /// <inheritdoc/>
        public override FontFamily[] Families => FontFamily.Families;
    }

    /// <summary>
    /// A collection of font families loaded from files or memory at runtime rather than installed on
    /// the system. Cross-platform replacement for <c>System.Drawing.Text.PrivateFontCollection</c>.
    /// </summary>
    /// <remarks>
    /// Families added here are registered process-wide, so a <see cref="Font"/> constructed with one
    /// of their names resolves to the loaded typeface even though the font is not installed --
    /// matching the GDI+ behaviour where a private font is usable via
    /// <c>new Font(collection.Families[0], size)</c>. Disposing the collection unregisters its
    /// families again.
    /// </remarks>
    public sealed class PrivateFontCollection : FontCollection
    {
        private readonly List<string> familyNames = new ();
        private readonly List<SKTypeface> typefaces = new ();
        private readonly List<SKData> retainedData = new ();
        private bool disposed;

        /// <summary>Initializes a new, empty PrivateFontCollection.</summary>
        public PrivateFontCollection () { }

        /// <inheritdoc/>
        public override FontFamily[] Families => familyNames.Select (n => new FontFamily (n)).ToArray ();

        /// <summary>
        /// Adds a font file (.ttf / .otf / .ttc) to this collection. Unreadable or malformed files
        /// are ignored, matching the compat layer's no-throw policy for unusable resources.
        /// </summary>
        public void AddFontFile (string filename)
        {
            Guard.ThrowIfDisposed (disposed, this);
            Guard.ThrowIfNull (filename);
            if (!File.Exists (filename))
                throw new FileNotFoundException ("Font file not found.", filename);

            SKTypeface? typeface = null;
            try {
                typeface = SKTypeface.FromFile (filename);
            } catch (Exception) {
                typeface = null;
            }

            Register (typeface, retainedData: null);
        }

        /// <summary>
        /// Adds a font held in unmanaged memory to this collection (as produced by, for example,
        /// <c>Marshal.AllocCoTaskMem</c> plus <c>Marshal.Copy</c> of an embedded resource). The
        /// bytes are copied, so the caller may free <paramref name="memory"/> immediately after.
        /// </summary>
        public void AddMemoryFont (IntPtr memory, int length)
        {
            Guard.ThrowIfDisposed (disposed, this);
            if (memory == IntPtr.Zero)
                throw new ArgumentNullException (nameof (memory));
            Guard.ThrowIfNegativeOrZero (length);

            var bytes = new byte[length];
            Marshal.Copy (memory, bytes, 0, length);
            AddMemoryFont (bytes);
        }

        /// <summary>
        /// Adds a font held in a managed byte array. Majorsilence.Forms.Drawing extension over the
        /// GDI+ surface -- the safe equivalent of <see cref="AddMemoryFont(IntPtr, int)"/> for the
        /// common "font is an embedded resource" case.
        /// </summary>
        public void AddMemoryFont (byte[] fontData)
        {
            Guard.ThrowIfDisposed (disposed, this);
            Guard.ThrowIfNull (fontData);

            // The SKData keeps the native buffer alive for the typeface's lifetime -- same pattern
            // FontSubstitution uses for the embedded fallback fonts.
            var data = SKData.CreateCopy (fontData);
            SKTypeface? typeface = null;
            try {
                typeface = SKTypeface.FromData (data);
            } catch (Exception) {
                typeface = null;
            }

            if (typeface is null) {
                data.Dispose ();
                return;
            }

            Register (typeface, data);
        }

        private void Register (SKTypeface? typeface, SKData? retainedData)
        {
            if (typeface is null) {
                retainedData?.Dispose ();
                return;
            }

            typefaces.Add (typeface);
            if (retainedData is not null)
                this.retainedData.Add (retainedData);

            if (!familyNames.Contains (typeface.FamilyName, StringComparer.OrdinalIgnoreCase))
                familyNames.Add (typeface.FamilyName);

            PrivateFontRegistry.Add (typeface);
        }

        /// <inheritdoc/>
        public override void Dispose ()
        {
            if (disposed)
                return;
            disposed = true;

            foreach (var typeface in typefaces) {
                PrivateFontRegistry.Remove (typeface);
                typeface.Dispose ();
            }
            typefaces.Clear ();

            foreach (var data in retainedData)
                data.Dispose ();
            retainedData.Clear ();

            familyNames.Clear ();
            base.Dispose ();
        }
    }

    /// <summary>
    /// Process-wide index of typefaces loaded through <see cref="PrivateFontCollection"/>, so that
    /// <see cref="Font"/> can resolve a family name that is not installed on the system.
    /// </summary>
    internal static class PrivateFontRegistry
    {
        private static readonly object gate = new ();

        // Family name -> the typefaces registered for it, in registration order.
        private static readonly Dictionary<string, List<SKTypeface>> byFamily =
            new (StringComparer.OrdinalIgnoreCase);

        // byFamily.Count, kept outside the lock. Every text layout asks IsEmpty (CachingFontMapper, once per run), and
        // taking the lock for it made report threads laying text out at once queue on this one object: 16 % of
        // the time of eight threads measuring new strings (ConcurrentMeasureBenchmarks). A reader that races an Add
        // sees the registry as it was a moment earlier, which is all the lock gave it too.
        private static volatile int familyCount;

        public static bool IsEmpty => familyCount == 0;

        // Changes with every font added or removed. What is remembered about a character no font had, or about one a
        // removed font had, is keyed by it.
        private static volatile int version;

        public static int Version => version;

        // The version before the layouts: one made in between is made again rather than kept.
        private static void Changed ()
        {
            System.Threading.Interlocked.Increment (ref version);
            Rendering.TextLayoutEngine.ClearTextBlockCache ();
        }

        /// <summary>A registered face with a glyph for <paramref name="codepoint"/>, the nearest to the style first, or null.</summary>
        public static SKTypeface? Covering (int codepoint, SKFontStyle style)
        {
            if (familyCount == 0)
                return null;

            lock (gate) {
                return byFamily.Values.SelectMany (faces => faces).Where (face => face.ContainsGlyph (codepoint))
                    .OrderBy (face => (face.FontSlant != style.Slant ? 1000 : 0) + Math.Abs (face.FontWeight - style.Weight)).FirstOrDefault ();
            }
        }

        /// <summary>Registers the face behind a typeface handle (#686 stage 4).</summary>
        public static void Add (Rendering.RenderTypeface typeface) => Add (typeface.SkiaTypeface);

        /// <summary>The registered face for a family at a weight and slant (normal width), as a typeface handle.</summary>
        public static Rendering.RenderTypeface? Resolve (string familyName, Rendering.RenderFontWeight weight, Rendering.RenderFontSlant slant)
            => Rendering.RenderTypeface.FromNullable (Resolve (familyName, new SKFontStyle (Rendering.RenderConvert.ToSkia (weight), SKFontStyleWidth.Normal, Rendering.RenderConvert.ToSkia (slant))));

        /// <summary>Unregisters the face behind a typeface handle.</summary>
        public static void Remove (Rendering.RenderTypeface typeface) => Remove (typeface.SkiaTypeface);

        public static void Add (SKTypeface typeface)
        {
            lock (gate) {
                if (!byFamily.TryGetValue (typeface.FamilyName, out var list))
                    byFamily[typeface.FamilyName] = list = new List<SKTypeface> ();
                list.Add (typeface);
                familyCount = byFamily.Count;
            }
            Changed ();
        }

        public static void Remove (SKTypeface typeface)
        {
            lock (gate) {
                if (!byFamily.TryGetValue (typeface.FamilyName, out var list))
                    return;
                list.Remove (typeface);
                if (list.Count == 0)
                    byFamily.Remove (typeface.FamilyName);
                familyCount = byFamily.Count;
            }
            Changed ();
        }

        /// <summary>
        /// Returns the best registered typeface for the family/style, or null when the family was
        /// never registered privately. Prefers an exact weight/slant match, then any entry for the
        /// family (SkiaSharp synthesizes bold/italic when the real face isn't present).
        /// </summary>
        public static SKTypeface? Resolve (string familyName, SKFontStyle style)
        {
            if (string.IsNullOrEmpty (familyName) || familyCount == 0)
                return null;

            lock (gate) {
                if (byFamily.Count == 0 || !byFamily.TryGetValue (familyName, out var list) || list.Count == 0)
                    return null;

                foreach (var typeface in list) {
                    if (typeface.FontWeight == style.Weight && typeface.FontSlant == style.Slant)
                        return typeface;
                }
                return list[0];
            }
        }
    }
}
