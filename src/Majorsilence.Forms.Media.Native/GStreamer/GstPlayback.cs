using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Majorsilence.Forms.Media.GStreamer
{
    // One playbin. Its video sink is a small bin: turn the picture as the recording asks, convert and scale to
    // what the sink takes, and hand each frame to an appsink. Messages arrive on GStreamer's own threads through
    // the bus's sync handler and frames through appsink callbacks, so no thread or main loop is needed here.
    internal sealed unsafe class GstPlayback : MediaPlayback
    {
        private readonly object frame_gate = new ();
        private readonly TimeSpan open_timeout;
        private GCHandle self;
        private nint pipeline;
        private nint flip;
        private nint sink;
        private nint bus;
        private bool prerolled;
        private volatile bool wants_play;
        private TimeSpan last_position;
        private TimeSpan? duration;
        private Size natural_size;

        public static string? Probe ()
        {
            if (Gst.gst_init_check (0, 0, out var error) == 0) {
                if (error != 0)
                    Gst.g_error_free (error);

                return "GStreamer did not start.";
            }

            var playbin = Gst.gst_element_factory_make ("playbin", null);

            if (playbin == 0)
                return "GStreamer has no playbin: install the base plugins.";

            Gst.gst_object_unref (playbin);
            return null;
        }

        public GstPlayback (Uri source, TimeSpan openTimeout, Size maximumFrameSize, string? audioSink) : base (source)
        {
            open_timeout = openTimeout;

            if (FailIfMissing ())
                return;

            self = GCHandle.Alloc (this);
            pipeline = Gst.gst_element_factory_make ("playbin", null);

            // To RGB before turning: an untagged recording's colour matrix is guessed from its height, which a quarter
            // turn changes. Pixel aspect 1/1 makes the scaler undo anamorphic sources; the ranges are the frame cap.
            var description = "videoconvert ! video/x-raw,format=BGRx ! videoflip name=flip method=automatic ! videoscale ! "
                + $"appsink name=frames caps=\"video/x-raw,format=BGRx,pixel-aspect-ratio=1/1,width=[1,{Math.Max (1, maximumFrameSize.Width)}],height=[1,{Math.Max (1, maximumFrameSize.Height)}]\"";
            var video = Gst.gst_parse_bin_from_description (description, 1, out var error);

            if (pipeline == 0 || video == 0 || error != 0) {
                if (error != 0)
                    Gst.g_error_free (error);

                FailNow (MediaError.Other, "GStreamer is missing elements: install the base and good plugins.");
                return;
            }

            flip = Gst.gst_bin_get_by_name (video, "flip");
            sink = Gst.gst_bin_get_by_name (video, "frames");

            // Without native-video, playsink converts and scales to suit the sink before the bin sees the picture,
            // which loses its natural size. The bin does both itself.
            Gst.gst_util_set_object_arg (pipeline, "flags", "video+audio+text+soft-volume+native-video+deinterlace");

            var callbacks = new Gst.AppSinkCallbacks { NewPreroll = &OnPreroll, NewSample = &OnSample };
            Gst.gst_app_sink_set_callbacks (sink, ref callbacks, GCHandle.ToIntPtr (self), 0);
            Gst.SetElement (pipeline, "video-sink", video);

            if (audioSink is not null) {
                var audio = Gst.gst_parse_bin_from_description (audioSink, 1, out _);

                if (audio != 0)
                    Gst.SetElement (pipeline, "audio-sink", audio);
            }

            // Keeps voices at their own pitch at other rates; without the plugin they rise and fall with it.
            var tempo = Gst.gst_element_factory_make ("scaletempo", null);

            if (tempo != 0)
                Gst.SetElement (pipeline, "audio-filter", tempo);

            bus = Gst.gst_element_get_bus (pipeline);
            Gst.gst_bus_set_sync_handler (bus, &OnMessage, GCHandle.ToIntPtr (self), 0);

            Gst.gst_util_set_object_arg (pipeline, "uri", source.AbsoluteUri);

            BeginOpening (open_timeout);
            _ = Gst.gst_element_set_state (pipeline, Gst.StatePaused);   // reads the headers and the first frame
        }

        protected override void OnPlay (bool restart)
        {
            if (pipeline == 0)
                return;

            if (restart) {
                _ = Gst.gst_element_set_state (pipeline, Gst.StatePaused);
                SeekTo (TimeSpan.Zero);
            }

            wants_play = true;

            if (!prerolled)
                Report (MediaState.Opening);

            _ = Gst.gst_element_set_state (pipeline, Gst.StatePlaying);
        }

        protected override void OnPause ()
        {
            wants_play = false;

            if (pipeline != 0)
                _ = Gst.gst_element_set_state (pipeline, Gst.StatePaused);
        }

        protected override void OnStop ()
        {
            wants_play = false;
            last_position = TimeSpan.Zero;

            if (pipeline == 0)
                return;

            _ = Gst.gst_element_set_state (pipeline, Gst.StatePaused);

            if (prerolled)
                SeekTo (TimeSpan.Zero);
        }

        protected override void Seek (TimeSpan position) => SeekTo (position);

        private void SeekTo (TimeSpan position)
        {
            last_position = position;
            _ = Gst.gst_element_seek (pipeline, Rate, Gst.FormatTime, Gst.SeekFlush | Gst.SeekAccurate,
                Gst.SeekTypeSet, position.Ticks * 100, Gst.SeekTypeNone, -1);
        }

        protected override TimeSpan GetPosition ()
        {
            // The query fails for a moment during a seek, when the last answer is the best one.
            if (pipeline != 0 && Gst.gst_element_query_position (pipeline, Gst.FormatTime, out var nanoseconds) != 0 && nanoseconds >= 0)
                last_position = TimeSpan.FromTicks (nanoseconds / 100);

            return last_position;
        }

        protected override TimeSpan? GetDuration ()
        {
            if (pipeline != 0 && Gst.gst_element_query_duration (pipeline, Gst.FormatTime, out var nanoseconds) != 0 && nanoseconds > 0)
                duration = TimeSpan.FromTicks (nanoseconds / 100);

            return duration;
        }

        protected override Size? GetVideoSize ()
        {
            if (!natural_size.IsEmpty || flip == 0)
                return natural_size.IsEmpty ? null : natural_size;

            // What leaves the flip: turned, and not yet scaled down.
            var pad = Gst.gst_element_get_static_pad (flip, "src");
            var caps = Gst.gst_pad_get_current_caps (pad);
            Gst.gst_object_unref (pad);

            if (caps == 0)
                return null;

            var structure = Gst.gst_caps_get_structure (caps, 0);

            if (Gst.gst_structure_get_int (structure, "width", out var width) != 0 && Gst.gst_structure_get_int (structure, "height", out var height) != 0) {
                if (Gst.gst_structure_get_fraction (structure, "pixel-aspect-ratio", out var across, out var down) != 0 && down > 0)
                    width = (int) Math.Round (width * (double) across / down);

                natural_size = new Size (width, height);
            }

            Gst.gst_mini_object_unref (caps);
            return natural_size.IsEmpty ? null : natural_size;
        }

        // playbin's volume multiplies the signal.
        protected override void ApplySound ()
        {
            if (pipeline == 0)
                return;

            Gst.gst_util_set_object_arg (pipeline, "volume", Amplitude.ToString (System.Globalization.CultureInfo.InvariantCulture));
            Gst.gst_util_set_object_arg (pipeline, "mute", Muted ? "true" : "false");
        }

        // A rate is a property of a seek, which needs a prerolled pipeline; OnPrerolled covers the other case.
        protected override void ApplyRate ()
        {
            if (prerolled)
                SeekTo (GetPosition ());
        }

        protected override void OnSinkChanged (IVideoSink? sink)
        {
            lock (frame_gate) { }   // waits out a frame being written to the old one
        }

        protected override void OnFailed ()
        {
            wants_play = false;

            if (pipeline != 0)
                _ = Gst.gst_element_set_state (pipeline, Gst.StateNull);
        }

        protected override void Dispose (bool disposing)
        {
            if (bus != 0)
                Gst.gst_bus_set_sync_handler (bus, null, 0, 0);

            // Returns once the streaming threads have stopped, after which no callback runs.
            if (pipeline != 0)
                _ = Gst.gst_element_set_state (pipeline, Gst.StateNull);

            foreach (var instance in new[] { flip, sink, bus, pipeline })
                if (instance != 0)
                    Gst.gst_object_unref (instance);

            flip = sink = bus = pipeline = 0;

            if (self.IsAllocated)
                self.Free ();
        }

        private void OnPrerolled ()
        {
            if (IsDisposed || prerolled)
                return;

            prerolled = true;
            Opened ();

            if (Rate != 1f)
                SeekTo (TimeSpan.Zero);
        }

        private void OnBuffering (int percent)
        {
            if (IsDisposed || pipeline == 0 || !wants_play)
                return;

            _ = Gst.gst_element_set_state (pipeline, percent < 100 ? Gst.StatePaused : Gst.StatePlaying);
        }

        [UnmanagedCallersOnly]
        private static int OnMessage (nint bus, nint message, nint data)
        {
            const int Drop = 0;

            if (GCHandle.FromIntPtr (data).Target is not GstPlayback playback)
                return Drop;

            var header = (Gst.Message*) message;

            switch (header->Type) {
                case Gst.MessageEos:
                    playback.wants_play = false;
                    playback.Report (MediaState.Ended);
                    break;

                case Gst.MessageError:
                    playback.OnError (message);
                    break;

                case Gst.MessageAsyncDone:
                    Application.RunOnUIThread (playback.OnPrerolled);
                    break;

                case Gst.MessageStateChanged when header->Source == playback.pipeline:
                    Gst.gst_message_parse_state_changed (message, out _, out var current, out var pending);

                    if (current == Gst.StatePlaying && pending == 0 && playback.wants_play)
                        playback.Report (MediaState.Playing);

                    break;

                case Gst.MessageBuffering:
                    Gst.gst_message_parse_buffering (message, out var percent);
                    Application.RunOnUIThread (() => playback.OnBuffering (percent));
                    break;
            }

            Gst.gst_mini_object_unref (message);   // dropping a message means owning it
            return Drop;
        }

        private void OnError (nint message)
        {
            Gst.gst_message_parse_error (message, out var error, out var debug);
            var category = UnexplainedError;
            var text = "GStreamer could not play the source.";

            if (error != 0) {
                var details = (Gst.Error*) error;
                text = Marshal.PtrToStringUTF8 (details->Text) ?? text;

                if (details->Domain == Gst.gst_resource_error_quark ())
                    category = Source.IsFile ? (details->Code == 3 ? MediaError.NotFound : MediaError.Other) : MediaError.Network;
                else if (details->Domain == Gst.gst_stream_error_quark ())
                    category = details->Code == 7 ? MediaError.Decode : MediaError.Unsupported;

                Gst.g_error_free (error);
            }

            if (debug != 0)
                Gst.g_free (debug);

            Fail (category, text);
        }

        [UnmanagedCallersOnly]
        private static int OnPreroll (nint appsink, nint data)
        {
            if (GCHandle.FromIntPtr (data).Target is GstPlayback playback)
                playback.Deliver (Gst.gst_app_sink_pull_preroll (appsink));

            return 0;   // GST_FLOW_OK
        }

        [UnmanagedCallersOnly]
        private static int OnSample (nint appsink, nint data)
        {
            if (GCHandle.FromIntPtr (data).Target is GstPlayback playback)
                playback.Deliver (Gst.gst_app_sink_pull_sample (appsink));

            return 0;
        }

        private void Deliver (nint sample)
        {
            if (sample == 0)
                return;

            var structure = Gst.gst_caps_get_structure (Gst.gst_sample_get_caps (sample), 0);
            var buffer = Gst.gst_sample_get_buffer (sample);

            if (Gst.gst_structure_get_int (structure, "width", out var width) != 0
                && Gst.gst_structure_get_int (structure, "height", out var height) != 0
                && Gst.gst_buffer_map (buffer, out var map, 1 /* read */) != 0) {
                lock (frame_gate) {
                    var row = width * 4;
                    var stride = height > 0 ? (int) (map.Size / height) : 0;

                    if (Sink is { } target && stride >= row) {
                        var frame = target.Lock (width, height);

                        for (var y = 0; y < height; y++)
                            Buffer.MemoryCopy ((void*) (map.Data + y * (nint) stride), (void*) (frame.Pixels + y * (nint) frame.RowBytes), row, row);

                        target.Publish ();
                    }
                }

                Gst.gst_buffer_unmap (buffer, ref map);
            }

            Gst.gst_mini_object_unref (sample);
        }
    }
}
