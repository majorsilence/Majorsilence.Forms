# Majorsilence.Forms.Media.LibVlc

LibVLC engine for [Majorsilence.Forms.Media](https://github.com/majorsilence/Majorsilence.Forms).

**VLC does not come with this package.** Add it to your application yourself:

1. The managed bindings, always:

   ```
   dotnet add package LibVLCSharp
   ```

2. The native libraries, one of:

   | Target | What to add |
   |---|---|
   | Windows | `dotnet add package VideoLAN.LibVLC.Windows`, or pass an installed VLC's folder to the engine |
   | macOS | `dotnet add package VideoLAN.LibVLC.Mac` |
   | Linux | your distribution's packages, for example `apt install vlc libvlc-dev` |

3. Set the engine once at startup:

   ```csharp
   using Majorsilence.Forms.Media;

   MediaEngines.Default = new LibVlcEngine ();
   // or, using an installed VLC:
   MediaEngines.Default = new LibVlcEngine (@"C:\Program Files\VideoLAN\VLC");
   ```

An installed VLC has to match your process: a 64-bit application cannot load a 32-bit VLC.

Use LibVLC 3.0.24 or later, which is what the NuGet packages have. VLC 3.0.16 (an installed copy, for example)
drops the last second of MP3, AAC, FLAC, Vorbis and Opus files that have no video, and misreports the length of
Ogg and Opus files. Releases between the two were not tested.

If something is missing, `LibVlcEngine.IsAvailable` is false and `UnavailableReason` says what.

## Licence

This package is MIT. LibVLCSharp and LibVLC are LGPL-2.1-or-later, and because you add them, their terms apply
to you when you ship: include their licence notice, make their source available (a pointer to VideoLAN's is the
usual way), and keep them replaceable (separate DLLs, not merged into a single-file or ahead-of-time build).
Some VLC plugins are GPL; check the ones you ship. This is not legal advice.
