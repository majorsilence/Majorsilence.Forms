using System.Diagnostics;
using Android.App;
using Android.Graphics;
using Android.Hardware;
using Android.Media;
using Android.OS;
using Android.Util;

namespace AndroidMediaSpike;

// Question: can MediaPlayer's decoded frames reach CPU memory, to be painted by Skia (Route B)? Each route points
// the player at a different ImageReader and reads pixels back. Output goes to logcat under the tag SPIKE.
[Activity (Name = "com.majorsilence.mediaspike.MainActivity", Label = "MediaSpike", MainLauncher = true)]
public class MainActivity : Android.App.Activity
{
    private const string Tag = "SPIKE";

    protected override void OnCreate (Bundle? savedInstanceState)
    {
        base.OnCreate (savedInstanceState);
        new System.Threading.Thread (Run) { IsBackground = true }.Start ();
    }

    private enum Route { Rgba, Yuv, YuvToBgra, HardwareBuffer }

    private void Run ()
    {
        Say ($"device {Build.Manufacturer} {Build.Model}, API {(int) Build.VERSION.SdkInt}");

        foreach (var (clip, width, height) in new[] { ("quad.mp4", 640, 360), ("big1080p60.mp4", 1920, 1080) }) {
            foreach (var route in new[] { Route.Rgba, Route.Yuv, Route.YuvToBgra, Route.HardwareBuffer }) {
                try {
                    Frames (clip, width, height, route);
                } catch (Exception ex) {
                    Say ($"{clip} {route}: {ex.GetType ().Name}: {ex.Message.Split ('\n')[0]}");
                }
            }
        }

        try {
            Seek ();
        } catch (Exception ex) {
            Say ($"seek: {ex.Message}");
        }

        Say ("done");
    }

    private static void Say (string text) => Log.Info (Tag, text);

    private MediaPlayer Open (string clip)
    {
        var player = new MediaPlayer ();

        using (var asset = Assets!.OpenFd (clip))
            player.SetDataSource (asset.FileDescriptor, asset.StartOffset, asset.Length);

        player.SetVolume (0, 0);
        return player;
    }

    private static ImageReader Reader (int width, int height, Route route) => route switch {
        Route.Rgba => ImageReader.NewInstance (width, height, (ImageFormatType) (int) Format.Rgba8888, 3),
        Route.Yuv or Route.YuvToBgra => ImageReader.NewInstance (width, height, ImageFormatType.Yuv420888, 3),
        _ => ImageReader.NewInstance (width, height, ImageFormatType.Private, 3, 0x100 /* HardwareBuffer.UsageGpuSampledImage */),
    };

    private sealed class Listener (Action<ImageReader> handler) : Java.Lang.Object, ImageReader.IOnImageAvailableListener
    {
        public void OnImageAvailable (ImageReader? reader) => handler (reader!);
    }

    private void Frames (string clip, int width, int height, Route route)
    {
        using var thread = new HandlerThread ("frames");
        thread.Start ();
        using var handler = new Handler (thread.Looper!);
        using var reader = Reader (width, height, route);
        var count = 0;
        var copy_ticks = 0L;
        var sample = "";
        string? failure = null;

        using var listener = new Listener (source => {
            try {
                using var image = source.AcquireLatestImage ();

                if (image is null)
                    return;

                var started = Stopwatch.GetTimestamp ();
                var pixels = Read (image, route, width, height);
                copy_ticks += Stopwatch.GetTimestamp () - started;

                if (count++ == 5)
                    sample = pixels;

                image.Close ();
            } catch (Exception ex) {
                failure ??= $"{ex.GetType ().Name}: {ex.Message.Split ('\n')[0]}";
            }
        });

        reader.SetOnImageAvailableListener (listener, handler);

        using var player = Open (clip);
        var errors = "";
        player.Error += (_, e) => { errors += $" error {e.What}/{e.Extra}"; e.Handled = true; };
        player.SetSurface (reader.Surface);
        player.Prepare ();
        player.Start ();
        System.Threading.Thread.Sleep (3000);
        var position = player.CurrentPosition;
        player.Release ();
        thread.QuitSafely ();
        thread.Join ();

        var ms = count == 0 ? 0 : copy_ticks * 1000.0 / Stopwatch.Frequency / count;
        Say ($"{clip} {route}: {count} frames in 3 s, position {position} ms, read+copy {ms:0.0} ms/frame, sample [{sample}]{errors}{(failure is null ? "" : " FAILED " + failure)}");
    }

