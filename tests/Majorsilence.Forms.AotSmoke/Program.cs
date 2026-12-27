using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;

// See the .csproj header. Exits 0 on success, 1 on any failure -- the `aot-smoke` CI job publishes
// this with PublishAot=true and runs the native binary.

#if NATIVE_STATIC
// The statically linked build carries the Avalonia backend, so it can also be asked to open a real window.
if (args is ["--window"])
    return ShowWindow ();
#endif

try
{
    HeadlessRenderer.Use ();

    using var form = new Form { Text = "AOT smoke", Size = new Size (240, 260) };

    form.Controls.Add (new Label { Text = "Hello from NativeAOT", Left = 8, Top = 8, Width = 200, Height = 24 });
    form.Controls.Add (new Button { Text = "OK", Left = 8, Top = 40, Width = 80, Height = 28 });

    var tree = new TreeView { Left = 8, Top = 76, Width = 200, Height = 100 };
    for (var i = 0; i < 12; i++)
        tree.Nodes.Add ($"Node {i}");
    form.Controls.Add (tree);

    // Data binding finds members by name at run time, which is exactly what trimming and ILC remove, so it is checked here in both
    // directions rather than assumed.
    var model = new SmokeViewModel ("first");
    var titleLabel = new Label { Left = 8, Top = 180, Width = 200, Height = 24 };
    titleLabel.DataBindings.Add ("Text", model, nameof (SmokeViewModel.Title));
    var nameBox = new TextBox { Left = 8, Top = 210, Width = 200, Height = 24 };
    nameBox.DataBindings.Add ("Text", model, nameof (SmokeViewModel.Name), false, DataSourceUpdateMode.OnPropertyChanged);
    form.Controls.Add (titleLabel);
    form.Controls.Add (nameBox);

    form.Show ();

    // A grid builds its new-row placeholder by cloning its template, and Clone constructs GetType () by reflection.
    // Nothing here calls those constructors directly, so only the annotations on the cloneable types keep them.
    using var gridForm = new Form { Size = new Size (240, 160) };
    var grid = new DataGridView { Width = 220, Height = 120 };
    grid.Columns.Add ("name", "Name");
    grid.Rows.Add ("Ada");
    gridForm.Controls.Add (grid);
    gridForm.Show ();
    HeadlessRenderer.CapturePng (gridForm, 240, 160);
    _ = grid.Rows[0].Clone ();
    _ = grid.Columns[0].Clone ();
    _ = grid.Rows[0].Cells[0].Clone ();

    var problems = new List<string> ();
    if (titleLabel.Text != "first")
        problems.Add ($"the bound label did not read the view model: it shows '{titleLabel.Text}', expected 'first'");
    model.ChangeTitle ("second");
    if (titleLabel.Text != "second")
        problems.Add ($"a view-model change did not reach the bound label: it shows '{titleLabel.Text}', expected 'second'");
    nameBox.Text = "typed";
    if (model.CurrentName () != "typed")
        problems.Add ($"typing into the bound text box did not reach the view model: it holds '{model.CurrentName ()}', expected 'typed'");
    if (problems.Count > 0)
        return Fail ("Binding: " + string.Join ("; ", problems) + ".");

    if (RenderSeamProblem () is { } seamProblem)
        return Fail ("Render seam: " + seamProblem);

    var png = HeadlessRenderer.CapturePng (form, 240, 260);

    if (png.Length < 200)
        return Fail ($"PNG is implausibly small ({png.Length} bytes) -- the scene did not render.");

    // PNG signature.
    ReadOnlySpan<byte> sig = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
    if (!png.AsSpan (0, 8).SequenceEqual (sig))
        return Fail ("Output is not a PNG.");

    // A blank fill compresses to almost nothing; a real rendered form with text and a tree does not.
    if (png.Length < 1500)
        return Fail ($"PNG is only {png.Length} bytes -- looks blank, the controls probably did not paint.");

    Console.WriteLine ($"AOT smoke OK: rendered a {png.Length}-byte PNG with a Label, Button and TreeView, and a view model bound in both directions, and drew through the render seam.");
    return 0;
}
catch (Exception ex)
{
    return Fail (ex.ToString ());
}

