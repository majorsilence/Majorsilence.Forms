using System;
using System.IO;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Media;

namespace MediaPlayerSample
{
    // Media player: a VideoView with a few buttons, playing through LibVLC.
    //
    //   dotnet run --project samples/MediaPlayer -- movie.mp4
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

            for (var i = 0; i < args.Length; i++) {
                if (args[i] == "--libvlc-dir" && i + 1 < args.Length)
                    directory = args[++i];
                else if (args[i] == "--render-headless" && i + 1 < args.Length)
                    output = args[++i];
                else
                    file = args[i];
            }

            using var engine = new LibVlcEngine (directory);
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
                () => form.View.State == MediaState.Error || DateTime.UtcNow - started > TimeSpan.FromSeconds (1),
                TimeSpan.FromSeconds (20));

            File.WriteAllBytes (output, HeadlessRenderer.CapturePng (form, 640, 400));
            Console.WriteLine ($"{form.View.State} {form.View.ErrorMessage}");
            form.Close ();

            return form.View.State == MediaState.Error ? 1 : 0;
        }
    }
}
