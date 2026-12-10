# Native media engines: findings and the bar they have to clear

**Investigated 2026-12-10.** A follow-up to [media-plan.md](media-plan.md): can each platform's own media
stack replace LibVLC behind `IMediaEngine`, and how would we know it is good enough?

**The standing decision:** LibVLC remains the recommended engine until a native one is proved as solid.
Native engines are opt-in and an application chooses them. Nothing here changes that.

## How much of this was run

| Platform | What ran | What did not |
|---|---|---|
| Windows | A real `IMediaEngine` on Media Foundation, painting through `VideoView` on the headless backend. Windows 11 (build 26300), x64 | Anything audible: the machine had **no audio output device**. NativeAOT publish (no C++ linker). A visible window |
| Android | A `MediaPlayer` frame-readback probe on an emulator (API 36, x86_64) | A real device, audio, an engine behind the seam |
| Browser | A frame-readback probe in plain JavaScript, desktop Chromium 156 | Anything from .NET or WebAssembly, Safari, Firefox, phones |
| Linux | Reflection over the GirCore 0.8.1 bindings only | GStreamer itself (not installed here) |
| macOS, iOS | Nothing. Only checked that `Microsoft.iOS` exposes the video-output types | Everything |

The probes are in [`spikes/media/`](../spikes/media/README.md). They are not in the solution and nothing
ships them. LibVLC was not run as part of this investigation, so **none of the thresholds below has been
tried against it**.

## Summary

