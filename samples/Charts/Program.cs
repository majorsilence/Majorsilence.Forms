using System;
using System.Globalization;
using System.IO;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;

namespace ChartsSample
{
    // Twenty-six charts on seven pages, and a row of tiles. On the first, clicking a season shows its months.
    //
    //   dotnet run --project samples/Charts
    //   dotnet run --project samples/Charts -- --dark
    //   dotnet run --project samples/Charts -- --render-headless out.png [--page 2]
    internal static class Program
    {
        [STAThread]
        private static int Main (string[] args)
        {
            string? output = null;
            var page = 0;

            for (var i = 0; i < args.Length; i++) {
                if (args[i] == "--dark")
                    Theme.SetBuiltInTheme (BuiltInTheme.Dark);
                else if (args[i] == "--render-headless" && i + 1 < args.Length)
                    output = args[++i];
                else if (args[i] == "--page" && i + 1 < args.Length)
                    page = int.Parse (args[++i], CultureInfo.InvariantCulture) - 1;
            }

            if (output is null) {
                Application.Run (new MainForm ());
                return 0;
            }

            HeadlessRenderer.Use ();
            HeadlessRenderer.PrefersReducedMotion = true;   // or the picture would be of the first moment of an animation
            using var form = new MainForm ();
            form.Show ();
            form.ShowPage (page);
            File.WriteAllBytes (output, HeadlessRenderer.CapturePng (form, 960, 680));
            return 0;
        }
    }
}
