using System;
using System.Runtime.CompilerServices;
using System.Threading;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Drawing.Common.Tests
{
    // #813: a rare segmentation fault in libSkiaSharp while text was laid out. RichTextKit's
    // FontFallback.GetFontRuns asks an SKFont it holds nowhere else for glyphs. SkiaSharp 3.119.4 read the font's
    // handle and called native code with nothing keeping the managed font reachable, so a collection in between let
    // the finalizer free the native font before the native call read it. SkiaSharp 4 keeps the object alive across
    // the call (GC.KeepAlive in the bindings), and that is all this library's fix is: the version it references.
    // This pins the property, so a version without it cannot come back unnoticed.
    public class SkiaNativeCallLifetimeTests
    {
        private static volatile WeakReference? weak_font;
        private static volatile bool returned;
        private static volatile bool collected_during_call;
        private static volatile int collections_during_call;

        [Fact]
        public void A_font_nothing_else_holds_is_not_collected_while_its_own_native_call_runs ()
        {
            // Long enough that several full collections finish inside it.
            var codepoints = new int[4_000_000];
            for (var i = 0; i < codepoints.Length; i++)
                codepoints[i] = 'a' + (i % 26);
            var glyphs = new ushort[codepoints.Length];

            // Only optimized code lets go of the font early: unoptimized code keeps every local and argument
            // reachable to the end of its method. That goes for SkiaSharp's own GetGlyphs too, which the runtime
            // compiles unoptimized first and again, optimized, in the background once it has been called often
            // enough. So each attempt calls it often, gives the runtime time, and only then watches a long call.
            // A version that keeps the font alive passes whatever was compiled how.
            var few = new int[16];
            Array.Fill (few, 'a');
            var few_glyphs = new ushort[few.Length];

            // The test counts only if a collection ran while the native call was under way, which the glyphs show:
            // the first is written and the last is not. The collector thread can be scheduled too late for that.
            collections_during_call = 0;
            for (var attempt = 0; attempt < 20 && !collected_during_call && (attempt < 4 || collections_during_call == 0); attempt++) {
                for (var i = 0; i < 200; i++)
                    GetGlyphsAsRichTextKitDoes (SKTypeface.Default, few, few_glyphs);
                Thread.Sleep (300);

                weak_font = null;
                returned = false;
                glyphs[0] = 0;
                glyphs[^1] = 0;

                // Once the native call has returned the font is rightly collectable, and that can happen before
                // this thread gets to say so in `returned`. The last glyph is the last thing the native call
                // writes, so while it is still unset the call has not finished.
                using var started = new ManualResetEventSlim ();
                var collector = new Thread (() => {
                    started.Set ();
                    while (!returned) {
                        // Every generation: an earlier collection may have promoted the font out of the youngest.
                        var font_made = weak_font is not null;
                        GC.Collect (GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
                        GC.WaitForPendingFinalizers ();
                        if (font_made && Volatile.Read (ref glyphs[^1]) == 0) {
                            if (Volatile.Read (ref glyphs[0]) != 0)
                                collections_during_call++;
                            if (!weak_font!.IsAlive)
                                collected_during_call = true;
                        }
                    }
                });
                collector.Start ();
                try {
                    started.Wait (TestContext.Current.CancellationToken);
                    GetGlyphsAsRichTextKitDoes (SKTypeface.Default, codepoints, glyphs);
                } finally {
                    // Also when cancelled or thrown out of: the collector loops until told, and would outlive the test.
                    returned = true;
                    collector.Join ();
                }
            }

            Assert.True (collections_during_call > 0, "no collection ran during SKFont.GetGlyphs, so nothing was tested");
            Assert.False (collected_during_call, "the font was collected while SKFont.GetGlyphs was still in native code");
            Assert.NotEqual (0, glyphs[0]);
            Assert.NotEqual (0, glyphs[^1]);
        }

        // The shape of the call in Topten.RichTextKit.FontFallback.GetFontRuns: the font is a temporary.
        [MethodImpl (MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
        private static void GetGlyphsAsRichTextKitDoes (SKTypeface typeface, int[] codepoints, ushort[] glyphs)
        {
            var font = new SKFont (typeface, 12f, 1f, 0f);
            weak_font = new WeakReference (font);
            font.GetGlyphs (codepoints, glyphs);
        }
    }
}
