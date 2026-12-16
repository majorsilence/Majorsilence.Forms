using System.Drawing;
using BenchmarkDotNet.Attributes;
using Majorsilence.Forms.Charting;

namespace Majorsilence.Forms.Benchmarks;

// Repainting a chart whose data has not changed must reuse its layout: moving the keyboard from point to point repaints each time.
[MemoryDiagnoser]
public class ChartPaintBenchmarks
{
    private Form form = null!;
    private Chart chart = null!;

    [GlobalSetup]
    public void Setup ()
    {
        chart = new Chart { Dock = DockStyle.Fill, Title = "Readings" };

        for (var s = 0; s < 4; s++) {
            var series = chart.Series.Add ("Series " + s, s % 2 == 0 ? ChartSeriesType.Column : ChartSeriesType.Line);

            for (var i = 0; i < 50; i++)
                series.Points.Add ("P" + i, (i * 7 + s * 13) % 40);
        }

        form = new Form { ClientSize = new Size (900, 700) };
        form.Controls.Add (chart);
        form.Show ();
        Frame.Render (form);
    }

    [GlobalCleanup]
    public void Cleanup () => form.Dispose ();

    [Benchmark]
    [BenchmarkCategory (AllocationGate.Category)]
    public void Repaint ()
    {
        chart.Invalidate ();
        Frame.Render (form);
    }

    [Benchmark]
    public void LayoutAndPaint ()
    {
        chart.Series[0].Points[0].Value = chart.Series[0].Points[0].Value == 1 ? 2 : 1;
        Frame.Render (form);
    }
}
