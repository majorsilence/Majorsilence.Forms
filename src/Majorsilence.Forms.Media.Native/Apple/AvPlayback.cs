using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;

namespace Majorsilence.Forms.Media.Apple
{
    // AVPlayer + AVPlayerItemVideoOutput, read from one thread of our own: no key-value observers, no
    // notification observers, no completion blocks.
    //
    // It needs the main thread to turn its run loop, which every desktop and iOS host's event loop does. Without
    // that an item never leaves "unknown", and the open timeout is what reports it.
    internal sealed class AvPlayback : MediaPlayback
    {
        private const int ItemReady = 1;
        private const int ItemFailed = 2;
        private const int ControlPaused = 0;
        private const int ControlWaiting = 1;
        private const int ControlPlaying = 2;

        private readonly TimeSpan open_timeout;
        private readonly Size maximum;
        private readonly ManualResetEventSlim closing = new ();
        private readonly object gate = new ();
        private readonly nint player;
        private readonly nint item;
        private nint output;
        private Thread? pump;
        private volatile bool wants_play;
        private volatile bool ready;
        private MediaState reported;    // under gate
        private long asked_to_play;     // under gate
        private int quarter_turns;
        private Size natural_size;

        public static string? Probe () => Class.AVFoundation != 0 && Class.AVPlayerItemVideoOutput != 0 ? null : "AVFoundation is not available.";

        public AvPlayback (Uri source, TimeSpan openTimeout, Size maximumFrameSize) : base (source)
        {
            open_timeout = openTimeout;
            maximum = maximumFrameSize;

            if (FailIfMissing ())
                return;

            using var pool = AutoreleasePool.Enter ();

            if (OperatingSystem.IsIOS () && !OperatingSystem.IsMacCatalyst ())
                PlayDespiteTheSilentSwitch ();

            var url = source.IsFile
                ? ObjC.Send (Class.NSUrl, Sel.FileUrlWithPath, ObjC.String (source.LocalPath))
                : ObjC.Send (Class.NSUrl, Sel.UrlWithString, ObjC.String (source.AbsoluteUri));

            item = ObjC.Send (ObjC.Send (Class.AVPlayerItem, Sel.Alloc), Sel.InitWithUrl, url);
            player = ObjC.Send (ObjC.Send (Class.AVPlayer, Sel.Alloc), Sel.InitWithPlayerItem, item);

            BeginOpening (open_timeout);
            pump = new Thread (Pump) { IsBackground = true, Name = "media-frames" };
            pump.Start ();
        }

        private static void PlayDespiteTheSilentSwitch ()
        {
            var session_class = ObjC.objc_getClass ("AVAudioSession");

            if (session_class == 0 || !NativeLibrary.TryGetExport (Class.AVFoundation, "AVAudioSessionCategoryPlayback", out var category))
                return;

            _ = ObjC.Send (ObjC.Send (session_class, Sel.SharedInstance), Sel.SetCategoryError, Marshal.ReadIntPtr (category), 0);
        }

        protected override TimeSpan GetPosition ()
        {
            if (player == 0)
                return TimeSpan.Zero;

            using var pool = AutoreleasePool.Enter ();
            var seconds = ObjC.SendTime (player, Sel.CurrentTime).Seconds;
            return double.IsFinite (seconds) ? TimeSpan.FromSeconds (seconds) : TimeSpan.Zero;
        }

        protected override TimeSpan? GetDuration ()
        {
            if (item == 0)
                return null;

            using var pool = AutoreleasePool.Enter ();
            var seconds = ObjC.SendTime (item, Sel.Duration).Seconds;
            return double.IsFinite (seconds) ? TimeSpan.FromSeconds (seconds) : null;
        }

        protected override Size? GetVideoSize () => natural_size.IsEmpty ? null : natural_size;

        protected override void Seek (TimeSpan position)
        {
            using var pool = AutoreleasePool.Enter ();
            SeekTo (position.TotalSeconds);
        }

        // Exact: the default tolerance snaps to a keyframe, which can be seconds away.
        private void SeekTo (double seconds) => ObjC.SendVoid (player, Sel.SeekToTimeTolerance, CMTime.FromSeconds (seconds), CMTime.Zero, CMTime.Zero);

        protected override void OnPlay (bool restart)
        {
            if (player == 0)
                return;

            using var pool = AutoreleasePool.Enter ();

            lock (gate) {
                // At the end the player would stay there: play alone does nothing.
                if (restart) {
                    SeekTo (0);
                    reported = MediaState.Paused;
                }

                wants_play = true;
                asked_to_play = Environment.TickCount64;
                ObjC.SendVoid (player, Sel.Play);

                if (Rate != 1f)
                    ObjC.SendVoid (player, Sel.SetRate, Rate);
            }

            if (!ready)
                Report (MediaState.Opening);
        }

