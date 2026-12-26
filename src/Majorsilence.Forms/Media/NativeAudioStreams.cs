using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Majorsilence.Forms.Backends;

namespace Majorsilence.Forms.Media
{
    // AudioStream's desktop outputs. Like NativeAudio they use what the operating system already has, so there is
    // nothing to ship.
    internal static class NativeAudioStreams
    {
        private static readonly string[] linux_players = ["/usr/bin/pw-cat", "/usr/bin/pacat", "/usr/bin/aplay"];

        private static string? LinuxPlayer => linux_players.FirstOrDefault (File.Exists);

        public static bool IsAvailable
            => OperatingSystemCompat.IsWindows ()
            || (OperatingSystemCompat.IsMacOS () && File.Exists ("/usr/bin/afplay"))
            || (OperatingSystemCompat.IsLinux () && LinuxPlayer is not null);

        public static IAudioStreamDevice? Open (int sampleRate, int channels)
        {
            try {
                if (OperatingSystemCompat.IsWindows ())
                    return new WaveOutStream (sampleRate, channels);
                if (OperatingSystemCompat.IsMacOS () && File.Exists ("/usr/bin/afplay"))
                    return new AfplayStream (sampleRate, channels);
                if (OperatingSystemCompat.IsLinux () && LinuxPlayer is { } player)
                    return new PipeStream (PipeCommand (player, sampleRate, channels), sampleRate, channels);
            } catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or DllNotFoundException) {
                Debug.WriteLine ("AudioStream could not open an output: " + ex.Message);
            }

            return null;
        }

        // Raw PCM on standard input, with about 150ms of the player's own buffering.
        internal static ProcessStartInfo PipeCommand (string player, int sampleRate, int channels)
        {
            var rate = sampleRate.ToString (CultureInfo.InvariantCulture);
            var count = channels.ToString (CultureInfo.InvariantCulture);
            var arguments = Path.GetFileName (player) switch {
                "pw-cat" => $"--playback --raw --format s16 --rate {rate} --channels {count} --latency 150ms -",
                "pacat" => $"--playback --raw --format=s16le --rate={rate} --channels={count} --latency-msec=150",
                _ => $"-q -t raw -f S16_LE -r {rate} -c {count} --buffer-time=150000 -",
            };

            return new ProcessStartInfo (player, arguments) { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true };
        }

        // The position of an output that cannot report one: audio counts as heard as the clock runs from the first
        // write, never past what was written and not while paused, less the player's own buffer.
        internal sealed class ClockedPosition (TimeSpan latency, Func<TimeSpan> now)
        {
            private readonly object gate = new ();
            private TimeSpan written;
            private TimeSpan played;
            private TimeSpan last;
            private bool paused;
            private bool running;

            public void Wrote (TimeSpan duration)
            {
                lock (gate) {
                    Update ();
                    running = true;
                    written += duration;
                }
            }

            public TimeSpan Position {
                get {
                    lock (gate) {
                        Update ();
                        return played > latency ? played - latency : TimeSpan.Zero;
                    }
                }
            }

            public void Pause (bool pause)
            {
                lock (gate) {
                    Update ();
                    paused = pause;
                }
            }

            private void Update ()
            {
                var time = now ();
                if (running && !paused) {
                    var next = played + (time - last);
                    var limit = written + latency;
                    played = next < limit ? next : limit;
                }
                last = time;
            }
        }

        private static ClockedPosition Clock (int latencyMilliseconds)
        {
            var stopwatch = Stopwatch.StartNew ();
            return new ClockedPosition (TimeSpan.FromMilliseconds (latencyMilliseconds), () => stopwatch.Elapsed);
        }

        // Pause on Linux and macOS stops the player process (SIGSTOP) and SIGCONT carries it on.
        private static void Signal (Process process, bool stop)
        {
            var mac = OperatingSystemCompat.IsMacOS ();

            try {
                if (!process.HasExited)
                    _ = kill (process.Id, stop ? (mac ? 17 : 19) : (mac ? 19 : 18));
            } catch (InvalidOperationException) {
                // Gone.
            }
        }