    // Pulls the frame into managed memory (what a sink would be given) and returns two pixels from it.
    private string Read (Image image, Route route, int width, int height)
    {
        if (route == Route.HardwareBuffer) {
            using var buffer = image.HardwareBuffer!;
            using var space = ColorSpace.Get (ColorSpace.Named.Srgb!)!;
            using var wrapped = Bitmap.WrapHardwareBuffer (buffer, space)!;   // GPU does YUV to RGB
            using var copy = wrapped.Copy (Bitmap.Config.Argb8888!, false)!;
            var destination = Java.Nio.ByteBuffer.AllocateDirect (copy.ByteCount);
            copy.CopyPixelsToBuffer (destination);
            return $"{copy.Width}x{copy.Height} tl={copy.GetPixel (copy.Width / 4, copy.Height / 4):X8} bl={copy.GetPixel (copy.Width / 4, copy.Height * 3 / 4):X8}";
        }

        var planes = image.GetPlanes ()!;

        if (route == Route.YuvToBgra)
            return Convert (image, planes);

        if (route == Route.Rgba) {
            var plane = planes[0];
            var data = plane.Buffer!;
            var managed = new byte[data.Remaining ()];
            data.Get (managed);
            var tl = (height / 4) * plane.RowStride + (width / 4) * 4;
            var bl = (height * 3 / 4) * plane.RowStride + (width / 4) * 4;
            return $"{image.Width}x{image.Height} stride {plane.RowStride} tl={managed[tl]:X2}{managed[tl + 1]:X2}{managed[tl + 2]:X2} bl={managed[bl]:X2}{managed[bl + 1]:X2}{managed[bl + 2]:X2}";
        }

        var text = $"{image.Width}x{image.Height}";

        foreach (var plane in planes) {
            var data = plane.Buffer!;
            var managed = new byte[data.Remaining ()];
            data.Get (managed);
            text += $" [stride {plane.RowStride}/{plane.PixelStride} first {managed[0]}]";
        }

        return text;
    }

    private byte[] bgra = [];

    // What an engine would really do: read the planes where they are (no Java or managed copy) and convert
    // straight into the sink's buffer. BT.601 limited range, integer arithmetic, one thread, no SIMD.
    private unsafe string Convert (Image image, Image.Plane[] planes)
    {
        var width = image.Width;
        var height = image.Height;

        if (bgra.Length < width * height * 4)
            bgra = new byte[width * height * 4];

        var y_plane = (byte*) Android.Runtime.JNIEnv.GetDirectBufferAddress (planes[0].Buffer!.Handle);
        var u_plane = (byte*) Android.Runtime.JNIEnv.GetDirectBufferAddress (planes[1].Buffer!.Handle);
        var v_plane = (byte*) Android.Runtime.JNIEnv.GetDirectBufferAddress (planes[2].Buffer!.Handle);
        int y_stride = planes[0].RowStride, uv_stride = planes[1].RowStride, uv_step = planes[1].PixelStride;

        fixed (byte* output = bgra) {
            for (var row = 0; row < height; row++) {
                var y = y_plane + row * y_stride;
                var u = u_plane + (row >> 1) * uv_stride;
                var v = v_plane + (row >> 1) * uv_stride;
                var pixel = output + row * width * 4;

                for (var column = 0; column < width; column++, pixel += 4) {
                    var c = 298 * (y[column] - 16);
                    var d = u[(column >> 1) * uv_step] - 128;
                    var e = v[(column >> 1) * uv_step] - 128;
                    pixel[0] = Clamp ((c + 516 * d + 128) >> 8);
                    pixel[1] = Clamp ((c - 100 * d - 208 * e + 128) >> 8);
                    pixel[2] = Clamp ((c + 409 * e + 128) >> 8);
                    pixel[3] = 255;
                }
            }
        }

        var tl = (height / 4 * width + width / 4) * 4;
        var bl = (height * 3 / 4 * width + width / 4) * 4;
        return $"{width}x{height} BGRA tl={bgra[tl]:X2}{bgra[tl + 1]:X2}{bgra[tl + 2]:X2} bl={bgra[bl]:X2}{bgra[bl + 1]:X2}{bgra[bl + 2]:X2}";
    }

    private static byte Clamp (int value) => (byte) (value < 0 ? 0 : value > 255 ? 255 : value);

    private void Seek ()
    {
        using var player = Open ("seek.mp4");
        player.Prepare ();
        Say ($"seek.mp4 duration {player.Duration} ms");
        using var done = new ManualResetEventSlim ();
        player.SeekComplete += (_, _) => done.Set ();

        foreach (var target in new[] { 2500, 1500, 3500, 500 }) {
            done.Reset ();
            player.SeekTo (target, MediaPlayerSeekMode.Closest);
            done.Wait (3000);
            Say ($"seek to {target}: position {player.CurrentPosition}");
        }

        player.Release ();
    }
}
