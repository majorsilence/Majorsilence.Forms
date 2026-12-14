using System.Drawing;
using BenchmarkDotNet.Attributes;
using Majorsilence.Forms.Headless;
using Majorsilence.Forms.Media;

namespace Majorsilence.Forms.Benchmarks;

// A video hands a frame over thirty or sixty times a second for as long as it plays, so taking one must not allocate: the three
// bitmaps are reused until the size changes, and the repaint is posted through a delegate made once. One operation is what a decoder
// does with a 720p frame, then the UI thread's part of it; the paint itself is the ordinary paint path, which other benchmarks cover.
[MemoryDiagnoser]
public class VideoViewFrameBenchmarks
{
    private Form form = null!;
    private VideoView view = null!;
    private SinkEngine engine = null!;

    [GlobalSetup]
    public void Setup ()
    {
        engine = new SinkEngine ();
        view = new VideoView { Engine = engine, Dock = DockStyle.Fill };
        form = new Form { ClientSize = new Size (640, 360) };
        form.Controls.Add (view);
        form.Show ();
        view.Source = new Uri ("file:///frames");
        Frame.Render (form, 640, 360);

        // A gate that measures frames going nowhere would pass at 0 B for the wrong reason.
        var repaints = 0;
        InvalidateEventHandler count = (_, _) => repaints++;
        view.Invalidated += count;

        for (var i = 0; i < 4; i++)
            VideoFrame ();

        view.Invalidated -= count;

        if (engine.Sink is null || repaints != 4)
            throw new InvalidOperationException ("Frames are not reaching the view.");
    }

    [GlobalCleanup]
    public void Cleanup () => form.Dispose ();

    [Benchmark]
    [BenchmarkCategory (AllocationGate.Category)]
    public void VideoFrame ()
    {
        var sink = engine.Sink!;
        sink.Lock (1280, 720);
        sink.Publish ();
        Application.DoEvents ();
    }

    private sealed class SinkEngine : IMediaEngine
    {
        public IVideoSink? Sink { get; private set; }
        public bool IsAvailable => true;
        public string? UnavailableReason => null;
        public TimeSpan OpenTimeout { get; set; }
        public Size MaximumFrameSize { get; set; }

        public IMediaPlayback Open (Uri source) => new Playback (this);
        public IMediaPlayback Open (Stream source) => new Playback (this);
        public void Dispose () { }

        private sealed class Playback (SinkEngine engine) : IMediaPlayback
        {
            // Playing, so that the view would paint what it is given.
            public MediaState State => MediaState.Playing;
            public MediaError Error => MediaError.None;
            public string? ErrorMessage => null;
            public TimeSpan Position { get; set; }
            public TimeSpan? Duration => null;
            public Size? VideoSize => null;
            public float Volume { get; set; } = 1f;
            public bool Muted { get; set; }
            public float Rate { get; set; } = 1f;
            public IVideoSink? VideoSink { set => engine.Sink = value; }
            public event EventHandler? StateChanged { add { } remove { } }
            public void Play () { }
            public void Pause () { }
            public void Stop () { }
            public void Dispose () => engine.Sink = null;
        }
    }
}