        protected override void OnPause ()
        {
            if (player == 0)
                return;

            using var pool = AutoreleasePool.Enter ();

            lock (gate) {
                wants_play = false;
                reported = MediaState.Paused;
                ObjC.SendVoid (player, Sel.Pause);
            }
        }

        protected override void OnStop ()
        {
            if (player == 0)
                return;

            using var pool = AutoreleasePool.Enter ();

            lock (gate) {
                wants_play = false;
                reported = MediaState.Stopped;
                ObjC.SendVoid (player, Sel.Pause);

                if (ready)
                    SeekTo (0);
            }
        }

        // AVPlayer's volume multiplies the signal.
        protected override void ApplySound ()
        {
            if (player == 0)
                return;

            using var pool = AutoreleasePool.Enter ();
            ObjC.SendVoid (player, Sel.SetVolume, Amplitude);
            ObjC.SendVoid (player, Sel.SetMuted, (byte) (Muted ? 1 : 0));
        }

        // Setting a rate also starts playback, so it waits for Play when not playing.
        protected override void ApplyRate ()
        {
            if (player == 0 || !wants_play)
                return;

            using var pool = AutoreleasePool.Enter ();
            ObjC.SendVoid (player, Sel.SetRate, Rate);
        }

        protected override void OnSinkChanged (IVideoSink? sink)
        {
            lock (gate) { }   // waits out a frame being written to the old one
        }

        protected override void OnFailed ()
        {
            if (player == 0)
                return;

            using var pool = AutoreleasePool.Enter ();
            wants_play = false;
            ObjC.SendVoid (player, Sel.Pause);
        }

        protected override void Dispose (bool disposing)
        {
            closing.Set ();
            pump?.Join ();

            if (player == 0)
                return;

            using var pool = AutoreleasePool.Enter ();
            ObjC.SendVoid (player, Sel.Pause);

            if (output != 0) {
                ObjC.SendVoid (item, Sel.RemoveOutput, output);
                ObjC.SendVoid (output, Sel.Release);
                output = 0;
            }

            ObjC.SendVoid (player, Sel.ReplaceCurrentItem, (nint) 0);
            ObjC.SendVoid (item, Sel.Release);
            ObjC.SendVoid (player, Sel.Release);
        }

        private void Pump ()
        {
            while (!closing.Wait (5)) {
                using var pool = AutoreleasePool.Enter ();

                lock (gate) {
                    PollState ();

                    if (output != 0)
                        DeliverFrame ();
                }
            }
        }

        // The frame thread reads what an observer would have been told.
        private void PollState ()
        {
            var status = (int) ObjC.Send (item, Sel.Status);

            if (status == ItemFailed) {
                if (reported != MediaState.Error) {
                    reported = MediaState.Error;
                    FailFrom (ObjC.Send (item, Sel.Error));
                }

                return;
            }

            if (status == ItemReady && !ready)
                OnReady ();

            if (!wants_play || reported == MediaState.Error)
                return;

            var control = (int) ObjC.Send (player, Sel.TimeControlStatus);

            if (ready && control != ControlPlaying && reported != MediaState.Playing)
                StartIfStuck (control);

            switch (control) {
                case ControlPlaying:
                    Tell (MediaState.Playing);
                    break;
                case ControlWaiting when reported == MediaState.Stopped:
                    Tell (MediaState.Opening);
                    break;
                case ControlPaused when ready && reported == MediaState.Playing:
                    // The player pauses itself at the end of the item; nothing else stops one we asked to play.
                    var at = ObjC.SendTime (player, Sel.CurrentTime).Seconds;
                    var length = ObjC.SendTime (item, Sel.Duration).Seconds;

                    if (!double.IsFinite (length) || at >= length - 0.1) {
                        wants_play = false;
                        Tell (MediaState.Ended);
                    }

                    break;
            }
        }

        // A play made before the item was ready, or just as a clip ended, has been seen not to take, leaving the player at
        // the start for good. A file has nothing to buffer, so one that is only waiting is made to go.
        private void StartIfStuck (int control)
        {
            if (Environment.TickCount64 - asked_to_play < 2000 || (control != ControlPaused && !Source.IsFile))
                return;

            asked_to_play = Environment.TickCount64;
            ObjC.SendVoid (player, Sel.PlayImmediatelyAtRate, Rate);
        }

