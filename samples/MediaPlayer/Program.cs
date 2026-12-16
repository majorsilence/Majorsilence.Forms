using System;
using System.IO;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Media;

namespace MediaPlayerSample
{
    // Media player: a MediaPlayerControl, playing through the operating system's own player (Majorsilence.Forms.Media.Native)
    // or through LibVLC.
    //
    //   dotnet run --project samples/MediaPlayer -- movie.mp4
    //   dotnet run --project samples/MediaPlayer -- movie.mp4 --libvlc
    //   dotnet run --project samples/MediaPlayer -- movie.mp4 --libvlc-dir "C:\Program Files\VideoLAN\VLC"
    //   dotnet run --project samples/MediaPlayer -- movie.mp4 --render-headless out.png
    //
    // An installed VLC has to match the process: for a 32-bit VLC add "--arch x86" to dotnet run.
    internal static class Program
    {
        [STAThread]
        private static int Main (string[] args)
        {
            string? file = null, directory = null, output = null;

            var use_libvlc = false;

            for (var i = 0; i < args.Length; i++) {
                if (args[i] == "--libvlc")
                    use_libvlc = true;
                else if (args[i] == "--libvlc-dir" && i + 1 < args.Length)
                    directory = args[++i];
                else if (args[i] == "--render-headless" && i + 1 < args.Length)
                    output = args[++i];
                else
                    file = args[i];
            }

            IMediaEngine engine = new NativeMediaEngine ();

            // Naming a LibVLC directory is asking for LibVLC; it is also what is left when the system has no player.
            if (use_libvlc || directory is not null || !engine.IsAvailable) {
                engine.Dispose ();
                engine = new LibVlcEngine (directory);
            }

            using var owned = engine;
            MediaEngines.Default = engine;

            if (output is not null)
                return RenderHeadless (file, output);

            Application.Run (new MainForm (file));
            return 0;
        }

        private static int RenderHeadless (string? file, string output)
        {
            HeadlessRenderer.Use ();

            using var form = new MainForm (file);
            form.Show ();

            var started = DateTime.UtcNow;

            // A second of playback, so a frame has been decoded.
            HeadlessRenderer.PumpUntil (
                () => form.Player.State == MediaState.Error || DateTime.UtcNow - started > TimeSpan.FromSeconds (1),
                TimeSpan.FromSeconds (20));

            File.WriteAllBytes (output, HeadlessRenderer.CapturePng (form, 640, 400));
            Console.WriteLine ($"{form.Player.State} {form.Player.ErrorMessage}");
            form.Close ();

            return form.Player.State == MediaState.Error ? 1 : 0;
        }
    }
}