        private static void Kill (Process process)
        {
            try {
                Signal (process, stop: false);
                if (!process.HasExited)
                    process.Kill ();
            } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) {
                // It finished first.
            }
        }

        [DllImport ("libc", SetLastError = true)]
        private static extern int kill (int pid, int signal);

        // Linux: one long-running player for the life of the stream.
        private sealed class PipeStream : IAudioStreamDevice
        {
            private readonly Process process;
            private readonly Stream input;
            private readonly ClockedPosition clock = Clock (150);
            private readonly int bytes_per_second;
            private volatile bool disposed;

            public PipeStream (ProcessStartInfo command, int sampleRate, int channels)
            {
                process = Process.Start (command) ?? throw new IOException ("Could not start " + command.FileName);
                input = process.StandardInput.BaseStream;
                bytes_per_second = sampleRate * channels * 2;
            }

            public async Task WriteAsync (ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken)
            {
                clock.Wrote (TimeSpan.FromSeconds (pcm.Length / (double) bytes_per_second));
                try {
#if NET8_0_OR_GREATER
                    await input.WriteAsync (pcm, cancellationToken).ConfigureAwait (false);
#else
                    var bytes = pcm.ToArray ();
                    await input.WriteAsync (bytes, 0, bytes.Length, cancellationToken).ConfigureAwait (false);
#endif
                    await input.FlushAsync (cancellationToken).ConfigureAwait (false);
                } catch (Exception ex) when (ex is IOException or ObjectDisposedException) {
                    // A write that Stop interrupted is not a failure.
                    if (!disposed)
                        throw new IOException ("The audio player stopped: " + ex.Message, ex);
                }
            }

            public TimeSpan Position => clock.Position;

            public void Pause ()
            {
                clock.Pause (true);
                Signal (process, stop: true);
            }

            public void Resume ()
            {
                Signal (process, stop: false);
                clock.Pause (false);
            }

            public void Dispose ()
            {
                if (disposed)
                    return;

                disposed = true;
                Kill (process);
                process.Dispose ();
            }
        }

        // macOS: what has been written is played in segments, a temporary WAVE file each, one after another.
        private sealed class AfplayStream (int sampleRate, int channels) : IAudioStreamDevice
        {
            private readonly object gate = new ();
            private readonly MemoryStream pending = new ();
            private readonly ClockedPosition clock = Clock (80);
            private Process? player;
            private bool playing;
            private bool paused;
            private bool disposed;

            public Task WriteAsync (ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken)
            {
                var bytes = pcm.ToArray ();

                lock (gate) {
                    pending.Write (bytes, 0, bytes.Length);
                    clock.Wrote (TimeSpan.FromSeconds (bytes.Length / (double) (sampleRate * channels * 2)));

                    if (!playing) {
                        playing = true;
                        Task.Run (PlayQueued, CancellationToken.None);
                    }
                }

                return Task.CompletedTask;
            }

            private void PlayQueued ()
            {
                while (true) {
                    byte[] segment;

                    lock (gate) {
                        if (disposed || pending.Length == 0) {
                            playing = false;
                            return;
                        }

                        segment = pending.ToArray ();
                        pending.SetLength (0);
                    }

                    var file = Path.Combine (Path.GetTempPath (), $"majorsilence-audiostream-{Guid.NewGuid ():N}.wav");

                    try {
                        File.WriteAllBytes (file, Wave (sampleRate, channels, segment));
                        using var process = Process.Start (new ProcessStartInfo ("/usr/bin/afplay", $"\"{file}\"") { UseShellExecute = false, CreateNoWindow = true });

                        lock (gate) {
                            player = process;
                            if (process is not null && disposed)
                                Kill (process);
                            else if (process is not null && paused)
                                Signal (process, stop: true);
                        }

                        process?.WaitForExit ();

                        lock (gate)
                            player = null;
                    } catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException) {
                        Debug.WriteLine ("AudioStream could not play a segment: " + ex.Message);
                    } finally {
                        try {
                            File.Delete (file);
                        } catch (IOException) {
                        }
                    }
                }
            }

            public TimeSpan Position => clock.Position;

            public void Pause ()
            {
                lock (gate) {
                    paused = true;
                    clock.Pause (true);
                    if (player is not null)
                        Signal (player, stop: true);
                }
            }

            public void Resume ()
            {
                lock (gate) {
                    paused = false;
                    if (player is not null)
                        Signal (player, stop: false);
                    clock.Pause (false);
                }
            }

            public void Dispose ()
            {
                lock (gate) {
                    disposed = true;
                    pending.SetLength (0);
                    if (player is not null)
                        Kill (player);
                }
            }
        }

        // A 16-bit PCM WAVE file.
        internal static byte[] Wave (int sampleRate, int channels, byte[] pcm)
        {
            using var file = new MemoryStream (44 + pcm.Length);
            using var writer = new BinaryWriter (file);

            writer.Write ("RIFF"u8.ToArray ());
            writer.Write (36 + pcm.Length);
            writer.Write ("WAVEfmt "u8.ToArray ());
            writer.Write (16);
            writer.Write ((short) 1);
            writer.Write ((short) channels);
            writer.Write (sampleRate);
            writer.Write (sampleRate * channels * 2);
            writer.Write ((short) (channels * 2));
            writer.Write ((short) 16);
            writer.Write ("data"u8.ToArray ());
            writer.Write (pcm.Length);
            writer.Write (pcm);
            writer.Flush ();

            return file.ToArray ();
        }

        // Windows: every write is a queued waveOut buffer, and the device reports the position.
        private sealed class WaveOutStream : IAudioStreamDevice
        {
            private const uint WaveMapper = unchecked ((uint) -1);
            private const int TimeBytes = 4;
            private const int HeaderDone = 1;

            private readonly object gate = new ();
            private readonly List<(IntPtr Header, IntPtr Data)> queued = [];
            private readonly int bytes_per_second;
            private IntPtr device;

            public WaveOutStream (int sampleRate, int channels)
            {
                bytes_per_second = sampleRate * channels * 2;
                var format = new WaveFormat {
                    FormatTag = 1, Channels = (short) channels, SamplesPerSecond = sampleRate,
                    AverageBytesPerSecond = bytes_per_second, BlockAlign = (short) (channels * 2), BitsPerSample = 16,
                };
                Check (waveOutOpen (out device, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, 0), "open");
            }

            public Task WriteAsync (ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken)
            {
                lock (gate) {
                    if (device == IntPtr.Zero)
                        return Task.CompletedTask;

                    Collect ();

                    var data = Marshal.AllocHGlobal (pcm.Length);
                    Marshal.Copy (pcm.ToArray (), 0, data, pcm.Length);
                    var header = Marshal.AllocHGlobal (Marshal.SizeOf<WaveHeader> ());
                    Marshal.StructureToPtr (new WaveHeader { Data = data, BufferLength = pcm.Length }, header, false);
                    queued.Add ((header, data));

                    Check (waveOutPrepareHeader (device, header, Marshal.SizeOf<WaveHeader> ()), "prepare");
                    Check (waveOutWrite (device, header, Marshal.SizeOf<WaveHeader> ()), "write");
                }

                return Task.CompletedTask;
            }

            public TimeSpan Position {
                get {
                    lock (gate) {
                        if (device == IntPtr.Zero)
                            return TimeSpan.Zero;

                        var time = new MmTime { Type = TimeBytes };

                        return waveOutGetPosition (device, ref time, Marshal.SizeOf<MmTime> ()) == 0
                            ? TimeSpan.FromSeconds (time.Bytes / (double) bytes_per_second)
                            : TimeSpan.Zero;
                    }
                }
            }

            public void Pause ()
            {
                lock (gate)
                    if (device != IntPtr.Zero)
                        _ = waveOutPause (device);
            }

            public void Resume ()
            {
                lock (gate)
                    if (device != IntPtr.Zero)
                        _ = waveOutRestart (device);
            }

            public void Dispose ()
            {
                lock (gate) {
                    if (device == IntPtr.Zero)
                        return;

                    _ = waveOutReset (device);
                    foreach (var (header, data) in queued)
                        Free (header, data);
                    queued.Clear ();
                    _ = waveOutClose (device);
                    device = IntPtr.Zero;
                }
            }

            // Frees the buffers the device has finished with.
            private void Collect ()
            {
                for (var i = queued.Count - 1; i >= 0; i--) {
                    var (header, data) = queued[i];
                    if ((Marshal.PtrToStructure<WaveHeader> (header).Flags & HeaderDone) == 0)
                        continue;

                    Free (header, data);
                    queued.RemoveAt (i);
                }
            }

            private void Free (IntPtr header, IntPtr data)
            {
                _ = waveOutUnprepareHeader (device, header, Marshal.SizeOf<WaveHeader> ());
                Marshal.FreeHGlobal (data);
                Marshal.FreeHGlobal (header);
            }

            private static void Check (int result, string what)
            {
                if (result != 0)
                    throw new IOException ($"Windows audio ({what}) failed: MMSYSERR {result}.");
            }
        }

        [StructLayout (LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormat
        {
            public short FormatTag;
            public short Channels;
            public int SamplesPerSecond;
            public int AverageBytesPerSecond;
            public short BlockAlign;
            public short BitsPerSample;
            public short Size;
        }

        [StructLayout (LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr Data;
            public int BufferLength;
            public int BytesRecorded;
            public IntPtr User;
            public int Flags;
            public int Loops;
            public IntPtr Next;
            public IntPtr Reserved;
        }

        // MMTIME: a type, then a union whose byte count is the member asked for here.
        [StructLayout (LayoutKind.Explicit, Size = 12)]
        private struct MmTime
        {
            [FieldOffset (0)] public int Type;
            [FieldOffset (4)] public int Bytes;
        }

        [DllImport ("winmm.dll")]
        private static extern int waveOutOpen (out IntPtr device, uint deviceId, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);

        [DllImport ("winmm.dll")]
        private static extern int waveOutPrepareHeader (IntPtr device, IntPtr header, int size);

        [DllImport ("winmm.dll")]
        private static extern int waveOutUnprepareHeader (IntPtr device, IntPtr header, int size);

        [DllImport ("winmm.dll")]
        private static extern int waveOutWrite (IntPtr device, IntPtr header, int size);

        [DllImport ("winmm.dll")]
        private static extern int waveOutGetPosition (IntPtr device, ref MmTime time, int size);

        [DllImport ("winmm.dll")]
        private static extern int waveOutPause (IntPtr device);

        [DllImport ("winmm.dll")]
        private static extern int waveOutRestart (IntPtr device);

        [DllImport ("winmm.dll")]
        private static extern int waveOutReset (IntPtr device);

        [DllImport ("winmm.dll")]
        private static extern int waveOutClose (IntPtr device);
    }
}
