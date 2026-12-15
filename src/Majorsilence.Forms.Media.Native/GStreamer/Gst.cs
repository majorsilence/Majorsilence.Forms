using System;
using System.Runtime.InteropServices;

namespace Majorsilence.Forms.Media.GStreamer
{
    // The few GStreamer, GObject and GLib entry points playback needs, by their sonames. Calling them directly
    // rather than through bindings keeps the package free of dependencies, and reaches the mapped bytes of a buffer.
    internal static unsafe partial class Gst
    {
        private const string Core = "libgstreamer-1.0.so.0";
        private const string App = "libgstapp-1.0.so.0";
        private const string GObject = "libgobject-2.0.so.0";
        private const string GLib = "libglib-2.0.so.0";

        public const int StateNull = 1;
        public const int StatePaused = 3;
        public const int StatePlaying = 4;

        public const int FormatTime = 3;
        public const int SeekFlush = 1;
        public const int SeekAccurate = 2;
        public const int SeekTypeNone = 0;
        public const int SeekTypeSet = 1;

        public const uint MessageEos = 1u << 0;
        public const uint MessageError = 1u << 1;
        public const uint MessageBuffering = 1u << 5;
        public const uint MessageStateChanged = 1u << 6;
        public const uint MessageAsyncDone = 1u << 21;

        public const long SecondInNanoseconds = 1_000_000_000;

        [StructLayout (LayoutKind.Sequential)]
        public struct MiniObject
        {
            public nint Type;
            public int RefCount;
            public int LockState;
            public uint Flags;
            public nint Copy;
            public nint Dispose;
            public nint Free;
            public uint QDataCount;
            public nint QData;
        }

        [StructLayout (LayoutKind.Sequential)]
        public struct Message
        {
            public MiniObject Parent;
            public uint Type;
            public ulong Timestamp;
            public nint Source;
        }

        [StructLayout (LayoutKind.Sequential)]
        public struct Error
        {
            public uint Domain;
            public int Code;
            public nint Text;
        }

        [StructLayout (LayoutKind.Sequential)]
        public struct MapInfo
        {
            public nint Memory;
            public int Flags;
            public nint Data;
            public nint Size;
            public nint MaxSize;
            public fixed long Padding[8];   // user_data and reserved, at least as large as theirs
        }

        [StructLayout (LayoutKind.Sequential)]
        public struct Value
        {
            public nint Type;
            public long Data0;
            public long Data1;
        }

        [StructLayout (LayoutKind.Sequential)]
        public struct AppSinkCallbacks
        {
            public delegate* unmanaged<nint, nint, void> Eos;
            public delegate* unmanaged<nint, nint, int> NewPreroll;
            public delegate* unmanaged<nint, nint, int> NewSample;
            public fixed long Reserved[8];   // new_event, propose_allocation and padding
        }

        [LibraryImport (Core)]
        public static partial int gst_init_check (nint argc, nint argv, out nint error);

        [LibraryImport (Core, StringMarshalling = StringMarshalling.Utf8)]
        public static partial nint gst_element_factory_make (string factory, string? name);

        [LibraryImport (Core, StringMarshalling = StringMarshalling.Utf8)]
        public static partial nint gst_parse_bin_from_description (string description, int ghostUnlinkedPads, out nint error);

        [LibraryImport (Core, StringMarshalling = StringMarshalling.Utf8)]
        public static partial nint gst_bin_get_by_name (nint bin, string name);

        [LibraryImport (Core, StringMarshalling = StringMarshalling.Utf8)]
        public static partial void gst_util_set_object_arg (nint target, string name, string value);

        [LibraryImport (Core, StringMarshalling = StringMarshalling.Utf8)]
        public static partial nint gst_element_get_static_pad (nint element, string name);

        [LibraryImport (Core)]
        public static partial nint gst_pad_get_current_caps (nint pad);

        [LibraryImport (Core)]
        public static partial int gst_element_set_state (nint element, int state);

        [LibraryImport (Core)]
        public static partial nint gst_element_get_bus (nint element);

        [LibraryImport (Core)]
        public static partial void gst_bus_set_sync_handler (nint bus, delegate* unmanaged<nint, nint, nint, int> handler, nint data, nint notify);

        [LibraryImport (Core)]
        public static partial void gst_object_unref (nint instance);

        [LibraryImport (Core)]
        public static partial void gst_mini_object_unref (nint instance);

        [LibraryImport (Core)]
        public static partial void gst_message_parse_error (nint message, out nint error, out nint debug);

        [LibraryImport (Core)]
        public static partial void gst_message_parse_state_changed (nint message, out int old, out int current, out int pending);

        [LibraryImport (Core)]
        public static partial void gst_message_parse_buffering (nint message, out int percent);

        [LibraryImport (Core)]
        public static partial uint gst_resource_error_quark ();

        [LibraryImport (Core)]
        public static partial uint gst_stream_error_quark ();

        [LibraryImport (Core)]
        public static partial int gst_element_query_position (nint element, int format, out long value);

        [LibraryImport (Core)]
        public static partial int gst_element_query_duration (nint element, int format, out long value);

        [LibraryImport (Core)]
        public static partial int gst_element_seek (nint element, double rate, int format, int flags, int startType, long start, int stopType, long stop);

        [LibraryImport (Core)]
        public static partial nint gst_sample_get_caps (nint sample);

        [LibraryImport (Core)]
        public static partial nint gst_sample_get_buffer (nint sample);

        [LibraryImport (Core)]
        public static partial nint gst_caps_get_structure (nint caps, uint index);

        [LibraryImport (Core, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int gst_structure_get_int (nint structure, string field, out int value);

        [LibraryImport (Core, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int gst_structure_get_fraction (nint structure, string field, out int numerator, out int denominator);

        [LibraryImport (Core)]
        public static partial int gst_buffer_map (nint buffer, out MapInfo info, int flags);

        [LibraryImport (Core)]
        public static partial void gst_buffer_unmap (nint buffer, ref MapInfo info);

        [LibraryImport (App)]
        public static partial void gst_app_sink_set_callbacks (nint sink, ref AppSinkCallbacks callbacks, nint data, nint notify);

        [LibraryImport (App)]
        public static partial nint gst_app_sink_pull_preroll (nint sink);

        [LibraryImport (App)]
        public static partial nint gst_app_sink_pull_sample (nint sink);

        [LibraryImport (GObject)]
        public static partial nint g_object_get_type ();

        [LibraryImport (GObject)]
        public static partial nint g_value_init (ref Value value, nint type);

        [LibraryImport (GObject)]
        public static partial void g_value_set_object (ref Value value, nint instance);

        [LibraryImport (GObject)]
        public static partial void g_value_unset (ref Value value);

        [LibraryImport (GObject, StringMarshalling = StringMarshalling.Utf8)]
        public static partial void g_object_set_property (nint target, string name, ref Value value);

        [LibraryImport (GLib)]
        public static partial void g_error_free (nint error);

        [LibraryImport (GLib)]
        public static partial void g_free (nint memory);

        public static void SetElement (nint target, string property, nint element)
        {
            var value = default (Value);
            _ = g_value_init (ref value, g_object_get_type ());
            g_value_set_object (ref value, element);   // takes a reference, which also sinks a floating one
            g_object_set_property (target, property, ref value);
            g_value_unset (ref value);
        }
    }
}
