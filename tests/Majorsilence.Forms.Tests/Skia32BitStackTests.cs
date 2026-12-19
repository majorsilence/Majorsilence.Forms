using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Drawing.Drawing2D;
using SkiaSharp;
using Xunit;
using Pen = Majorsilence.Forms.Drawing.Pen;

namespace Majorsilence.Forms.Tests
{
    // SkiaSharp 3.x on 32-bit Windows leaves a P/Invoke's arguments on the stack wherever the JIT inlines the
    // call into a caller, until that caller returns (mono/SkiaSharp#5168, fixed in 4.157), so a long loop
    // overflows. See SkiaCalls. x64 has one calling convention and cannot show it, hence the two layers here:
    // a scan that runs everywhere, and a measurement that needs a 32-bit Release run, which CI does as
    //     dotnet build/build.cs -- --target=Test32Bit
    public class Skia32BitStackTests
    {
        // The Skia members the framework calls once per point or per pixel.
        private static readonly string[] per_item = [
            "SKPath.MoveTo", "SKPath.LineTo", "SKPath.QuadTo", "SKPath.ConicTo", "SKPath.CubicTo", "SKPath.Close", "SKPath.AddRect",
            "SKBitmap.GetPixel", "SKBitmap.SetPixel", "SKMatrix.MapPoint", "SKMatrix.MapVector", "SKMatrix.MapRect",
            "RawIterator.Next", "RawIterator.ConicWeight", "RectIterator.Next",
        ];

