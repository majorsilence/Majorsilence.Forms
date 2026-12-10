# Native media engine spikes

Throwaway probes behind [docs/media-native-engines.md](../../docs/media-native-engines.md). **Not products**:
none of these is in `Majorsilence.Forms.slnx`, nothing packs them, CI never builds them, and no shipped
project may reference them. Delete this folder once the engines they informed exist.

| Folder | Question | Runs on |
|---|---|---|
| `MediaFoundation/` | Can `IMFMediaEngine` frame-server mode feed `IVideoSink` from the plain `net10.0` row, with no window? | Windows |
| `AVFoundation/` | Can `AVPlayerItemVideoOutput` feed `IVideoSink` from the plain `net10.0` row, through `objc_msgSend` alone? | macOS |
| `Android/` | Can `MediaPlayer`'s frames be read back into CPU memory? | Android (API 29+) |
| `browser/` | What does it cost to get a `<video>` frame into bytes? | any browser |
| `AudioProbe/` | Does sound actually come out of `LibVlcEngine` and the Media Foundation engine, in full, and do mute, volume and pause act on it? | Windows, with an output device |

## Test clips

Generated, never committed:

```bash
spikes/media/make-test-media.sh /path/to/clips
```

A clip whose encoder the local ffmpeg lacks is skipped with a message (Homebrew's ffmpeg has no Theora
encoder, for one). The macOS spike then lists that clip as not generated; the Windows one would report it as a
missing file.

## Running

```bash
# Windows
dotnet run --project spikes/media/MediaFoundation -- /path/to/clips

# macOS (x64 under Rosetta: dotnet publish -r osx-x64 --self-contained, then run the executable)
dotnet run -c Release --project spikes/media/AVFoundation -- /path/to/clips

# Android (an emulator or device attached)
dotnet build spikes/media/Android -c Release -p:SpikeMedia=/path/to/clips -p:EmbedAssembliesIntoApk=true
adb install spikes/media/Android/bin/Release/net10.0-android/com.majorsilence.mediaspike-Signed.apk
adb shell am start -n com.majorsilence.mediaspike/.MainActivity
adb logcat -s SPIKE

# Browser: copy the page beside the clips, serve the folder, open it
cp spikes/media/browser/frame-readback.html /path/to/clips/
python -m http.server 8765 --bind 127.0.0.1 --directory /path/to/clips
```

The Windows spike takes `SPIKE_ONLY=seek|accuracy|performance|churn|network` to run one part, and
`SPIKE_D3D=1` to give the engine a Direct3D 11 device.

The macOS spike takes `SPIKE_ONLY=formats|behaviour|seek|accuracy|performance|churn|network`, and
`SPIKE_RUNLOOP=ui|parked|pump|none` to choose who turns the main thread's run loop (`ui`, the default, and
`parked` work; the other two show what happens without it). It plays muted.

`AudioProbe` plays tones out loud and measures them with WASAPI loopback capture of the default output device:

```bash
# LibVLC from an installed VLC (a 32-bit one needs -a x86), or from the NuGet package
dotnet build spikes/media/AudioProbe -a x86
spikes/media/AudioProbe/bin/Debug/net10.0/win-x86/AudioProbe.exe /path/to/clips vlc "C:\Program Files (x86)\VideoLAN\VLC"
dotnet build spikes/media/AudioProbe -a x64 -p:ProbeLibVlcPackage=true -o /path/to/probe
/path/to/probe/AudioProbe.exe /path/to/clips vlc

# The Media Foundation engine from MediaFoundation/
/path/to/probe/AudioProbe.exe /path/to/clips mf
```

`PROBE_ONLY=formats|steps|latency|direct` runs one part (`direct` is a bare LibVLCSharp player, to tell a
wrapper fault from a libvlc one), and `PROBE_PASSES=n` repeats the format pass. Other sound playing on the
machine at 440-660 Hz disturbs the readings.

The engines in `MediaFoundation/` and `AVFoundation/` are evidence, not a starting point to ship. The first
ignores several error paths, polls on a fixed 4 ms thread and leaks the Direct3D device it creates. The second
also polls every 4 ms, does not rotate frames, does not notice a video track it cannot decode, and reports a
missing file as an unknown error.
