# Native media engines: findings and the bar they have to clear

**Investigated 2026-12-10.** A follow-up to [media-plan.md](media-plan.md): can each platform's own media
stack replace LibVLC behind `IMediaEngine`, and how would we know it is good enough?

**Since then** the engines were built as `Majorsilence.Forms.Media.Native`, with the seam changes and the
contract suite (`tests/Majorsilence.Forms.Media.Tests/MediaEngineContract.cs`) this document asked for. The
contract passes with LibVLC and GStreamer on Linux, the Android engine on an emulator and the browser engine in
headless Chromium. **The Windows, macOS and iOS engines have not been run.** It is not the whole table under
["As solid as VLC"](#as-solid-as-vlc-the-bar): no truncated-file, 1,000-cycle, delivery-rate or audible-tone
cases, and no engine has been promoted. The findings below are as they were on 2026-12-10.

**The standing decision:** LibVLC remains the recommended engine until a native one is proved as solid.
Native engines are opt-in and an application chooses them. Nothing here changes that.

## How much of this was run

| Platform | What ran | What did not |
|---|---|---|
| Windows | A real `IMediaEngine` on Media Foundation, painting through `VideoView` on the headless backend. Windows 11 (build 26300), x64. Later the same day, with speakers connected, **sound** through that engine and through `LibVlcEngine` (LibVLC 3.0.16 installed and 3.0.24 from NuGet), measured by loopback capture and heard by a person | NativeAOT publish (no C++ linker). A visible window. Lip sync |
| Android | A `MediaPlayer` frame-readback probe on an emulator (API 36, x86_64) | A real device, audio, an engine behind the seam |
| Browser | A frame-readback probe in plain JavaScript, desktop Chromium 156 | Anything from .NET or WebAssembly, Safari, Firefox, phones |
| Linux | Reflection over the GirCore 0.8.1 bindings only | GStreamer itself (not installed here) |
| macOS | A real `IMediaEngine` on AVFoundation, painting through `VideoView` on the headless backend. macOS 27.2 on an Apple M1 Max: arm64, x64 under Rosetta 2, and an arm64 NativeAOT publish | Anything audible (it played muted; nobody listened). Intel hardware, an older macOS, a visible window, a signed or sandboxed app bundle, a `Stream` source |
| iOS | Nothing. Only checked that `Microsoft.iOS` exposes the video-output types | Everything |

The probes are in [`spikes/media/`](../spikes/media/README.md). They are not in the solution and nothing
ships them. LibVLC was run only for the audio checks, so **none of the other thresholds below has been tried
against it**.

## Summary

| Platform | Frames reach `IVideoSink`? | .NET access | Ships with the app (LibVLC's NuGet size, for contrast) | Effort | Risk |
|---|---|---|---|---|---|
| Windows | **Yes, measured** | Source-generated COM, plain `net*` row | Nothing (138.5 MB) | Medium | Low to medium: hardware decode is open |
| Linux | Expected yes | `GirCore.Gst-1.0` + `GstApp-1.0` 0.8.1, one hand P/Invoke | Nothing; distro GStreamer (distro VLC, also nothing) | Small to medium | Plugin availability |
| macOS | **Yes, measured** | Objective-C P/Invoke, plain `net*` row | Nothing (68 MB) | Medium | Needs the main thread's run loop; rotation and undecodable video are the engine's job |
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
- **Audio-only files need an output device.** With none, every one (MP3, AAC, WAV, FLAC, Vorbis, Opus) ended
  in `Error`, and video files with an AAC track played silently. With speakers, all of them play with sound,
  in full; see [Audio on Windows](#audio-on-windows-both-engines).

### Open or surprising

- **Hardware decode.** Handing the engine a D3D11 device manager produced **no frames at all** with the same WIC
  destination. Not debugged. The likely route is a DXGI texture plus a staging readback. Without it, 1080p60
  costs one and a half cores.
- **Timestamps ignore the MP4 edit list.** A file with B-frames reads as shifted by two frames: `Position`
  after `Stop` is 0.067, and a seek to 2.03 s shows the frame from 1.97 s. The engine should report zero while
  stopped; seek tolerance in the contract has to allow for it.
- Opening a file with an audio track took 2.2 s with no audio device. With one, `Playing` came 100-420 ms after
  `Play`, so the missing device was the cause.
- COM wrappers must be created as unique instances and released at once. One lazily released WIC lock froze the
  picture while every call returned success, and a test with a static picture still passed.
- One 900-cycle run stopped reporting after cycle 300 and never finished. It did not recur in the ten runs
  counted above (six with a watchdog). **Unexplained**, so the contract suite needs a hang watchdog.
- Windows N lacks Media Foundation until the media feature pack is installed; `IsAvailable` must say so.

## Audio on Windows, both engines

Run with [`spikes/media/AudioProbe`](../spikes/media/AudioProbe/Program.cs) on the same Windows 11 machine,
speakers connected. The probe plays 440 Hz tones and measures them in what Windows mixes for the output device
(WASAPI loopback), at the tone's own frequency against a neighbouring one, so other sound on the machine does
not count. A person in the room heard the tones too. `LibVlcEngine` is the committed engine, unchanged; Media
Foundation is the spike's.

| Check | LibVLC 3.0.24 (NuGet, x64 and x86) | LibVLC 3.0.16 (installed VLC, x86) | Media Foundation (spike, x64) |
|---|---|---|---|
| Sound from the tone files (WAV, MP3, AAC, FLAC, Vorbis, Opus) | All, in full | All, but see the next row | All, in full |
| Last second of an audio-only file | Heard | **Lost** in MP3, AAC, FLAC, Vorbis and Opus: `Ended` about 1.9 s into a 3 s file. WAV is complete | Heard |
| Duration reported for those files | Right (Opus 2.93 s) | Ogg 0.91 s, Opus 2.00 s for 3 s files | Right |
| Sound from video files (AAC, Vorbis, Opus, MP3, WMA tracks) | All, including Theora and HEVC | All | All that open; Theora and HEVC end in `Error` |
| Sound starts after `Play` | 0-210 ms; `Playing` reported at about 110 ms | Up to 400 ms after `Playing` | 0-220 ms |
| Mute, volume 0, pause take effect | Within 100-200 ms | Within 300 ms (not timed finer) | Mute 300 ms; volume 0 and pause within 100 ms |
| `Volume = 0.5` gives this much of the amplitude | 0.12-0.15 (a cubic curve) | 0.12 | 0.47 (linear) |
| `Volume = 0.25` set before `Play` | Applied (0.018 of full, as cubic predicts) | Applied (0.021) | Unclear: 0.44 of full, read while other sound at 440 Hz was on the machine |

What this means:

- **The truncation is libvlc's, not the wrapper's.** A bare LibVLCSharp player in the same process, with no video
  callbacks, lost the same second on 3.0.16; the 32-bit 3.0.24 from the NuGet package did not. An application
  that points `LibVlcEngine` at an installed VLC inherits whatever version that is, so the engine or its README
  should name a minimum version, and the contract suite should run on the version applications are told to ship.
  Which release between 3.0.16 and 3.0.24 fixed it was not checked.
- **`Volume` means different loudness per engine.** The seam says "0 to 1" but not on what scale. LibVLC's
  percentage is cubic in amplitude; Media Foundation's is linear. An app that saves a volume and switches engines
  changes loudness. The seam has to choose one (see the gap below).
- **Possible sound after `Error` on Media Foundation.** The Theora file reported `Error` at about 100 ms, but the
  loopback then held the tone, broken up, for about three seconds. Once, with other sound on the machine, so
  unconfirmed. If real, a playback in `Error` is still playing its audio track and has to be torn down.
- **Once, an MP3 stayed in `Opening` for 4.5 s** on Media Foundation, and opened normally in every other run.
  Another reason for the open timeout. In one run the VP8 WebM's Vorbis sound also broke up for about a second.
- **One LibVLC 3.0.24 run left a sixth of the level after `Muted = true`.** The timed runs that followed muted
  within 200 ms, so it is probably the measuring window, but it was not reproduced either way.
- The spike's `Stop` ends in `Paused`: the engine's own pause event arrives after the stop and overwrites the
  state. That is a spike bug, of the late-event kind contract case L2 exists to catch.

Not checked: lip sync, a device unplugged or changed mid-playback, Bluetooth output, and more than one playback
at a time.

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

**Verdict: it works from the plain `net*` row, by polling alone.** `AVPlayer` with an
`AVPlayerItemVideoOutput` asked for 32BGRA, read from one thread of our own: no bindings, no observers, no
blocks, no delegates. The arm64 build, the x64 build under Rosetta 2 and an arm64 NativeAOT publish gave the
same results.

How it works: create the item and the player; when the item's `status` reads ready, add the output; every 4 ms
ask `hasNewPixelBufferForItemTime:`, `copyPixelBufferForItemTime:itemTimeForDisplay:`, lock the base address,
copy the rows into the sink's buffer, release. State comes from reading `status`, `timeControlStatus` and
`currentTime` on that same thread, which is everything an observer would have been told.

**It needs the main thread's run loop, and this decides how the tests are hosted.** While the main thread is
not turning its `CFRunLoop`, an item never leaves `unknown`: no duration, no frame, not even the error for a
missing file. Turning the frame thread's own run loop does not help. Two arrangements work: the UI thread is the
main thread and turns the loop between its own work (what a desktop backend's event loop already does), or the
main thread does nothing but turn the loop while the UI thread is another one. The headless backend does
neither, and xunit runs tests on pool threads rather than the main one (known of xunit, not tried here), so the
macOS leg of the contract suite needs a host whose main thread runs the loop. `IsAvailable` cannot detect this; an engine opened without it just stays in
`Opening`, which is one more reason for an open timeout.

### Measured

| Behaviour | Result |
|---|---|
| Picture | Correct colours through `VideoView`; bytes are B,G,R,255 |
| Metadata without `Play` | Duration and the first frame arrive on their own |
| Pause, end, replay | Position holds and no frame arrives while paused. At the end the player pauses itself with position exactly the duration: `Ended` once, last frame kept. `Play` then has to seek to zero first |
| Seek while paused | Exact with zero tolerances, one new frame in 3-25 ms, in a file with a single keyframe |
| Seek while playing | The first frame delivered is the one asked for; none from before the seek was seen |
| B-frames, edit list | No offset: position after `Stop` is 0.000, and seeks to 1.97 s and 2.03 s show the frames at 1.967 and 2.000 |
| Rate 2.0, volume | Work natively. Looping does not (it is a second class, `AVPlayerLooper`), so restart on `Ended` |
| Rotation metadata | **Not applied.** `presentationSize` says 360x640, the buffers arrive 640x360 and unrotated. The engine has to turn them by the track's `preferredTransform` |
| Odd size (642x362), path with spaces and non-ASCII | Work |
| `http://` | Works for `localhost` and `127.0.0.1`; two ranged GETs (`bytes=0-1`, then the whole file). App Transport Security did not refuse plain HTTP to a remote host either (tried once by hand, not in the spike; the server's 404 came back). That is this unbundled process; a bundled application was not tried |
| Garbage or truncated file | `Error`, `AVFoundationErrorDomain -11829` ("may be damaged") |
| Unsupported container | `Error`, `AVFoundationErrorDomain -11828` ("format is not supported") |
| Missing file | `Error` at once, but as `-11800` "unknown error (-17913)": nothing says "not found", so the engine should look for the file itself |
| Refused TCP connection, unknown host | `Error` within about 120 ms (`NSURLErrorDomain -1004`, `-1003`), against 32 s on Windows |
| 1080p60 H.264 or HEVC | 59-60 fps delivered; `copyPixelBuffer` 0.15-0.4 ms and the row copy 1.0-2.3 ms per frame; **9-17 % of one core** in this process (nothing painted) |
| 2160p60 H.264 | 59-60 fps; row copy 2.9-5.4 ms; 25-31 % of one core |
| Frame cap | Free: with a width and height in its attributes the output scales for us. 1080p60 capped to 640x360 costs 0.1-0.3 ms a frame and 5-9 %. 2160p60 capped to 720p delivered 59 fps in three runs and 52 in a fourth |
| Open, play, dispose | 900 cycles under a watchdog: no hang, working set flat at 123 MB, threads flat at 37-38 |

The error times are "by the spike's next look", which is every 50 ms. The CPU
figures count this process only; decoding is VideoToolbox's and partly outside it.

### Formats (this machine, macOS 27.2)

- **Played:** H.264 + AAC in MP4 and MOV; HEVC (`hvc1`) in MP4; MP3, AAC and ALAC in M4A, WAV, FLAC, and Vorbis
  and Opus in Ogg. The Ogg pair was not expected and older releases may differ, so do not promise it.
- **Ended in `Error`:** MKV, WebM (VP8 and VP9), MPEG-4 Part 2 in AVI, WMV.
- **Played wrongly: AV1 in MP4.** This Mac has no AV1 decoder. The item still becomes ready, plays the audio,
  reports a zero `presentationSize` and raises **no error**. The video track does answer `isPlayable` and
  `isDecodable` with NO, so an engine has to ask each video track and fail, or say there is no picture.
- **Not tried:** Ogg Theora (the ffmpeg here could not encode it), HLS, FairPlay (which yields no pixel buffers
  and would need a hosted `AVPlayerLayer`).
- **Unverified:** sound. The machine has an output device and audio-only files played to the end, but muted.

### Interop notes

- `CMTime` (24 bytes) and `CGAffineTransform` come back through `objc_msgSend_stret` on x64 and plain
  `objc_msgSend` on arm64, where the other symbol does not exist. Both paths ran, the x64 one under Rosetta
  rather than on Intel hardware.
- Nothing links AVFoundation into a plain `net*` process: `NativeLibrary.Load` it before `objc_getClass`, or the
  classes are not there. Exported constants (`kCVPixelBufferPixelFormatTypeKey`) are a `GetExport` and one
  pointer read.
- Every thread that calls Objective-C wraps its calls in an autorelease pool. The 900 cycles were flat with one
  per call on the UI thread and one per tick on the frame thread.
- All of it is `[LibraryImport]`, which passes the trim/AOT analyzers.
- `tracksWithMediaType:`, used for `HasAudio` and the rotation, is deprecated since macOS 15 in favour of a
  loader that takes a completion block. It still answers. If it goes, that is the first place a block is forced.
- Apple documents `AVPlayer` for the main thread. The spike reads and sets it from the frame thread and the UI
  thread without a failure in these runs, which is evidence, not a guarantee.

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
| **Frame size cap** | Only `LibVlcEngine` has `MaximumFrameWidth/Height`; every engine needs it, and Android needs it most. AVFoundation scales in its output for free; on Media Foundation the cap did not lower the cost | Move it to `IMediaEngine` or to the sink |
| **`Open (Stream)`** | Planned, not in the seam | Proven for Media Foundation; awkward on Apple (a resource-loader delegate, or a temporary file) |
| **`Rate`** | The WMP shim needs it | Add it; every platform has it |
| **Hosted view** | Browser at size, DRM, perhaps Android | An optional interface a playback implements, with a per-backend adapter, since engines do not know the backend |
| **Threading words** | `IVideoSink` says "never from the UI thread"; WebAssembly has only that thread | Say "may be, where the platform has one thread" |
| **Pixel format** | Browser `getImageData` gives RGBA, Android gives YUV | Keep BGRX and let engines convert; revisit only if the browser engine measures the swap as significant |
| **Volume scale** | LibVLC's volume is cubic in amplitude, Media Foundation's linear: the same `Volume` is a different loudness | Say which scale `Volume` is (perceptual, like LibVLC and most players' sliders) and convert in the engines that differ |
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

A `net10.0-ios` row puts the package in `mobileProjects` in `build/build.cs`, and the Android and iOS rows need the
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
| A1 | Volume and mute | Clamped, round-trip, and still applied when set before `Play`; heard within 300 ms where a loopback can measure it |
| A2 | Audio-only MP3, AAC, WAV | Plays to `Ended` (needs an output device or a null sink); duration within 0.1 s |
| A3 | No output device | Video still plays |
| A4 | A three-step tone (440, 550, 660 Hz, one second each) in every audio format | All three steps heard, `Ended` no earlier than 2.9 s. Needs a loopback, so a manual or lab-machine case. LibVLC 3.0.16 fails it |
| A5 | `Volume` 0.5 | The amplitude the seam's chosen scale gives, within 20 % |
| I1 | Path with spaces and non-ASCII; `file:` URI; ranged HTTP; `Stream` | All play |
| F1 | Safe set: H.264 + AAC in MP4, MP3, AAC in M4A, WAV | Must play. Every other format is **recorded**, and must end in `Error` if it does not play |

CI runners are a gap to plan for: Windows runners are likely to have no audio device (which, per the above,
fails audio-only playback on Media Foundation), Linux needs a null sink, Android needs the suite run as an
instrumented app, and macOS needs a test host whose main thread turns the run loop (above). An installed VLC can be 32-bit (it is on the machine used here), so run the LibVLC leg in a Release x86
process too, where SkiaSharp 3.119 has a known stack problem in loops. An installed VLC can also be old: the
one here, 3.0.16, fails A4, so the LibVLC leg should use the version applications are told to ship. The
existing `LibVlcPlaybackTests` pass `--aout=dummy`, which keeps them off the sound card but also means they
cannot see this.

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
2. **Windows.** Proven here, sound included; what remains is error mapping, timeouts, hardware decode, the volume
   scale, and the full suite.
3. **iOS, then macOS.** One design. iOS gains the most (LGPL on iOS) and is the easier code. The macOS interop
   is no longer the unknown it was: the spike's engine runs, so the two could as well be done the other way
   round, with macOS as the one a developer can test at their desk.
4. **Android.** Needs a real-device measurement before design.
5. **Linux.** Cheap and CI-friendly, but gains least: a distro's VLC already costs the application nothing to
   ship. Move it up if requiring a VLC install is the complaint.

**Browser** is a separate track, to start whenever video on the web is wanted: readback for small video first,
the hosted element after the seam has one.