// Skia-isolation spike (#686): the internal Skia-free render seam, drawn into host-owned memory as a backend would
// hand it a framebuffer, with a solid fill, a gradient (a shader built per call) and text. Null when all three drew.
static string? RenderSeamProblem ()
{
    const int Width = 64, Height = 32, RowBytes = Width * 4;
    var pixels = System.Runtime.InteropServices.Marshal.AllocHGlobal (RowBytes * Height);
    try {
        using (var surface = new Majorsilence.Forms.Drawing.Rendering.RenderSurface (pixels, Width, Height, RowBytes)) {
            surface.Canvas.Clear (Color.White);
            surface.Canvas.FillRectangle (Color.Red, 0, 0, 8, 8);
            surface.Canvas.FillLinearGradient (new RectangleF (8, 0, 56, 8), new PointF (8, 0), new PointF (64, 0), Color.Black, Color.Blue);
            using var font = new Majorsilence.Forms.Drawing.Font ("Arial", 12);
            surface.Canvas.DrawText ("Ag", font, Color.Black, 2, 28);
        }

        uint At (int x, int y) => (uint)System.Runtime.InteropServices.Marshal.ReadInt32 (pixels, y * RowBytes + x * 4);

        if (At (4, 4) != 0xFFFF0000u)
            return $"the solid fill drew 0x{At (4, 4):X8}, expected red";
        if ((At (10, 4) & 0xFF) >= (At (60, 4) & 0xFF))
            return "the gradient did not run from black to blue";
        var ink = 0;
        for (var y = 10; y < Height; y++)
            for (var x = 0; x < 30; x++)
                if (At (x, y) != 0xFFFFFFFFu)
                    ink++;
        return ink > 10 ? null : "the text drew no ink";
    } finally {
        System.Runtime.InteropServices.Marshal.FreeHGlobal (pixels);
    }
}

#if NATIVE_STATIC
// Opens a real window on the Avalonia backend and closes it once it has painted. This is what reaches the window system,
// the GPU libraries and, on macOS, libAvaloniaNative.
static int ShowWindow ()
{
    // A window system that never answers must fail the job, not hang it.
    new System.Threading.Thread (() => {
        System.Threading.Thread.Sleep (TimeSpan.FromSeconds (60));
        Environment.Exit (Fail ("the window did not paint within 60 seconds."));
    }) { IsBackground = true }.Start ();

    var painted = 0;
    var form = new Form { Text = "static window smoke", Size = new Size (320, 200) };
    form.Controls.Add (new Button { Text = "static", Left = 20, Top = 20, Width = 120, Height = 32 });
    form.Paint += (_, _) => painted++;
    var timer = new Majorsilence.Forms.Timer { Interval = 500 };
    timer.Tick += (_, _) => {
        if (painted == 0)
            return;
        timer.Stop ();
        form.Close ();
    };
    timer.Start ();
    Application.Run (form);

    if (painted == 0)
        return Fail ("the window closed without painting.");
    Console.WriteLine ($"AOT smoke OK: a window on the {Majorsilence.Forms.Backends.Platform.Backend.Name} backend painted.");
    return 0;
}
#endif

static int Fail (string message)
{
    Console.Error.WriteLine ($"AOT smoke FAILED: {message}");
    return 1;
}

// No bound property is called from this program: binding reaches them by name and nothing else does. That is the case trimming and
// ILC cannot see, and the usual one in a real view model (a read-only status text that only the UI ever reads).
sealed class SmokeViewModel : INotifyPropertyChanged
{
    private string title;
    private string name = "";

    public SmokeViewModel (string title) => this.title = title;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Title {
        get => title;
        set => title = value;
    }

    public string Name {
        get => name;
        set => name = value;
    }

    public void ChangeTitle (string value)
    {
        title = value;
        PropertyChanged?.Invoke (this, new PropertyChangedEventArgs (nameof (Title)));
    }

    public string CurrentName () => name;
}
