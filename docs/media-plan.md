# Media package plan (video and richer audio)

**Sketched 2026-12-09**, and since built, with the differences listed in
[the last section](#as-built-2026-12-13). The text above that section is the design as it was sketched. Platform API
statements marked **(verify)** are from memory or indirect sources; prove each with a spike before
depending on it.

**Native engines were investigated on 2026-12-10:** [media-native-engines.md](media-native-engines.md) has the
per-platform findings, what the seam still lacks, the test bar for replacing LibVLC and the recommended order.
Where it disagrees with the engine table below, it is the newer of the two.

## Why

Today the framework has desktop WAV cues (`SoundPlayer`, `Media/NativeAudio.cs`), mobile tracks with
volume and usage (`AudioPlayer`), text to speech (`Essentials.Speech`) and a native webview. It has no
video, no seekable or volume-controlled desktop playback, and no replacement for
`AxWindowsMediaPlayer`, which a migrating WinForms app commonly has on a form. `AxHost` is deliberately
excluded (`docs/winforms-gap-plan.md`), so the migrator can only say "replace the control".
`docs/native-interop.md` already names the right technique (Route B, decoded frames drawn into Skia) and
lists "no media/video control ships" under Known gaps.

## Decisions already made by the repo (do not re-litigate)

- Core stays dependency-free. Media lives in an opt-in package, the same split as
  `Majorsilence.Forms.Essentials`.
- Video is Route B: frames copied into an `SKBitmap` and painted in `OnPaint`. It composites with
  every other control, works on every backend including Headless, and is testable by pixels.
- Never throw from a playback call because the platform cannot help: degrade, and expose an
  `IsSupported`-style check (the `AudioPlayer.IsSupported` contract).

## Engines: use what each platform already has

| Platform | Engine | .NET access | Frames for Route B | Ships with the app |
|---|---|---|---|---|
| Windows | Media Foundation, `IMFMediaEngine` in frame-server mode | COM interop (`ComWrappers`) from the plain `net*` row, no `windows10` TFM | `OnVideoStreamTick`, then `TransferVideoFrame` into a WIC bitmap (CPU copy); proven in software decode | nothing |
| macOS | AVFoundation, `AVPlayer` | Objective-C runtime P/Invoke from the plain `net*` row (`Backends/DesktopReducedMotion.cs` already calls `objc_msgSend` directly) | `AVPlayerItemVideoOutput`, BGRA pixel buffers; proven, given a main thread that turns its run loop | nothing |
| iOS | AVFoundation, `AVPlayer` | `net10.0-ios` bindings | same as macOS | nothing |
| Linux | GStreamer, `playbin` + `appsink` | `GirCore.Gst-1.0`, `GirCore.GstApp-1.0` 0.8.1, the version the GTK 4 backend already uses | `appsink` with BGRA caps | nothing; the distro's GStreamer and plugins |
| Android | `MediaPlayer` (built in), or AndroidX Media3 ExoPlayer for streaming | `net10.0-android` bindings | `ImageReader` (YUV only, converted to BGRA by us); works on an emulator, too slow there at 1080p | nothing (`MediaPlayer`) |
| Headless | `FakeMediaEngine` | managed | generated frames | n/a |
| Browser | HTML `<video>` | `[JSImport]` | readback for small video, a hosted element (Route A) for large; see the findings | nothing |

Why this over one bundled engine: no native binaries to redistribute, no GPL plugin audit, codec patent
licensing is the OS vendor's, and the package stays small. It also closes the `AudioPlayer` desktop gap
without a new dependency (see below).

What it costs:

- Four engines to write and keep in step, against one. Behaviour differs (event order, seek accuracy,
  when `Duration` becomes known); the shared engine contract tests exist to pin the common behaviour.
- **Format support differs by machine.** H.264/AAC in MP4 and MP3 are the safe set. Do not promise MKV,
  WebM or Ogg across platforms. Windows N editions lack Media Foundation until the media feature pack
  is installed; Linux depends on which plugin packages are present. `IsSupported` and the `Failed`
  event have to make this visible.

**Rejected as the default, kept possible:** LibVLC (one engine and the widest format support, but
tens of megabytes of LGPL natives to ship, some GPL plugins to audit, hard to keep "replaceable" on iOS
and under single-file/NativeAOT); FFmpeg (demux, A/V sync and audio output would all be ours, plus
licence build variants); mpv (excellent playback, GPL unless built specially). Any of them can be a
later `IMediaEngine` in its own package.

## Shape

One package, `Majorsilence.Forms.Media`, in the shape of `Majorsilence.Forms.Essentials`: controls, the
engine seam, and `Platform*.Desktop.cs` / `.Android.cs` / `.iOS.cs` files per TFM, with the desktop file
choosing Windows, macOS or Linux at run time. The package takes the GirCore GStreamer references (managed
only). **Open decision 1:** whether that justifies a separate `.GStreamer` package.

### The engine seam

```csharp
public interface IMediaEngine : IDisposable
{
    bool IsAvailable { get; }                       // platform media stack found? never throws to answer it
    IMediaPlayback Open (Uri source);               // also: Open (string path), Open (Stream)
}

public interface IMediaPlayback : IDisposable
{
    MediaState State { get; }                        // Closed, Opening, Buffering, Playing, Paused, Stopped, Ended, Error
    TimeSpan Position { get; set; }                  // seek
    TimeSpan? Duration { get; }                      // null until known / for live streams
    float Volume { get; set; }                       // 0..1, clamped like AudioPlayer.Volume
    bool Muted { get; set; }
    float Rate { get; set; }
    void Play ();  void Pause ();  void Stop ();

    // Raised on an engine thread. The controls marshal; engines never touch the UI.
    event EventHandler<MediaStateChangedEventArgs> StateChanged;
    event EventHandler<MediaErrorEventArgs> Failed;

    // Null when the source has no video (audio only). Engines write frames, the control reads them.
    IVideoSink? VideoSink { set; }
}

public interface IVideoSink
{
    // Hands the engine pinned back-buffer memory, so it converts straight into the bitmap.
    // Row pitch is part of the answer: platform buffers are often padded.
    FrameBuffer Lock (int width, int height);
    void Publish ();                                  // frame complete: swap front/back
}
```

`MediaEngines.Default` is the platform engine unless an app (or a test) replaces it, which keeps
`new MediaPlayerControl ()` working from designer-style code.

### Controls (engine-neutral)

| Type | What it is |
|---|---|
| `VideoView : Control` | The Route B surface. Owns two `SKBitmap`s (front/back), implements `IVideoSink`, paints the front one with a `Stretch` mode (`Uniform`, `UniformToFill`, `Fill`, `None`, defaulting to `Uniform`). Paints a themed empty background when nothing is playing. |
| `MediaPlayerControl : Control` | `VideoView` plus a transport strip built from existing controls (`Button`, `TrackBar`, `Label`), so theming, DPI and accessibility come for free. `ShowTransport`, `AutoPlay`, `Loop`, `Source`. |
| `MediaPlayerControl.Playback` | The current `IMediaPlayback`, for anything the strip does not expose. |

Frame handling, the part that is easy to get wrong:

- Frames arrive off the UI thread (or are pulled on a timer, on Windows and Apple). `Publish` does one
  `Interlocked.Exchange` of front/back, then asks for a repaint. The repaint request is **coalesced**
  (a pending flag), because one `BeginInvoke (Invalidate)` per frame floods the message queue.
- Zero allocation per frame: bitmaps are reallocated only when the video size changes. Add a
  `VideoViewFrameBenchmarks` case to the allocation gate.
- Pixel format is BGRA premul to match `SKColorType.Bgra8888`.
- A cap on delivered size (default 1920 x 1080) so a 4K file does not make the CPU copy dominate.

### `AxWindowsMediaPlayer` compatibility shim

A small class in the package, namespace `AxWMPLib` so migrated `using AxWMPLib;` code compiles
unchanged, deriving from `MediaPlayerControl`:

| WMP member | Maps to |
|---|---|
| `URL` (string) | `Source` (setting it starts playback when `settings.autoStart`, WMP's default is true) |
| `Ctlcontrols.play () / pause () / stop ()` | `Play / Pause / Stop` |
| `Ctlcontrols.currentPosition` (seconds, double) | `Position` |
| `settings.volume` (0..100), `settings.mute`, `settings.rate`, `settings.autoStart` | `Volume`, `Muted`, `Rate`, `AutoPlay` |
| `playState` (`WMPPlayState` ints: 1 stopped, 2 paused, 3 playing, 8 ended, ...) | `State` mapped onto the same integers, because apps compare against the numbers |
| `PlayStateChange` event (`_WMPOCXEvents_PlayStateChangeEvent`) | `StateChanged` |
| `currentMedia.duration` (seconds) | `Duration` |
| `uiMode` (`"none"`, `"mini"`, `"full"`) | `ShowTransport` |

Lower-case member names break the repo's naming habit on purpose. Members outside the table are absent
(compile error, not a silent no-op). The migrator rule rewrites `AxWMPLib.AxWindowsMediaPlayer`
references and drops the `OcxState` blob it already detects.

### Audio on desktop

`AudioPlayer.IsSupported` is false off mobile because spawning an OS utility cannot give volume or a
completion event. All three desktop engines can. It needs one core seam: `AudioPlayer` falls back to a
registered `IAudioTrackFactory` when the backend is not an `IAudioBackend`, and the media package
registers one. Core gains an interface and a static registration point, no dependency. Mapping
`AudioUsage` onto desktop is best-effort. `SoundPlayer` and `SystemSounds` are **not** changed.
**Open decision 2** (separable; nothing else depends on it).

## Licence

Our code stays MIT. Windows, Apple and Android media stacks are part of the OS. GStreamer is LGPL, but
the app uses the distro's copy and ships none of it; GirCore is MIT **(verify)**. Add both to
`third-party-licenses.md`. An app that bundles GStreamer (AppImage, Flatpak) takes on the LGPL terms and
must check its plugin set, since some are GPL; the README says so. Not legal advice.

## Phases and exit criteria

1. **Seam, `VideoView`, fake engine, Windows and Linux engines.** Spike Windows frame-server first, it
   is the riskiest desktop piece. Exit: a sample plays a local MP4 with sound on both; headless tests
   drive `VideoView` with the fake engine and assert pixels and state transitions;
   `VideoViewFrameBenchmarks` shows 0 B per frame.
2. **`MediaPlayerControl` transport, seek, volume, loop, stream sources, error surface.** Exit: seek and
   end-of-media covered; a bad path and a missing media stack end in `State.Error` /
   `IsAvailable == false`, never an exception.
3. **macOS and iOS engines.** One AVFoundation design, two interop layers.
4. **WMP shim and migrator rule.** Exit: a sample with an `AxWindowsMediaPlayer` migrates and plays.
5. **Android engine.** Spike frame delivery on a real device first. If Route B does not hold up, decide
   whether hosting a native video view (Route A, with its z-order limits) is acceptable there.
6. **Optional: desktop `AudioPlayer` through the engines.**

Each phase is one PR off `main`, per CONTRIBUTING.md.

## Repo housekeeping a new consumer-facing package needs (from `CLAUDE.md`)

- Packable csproj copied from `src/Majorsilence.Forms.Essentials/`, including its TFM rows and
  per-platform `Compile Remove` groups.
- Added to the `.slnx` in the matching folder, and to the right list in `build/build.cs`. With a
  `net10.0-ios` row that is `macProjects`, not `crossPlatformProjects`.
- GirCore GStreamer packages added to `Directory.Packages.props`.
- Tests in a new `tests/Majorsilence.Forms.Media.Tests` (parallelization off, as in the main suite).
  Engine contract tests run against the fake and every real engine available; a real engine that is
  absent **skips with a stated reason**, never passes vacuously. CI installs the GStreamer plugins on
  the Linux leg.
- A sample (`samples/MediaPlayer`).
- Docs: `docs/native-interop.md` "Known gaps" line replaced with a pointer here; a
  `COMPATIBILITY_MATRIX.md` row for `AxWindowsMediaPlayer` (shim, not "supported"); `docs/samples.md`.
- Tests prove they can fail: break the front/back swap and the coalescing, watch the pixel and
  frame-count tests go red, before claiming them.

## Open decisions

1. GStreamer inside the one package, or its own `.GStreamer` package?
2. Include the desktop `AudioPlayer` fallback seam in core, and when?
3. Ship the `AxWMPLib` shim at all, or leave migration at "use `MediaPlayerControl`"?
4. Is the platform-dependent format support acceptable, or is "any file plays everywhere" a requirement?
   The latter brings LibVLC back as an optional engine.

## Update: LibVLC first, a lighter native option later (decided during the build)

LibVLC is the first engine, and applications add LibVLCSharp and the native libraries themselves
(`Majorsilence.Forms.Media.LibVlc` declares no dependency on either). This replaces the recommendation above
to start with native engines. They are still wanted, as a lighter alternative an application can pick instead:
Media Foundation, AVFoundation, GStreamer and Android `MediaPlayer`, each another `IMediaEngine`. The split is
by operating system, not by Majorsilence.Forms backend: Avalonia runs on all of them, and `VideoView` does
not care which backend hosts it.

State of phase 1: `VideoView`, the LibVLC engine, tests (`tests/Majorsilence.Forms.Media.Tests`) and the
`samples/MediaPlayer` sample are in. Real playback was checked on Windows with an installed 32-bit VLC (decode,
colour order, end of media), and the tests pass against LibVLC 3.0.24 in a 64-bit process. Sound was
checked on Windows by loopback capture ([media-native-engines.md](media-native-engines.md#audio-on-windows-both-engines)):
it plays, and mute, volume and pause act on it, but VLC 3.0.16 drops the last second of compressed audio-only
files, so the engine's README asks for 3.0.24. LibVLC on macOS has not been run at all. Differences from the
design above: engines are set explicitly (`MediaEngines.Default`), frames are triple buffered, errors arrive as
`State.Error` with no separate `Failed` event, and `IMediaPlayback` has no `Rate` yet. Not done: a frame case in
the allocation gate (its baseline is generated on Linux).

## As built (2026-12-13)

- `Majorsilence.Forms.Media` has `VideoView`, `MediaPlayerControl`, the `AxWMPLib` shim, the `MediaEngine` and
  `MediaPlayback` base classes, and the desktop `AudioPlayer` fallback.
- `IMediaEngine` and `IMediaPlayback` gained `Open (Stream)`, `OpenTimeout`, `MaximumFrameSize`, `Error`
  (`MediaError`), `VideoSize` and `Rate`. `StateChanged` is raised on the UI thread and there is no `Failed` event.
  `Volume` is cubic in amplitude, as LibVLC's is.
- One package, `Majorsilence.Forms.Media.Native`, holds every native engine. GStreamer is called directly rather
  than through GirCore, so it needs no package of its own, and iOS shares the macOS engine, so there is no
  `net10.0-ios` row and it is packed with the cross-platform packages.
- The shim has no `"mini"` or `"full"` distinction in `uiMode`, and no WMP playlists.
- The hosted element (Route A) for large browser video is `VideoView.Presentation = Hosted`, on the Avalonia
  backend only. It is an explicit choice: nothing switches to it by size, and nothing falls back to frames while
  a popup overlaps. It is tested in a real browser by `tests/Majorsilence.Forms.Media.BrowserTests`.
- Not built: hardware decode on Windows.

What has and has not been run is in the
[package README](../src/Majorsilence.Forms.Media.Native/README.md).
