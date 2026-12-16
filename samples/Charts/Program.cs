using System;
using System.IO;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;

namespace ChartsSample
{
    // Four charts over one small data set; clicking a season shows its months.
    //
    //   dotnet run --project samples/Charts
    //   dotnet run --project samples/Charts -- --dark
    //   dotnet run --project samples/Charts -- --render-headless out.png
    internal static class Program
    {
        [STAThread]
        private static int Main (string[] args)
        {
            string? output = null;

            for (var i = 0; i < args.Length; i++) {
                if (args[i] == "--dark")
                    Theme.SetBuiltInTheme (BuiltInTheme.Dark);
                else if (args[i] == "--render-headless" && i + 1 < args.Length)
                    output = args[++i];
            }

            if (output is null) {
                Application.Run (new MainForm ());
                return 0;
            }

            HeadlessRenderer.Use ();
            using var form = new MainForm ();
            form.Show ();
            File.WriteAllBytes (output, HeadlessRenderer.CapturePng (form, 960, 680));
            return 0;
        }
    }
}
