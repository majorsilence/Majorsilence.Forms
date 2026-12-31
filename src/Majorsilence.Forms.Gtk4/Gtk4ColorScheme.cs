using System;
using System.Runtime.InteropServices;
using Majorsilence.Forms.Backends;

namespace Majorsilence.Forms.Gtk4
{
    /// <summary>
    /// The desktop's light or dark preference, for <see cref="Gtk4PlatformBackend"/>'s <see cref="IColorSchemeSource"/>.
    /// </summary>
    /// <remarks>
    /// Read from the XDG desktop portal's <c>org.freedesktop.appearance color-scheme</c>, which GNOME, KDE and the other
    /// desktops all answer whatever GTK version is installed. GTK's own <c>gtk-interface-color-scheme</c> says the same,
    /// but only from 4.20; it is the fallback for a session with no portal, Windows and macOS. Before 4.20 the fallback
    /// is <c>gtk-application-prefer-dark-theme</c>, which a desktop can set in GTK's settings.ini (KDE does).
    /// </remarks>
    internal sealed partial class Gtk4ColorScheme : IDisposable
    {
        private const string PortalName = "org.freedesktop.portal.Desktop";
        private const string PortalPath = "/org/freedesktop/portal/desktop";
        private const string PortalInterface = "org.freedesktop.portal.Settings";
        private const string AppearanceNamespace = "org.freedesktop.appearance";
        private const string ColorSchemeKey = "color-scheme";

        // The first read is synchronous, so that a theme chosen at startup is right the first time. A portal that is
        // installed but hung must not hold the application up for D-Bus's default 25 seconds.
        private const int PortalTimeoutMilliseconds = 1000;

        private Gio.DBusConnection? _bus;
        private GCHandle _callback;   // GIO holds the callback until the subscription is removed
        private uint _subscription;
        private global::Gtk.Settings? _settings;
        private bool? _portal;

        /// <summary>Reads the preference and starts listening for changes. Call it on the UI thread, with GTK initialized.</summary>
        public Gtk4ColorScheme ()
        {
            if (OperatingSystem.IsLinux () || OperatingSystem.IsFreeBSD ())
                ConnectPortal ();

            _settings = global::Gtk.Settings.GetDefault ();
            if (_settings is not null)
                _settings.OnNotify += OnSettingsNotify;

            IsDark = Read ();
        }

        /// <summary>Gets whether the desktop currently prefers dark.</summary>
        public bool IsDark { get; private set; }

        /// <summary>Raised from the GLib main loop when <see cref="IsDark"/> changes.</summary>
        public event Action? Changed;

        private void ConnectPortal ()
        {
            try {
                _bus = Gio.DBusConnection.Get (Gio.BusType.Session);
                // The shared session connection ends the process when the bus goes away unless told otherwise.
                _bus.SetExitOnClose (false);

                // Listening before reading, so that a change between the two is not missed. The match is on the portal's
                // name, so this also covers one that starts later.
                SignalCallback callback = OnPortalSettingChanged;
                _callback = GCHandle.Alloc (callback);
                _subscription = SignalSubscribe (_bus.Handle.DangerousGetHandle (), PortalName, PortalInterface, "SettingChanged",
                    PortalPath, AppearanceNamespace, 0, callback, IntPtr.Zero, IntPtr.Zero);

                // Read, and not the newer ReadOne, which portals before version 2 lack.
                using var arguments = GLib.Variant.NewTuple (new[] { GLib.Variant.NewString (AppearanceNamespace), GLib.Variant.NewString (ColorSchemeKey) });
                using var reply = _bus.CallSync (PortalName, PortalPath, PortalInterface, "Read", arguments, null,
                    Gio.DBusCallFlags.None, PortalTimeoutMilliseconds, null);
                _portal = ParseColorScheme (reply.GetChildValue (0));
            } catch (Exception) {
                // No session bus, no portal, or one with no appearance setting: GTK's own settings answer instead.
            }
        }

        /// <summary>
        /// What a portal <c>color-scheme</c> value asks for: 1 is dark, 2 light and 0 no preference, which is light. Null for a value
        /// of another type. <c>Read</c> wraps the value in two variants and the change signal in one.
        /// </summary>
        internal static bool? ParseColorScheme (GLib.Variant value)
        {
            while (value.GetTypeString () == "v")
                value = value.GetVariant ();

            return value.GetTypeString () == "u" ? value.GetUint32 () == 1 : null;
        }

        private void OnPortalSettingChanged (IntPtr connection, IntPtr sender, IntPtr path, IntPtr interfaceName,
            IntPtr signal, IntPtr parameters, IntPtr userData)
        {
            // An exception cannot unwind through GIO, which called this. There is nothing of the application's to report:
            // Changed only queues its handlers.
            try {
                using var arguments = new GLib.Variant (GLib.Internal.VariantOwnedHandle.FromUnowned (parameters));

                // (namespace, key, value); the subscription already matched the namespace.
                if (arguments.GetTypeString () != "(ssv)" || arguments.GetChildValue (1).GetString (out _) != ColorSchemeKey)
                    return;

                _portal = ParseColorScheme (arguments.GetChildValue (2)) ?? _portal;
                Update ();
            } catch (Exception) {
                // Keep the last value.
            }
        }

        private void OnSettingsNotify (GObject.Object sender, GObject.Object.NotifySignalArgs args) => Update ();

        private void Update ()
        {
            var dark = Read ();
            if (dark == IsDark)
                return;

            IsDark = dark;
            Changed?.Invoke ();
        }

        private bool Read ()
        {
            if (_portal is { } portal)
                return portal;

            if (_settings is null)
                return false;

            // Reading a property this GTK does not have would only log a critical warning.
            if (global::Gtk.Functions.CheckVersion (4, 20, 0) is null) {
                var scheme = _settings.GtkInterfaceColorScheme;
                if (scheme != global::Gtk.InterfaceColorScheme.Unsupported)
                    return scheme == global::Gtk.InterfaceColorScheme.Dark;
            }

            return _settings.GtkApplicationPreferDarkTheme;
        }

        /// <summary>Stops listening.</summary>
        public void Dispose ()
        {
            if (_subscription != 0) {
                _bus?.SignalUnsubscribe (_subscription);
                _subscription = 0;
            }

            if (_callback.IsAllocated)
                _callback.Free ();

            if (_settings is not null) {
                _settings.OnNotify -= OnSettingsNotify;
                _settings = null;
            }
        }

        // Declared here because gir.core 0.8.1's DBusConnection.SignalSubscribe ends the process on the first signal: its
        // callback takes the parameters as a SafeHandle, which the runtime cannot marshal from native code.
        [UnmanagedFunctionPointer (CallingConvention.Cdecl)]
        private delegate void SignalCallback (IntPtr connection, IntPtr sender, IntPtr path, IntPtr interfaceName,
            IntPtr signal, IntPtr parameters, IntPtr userData);

        [LibraryImport ("libgio-2.0.so.0", EntryPoint = "g_dbus_connection_signal_subscribe", StringMarshalling = StringMarshalling.Utf8)]
        private static partial uint SignalSubscribe (IntPtr connection, string sender, string interfaceName, string member,
            string objectPath, string arg0, uint flags, SignalCallback callback, IntPtr userData, IntPtr userDataFree);
    }
}