| Platform | Frames reach `IVideoSink`? | .NET access | Ships with the app (LibVLC's NuGet size, for contrast) | Effort | Risk |
|---|---|---|---|---|---|
| Windows | **Yes, measured** | Source-generated COM, plain `net*` row | Nothing (138.5 MB) | Medium | Low to medium: hardware decode is open |
| Linux | Expected yes | `GirCore.Gst-1.0` + `GstApp-1.0` 0.8.1, one hand P/Invoke | Nothing; distro GStreamer (distro VLC, also nothing) | Small to medium | Plugin availability |
| macOS | Expected yes | Objective-C P/Invoke, plain `net*` row | Nothing (68 MB) | Medium | Interop mistakes crash the process |
| iOS | Expected yes | `net10.0-ios` bindings | Nothing (47 MB) | Small after macOS design | Low |
| Android | **Yes, measured, but converted on the CPU** | `net10.0-android` bindings | Nothing (79 MB) | Medium to large | Frame cost above SD |
| Browser | Yes for small video only; large video needs a hosted `<video>` | `[JSImport]`, a `net10.0-browser` row | Nothing (no LibVLC package) | Medium (readback), large (hosted) | UI-thread cost |

Sizes are the compressed `.nupkg` on nuget.org, covering every architecture in it, not what one app grows by.
Effort is relative: small is about a week, medium two to three, large more.

## Windows: Media Foundation `IMFMediaEngine`

**Verdict: frame-server mode works, with no window and no Direct3D device.** The least certain desktop piece in
the plan is settled for software decoding.

How it works: create the engine with a notify callback and `MF_MEDIA_ENGINE_VIDEO_OUTPUT_FORMAT` =
`B8G8R8A8_UNORM`, poll `OnVideoStreamTick` on a thread of our own, `TransferVideoFrame` into a WIC bitmap,
copy its rows into the sink's buffer. No NuGet packages. The spike uses `[GeneratedComInterface]`, which
passes the trim/AOT analyzers.

### Measured

| Behaviour | Result |
|---|---|
| Picture | Correct colours through `VideoView`; bytes are B,G,R,255 |
| Metadata without `Play` | Duration and the first frame arrive on their own |
| Pause, end, replay | Position holds; `Ended` once, position = duration, last frame kept; `Play` restarts |
| Seek while paused | One new frame in about 80 ms, correct picture |
| Seek while playing | Correct, but one frame from before the seek can arrive first |
| Rate 2.0, loop, volume | Work natively |
| Rotation metadata | Applied (the frame arrives upright, 360x640) |
| Odd size (642x362), path with spaces and non-ASCII | Work |
| `Stream` source (`IStream` to `IMFByteStream`) | Works |
| `http://` | Works; one ranged GET |
| Missing, truncated, garbage file; unknown host | `Error` within 100 ms |
| Refused TCP connection | `Error` only after **32 s**, with no message text |
| 1080p60, software decode | 60 fps delivered; transfer 1.5-1.7 ms and copy 1.2-1.3 ms per frame; **150-170 % of one core** (nothing painted). Capping to 640x360 did not lower it |
| Open, play, dispose | Ten runs of 900 cycles stayed flat (about 870 handles, 64 MB private) |

### Formats (this machine)

- **Played:** H.264 + AAC in MP4, MOV and MKV; AV1 in MP4; VP8 and VP9 in WebM; MPEG-4 Part 2 in AVI; WMV.
  WebM, VP9 and AV1 had Store extensions installed here (Web Media, VP9, AV1), so do not promise them.
- **Failed:** HEVC (`0xC00D5212`, no decoder without the HEVC extension). Ogg Theora, which opens, reports a
  duration and *then* errors.
- **Unverified:** every audio-only file (MP3, AAC, WAV, FLAC, Vorbis, Opus) failed because there was no output
  device to create a renderer for. Video files with an AAC track played, silently. A real machine has to
  answer the audio questions.

### Open or surprising

- **Hardware decode.** Handing the engine a D3D11 device manager produced **no frames at all** with the same WIC
  destination. Not debugged. The likely route is a DXGI texture plus a staging readback. Without it, 1080p60
  costs one and a half cores.
- **Timestamps ignore the MP4 edit list.** A file with B-frames reads as shifted by two frames: `Position`
  after `Stop` is 0.067, and a seek to 2.03 s shows the frame from 1.97 s. The engine should report zero while
  stopped; seek tolerance in the contract has to allow for it.
- Opening a file with an audio track took 2.2 s, without one 21 ms. Probably the missing audio device.
- COM wrappers must be created as unique instances and released at once. One lazily released WIC lock froze the
  picture while every call returned success, and a test with a static picture still passed.
- One 900-cycle run stopped reporting after cycle 300 and never finished. It did not recur in the ten runs
  counted above (six with a watchdog). **Unexplained**, so the contract suite needs a hang watchdog.
- Windows N lacks Media Foundation until the media feature pack is installed; `IsAvailable` must say so.

## Linux: GStreamer `playbin` + `appsink`

**Not run.** The design is the usual one: `playbin` with an `appsink` as `video-sink`, caps
`video/x-raw,format=BGRx`, a thread that calls `TryPullSample` and polls the bus, so no GLib main loop is
needed. Frames can reach the sink.

What reflecting over the bindings showed:

- `GirCore.Gst-1.0` and `GirCore.GstApp-1.0` 0.8.1 exist, are MIT, and match the version the GTK 4 backend uses.
- `Gst.MapInfo` exposes only `Size`, no data pointer. `Gst.Buffer.Extract (offset, span)` copies into the
  sink's buffer instead, a row at a time because the sink pads its rows.
- There is no `Message.ParseError`, so the error text needs one `[LibraryImport]` of `gst_message_parse_error`.
- `AppSink.TryPullSample`, `Element.SeekSimple`/`Seek` (rate), `QueryPosition`/`QueryDuration` are all there.
  A `Stream` source would go through `appsrc`.

Ships: nothing. Which formats play depends on the plugin packages installed; H.264 and AAC decoding may need
`gst-libav` or another extra package (unverified per distribution), so `Failed` text should name the missing plugin. Core, base and good
are LGPL; some of ugly, bad and libav carry GPL or patent concerns. An AppImage or Flatpak that bundles
GStreamer takes those terms on. CI can test it on every pull request with the plugins installed and a
`fakesink` for audio, which no other native engine gets so cheaply.

## macOS: AVFoundation

**Not run.** `AVPlayer` + `AVPlayerItemVideoOutput` with 32BGRA pixel buffers is the established way to get
frames, so they should reach the sink: ask `hasNewPixelBufferForItemTime:`, copy, lock the base address, copy
rows (padded) into the sink.

From the plain `net*` row this is Objective-C runtime P/Invoke, the technique
`Backends/DesktopReducedMotion.cs` uses, but far more of it. Points to design for:

- **No blocks, no delegates.** Poll `status`, `rate` and `currentTime` from the frame thread rather than build
  Objective-C blocks for observers and end-of-item notifications from C#.
- `CMTime` is a 24-byte struct. On x64 returning it needs `objc_msgSend_stret`; on arm64 it must not use it.
  Getting this wrong is a crash, and both architectures need a test leg.
- Each thread calling Objective-C needs an autorelease pool.
- A console or headless test host may have to run the main run loop before status changes arrive (verify
  first, it decides how the contract tests are hosted).

Formats (unverified): H.264 and HEVC in MP4/MOV, MP3, AAC, ALAC, WAV, FLAC. No MKV or WebM according to
Apple's forums and third-party tables, and presumably no Ogg. FairPlay-protected video yields no pixel buffers and would need a hosted
`AVPlayerLayer`.

## iOS: AVFoundation through the bindings

**Not run.** The same design as macOS in ordinary C# (`Microsoft.iOS` has `AVPlayerItemVideoOutput`,
`CopyPixelBuffer` and `HasNewPixelBufferForItemTime`), without the interop hazards. Platform duties the engine
or its README must cover: set the `AVAudioSession` category (otherwise the silent switch mutes playback),
handle interruptions and backgrounding, and App Transport Security for `http://`. This is also where LibVLC is
hardest to ship, since keeping an LGPL library replaceable inside an iOS app is awkward.

