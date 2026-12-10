# Majorsilence.Forms.Media

Video for [Majorsilence.Forms](https://github.com/majorsilence/Majorsilence.Forms): a `VideoView` control
that paints decoded frames into the Skia scene, so it overlaps, clips and scrolls like any other control.

No decoder is included. Add an engine, for example `Majorsilence.Forms.Media.LibVlc`, and set it once:

```csharp
using Majorsilence.Forms.Media;

MediaEngines.Default = new LibVlcEngine ();

var view = new VideoView { Dock = DockStyle.Fill, AutoPlay = true };
view.Load ("movie.mp4");
```

`VideoView` has no transport buttons yet; call `Play`, `Pause` and `Stop`, and use `Playback` for position,
duration and volume. With no engine, or one whose libraries are missing, `State` is `Error` and
`ErrorMessage` says why. Nothing throws.

To write an engine, implement `IMediaEngine` and `IMediaPlayback`, and write frames into the `IVideoSink`.
