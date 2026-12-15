# Majorsilence.Forms.Media.Native

An engine for [Majorsilence.Forms.Media](https://github.com/majorsilence/Majorsilence.Forms) that plays through
the media stack the operating system already has. Nothing native ships with your application and there is no
third-party dependency.

```csharp
using Majorsilence.Forms.Media;

MediaEngines.Default = new NativeMediaEngine ();
```

LibVLC (`Majorsilence.Forms.Media.LibVlc`) is still the recommended engine where you can ship it: it plays more
formats and behaves the same everywhere. This one is the lighter choice, and the only one in a browser.

## What it uses, and how far each has been tested

Every engine is held to one set of tests. Which of them have actually passed it differs:

| Platform | Player | Tested |
|---|---|---|
| Linux | GStreamer (`playbin`) | Passes, on Ubuntu with GStreamer 1.28 |
| Android | `MediaPlayer` | Passes on an emulator (API 36, x86_64). Not on a real device |
| Browser (`net*-browser`) | `<video>`, read back frame by frame | Passes in a headless Chromium browser. Not in Firefox or Safari |
| Windows | Media Foundation (`IMFMediaEngine`) | **Not run.** It compiles, and follows a prototype that was run |
| macOS | AVFoundation (`AVPlayer`) | **Not run.** It compiles, and follows a prototype that was run |
| iOS | AVFoundation | **Not run** |

Sound was not listened to on Linux or Android; on Linux the volume scale was measured at the engine's output.

## What each needs

- **Linux:** the distribution's GStreamer, for example
  `apt install gstreamer1.0-plugins-base gstreamer1.0-plugins-good gstreamer1.0-libav`. H.264 and AAC come from
  `gstreamer1.0-libav`.
- **Windows:** nothing, except that the N editions need Microsoft's Media Feature Pack.
- **Android:** the `INTERNET` permission to play from the web, and cleartext traffic allowed for `http:`.
- **Browser:** video from another origin needs CORS headers (`Access-Control-Allow-Origin`), or no frame can be read
  and the playback ends in `Error`; sound alone plays without them. A browser may refuse to start
  sound before the user has clicked something. Reading frames back costs the one thread there is, so they are
  capped at 640x360 by default. For larger video use `VideoPresentation.Hosted`
  (see the Majorsilence.Forms.Media README), which copies nothing and needs no CORS.

With no usable player, `IsAvailable` is false and `UnavailableReason` says why. Nothing throws.

## Formats

They are the operating system's. H.264 with AAC in MP4, MP3, and AAC in M4A are the set to rely on; do not
promise MKV, WebM or Ogg everywhere. A file the system cannot play ends in `MediaState.Error` with
`MediaError.Unsupported`.

## Frame size

`MaximumFrameSize` caps the frames handed to `VideoView`: 1920x1080, 1280x720 on Android, 640x360 in a browser.
Raise it before opening if you want more and the machine can afford it.

## Licence

This package is MIT. It ships no native library; on Linux your application uses the distribution's GStreamer
(LGPL, some plugins GPL). If you bundle GStreamer, as an AppImage or Flatpak may, its terms apply to what you ship.
This is not legal advice.