        [Fact]
        public void No_loop_calls_a_per_item_Skia_member_directly ()
        {
            var offenders = new[] { typeof (Bitmap).Assembly, typeof (Control).Assembly }
                .SelectMany (assembly => assembly.GetTypes ())
                .SelectMany (type => type.GetMethods (BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                    .Cast<MethodBase> ()
                    .Concat (type.GetConstructors (BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)))
                // An 8x8 hatch tile: 64 pixels, whatever the caller draws.
                .Where (method => !(method.DeclaringType!.Name == "HatchBrush" && method.Name == "CreatePaint"))
                .SelectMany (method => CallsInsideLoops (method)
                    .Where (callee => per_item.Contains ($"{callee.DeclaringType!.Name}.{callee.Name}"))
                    .Select (callee => $"{method.DeclaringType!.FullName}.{method.Name} calls {callee.DeclaringType!.Name}.{callee.Name}"))
                .Distinct ()
                .ToList ();

            Assert.True (offenders.Count == 0,
                "Call these through SkiaCalls, which keeps the 32-bit calling-convention leak in a frame that returns at once:\n"
                + string.Join ('\n', offenders));
        }

        [Theory]
        [InlineData (typeof (Majorsilence.Forms.Drawing.Image), "get_Width")]
        [InlineData (typeof (Majorsilence.Forms.Drawing.Image), "get_Height")]
        [InlineData (typeof (Icon), "get_Width")]
        [InlineData (typeof (Icon), "get_Height")]
        [InlineData (typeof (Bitmap), "GetPixel")]
        [InlineData (typeof (Bitmap), "SetPixel")]
        public void A_member_an_image_loop_reads_is_never_inlined_into_it (Type type, string name)
        {
            var method = type.GetMethod (name)!;

            Assert.True (method.MethodImplementationFlags.HasFlag (MethodImplAttributes.NoInlining), $"{type.Name}.{name}");
        }

        private const int Calls = 2_000;
        private const MethodImplOptions Optimized = MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization;
        private static int sink;

        [Fact]
        public void A_32_bit_loop_over_the_drawing_api_does_not_grow_the_stack ()
        {
            Assert.SkipUnless (RuntimeInformation.ProcessArchitecture == Architecture.X86 && OperatingSystem.IsWindows (),
                "Only 32-bit Windows has a second calling convention; run with --arch x86.");
#if DEBUG
            Assert.Skip ("Unoptimized code inlines nothing, so there is nothing to measure; run with -c Release.");
#endif
            using var bitmap = new Bitmap (64, 64);
            using var graphics = Graphics.FromImage (bitmap);
            using var skia = new SKBitmap (64, 64);
            using var canvas = new SKCanvas (skia);
            var render = new Majorsilence.Forms.Drawing.Rendering.RenderCanvas (canvas);
            var path = new GraphicsPath ();
            var matrix = new Matrix ();

            var leaks = new List<string> ();
            void Check (string name, Func<nint> loop)
            {
                var bytes = loop ();
                if (bytes >= Calls)
                    leaks.Add ($"{name}: {(double)bytes / Calls:F0} bytes per call");
            }

            // Each lambda owns its loop: whatever the JIT inlines into it stays until the lambda returns.
            Check ("Image.Width", [MethodImpl (Optimized)] () => { byte at = 0; var before = Depth (ref at); for (var i = 0; i < Calls; i++) sink += bitmap.Width; return before - Depth (ref at); });
            Check ("Image.Size", [MethodImpl (Optimized)] () => { byte at = 0; var before = Depth (ref at); for (var i = 0; i < Calls; i++) sink += bitmap.Size.Height; return before - Depth (ref at); });
            Check ("Bitmap.GetPixel", [MethodImpl (Optimized)] () => { byte at = 0; var before = Depth (ref at); for (var i = 0; i < Calls; i++) sink += bitmap.GetPixel (1, 1).A; return before - Depth (ref at); });
            Check ("Bitmap.SetPixel", [MethodImpl (Optimized)] () => { byte at = 0; var before = Depth (ref at); for (var i = 0; i < Calls; i++) bitmap.SetPixel (1, 1, Color.Red); return before - Depth (ref at); });
            Check ("Graphics.DrawImage", [MethodImpl (Optimized)] () => { byte at = 0; var before = Depth (ref at); for (var i = 0; i < Calls; i++) graphics.DrawImage (bitmap, 1f, 1f); return before - Depth (ref at); });
            Check ("Graphics.Clear", [MethodImpl (Optimized)] () => { byte at = 0; var before = Depth (ref at); for (var i = 0; i < Calls; i++) graphics.Clear (Color.White); return before - Depth (ref at); });
            Check ("GraphicsPath.AddLine", [MethodImpl (Optimized)] () => { byte at = 0; var before = Depth (ref at); for (var i = 0; i < Calls; i++) path.AddLine (0f, 0f, 1f, 1f); return before - Depth (ref at); });
            Check ("GraphicsPath.AddBezier", [MethodImpl (Optimized)] () => { byte at = 0; var before = Depth (ref at); for (var i = 0; i < Calls; i++) path.AddBezier (0f, 0f, 1f, 1f, 2f, 2f, 3f, 3f); return before - Depth (ref at); });
            Check ("Matrix.Translate", [MethodImpl (Optimized)] () => { byte at = 0; var before = Depth (ref at); for (var i = 0; i < Calls; i++) matrix.Translate (0f, 0f); return before - Depth (ref at); });
            Check ("SkiaExtensions.DrawLine", [MethodImpl (Optimized)] () => { byte at = 0; var before = Depth (ref at); for (var i = 0; i < Calls; i++) render.DrawLine (1, 1, 9, 9, System.Drawing.Color.FromArgb (255, 0, 0)); return before - Depth (ref at); });

            Assert.True (leaks.Count == 0, "Stack left behind in the caller's frame:\n" + string.Join ('\n', leaks));
        }

        [Fact]
        public void A_32_bit_process_survives_a_large_point_array ()
        {
            Assert.SkipUnless (RuntimeInformation.ProcessArchitecture == Architecture.X86 && OperatingSystem.IsWindows (),
                "Only 32-bit Windows has a second calling convention; run with --arch x86.");

            // These loops are inside the framework, so a leak cannot be measured from outside: it overflows and
            // takes the test host with it. 200,000 points need several times the 1 MB given here when it leaks.
            var points = Enumerable.Range (0, 200_000).Select (i => new PointF (i % 50, i % 40)).ToArray ();
            using var bitmap = new Bitmap (64, 64);
            using var graphics = Graphics.FromImage (bitmap);
            using var pen = new Pen (Color.Red);
            var drawn = false;

            var thread = new Thread (() => {
                var path = new GraphicsPath ();
                path.AddLines (points);
                path.Flatten ();
                graphics.DrawLines (pen, points);
                new Matrix ().TransformPoints (points);
                drawn = true;
            }, 1024 * 1024);
            thread.Start ();
            thread.Join ();

            Assert.True (drawn);
        }

        // The distance from a local in the caller's frame to one in this frame. This frame sits under the
        // caller's stack pointer, so two readings from one frame differ by what the calls between them left.
        [MethodImpl (MethodImplOptions.NoInlining)]
        private static nint Depth (ref byte origin)
        {
            byte local = 0;
            return Unsafe.ByteOffset (ref origin, ref local);
        }

        // The methods called from inside a loop of this method: calls whose offset lies between a backward
        // branch's target and the branch.
        private static IEnumerable<MethodBase> CallsInsideLoops (MethodBase method)
        {
            var il = method.GetMethodBody ()?.GetILAsByteArray ();
            if (il is null)
                yield break;

            var loops = new List<(int From, int To)> ();
            var calls = new List<(int At, int Token)> ();
            for (var i = 0; i < il.Length;) {
                var at = i;
                int value = il[i++];
                if (value == 0xFE)
                    value = 0xFE00 | il[i++];
                var operand = opcodes[(short)value].OperandType;
                var size = operand switch {
                    OperandType.InlineNone => 0,
                    OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                    OperandType.InlineVar => 2,
                    OperandType.InlineI8 or OperandType.InlineR => 8,
                    OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32 (il, i),
                    _ => 4,
                };
                if (operand is OperandType.ShortInlineBrTarget or OperandType.InlineBrTarget) {
                    var offset = size == 1 ? (sbyte)il[i] : BitConverter.ToInt32 (il, i);
                    if (offset < 0)
                        loops.Add ((i + size + offset, at));
                } else if (operand == OperandType.InlineMethod) {
                    calls.Add ((at, BitConverter.ToInt32 (il, i)));
                }
                i += size;
            }

            var typeArguments = method.DeclaringType!.IsGenericType ? method.DeclaringType.GetGenericArguments () : null;
            var methodArguments = method.IsGenericMethod ? method.GetGenericArguments () : null;
            foreach (var (at, token) in calls) {
                if (loops.Any (loop => at >= loop.From && at <= loop.To))
                    yield return method.Module.ResolveMethod (token, typeArguments, methodArguments)!;
            }
        }

        private static readonly Dictionary<short, OpCode> opcodes = typeof (OpCodes)
            .GetFields (BindingFlags.Public | BindingFlags.Static)
            .Select (field => (OpCode)field.GetValue (null)!)
            .ToDictionary (code => code.Value);
    }
}