## Android: `MediaPlayer`

**Measured on an emulator: Route B works, but the conversion is ours.** The player's surface is an
`ImageReader`:

| Reader format | Result |
|---|---|
| `RGBA_8888` | Rejected: the decoder produces `YUV_420_888` and cannot be told otherwise |
| `PRIVATE` + `Bitmap.WrapHardwareBuffer` (GPU converts) | Returned null |
| `YUV_420_888` | **Works.** Planes read in place (`JNIEnv.GetDirectBufferAddress`), converted to BGRA in C#, colours correct |

| Size | Read + convert, per frame | Frames in 3 s of 30 or 60 fps video |
|---|---|---|
| 640x360 | 5.2 ms | 81 (about the source rate) |
| 1920x1080 | 58 ms | 39 |

Treat the numbers as an upper bound: an emulator's software codec and virtual CPU, one thread, scalar code.
But the conversion is not free anywhere. Before writing the engine, try on a **real device**, in order: a
vectorised conversion, a `SurfaceTexture` read back through OpenGL (GPU conversion, untested here), and the
frame cap at 720p. Seeking with `MediaPlayerSeekMode.Closest` reported exact positions.

Not checked: whether rotation metadata is applied to `ImageReader` buffers (it may not be), which colour matrix
each file needs (the conversion is ours, so BT.601 against BT.709 is too), audio focus, lifecycle.

Formats follow the device's decoders. Expect H.264, HEVC, VP8, VP9 in MP4 or WebM and AAC, MP3, Opus, Vorbis,
FLAC (unverified; only H.264 was tried). `http://` needs cleartext traffic allowed.

**Media3 ExoPlayer** (`Xamarin.AndroidX.Media3.ExoPlayer`, 1.11.1, Apache-2.0 Java library) is worth it only
for HLS/DASH or adaptive streaming. It renders to a surface like `MediaPlayer`, so it does not solve the frame
problem, and it adds packages. Start with `MediaPlayer`.

## Browser: HTML `<video>`

The plan called this out of scope. Both routes are possible, and the size of the video decides.

