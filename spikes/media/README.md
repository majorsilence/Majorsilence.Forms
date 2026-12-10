# Native media engine spikes

Throwaway probes behind [docs/media-native-engines.md](../../docs/media-native-engines.md). **Not products**:
none of these is in `Majorsilence.Forms.slnx`, nothing packs them, CI never builds them, and no shipped
project may reference them. Delete this folder once the engines they informed exist.

| Folder | Question | Runs on |
|---|---|---|
| `MediaFoundation/` | Can `IMFMediaEngine` frame-server mode feed `IVideoSink` from the plain `net10.0` row, with no window? | Windows |
| `Android/` | Can `MediaPlayer`'s frames be read back into CPU memory? | Android (API 29+) |
| `browser/` | What does it cost to get a `<video>` frame into bytes? | any browser |

## Test clips

Generated, never committed:

```bash
spikes/media/make-test-media.sh /path/to/clips
```

## Running

```bash
# Windows
dotnet run --project spikes/media/MediaFoundation -- /path/to/clips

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

The engine in `MediaFoundation/` is evidence, not a starting point to ship: it ignores several error paths,
polls on a fixed 4 ms thread and leaks the Direct3D device it creates.
