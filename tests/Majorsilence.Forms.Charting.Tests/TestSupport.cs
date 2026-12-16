using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Charting.Layout;
using Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

// The platform backend and Theme are process-wide.
[assembly: CollectionBehavior (DisableTestParallelization = true)]

namespace Majorsilence.Forms.Charting.Tests
{
    internal static class TestBackend
    {
        [ModuleInitializer]
        internal static void Initialize () => Platform.Backend = new HeadlessPlatformBackend ();
    }

    // A chart on a form, worked by the mouse, the keyboard and touch. The events with a modifier key held are raised on it directly.
    internal sealed class ChartOnForm : IDisposable
    {
        public sealed class Probe : Chart
        {
            public void PressWith (PointF at, Keys keys)
            {
                Capture = true;
                OnMouseDown (Args (at, keys));
            }

            public void MoveWith (PointF at, Keys keys) => OnMouseMove (Args (at, keys));

            public void ReleaseWith (PointF at, Keys keys)
            {
                Capture = false;
                OnMouseUp (Args (at, keys));
                OnMouseClick (Args (at, keys));
            }

            public void ClickWith (PointF at, Keys keys)
            {
                PressWith (at, keys);
                ReleaseWith (at, keys);
            }

            private static MouseEventArgs Args (PointF at, Keys keys) => new (MouseButtons.Left, 1, (int) at.X, (int) at.Y, Point.Empty, keyData: keys);
        }

        public Form Form { get; } = new () { ClientSize = new Size (640, 480) };

        public Probe Chart { get; } = new () { Location = new Point (20, 30), Size = new Size (500, 320), BackColor = Color.White };

        public Probe Show (Control? parent = null)
        {
            (parent?.Controls ?? Form.Controls).Add (Chart);
            Form.Show ();
            Paint ();
            Chart.Focus ();
            return Chart;
        }

        public ChartLayout Layout => Chart.CurrentLayout ();

        public Bitmap Paint ()
        {
            using var stream = new MemoryStream (HeadlessRenderer.CapturePng (Form));
            return new Bitmap (stream);
        }

        // The colour on screen at a place in the chart.
        public Color At (PointF location)
        {
            using var image = Paint ();
            var at = OnForm (location);
            var scale = image.Width / (float) Form.Size.Width;
            return image.GetPixel ((int) ((at.X + 0.5f) * scale) + frame.Value.Width, (int) ((at.Y + 0.5f) * scale) + frame.Value.Height);
        }

        // A window that draws its own frame paints its content that much further in than its coordinates say, so it is measured:
        // where the first pixel of a control is, less where it should be.
        private static readonly Lazy<Size> frame = new (() => {
            using var form = new Form { ClientSize = new Size (200, 100) };
            var panel = new Panel { Location = new Point (20, 30), Size = new Size (50, 50), BackColor = Color.FromArgb (1, 2, 3) };
            form.Controls.Add (panel);
            form.Show ();
            using var stream = new MemoryStream (HeadlessRenderer.CapturePng (form));
            using var image = new Bitmap (stream);
            var at = form.PointToClient (panel.PointToScreen (Point.Empty));
            var scale = image.Width / (float) form.Size.Width;

            for (var y = 0; y < image.Height; y++) {
                for (var x = 0; x < image.Width; x++) {
                    if (image.GetPixel (x, y) is { R: 1, G: 2, B: 3 })
                        return new Size (x - (int) (at.X * scale), y - (int) (at.Y * scale));
                }
            }

            throw new InvalidOperationException ("The panel was not painted.");
        });

        public Point OnForm (PointF location) => Form.PointToClient (Chart.PointToScreen (new Point ((int) location.X, (int) location.Y)));

        public void MoveTo (PointF at) => HeadlessRenderer.MouseMove (Form, OnForm (at).X, OnForm (at).Y);

        public void Click (PointF at) => HeadlessRenderer.Click (Form, OnForm (at).X, OnForm (at).Y);

        public void Wheel (PointF at, int delta) => HeadlessRenderer.MouseWheel (Form, OnForm (at).X, OnForm (at).Y, delta);

        public void Press (PointF at) => HeadlessRenderer.MouseDown (Form, OnForm (at).X, OnForm (at).Y);

        public void DragTo (PointF at) => HeadlessRenderer.MouseMove (Form, OnForm (at).X, OnForm (at).Y, MouseButtons.Left);

        public void Release (PointF at) => HeadlessRenderer.MouseUp (Form, OnForm (at).X, OnForm (at).Y);

        public void Keys (params Keys[] keys)
        {
            foreach (var key in keys)
                HeadlessRenderer.KeyDown (Form, key);
        }

        public void Dispose () => Form.Dispose ();
    }

    internal static class Charts
    {
        // Every character is 7 wide and every line 14 high, so layout tests do not depend on the machine's fonts.
        public static ChartLayout Arrange (this Chart chart, int width = 400, int height = 300)
            => ChartLayout.Create (chart, new SizeF (width, height), chart.Font, chart.Font, (text, _) => new SizeF (text.Length * 7, 14));

        public static Chart With (ChartSeriesType type, params double?[] values)
        {
            var chart = new Chart ();
            chart.AddSeries ("First", type, values);
            return chart;
        }

        public static ChartSeries AddSeries (this Chart chart, string name, ChartSeriesType type, params double?[] values)
        {
            var series = chart.Series.Add (name, type);

            for (var i = 0; i < values.Length; i++)
                series.Points.Add (((char) ('A' + i)).ToString (), values[i]);

            return series;
        }

        public static ChartSeries AddPoints (this Chart chart, string name, ChartSeriesType type, params (double X, double? Value)[] points)
        {
            var series = chart.Series.Add (name, type);

            foreach (var (x, value) in points)
                series.Points.Add (x, value);

            return series;
        }

        public static BarMark[] Bars (this ChartLayout layout) => layout.Marks.OfType<BarMark> ().ToArray ();

        public static MarkerMark[] Markers (this ChartLayout layout) => layout.Marks.OfType<MarkerMark> ().ToArray ();

        public static SliceMark[] Slices (this ChartLayout layout) => layout.Marks.OfType<SliceMark> ().ToArray ();
    }
}