**Frames to Skia (Route B).** Measured in plain JavaScript on desktop Chromium:

| Size | `drawImage` + `getImageData` | WebCodecs `VideoFrame.copyTo` (BGRA) |
|---|---|---|
| 640x360 | 3.8 ms | 3.1 ms |
| 1920x1080 | 18.6 ms | 15.9 ms |

WebAssembly runs it all on the one UI thread, and the Skia upload and paint come on top. So 360p is
comfortable and 1080p is not workable. From .NET it would be a `[JSImport]` taking a `MemoryView` over the
sink's buffer, copied synchronously.

**A hosted element (Route A).** Anything larger needs the real `<video>` placed over the canvas, with the
airspace limits in [native-interop.md](native-interop.md). Avalonia's browser `NativeControlHost` can hold a
DOM element (from its API docs; untried). The seam cannot express this today.

Limits either way: video from another origin without CORS headers cannot be read back, nor can DRM content;
playback with sound needs a user gesture, so `AutoPlay` can be refused. Formats are the browser's: this
Chromium reported H.264, HEVC (hardware-dependent), AV1, VP9, MP3, AAC, FLAC and Opus, and not Theora or
QuickTime.

There is no LibVLC to fall back on here, so a browser engine is not the lighter alternative but the only one.
Its bar is the contract below, not a comparison.

## What the seam lacks

In the order they block work:

| Gap | Why | Suggestion |
|---|---|---|
| Error **category** | A contract test cannot assert on `ErrorMessage`, and apps cannot tell "not found" from "unsupported" | `MediaError { NotFound, Unsupported, Network, Decode, Other }` beside the message |
| Open **timeout** | 32 s for a refused connection, with no say for the app | A timeout on the engine, ending in `Network` |
| **Natural video size** | Layout, `HasVideo`, the WMP shim | `Size? VideoSize` |
| **Frame size cap** | Only `LibVlcEngine` has `MaximumFrameWidth/Height`; every engine needs it, and Android needs it most | Move it to `IMediaEngine` or to the sink |
| **`Open (Stream)`** | Planned, not in the seam | Proven for Media Foundation; awkward on Apple (a resource-loader delegate, or a temporary file) |
| **`Rate`** | The WMP shim needs it | Add it; every platform has it |
| **Hosted view** | Browser at size, DRM, perhaps Android | An optional interface a playback implements, with a per-backend adapter, since engines do not know the backend |
| **Threading words** | `IVideoSink` says "never from the UI thread"; WebAssembly has only that thread | Say "may be, where the platform has one thread" |
| **Pixel format** | Browser `getImageData` gives RGBA, Android gives YUV | Keep BGRX and let engines convert; revisit only if the browser engine measures the swap as significant |
| **Loop** | Native on Media Foundation, restart elsewhere | `VideoView` can do it on `Ended`; add to the seam only if the gap is audible |

Mobile also needs suspend and resume behaviour written down before either mobile engine ships.

## Packaging

Recommended: one `Majorsilence.Forms.Media.Native` package with no third-party dependencies, whose TFM rows hold
the Media Foundation, AVFoundation, Android and browser engines, and a separate
`Majorsilence.Forms.Media.GStreamer` for the GirCore references (this answers open decision 1 in the plan). An
application opts in with one line:

```csharp
MediaEngines.Default = new NativeMediaEngine ();   // instead of new LibVlcEngine ()
```

A `net10.0-ios` row puts the package in `macProjects` in `build/build.cs`, and the Android and iOS rows need the
same `EnableAndroidHead` / `EnableIOSHead` gating the Avalonia backend uses.

## "As solid as VLC": the bar

### One suite, every engine

An abstract `MediaEngineContract` in `tests/Majorsilence.Forms.Media.Tests`, written once against
`IMediaEngine` and `VideoView`, with one subclass per engine. It starts from the existing
`LibVlcPlaybackTests`. A missing engine or device **skips with the reason**; it never passes vacuously.

