# Majorsilence.Forms.Media

Video and sound for [Majorsilence.Forms](https://github.com/majorsilence/Majorsilence.Forms). Decoded frames are
painted into the Skia scene, so video overlaps, clips and scrolls like any other control.

No decoder is included. Add an engine and set it once:

| Package | Plays through |
|---|---|
| `Majorsilence.Forms.Media.LibVlc` | LibVLC, which your application supplies. Recommended: the most formats |
| `Majorsilence.Forms.Media.Native` | The operating system's own player. Nothing to ship |

```csharp
using Majorsilence.Forms.Media;

MediaEngines.Default = new LibVlcEngine ();      // or: new NativeMediaEngine ()

var player = new MediaPlayerControl { Dock = DockStyle.Fill, AutoPlay = true };
player.Load ("movie.mp4");
```

With no engine, or one whose libraries are missing, `State` is `Error` and `ErrorMessage` says why. Nothing
throws.

## Controls

- **`MediaPlayerControl`:** the picture with play/pause, stop, seek, time, mute and volume. `ShowTransport = false`
  leaves the picture alone.
- **`VideoView`:** the picture only. `Source`, `Load`, `Play`, `Pause`, `Stop`, `Loop`, `Volume`, `Muted`, `Rate`,
  `VideoSize`, `State` and `Error`. `Playback` has the position and duration.
- **`AxWMPLib.AxWindowsMediaPlayer`:** for code moved from the Windows Media Player ActiveX control. `URL`,
  `Ctlcontrols`, `settings`, `currentMedia`, `playState`, `uiMode`, `stretchToFit` and `PlayStateChange`. It is a
  subset: a member it does not have is a compile error, not a call that does nothing.

## Large video in a browser

`VideoView.Presentation = VideoPresentation.Hosted` (on a `MediaPlayerControl`, `player.View.Presentation`) places
the browser's own `<video>` over the view in place of painting frames, so size costs nothing. It works with
`Majorsilence.Forms.Media.Native` on the Avalonia browser backend; elsewhere frames are painted as usual, and
`IsHosted` says which happened. Clicks still reach the view, and scrolling containers clip it.

The element is drawn **above everything**: a menu, drop-down, tooltip or dialog that overlaps it is hidden behind
it. Use `Frames`, the default, where something has to appear over the picture.

`Volume` is 0 to 1 on a loudness scale: the signal is multiplied by its cube, so 0.5 sounds about half as loud.

## Sound without a control

Setting `MediaEngines.Default` also makes `Majorsilence.Forms.Media.AudioPlayer` work on desktop, where it
otherwise reports `IsSupported == false`. The `AudioUsage` you ask for has no effect there.

## Writing an engine

Derive from `MediaEngine` and `MediaPlayback`, which handle the state, the UI thread, the open timeout and
disposal, and write frames into the `IVideoSink`. `IMediaEngine` and `IMediaPlayback` can also be implemented
directly.