        private void Tell (MediaState state)
        {
            if (reported == state)
                return;

            reported = state;
            Report (state);
        }

        private void FailFrom (nint error)
        {
            if (error == 0) {
                Fail (UnexplainedError, "AVFoundation could not play the source.");
                return;
            }

            var domain = ObjC.ToManaged (ObjC.Send (error, Sel.Domain));
            var code = (long) ObjC.Send (error, Sel.Code);
            var category = domain switch {
                "NSURLErrorDomain" => MediaError.Network,
                "AVFoundationErrorDomain" when code is -11828 or -11829 => MediaError.Unsupported,
                _ => UnexplainedError,
            };

            Fail (category, $"{domain} {code}: {ObjC.ToManaged (ObjC.Send (error, Sel.LocalizedDescription))}");
        }

        private void OnReady ()
        {
            var size = ObjC.SendSize (item, Sel.PresentationSize);
            var asset = ObjC.Send (item, Sel.Asset);

            // The synchronous track accessors are deprecated since macOS 15 in favour of a completion block; they still answer.
            var video = ObjC.Send (asset, Sel.TracksWithMediaType, ObjC.String ("vide"));

            if (ObjC.Send (video, Sel.Count) > 0) {
                var track = ObjC.Send (video, Sel.ObjectAtIndex, (nint) 0);

                // Without this, a codec the machine lacks plays its sound over no picture and reports no error.
                if (ObjC.SendBool (track, Sel.IsDecodable) == 0) {
                    reported = MediaState.Error;
                    Fail (MediaError.Unsupported, "This device cannot decode the source's video.");
                    return;
                }

                var turn = ObjC.SendTransform (track, Sel.PreferredTransform);
                quarter_turns = Math.Abs (turn.B) > 0.5 ? (turn.B > 0 ? 1 : 3) : turn.A < -0.5 ? 2 : 0;
            }

            if (size.Width > 0 && size.Height > 0) {
                // presentationSize is turned already; the buffers the output hands over are not.
                natural_size = new Size ((int) size.Width, (int) size.Height);

                var attributes = ObjC.Send (Class.NSMutableDictionary, Sel.Dictionary);
                Set (attributes, CoreVideo.PixelFormatTypeKey, CoreVideo.PixelFormat32Bgra);

                var fitted = VideoFrameLayout.Fit (natural_size, maximum);

                if (fitted != natural_size) {
                    var sideways = (quarter_turns & 1) != 0;
                    Set (attributes, CoreVideo.WidthKey, (uint) (sideways ? fitted.Height : fitted.Width));
                    Set (attributes, CoreVideo.HeightKey, (uint) (sideways ? fitted.Width : fitted.Height));
                }

                output = ObjC.Send (ObjC.Send (Class.AVPlayerItemVideoOutput, Sel.Alloc), Sel.InitWithPixelBufferAttributes, attributes);
                ObjC.SendVoid (item, Sel.AddOutput, output);
            }

            ready = true;
            Opened ();
        }

        private static void Set (nint dictionary, nint key, uint value) =>
            ObjC.SendVoid (dictionary, Sel.SetObjectForKey, ObjC.SendUInt (Class.NSNumber, Sel.NumberWithUnsignedInt, value), key);

        private unsafe void DeliverFrame ()
        {
            var time = ObjC.SendTime (item, Sel.CurrentTime);

            if (ObjC.SendBool (output, Sel.HasNewPixelBuffer, time) == 0)
                return;

            CMTime display;
            var buffer = ObjC.Send (output, Sel.CopyPixelBuffer, time, (nint) (&display));

            if (buffer == 0)
                return;

            if (CoreVideo.CVPixelBufferLockBaseAddress (buffer, 1 /* read only */) == 0) {
                var width = (int) CoreVideo.CVPixelBufferGetWidth (buffer);
                var height = (int) CoreVideo.CVPixelBufferGetHeight (buffer);
                var stride = (nint) CoreVideo.CVPixelBufferGetBytesPerRow (buffer);
                var data = CoreVideo.CVPixelBufferGetBaseAddress (buffer);

                if (Sink is { } target && data != 0) {
                    var sideways = (quarter_turns & 1) != 0;
                    var frame = target.Lock (sideways ? height : width, sideways ? width : height);
                    FrameCopy.Rotate (data, stride, width, height, frame.Pixels, frame.RowBytes, quarter_turns);
                    target.Publish ();
                }

                _ = CoreVideo.CVPixelBufferUnlockBaseAddress (buffer, 1);
            }

            CoreVideo.CFRelease (buffer);
        }
    }
}