Fixtures are the generated clips in `spikes/media/make-test-media.sh`. The small ones are a few tens of KB, so
commit them rather than make CI depend on ffmpeg. They must include **pictures that change over time**: the
frozen-frame bug above passed every static test.

**LibVLC runs it first.** Where LibVLC itself misses a threshold, the threshold is wrong; change it and record
why. The bar is what VLC does, not what this table guessed.

| # | Case | Passes when |
|---|---|---|
| E1 | Missing file; garbage file; truncated file | `Error` with the right category in 5 s; nothing thrown |
| E2 | Unreachable URL | `Error` within the configured timeout |
| L1 | Open without `Play` | `Stopped`; duration known within 5 s |
| L2 | `Play`, `Pause`, `Stop` | State within 5 s; paused position steady to 0.1 s; after `Stop`, position 0 and no stale event |
| L3 | End of media | `Ended` exactly once, position within 0.25 s of duration, last frame kept; `Play` restarts |
| L4 | Events | `StateChanged` on the UI thread only, in the documented order |
| L5 | Dispose while opening or playing | Returns in 2 s; the sink is never written afterwards |
| L6 | 1,000 open/play/dispose cycles, under a watchdog | No hang; handles and memory level off |
| P1 | Quadrant colours | Each within 24 per channel, first frame within 2 s of `Playing` |
| P2 | Odd size; rotated file | Natural size, no padding visible; upright |
| P3 | Frame cap | Not exceeded, aspect kept |
| P4 | Delivery rate | At least 28 of 30 fps at 720p over 5 s; no managed allocation per frame |
| S1 | Paused seek to each coloured second | Right picture within 0.5 s, position within 0.1 s |
| S2 | Playing seek | Lands within 0.25 s |
| S3 | Position and rate | 1.0 s per second within 15 %; `Rate` 2 gives 2.0 |
| A1 | Volume and mute | Clamped, round-trip, and still applied when set before `Play` |
| A2 | Audio-only MP3, AAC, WAV | Plays to `Ended` (needs an output device or a null sink) |
| A3 | No output device | Video still plays |
| I1 | Path with spaces and non-ASCII; `file:` URI; ranged HTTP; `Stream` | All play |
| F1 | Safe set: H.264 + AAC in MP4, MP3, AAC in M4A, WAV | Must play. Every other format is **recorded**, and must end in `Error` if it does not play |

CI runners are a gap to plan for: Windows runners are likely to have no audio device (which, per the above,
fails audio-only playback on Media Foundation), Linux needs a null sink, and Android needs the suite run as an
instrumented app. An installed VLC can be 32-bit (it is on the machine used here), so run the LibVLC leg in a Release x86
process too, where SkiaSharp 3.119 has a known stack problem in loops.

### Promoting an engine to default

On one platform at a time, all of:

1. Every case passes, with **no skips**, on real hardware with audio output, in the same run where LibVLC
   passes.
2. The manual list is signed off: lip sync over ten minutes, unplugging the audio device, sleep and resume,
   a phone-recorded (rotated, HDR) clip, 4K, an hour of playback.
3. At 1080p30, CPU use is no more than LibVLC's on the same machine.
4. It has shipped opt-in for at least one release with no open crash or hang.
5. The formats LibVLC plays that it does not are listed in its README. LibVLC stays available for them.

## Recommended order

1. **Seam changes and the contract suite, proved on LibVLC.** Everything after depends on it.
2. **Windows.** Proven here; what remains is error mapping, timeouts, hardware decode and the suite on a machine
   with a sound card.
3. **iOS, then macOS.** One design. iOS gains the most (LGPL on iOS) and is the easier code.
4. **Android.** Needs a real-device measurement before design.
5. **Linux.** Cheap and CI-friendly, but gains least: a distro's VLC already costs the application nothing to
   ship. Move it up if requiring a VLC install is the complaint.

**Browser** is a separate track, to start whenever video on the web is wanted: readback for small video first,
the hosted element after the seam has one.
