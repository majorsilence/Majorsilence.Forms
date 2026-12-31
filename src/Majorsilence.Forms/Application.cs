using System.ComponentModel;
using System.Reflection;
using Majorsilence.Forms.Backends;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Provides static methods and properties to manage an application, such as methods to start and stop an application.
    /// </summary>
    public static partial class Application
    {
        private static CancellationTokenSource? _mainLoopCancellationTokenSource;
        private static bool is_exiting;
        private static FormCollection? open_forms;
        private static string? startup_path;

        /// <summary>
        /// This is the top level active menu, if any.
        /// </summary>
        internal static MenuBase? ActiveMenu { get; set; }

        /// <summary>
        /// This is the open popup window, like the ComboBox dropdown, if any.
        /// </summary>
        internal static PopupWindow? ActivePopupWindow { get; set; }

        /// <summary>
        /// A window deactivated. Menus/popups must close when focus leaves our app, but NOT when the
        /// deactivation is merely the side effect of one of our own popups (or a nested submenu)
        /// stealing focus as it opens. We cannot know synchronously which window is gaining focus.
        ///
        /// This used to be decided with an activation-generation counter: schedule a close, cancel it
        /// if any of our own windows activated between scheduling and running. That assumed the
        /// parent's Deactivated always arrives before the popup's own Activated -- empirically false:
        /// logging real clicks (Linux, Avalonia, Mutter/XWayland) showed the popup's Activated
        /// consistently arriving BEFORE its parent's Deactivated, sometimes by 20-30ms. Since nothing
        /// else activates afterward, the counter never moved between scheduling and running, and the
        /// close always won -- the drop down flashed open and closed on every click, not intermittently.
        ///
        /// Fixed by checking current state instead of a before/after delta: <see cref="WindowBase.IsActive"/>
        /// on <see cref="ActivePopupWindow"/> reflects reality at the moment we ask, however the
        /// activate/deactivate pair for this transition happened to interleave. A synchronous check
        /// covers the (observed, common) case where the popup is already active; the posted fallback
        /// re-checks the same thing one tick later, for the reverse ordering.
        /// </summary>
        internal static void ScheduleClosePopupsOnDeactivate ()
        {
            if (ActiveMenu == null && ActivePopupWindow == null)
                return;

            if (ActivePopupWindow?.IsActive == true || IsMenuPopupActive (ActiveMenu))
                return;

            Backends.Platform.Backend.Post (() => {
                if (ActivePopupWindow?.IsActive != true && !IsMenuPopupActive (ActiveMenu))
                    ClosePopups (reason: ToolStripDropDownCloseReason.AppFocusChange);
            });
        }

        // Whether focus is still inside the open menu: any drop-down in its chain, not only the newest. Popups
        // activate (to receive clicks), and ActivePopupWindow is the most recently shown one -- an open
        // SUBMENU. Clicking back on its PARENT drop-down (pressing "Customers" while its submenu is showing)
        // moves activation from the submenu to the parent, which read as the application losing focus: the
        // menu closed under the click and left the submenu floating on its own. Upstream keeps both open.
        private static bool IsMenuPopupActive (MenuBase? menu)
        {
            if (menu is null)
                return false;

            if (menu is MenuDropDown { IsPopupActive: true })
                return true;

            foreach (var item in menu.Items)
                if (item.OpenDropDown is { } open && IsMenuPopupActive (open))
                    return true;

            return false;
        }

        /// <summary>
        /// Hides any open popups.
        /// </summary>
        /// <remarks>
        /// <paramref name="reason"/> is what a context menu's <c>Closing</c>/<c>Closed</c> report. The
        /// default is a click elsewhere in the application, the commonest caller (Control.RaiseMouseDown);
        /// focus leaving the app and an item click name theirs (TSM-21). A context menu whose
        /// <c>Closing</c> was cancelled is still on screen, and its popup is the active one, so it is
        /// left alone.
        /// A popup opened from another popup (a submenu) takes that one with it, up to
        /// <paramref name="pressed"/>, the window a click landed in: a click in a popup is not outside it.
        /// </remarks>
        internal static void ClosePopups (bool closeMenus = true, bool closePopups = true,
            ToolStripDropDownCloseReason reason = ToolStripDropDownCloseReason.AppClicked, WindowBase? pressed = null)
        {
            // Published for the length of the call, for an owner that is not a menu (a Ribbon) and so
            // is not told why through ActiveMenu: it learns that its drop-down closed from the popup
            // hiding, and reads the reason here.
            var outer_reason = ClosePopupsReason;
            ClosePopupsReason = reason;

            try {
                ClosePopupsCore (closeMenus, closePopups, reason, pressed);
            } finally {
                ClosePopupsReason = outer_reason;
            }
        }

        /// <summary>Why <see cref="ClosePopups"/> is closing the popups, while it is doing so; otherwise null.</summary>
        internal static ToolStripDropDownCloseReason? ClosePopupsReason { get; private set; }

        private static void ClosePopupsCore (bool closeMenus, bool closePopups, ToolStripDropDownCloseReason reason, WindowBase? pressed)
        {
            if (closeMenus) {
                (ActiveMenu as ContextMenu)?.SetCloseReason (reason);

                // A press back on the open item's strip is what moved focus here; its click must close the
                // drop-down rather than open it again (#737).
                if (reason == ToolStripDropDownCloseReason.AppFocusChange)
                    ActiveMenu?.NoteFocusDismissal ();

                ActiveMenu?.Deactivate ();
            }

            if (closePopups && ActiveMenu is not ContextMenu { IsShownMenu: true })
                CloseActivePopupChain (pressed);
        }

        // Hides the newest popup and those it was opened from. A menu bar or a context menu closes its drop-downs
        // itself, but the drop-down of a ribbon has no ActiveMenu: hiding only the newest closed the submenu and left
        // the drop-down it belonged to on screen, where no desktop window is deactivated to close it (a browser).
        private static void CloseActivePopupChain (WindowBase? pressed)
        {
            var popup = ActivePopupWindow;

            // Bounded, as PopupWindow.OwnerWindow is.
            for (var hops = 0; popup is not null && !ReferenceEquals (popup, pressed) && hops < 64; hops++) {
                popup.Hide ();
                popup = OpenAncestor (popup);
            }
        }

        // Closes what is open from the popup that this one is about to open from: a submenu, when a combo box hosted
        // in the same drop-down opens its list. Only one chain of popups is tracked, so the submenu was left on
        // screen with nothing to close it. The popups of an active menu are the menu's to close, and it does.
        internal static void ClosePopupsBeside (PopupWindow opening)
        {
            if (ActiveMenu is not null || opening.ParentWindow is not PopupWindow parent)
                return;

            var popup = ActivePopupWindow;

            for (var hops = 0; popup is not null && hops < 64; hops++) {
                if (ReferenceEquals (popup, opening))
                    return;

                if (ReferenceEquals (popup, parent)) {
                    // Through its item, which otherwise still says its submenu is open and is drawn so. Over
                    // copies: DropDownClosed runs in here, and its handler may change the menu.
                    foreach (var control in parent.Controls.ToArray ())
                        if (control is MenuDropDown drop_down) {
                            foreach (var item in drop_down.Items.ToArray ())
                                if (item.IsDropDownOpened)
                                    item.HideDropDown ();

                            drop_down.Invalidate ();
                        }

                    CloseActivePopupChain (parent);
                    return;
                }

                popup = popup.ParentWindow as PopupWindow;
            }
        }

        // What takes over as the active popup when this one goes: the nearest popup it was opened from that stays
        // on screen. Without it, a submenu that closed by itself left its drop-down with nothing to close it.
        internal static void ForgetActivePopup (WindowBase window)
        {
            if (ActivePopupWindow == window)
                ActivePopupWindow = OpenAncestor (window);
        }

        // A popup being closed still reads Visible while it takes the popups opened from it along, so it is asked
        // for that too: it stayed registered as the active popup after it was gone.
        private static PopupWindow? OpenAncestor (WindowBase window)
        {
            var popup = (window as PopupWindow)?.ParentWindow as PopupWindow;

            for (var hops = 0; popup is not null && hops < 64; hops++) {
                if (popup.Visible && !popup.IsBackendClosing)
                    return popup;

                popup = popup.ParentWindow as PopupWindow;
            }

            return null;
        }

        /// <summary>
        /// Embedded (non-top-level) surfaces that aren't in <see cref="OpenForms"/> but still need theme
        /// change notifications — e.g. a <see cref="HostedSurface"/> hosted inside Avalonia/Uno.
        /// </summary>
        internal static readonly System.Collections.Generic.List<HostedSurface> EmbeddedSurfaces = new ();

        /// <summary>
        /// Raises the OnThemeChanged event for all open forms and embedded surfaces. Runs *after* the
        /// Theme.ThemeChanged broadcast (see <see cref="Theme"/>), so every ControlStyle's cached colors
        /// are already refreshed before anything repaints — important for backends that repaint
        /// synchronously on Invalidate (e.g. Uno).
        /// </summary>
        internal static void DoThemeChanged ()
        {
            foreach (var form in OpenForms)
                form.OnThemeChanged (EventArgs.Empty);

            foreach (var surface in EmbeddedSurfaces.ToArray ())
                surface.OnThemeChanged (EventArgs.Empty);
        }

        /// <summary>
        /// Enables visual styles for the application. No-op in Majorsilence.Forms.
        /// </summary>
        public static void EnableVisualStyles () { }

        /// <summary>
        /// Sets compatible text rendering default. No-op in Majorsilence.Forms.
        /// </summary>
        public static void SetCompatibleTextRenderingDefault (bool defaultValue) { }

        /// <summary>
        /// Sets the high DPI mode for the application. No-op in Majorsilence.Forms (the platform backend handles DPI automatically).
        /// </summary>
        public static bool SetHighDpiMode (HighDpiMode highDpiMode) => true;

        /// <summary>
        /// Sets the ambient default font every control without an explicit Font inherits.
        /// </summary>
        /// <remarks>
        /// WinForms requires this before the first window is created and throws otherwise; here it is
        /// simply applied from the point it is called, so controls already created keep resolving to
        /// whatever the default was when they were measured. Passing null restores the platform default.
        /// </remarks>
        public static void SetDefaultFont (Majorsilence.Forms.Drawing.Font font)
            => SystemFonts.SetDefaultFont (font);

        private static double? ui_scale;

        /// <summary>
        /// An extra zoom factor applied to the whole UI, on top of the display's own scale factor.
        /// Defaults to 1.0 (no change).
        /// </summary>
        /// <remarks>
        /// This is the same machinery HiDPI already uses, just with a factor you choose instead of one
        /// the display reports: it multiplies <c>WindowBase.Scaling</c>, so every logical unit that
        /// goes through <c>LogicalToDeviceUnits</c> -- font sizes, paddings, control sizes, glyphs --
        /// grows together. Nothing about font sizes or designer coordinates changes, so layout
        /// arithmetic that a designer computed still holds; only the number of device pixels each
        /// logical unit turns into does.
        ///
        /// It exists because display scaling does not cover every case. A large, dense monitor that the
        /// OS reports at scale 1.0 renders WinForms' classic 8.25pt default font at its true, very small
        /// physical size, and no amount of DPI *detection* helps -- the OS is saying this is not a HiDPI
        /// display. This is the knob for that.
        ///
        /// Deliberately does not affect <c>WindowBase.DesktopScaling</c>, which stays the real display
        /// factor: <c>Control.PointToScreen</c> converts through <c>DesktopScaling / Scaling</c>, so
        /// leaving it alone makes that ratio compensate for the zoom automatically and screen
        /// coordinates keep round-tripping.
        ///
        /// The environment variable <c>MAJORSILENCE_UI_SCALE</c> seeds the initial value, so a scale can
        /// be tried against an app without rebuilding it. An explicit assignment overrides it.
        ///
        /// Caveat: anything that hardcodes pixel sizes instead of converting through
        /// <c>LogicalToDeviceUnits</c> will not grow with the rest, so a scale far from 1.0 can show up
        /// such spots.
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException">The value is not greater than zero.</exception>
        public static double UiScale {
            get => ui_scale ??= ReadUiScaleFromEnvironment ();
            set {
                Guard.ThrowIfLessThanOrEqual (value, 0);

                if (ui_scale == value)
                    return;

                ui_scale = value;

                // Every cached size in every open window was computed against the old factor.
                foreach (var form in OpenForms.ToArray ()) {
                    form.CheckDpiChanged ();
                    form.PerformLayout ();
                    form.Invalidate ();
                }
            }
        }

        private static double ReadUiScaleFromEnvironment ()
            => double.TryParse (Environment.GetEnvironmentVariable ("MAJORSILENCE_UI_SCALE"),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var scale) && scale > 0
                ? scale
                : 1.0;

        /// <summary>
        /// Exits the application.
        /// </summary>
        public static void Exit () => Exit (null);

        /// <summary>Exits the application, giving handlers a chance to cancel.</summary>
        /// <remarks>The Cancel flag is honoured: if a handler sets it before this is called, the
        /// shutdown does not happen. That is the point of the overload.</remarks>
        public static void Exit (CancelEventArgs? e)
        {
            if (e?.Cancel == true)
                return;

            is_exiting = true;

            // Close the open forms first, as upstream does: Exit walks OpenForms raising FormClosing
            // (which a handler may cancel) and then FormClosed, so a form's "save your work?" prompt
            // and its cleanup both run. This used to cancel the loop and leave every form unclosed, so
            // an application shut down by Exit () ran none of that.
            //
            // Over a copy, because closing mutates OpenForms.
            // ApplicationExitCall, not UserClosing: the "minimise to tray unless the app is really
            // exiting" pattern reads CloseReason to tell those apart.
            foreach (var form in OpenForms.Cast<Form> ().ToArray ())
                form.PendingCloseReason = CloseReason.ApplicationExitCall;

            foreach (var form in OpenForms.Cast<Form> ().ToArray ()) {
                var closing = new CancelEventArgs ();
                form.RaiseClosing (closing);

                if (closing.Cancel) {
                    is_exiting = false;

                    foreach (var form2 in OpenForms.Cast<Form> ().ToArray ())
                        form2.PendingCloseReason = CloseReason.UserClosing;

                    return;
                }
            }

            foreach (var form in OpenForms.Cast<Form> ().ToArray ())
                form.Close ();

            OnExit?.Invoke (null, EventArgs.Empty);
            ApplicationExit?.Invoke (null, EventArgs.Empty);
            RaiseThreadExit ();

            _mainLoopCancellationTokenSource?.Cancel ();
        }

        /// <summary>
        /// Exits the message loop on the current thread. In Majorsilence.Forms this is equivalent to <see cref="Exit()"/>.
        /// </summary>
        public static void ExitThread () => Exit ();

        /// <summary>
        /// Sets the application-wide color mode (light/dark/system).
        /// </summary>
        /// <remarks>This used to discard its argument, which left <see cref="ColorMode"/> with nothing
        /// to report. The value is now stored and is what ColorMode and IsDarkModeEnabled read.</remarks>
        public static void SetColorMode (SystemColorMode colorMode) => ColorMode = colorMode;

        /// <summary>
        /// Raised when the application is exiting.
        /// </summary>
        public static event EventHandler? OnExit;

        /// <summary>
        ///  Gets the forms collection associated with this application.
        /// </summary>
        public static FormCollection OpenForms => open_forms ??= [];

        /// <summary>
        /// The open forms that can own a modal dialog: those that actually own an OS window.
        /// </summary>
        /// <remarks>
        /// Frame-hosted forms -- MDI children, and forms placed in a control tree with
        /// <c>Controls.Add (form)</c> -- appear in <see cref="OpenForms"/> just as they do in WinForms,
        /// but they are composited into someone else's window rather than owning one. Making such a form
        /// a modal owner disables a backend that was never realized and then blocks forever in the modal
        /// loop, so every owner search goes through here instead of over OpenForms directly.
        /// </remarks>
        /// <remarks>A form that is not on screen is left out too: a hidden form cannot own a shown window
        /// (Avalonia refuses one), and a dialog over a window nobody can see reads as a hang.</remarks>
        internal static IEnumerable<Form> ModalOwnerCandidates => OpenForms.Where (f => !f.IsFrameHosted && f.CanOwnWindows);

        // The owner a dialog shown with none takes: the innermost open modal dialog, else the thread's active form
        // (upstream's GetActiveWindow), else the first form opened.
        internal static Form? DefaultDialogOwner => DefaultOwnerFor (null);

        // DefaultDialogOwner for a dialog that is a Form, which cannot own itself. Form.ShowDialog () with no owner
        // takes it as MessageBox.Show does: upstream gives both GetActiveWindow. ShowDialog () took the first form
        // opened instead, which put the dialog over a window the user was not looking at -- or, when the
        // application keeps its first form hidden, over no window at all.
        internal static Form? DefaultOwnerFor (Form? dialog)
        {
            if (ActiveModalForm is { } modal && modal != dialog)
                return modal;

            if (WindowBase.ThreadActiveForm is { } active && active != dialog)
                return active;

            return ModalOwnerCandidates.FirstOrDefault (f => f != dialog);
        }

        /// <summary>Gets the main form of the application (the first form passed to Run).</summary>
        public static Form? MainForm => OpenForms.Count > 0 ? OpenForms[0] : null;

        // Tracks nested Form.ShowDialog calls: pushed in Form.ShowDialogAsync, popped in
        // Form.CompleteClose. Lets code that needs "whatever window the user is actually looking at
        // right now" -- a MessageBox or FileDialog shown with no explicit owner -- find the innermost
        // open modal instead of defaulting to the first entry in ModalOwnerCandidates, which is
        // always the earliest-opened window (typically the main form). That default is wrong whenever
        // the call happens from inside an already-modal dialog: found via a real migrated app
        // (ReportDesigner), where a MessageBox raised from inside a modal "New Report from Database"
        // dialog parented itself to the main designer window sitting behind that dialog -- it rendered
        // off where the user was not looking, with no taskbar entry, indistinguishable from a hang.
        internal static readonly Stack<Form> ModalStack = new ();

        /// <summary>Gets the innermost currently-shown modal dialog, or null if none is open.</summary>
        internal static Form? ActiveModalForm => ModalStack.Count > 0 ? ModalStack.Peek () : null;

        /// <summary>Runs a message loop with no main form.</summary>
        /// <remarks>The loop ends when <see cref="Exit()"/> is called, since there is no form whose
        /// closing would end it -- which is the shape of a tray or background application.</remarks>
        public static void Run () => Run (new ApplicationContext ());

        /// <summary>
        /// Begins running a standard application message loop on the current thread, and makes the specified form visible.
        /// </summary>
        /// <param name="mainForm">A Form that represents the form to make visible.</param>
        public static void Run (Form mainForm)
        {
            Platform.Backend.Initialize ();

            mainForm.Show ();
            Run ((WindowBase)mainForm);
        }

        /// <summary>
        /// Begins running a standard application message loop on the current thread using an
        /// ApplicationContext. Matches real WinForms: the loop ends when <paramref name="context"/>
        /// raises <see cref="ApplicationContext.ThreadExit"/> (by default when MainForm closes, or any
        /// time <see cref="ApplicationContext.ExitThread"/> is called explicitly — e.g. a headless
        /// context with no MainForm driving its own shutdown), and the context is disposed once the
        /// loop exits.
        /// </summary>
        public static void Run (ApplicationContext context)
        {
            EventHandler onThreadExit = (s, e) => Exit ();
            context.ThreadExit += onThreadExit;
            try {
                if (context.MainForm != null) {
                    context.MainForm.Show ();
                    Run ((WindowBase)context.MainForm);
                } else {
                    // No MainForm to show/track: run a loop with nothing to auto-close it. The context
                    // is expected to end the loop itself via ExitThread()/ExitThreadCore() (e.g. an IPC
                    // host reacting to its own shutdown signal).
                    RunCore ();
                }
            } finally {
                context.ThreadExit -= onThreadExit;
                context.Dispose ();
            }
        }

        /// <summary>
        /// Runs the application's main loop until the given window is closed.
        /// </summary>
        /// <param name="closable">The window to track.</param>
        public static void Run (WindowBase closable)
        {
            // On the window going, closed or disposed: upstream's ApplicationContext ends the loop on
            // the main form's HandleDestroyed, which a Dispose without Close also raises.
            closable.WindowGone += (s, e) => Exit ();
            RunCore ();
        }

        /// <summary>
        /// Starts the application on a backend with asynchronous, host-driven startup (currently only
        /// the Avalonia browser/WebAssembly backend). Unlike <see cref="Run(Form)"/> this does not block:
        /// once the backend finishes its async bootstrap and the form returned by
        /// <paramref name="createMainForm"/> is shown, control returns to the caller and the host's own
        /// event loop (the browser tab's JS event loop, for Avalonia-in-WASM) drives the UI from then on —
        /// there is no <see cref="RunCore"/>/main-loop call to make, and none should be made.
        /// </summary>
        /// <param name="createMainForm">
        /// Creates the form to make visible. A factory rather than a ready-made <see cref="Form"/>
        /// because constructing any <see cref="WindowBase"/> touches the platform backend — on the
        /// browser backend that only succeeds once async bootstrap has completed, so the form must not
        /// be constructed until after that await below.
        /// </param>
        /// <param name="hostElementId">
        /// The id of the host page element to attach the UI to (e.g. a browser div id). Ignored by
        /// backends that don't implement <see cref="IAsyncPlatformBackend"/>.
        /// </param>
        public static async Task RunBrowserAsync (Func<Form> createMainForm, string hostElementId = "out")
        {
            if (Platform.Backend is IAsyncPlatformBackend asyncBackend)
                await asyncBackend.InitializeAsync (hostElementId).ConfigureAwait (true);
            else
                Platform.Backend.Initialize ();

            createMainForm ().Show ();
        }

        /// <summary>
        /// Starts the application on a backend with synchronous, host-driven startup where the host (not
        /// this method) already owns and pumps the platform's main loop — currently the Avalonia Android
        /// backend, whose <c>AvaloniaMainActivity</c> bootstraps Avalonia and starts pumping its dispatcher
        /// via the Activity's own Looper before this is ever called. Like <see cref="RunBrowserAsync"/>
        /// this does not block: once the backend initializes and the form returned by
        /// <paramref name="createMainForm"/> is shown, control returns to the caller (typically
        /// <c>MainActivity.OnCreate</c>) and the host's own event loop drives the UI from then on — there
        /// is no <see cref="RunCore"/>/main-loop call to make, and none should be made.
        /// </summary>
        /// <param name="createMainForm">
        /// Creates the form to make visible. A factory rather than a ready-made <see cref="Form"/> for the
        /// same reason as <see cref="RunBrowserAsync"/>: constructing any <see cref="WindowBase"/> touches
        /// the platform backend, so callers should not construct one before the backend is initialized.
        /// </param>
        public static void RunAndroid (Func<Form> createMainForm)
        {
            Platform.Backend.Initialize ();
            createMainForm ().Show ();
        }

        /// <summary>
        /// Starts the application on a backend with synchronous, host-driven startup where the host (not
        /// this method) already owns and pumps the platform's main loop — currently the Avalonia iOS
        /// backend, whose <c>AvaloniaAppDelegate</c> bootstraps Avalonia and starts pumping its dispatcher
        /// via the OS's own run loop before this is ever called. Identical to <see cref="RunAndroid"/>
        /// (both are host-driven, synchronous-bootstrap platforms) — kept as its own named entry point
        /// for symmetry with <see cref="RunAndroid"/>/<see cref="RunBrowserAsync"/> rather than reusing
        /// the Android name for a different platform. Like the others, this does not block: once the
        /// backend initializes and the form returned by <paramref name="createMainForm"/> is shown,
        /// control returns to the caller (typically <c>AppDelegate.FinishedLaunching</c>) and the host's
        /// own event loop drives the UI from then on — there is no <see cref="RunCore"/>/main-loop call
        /// to make, and none should be made.
        /// </summary>
        /// <param name="createMainForm">
        /// Creates the form to make visible. A factory rather than a ready-made <see cref="Form"/> for the
        /// same reason as <see cref="RunAndroid"/>: constructing any <see cref="WindowBase"/> touches
        /// the platform backend, so callers should not construct one before the backend is initialized.
        /// </param>
        public static void RunIOS (Func<Form> createMainForm)
        {
            Platform.Backend.Initialize ();
            createMainForm ().Show ();
        }

        /// <summary>Runs the platform backend's message loop until <see cref="Exit()"/> is called.</summary>
        private static void RunCore ()
        {
            if (_mainLoopCancellationTokenSource != null)
                throw new InvalidOperationException ("Run should only be called once");

            Platform.Backend.Initialize ();

            _mainLoopCancellationTokenSource = new CancellationTokenSource ();

            Platform.Backend.RunMainLoop (_mainLoopCancellationTokenSource.Token);

            // Make sure we call OnExit in case an error happened and Exit() wasn't called explicitly
            if (!is_exiting)
                OnExit?.Invoke (null, EventArgs.Empty);
        }

        /// <summary>
        /// Performs the desired Action on the UI thread.
        /// </summary>
        /// <param name="action">The action to perform on the UI thread.</param>
        public static void RunOnUIThread (Action action)
        {
            Platform.Backend.Post (action);
        }

        /// <summary>
        /// Gets the path for the executable file that started the application, not including the executable name.
        /// </summary>
        public static string StartupPath => startup_path ??= AppContext.BaseDirectory;

        /// <summary>Gets the path to the executable file that started the application.</summary>
        // No Assembly.Location fallback: it is the empty string in a single-file app (IL3000), and the
        // apphost path from MainModule.FileName is the closer match to WinForms' ExecutablePath anyway.
        public static string ExecutablePath =>
            System.Diagnostics.Process.GetCurrentProcess ().MainModule?.FileName is { Length: > 0 } fileName
                ? fileName
                : StartupPath;

        /// <summary>Gets or sets whether the application is running in user-interactive mode. Stub in Majorsilence.Forms.</summary>
        public static bool UserInteractive => true;

        /// <summary>Gets or sets the format string for the caption of top-level windows. Stub in Majorsilence.Forms.</summary>
        public static string SafeTopLevelCaptionFormat { get; set; } = "{0}";

        /// <summary>Gets or sets the visual style state of the application. Stub in Majorsilence.Forms.</summary>
        public static VisualStyleState VisualStyleState { get; set; } = VisualStyleState.ClientAndNonClientAreasEnabled;

        /// <summary>Gets the product name associated with this application.</summary>
        /// <remarks>
        /// The entry assembly's <c>AssemblyProduct</c>, else -- as upstream (Application.cs) -- the last
        /// segment of the entry point's namespace, else the entry point's type name. It used to stop at
        /// the attribute, so an assembly without one had no product name and
        /// <see cref="UserAppDataPath"/> collapsed to the bare roaming folder (FRM-35). Upstream's
        /// Win32 version-resource step is skipped: it reads the same attributes on a .NET assembly.
        /// </remarks>
        public static string? ProductName => ProductNameOf (Assembly.GetEntryAssembly ());

        /// <summary>Gets the product version associated with this application.</summary>
        /// <remarks>The entry assembly's informational version, else its assembly version, else "1.0.0.0" as upstream.</remarks>
        public static string? ProductVersion => ProductVersionOf (Assembly.GetEntryAssembly ());

        private static ApplicationInfo? application_info;

        /// <summary>
        /// Gets a <see cref="ApplicationInfo"/> facade grouping assembly metadata — the backing type for
        /// classic VB's <c>My.Application.Info</c> (Title/AssemblyName/Version/Copyright/CompanyName/
        /// Description/ProductName). Wraps the same entry-assembly reflection as <see cref="ProductName"/>/
        /// <see cref="ProductVersion"/>/<see cref="CompanyName"/> rather than recomputing it separately.
        /// </summary>
        public static ApplicationInfo Info =>
            application_info ??= new ApplicationInfo(System.Reflection.Assembly.GetEntryAssembly());

        /// <summary>Gets the company name associated with this application.</summary>
        /// <remarks>
        /// The entry assembly's <c>AssemblyCompany</c>, else -- as upstream -- the first segment of the
        /// entry point's namespace, else <see cref="ProductName"/>.
        /// </remarks>
        public static string? CompanyName => CompanyNameOf (Assembly.GetEntryAssembly ());

        /// <summary>Gets the common application data path for all users, creating it if it does not exist.</summary>
        /// <remarks><c>&lt;common data&gt;/&lt;CompanyName&gt;/&lt;ProductName&gt;/&lt;ProductVersion&gt;</c>, as upstream's GetDataPath.</remarks>
        public static string CommonAppDataPath =>
            DataPathOf (Environment.GetFolderPath (Environment.SpecialFolder.CommonApplicationData), Assembly.GetEntryAssembly ());

        /// <summary>Gets the user-specific application data path, creating it if it does not exist.</summary>
        /// <remarks><c>&lt;roaming data&gt;/&lt;CompanyName&gt;/&lt;ProductName&gt;/&lt;ProductVersion&gt;</c>, as upstream's GetDataPath.</remarks>
        public static string UserAppDataPath =>
            DataPathOf (Environment.GetFolderPath (Environment.SpecialFolder.ApplicationData), Assembly.GetEntryAssembly ());

        /// <summary>Gets the local user-specific application data path, creating it if it does not exist.</summary>
        /// <remarks><c>&lt;local data&gt;/&lt;CompanyName&gt;/&lt;ProductName&gt;/&lt;ProductVersion&gt;</c>, as upstream's GetDataPath.</remarks>
        public static string LocalUserAppDataPath =>
            DataPathOf (Environment.GetFolderPath (Environment.SpecialFolder.LocalApplicationData), Assembly.GetEntryAssembly ());

        // Upstream's GetAppMainType: the type declaring the entry point.
        private static Type? MainTypeOf (Assembly? entry) => entry?.EntryPoint?.ReflectedType;

        internal static string? ProductNameOf (Assembly? entry, Type? mainType = null)
        {
            var name = entry?.GetCustomAttribute<AssemblyProductAttribute> ()?.Product;

            if (!string.IsNullOrEmpty (name))
                return name;

            if ((mainType ?? MainTypeOf (entry)) is not { } type)
                return name;

            var ns = type.Namespace;

            if (string.IsNullOrEmpty (ns))
                return type.Name;

            var last_dot = ns!.LastIndexOf ('.');
            return last_dot != -1 && last_dot < ns.Length - 1 ? ns.Substring (last_dot + 1) : ns;
        }

        internal static string? CompanyNameOf (Assembly? entry, Type? mainType = null)
        {
            var name = entry?.GetCustomAttribute<AssemblyCompanyAttribute> ()?.Company;

            if (!string.IsNullOrEmpty (name))
                return name;

            if ((mainType ?? MainTypeOf (entry)) is not { } type)
                return name;

            var ns = type.Namespace;

            if (string.IsNullOrEmpty (ns))
                return ProductNameOf (entry, type);

            var first_dot = ns!.IndexOf ('.');
            return first_dot != -1 ? ns.Substring (0, first_dot) : ns;
        }

        internal static string ProductVersionOf (Assembly? entry)
        {
            var version = entry?.GetCustomAttribute<AssemblyInformationalVersionAttribute> ()?.InformationalVersion;

            if (string.IsNullOrEmpty (version))
                version = entry?.GetName ().Version?.ToString ();

            return string.IsNullOrEmpty (version) ? "1.0.0.0" : version!;
        }

        // Upstream's GetDataPath: base/Company/Product/Version, created if missing -- settings code
        // writes straight into it. The version segment was missing, so every version of an app shared
        // one folder where upstream gives each its own, and nothing created the folder.
        internal static string DataPathOf (string basePath, Assembly? entry, Type? mainType = null)
        {
            var path = System.IO.Path.Combine (
                basePath,
                CompanyNameOf (entry, mainType) ?? string.Empty,
                ProductNameOf (entry, mainType) ?? string.Empty,
                ProductVersionOf (entry));

            System.IO.Directory.CreateDirectory (path);
            return path;
        }

        /// <summary>Processes all messages currently in the message queue.</summary>
        public static void DoEvents () => Platform.Backend.DoEvents ();

        /// <summary>Restarts the application: relaunches the current executable and exits this instance.</summary>
        /// <remarks>
        /// This used to be <c>Environment.Exit (0)</c> — it quit without relaunching, so "restart to
        /// apply your changes" simply closed the application. The new process is started before this
        /// one shuts down, which is the order upstream uses.
        /// </remarks>
        public static void Restart ()
        {
#if NETSTANDARD2_0
            // Environment.ProcessPath is a .NET 6 addition.
            var executable = System.Diagnostics.Process.GetCurrentProcess ().MainModule?.FileName;
#else
            var executable = Environment.ProcessPath;
#endif

            if (!string.IsNullOrEmpty (executable)) {
                try {
                    System.Diagnostics.Process.Start (new System.Diagnostics.ProcessStartInfo (executable) {
                        UseShellExecute = true,
                        WorkingDirectory = Environment.CurrentDirectory,
                    });
                } catch (System.ComponentModel.Win32Exception) {
                    // Relaunch refused (policy, a deleted image). Still exit, as before: reporting a
                    // failure here would be a behaviour change on a path that used to be silent.
                }
            }

            Exit ();
            Environment.Exit (0);
        }

        /// <summary>Gets or sets the current input language. Stub in Majorsilence.Forms.</summary>
        public static System.Globalization.CultureInfo CurrentCulture {
            get => System.Globalization.CultureInfo.CurrentCulture;
            set => System.Threading.Thread.CurrentThread.CurrentCulture = value;
        }

        /// <summary>Gets or sets the current UI culture. Stub in Majorsilence.Forms.</summary>
        public static System.Globalization.CultureInfo CurrentInputLanguage {
            get => System.Globalization.CultureInfo.CurrentUICulture;
            set => System.Threading.Thread.CurrentThread.CurrentUICulture = value;
        }

        /// <summary>Raised when a thread exception occurs that is not otherwise handled.</summary>
        /// <remarks>
        /// Raised by the exception boundary around every pointer, key and timer dispatch into the
        /// window (<c>WindowBase.Handle*</c>, <c>Timer.OnTick</c>) as of W6 mechanisms: an exception
        /// escaping an event handler reaches the handler attached here instead of unwinding the
        /// backend's message loop. With no handler attached, or under
        /// <see cref="UnhandledExceptionMode.ThrowException"/>, it propagates exactly as before.
        /// </remarks>
        public static event System.Threading.ThreadExceptionEventHandler? ThreadException;

        /// <summary>Raised when the application is about to exit.</summary>
        /// <remarks>Raised by <see cref="Exit()"/>. It was declared <c>add { } remove { }</c> — it
        /// accepted a handler and threw it away, so the standard place to flush settings or a log on
        /// shutdown ran nothing.</remarks>
        public static event EventHandler? ApplicationExit;

        /// <summary>Raised when the application becomes idle.</summary>
        /// <remarks>Raised by the message loop when it has no queued work left. Nothing used to raise
        /// it, so the common "do deferred setup on first idle" idiom never ran.</remarks>
        public static event EventHandler? Idle;

        /// <summary>Raises <see cref="Idle"/>. Called by the backend's message loop when it drains.</summary>
        internal static void RaiseIdle () => Idle?.Invoke (null, EventArgs.Empty);

        /// <summary>Raised when the OS moves the application into the background (register item F10).</summary>
        /// <remarks>
        /// Real on Android and iOS, through Avalonia's <c>IActivatableLifetime</c> (a backend-level
        /// capability, not a per-window one — see <c>AvaloniaPlatformBackend.HookApplicationLifecycle</c>).
        /// Not raised at all on a backend that does not implement it (desktop's own
        /// <c>IClassicDesktopStyleApplicationLifetime</c> does not): minimising a desktop window is not the
        /// same OS-level concept as a mobile app being backgrounded, so this stays silent there rather than
        /// invent an equivalence nothing asked for.
        /// </remarks>
        public static event EventHandler? Suspended;

        /// <summary>Raised when the OS brings a backgrounded application back to the foreground. See <see cref="Suspended"/>.</summary>
        public static event EventHandler? Resumed;

        /// <summary>
        /// Raises <see cref="Suspended"/>. Called by a backend when the OS backgrounds the app -- public,
        /// like the <c>RaiseIdle (EventArgs)</c> overload, because the only caller lives in a separate
        /// backend assembly (<c>Majorsilence.Forms.Avalonia</c>), not this one.
        /// </summary>
        public static void RaiseSuspended () => Suspended?.Invoke (null, EventArgs.Empty);

        /// <summary>Raises <see cref="Resumed"/>. Called by a backend when the OS foregrounds the app again. See <see cref="RaiseSuspended"/>.</summary>
        public static void RaiseResumed () => Resumed?.Invoke (null, EventArgs.Empty);

        /// <summary>
        /// Gets or sets whether the screen is being kept on (register item F12) -- Android's
        /// <c>FLAG_KEEP_SCREEN_ON</c>, iOS's <c>IdleTimerDisabled</c>, or a desktop OS's own sleep-inhibit
        /// mechanism (Windows <c>SetThreadExecutionState</c>, macOS an IOKit power assertion, Linux
        /// <c>systemd-inhibit</c>). A bedside or status-display app's own concern to turn on and off, not
        /// something the OS changes on its own, so unlike <see cref="Suspended"/>/<see cref="Resumed"/>
        /// there is no companion changed event. Reading or setting this on a backend that does not
        /// implement <see cref="Backends.IKeepScreenAwakeBackend"/> answers/does nothing -- the same
        /// conservative degrade <see cref="SystemInformation.PrefersReducedMotion"/> uses.
        /// </summary>
        public static bool KeepScreenAwake {
            get => Backends.Platform.Backend is Backends.IKeepScreenAwakeBackend backend && backend.KeepScreenAwake;
            set {
                if (Backends.Platform.Backend is Backends.IKeepScreenAwakeBackend backend)
                    backend.KeepScreenAwake = value;
            }
        }

        /// <summary>
        /// Reports an unhandled exception from an event handler to <see cref="ThreadException"/>.
        /// </summary>
        /// <returns>True when a handler was attached and the exception was reported.</returns>
        /// <remarks>
        /// <see cref="ThreadException"/> is what WinForms applications rely on to show an error dialog
        /// rather than dying. Nothing raised it, so an exception from a handler took the process down.
        /// With no subscriber this returns false and the caller rethrows, matching
        /// <see cref="UnhandledExceptionMode.Automatic"/>.
        /// </remarks>
        internal static bool RaiseThreadException (Exception exception)
        {
            // ThrowException means exactly that: the application asked for exceptions to propagate,
            // so the boundary stands aside even when a handler is attached (W6 mechanisms).
            if (unhandled_exception_mode == UnhandledExceptionMode.ThrowException)
                return false;

            var handler = ThreadException;

            if (handler is null)
                return false;

            // The handler's sender is non-nullable; upstream reports the thread the exception came
            // from, which is also the only useful thing to name here.
            handler (System.Threading.Thread.CurrentThread, new System.Threading.ThreadExceptionEventArgs (exception));
            return true;
        }

        private static UnhandledExceptionMode unhandled_exception_mode = UnhandledExceptionMode.Automatic;

        /// <summary>Sets how an exception that escapes an event handler is dealt with.</summary>
        /// <remarks>
        /// Read by the input and timer boundaries (W6 mechanisms): <see cref="UnhandledExceptionMode.ThrowException"/>
        /// lets the exception propagate; the other modes report it through <see cref="ThreadException"/>
        /// when a handler is attached and propagate it when none is. It was an empty method.
        /// </remarks>
        public static void SetUnhandledExceptionMode (UnhandledExceptionMode mode) => unhandled_exception_mode = mode;

        /// <inheritdoc cref="SetUnhandledExceptionMode(UnhandledExceptionMode)"/>
        public static void SetUnhandledExceptionMode (UnhandledExceptionMode mode, bool threadScope) => unhandled_exception_mode = mode;

        // Copy-on-write so FilterMessage can walk the list without holding the lock: a filter is free
        // to add or remove filters while being called, which would otherwise mutate the collection
        // mid-enumeration.
        private static readonly object _messageFilterGate = new ();
        private static IMessageFilter[] _messageFilters = [];

        /// <summary>
        /// Adds a filter that sees input messages before they are dispatched to a control.
        /// </summary>
        /// <remarks>
        /// This is the portable way to watch input application-wide — the thing ported code otherwise
        /// reaches for a global OS hook to do (for example, dismissing a popup when a click lands
        /// outside it). Filters run for mouse and keyboard input; see
        /// <see cref="WindowMessages"/> for the message ids raised. WinForms keeps filters per-thread;
        /// here the list is process-wide, which matches single-UI-thread apps and is why a filter added
        /// on a worker thread still applies.
        /// </remarks>
        public static void AddMessageFilter (IMessageFilter value)
        {
            if (value is null)
                return;

            lock (_messageFilterGate)
                _messageFilters = [.. _messageFilters, value];
        }

        /// <summary>Removes a filter previously added by <see cref="AddMessageFilter"/>.</summary>
        public static void RemoveMessageFilter (IMessageFilter value)
        {
            if (value is null)
                return;

            lock (_messageFilterGate) {
                var index = System.Array.IndexOf (_messageFilters, value);
                if (index < 0)
                    return;

                var next = new IMessageFilter[_messageFilters.Length - 1];
                System.Array.Copy (_messageFilters, 0, next, 0, index);
                System.Array.Copy (_messageFilters, index + 1, next, index, next.Length - index);
                _messageFilters = next;
            }
        }


        /// <summary>Gets whether the application is still running the main message loop.</summary>
        public static bool MessageLoop => true;
    }

    /// <summary>Defines a message filter for the application's message loop. Stub in Majorsilence.Forms.</summary>
    public interface IMessageFilter
    {
        /// <summary>Filters an OS message, returning true to suppress the message.</summary>
        bool PreFilterMessage (ref Message m);
    }

    /// <summary>Represents a Windows message. Stub in Majorsilence.Forms — all fields are zero.</summary>
    public struct Message
    {
        /// <summary>Gets or sets the window handle.</summary>
        public IntPtr HWnd { get; set; }

        /// <summary>Gets or sets the message identifier.</summary>
        public int Msg { get; set; }

        /// <summary>Gets or sets additional message information.</summary>
        public IntPtr WParam { get; set; }

        /// <summary>Gets or sets additional message information.</summary>
        public IntPtr LParam { get; set; }

        /// <summary>Gets or sets the return value of the message.</summary>
        public IntPtr Result { get; set; }

        /// <summary>Creates a new message.</summary>
        public static Message Create (IntPtr hWnd, int msg, IntPtr wparam, IntPtr lparam) =>
            new () { HWnd = hWnd, Msg = msg, WParam = wparam, LParam = lparam };

        /// <summary>
        /// Marshals <see cref="LParam"/> into an instance of <paramref name="cls"/>, as WinForms does
        /// for messages that pass a struct by pointer (WM_COPYDATA and friends).
        /// </summary>
        /// <returns>
        /// The marshalled instance, or null when <see cref="LParam"/> is zero — which is what a filter
        /// or WndProc override sees on the backends here, since nothing synthesises struct pointers.
        /// </returns>
        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode ("Marshal.PtrToStructure needs the layout of the target type. On the backends here LParam is always zero, so this branch never runs.")]
        [System.Diagnostics.CodeAnalysis.RequiresDynamicCode ("Marshal.PtrToStructure generates marshalling code at runtime. On the backends here LParam is always zero, so this branch never runs.")]
        public readonly object? GetLParam (Type cls)
        {
            Guard.ThrowIfNull (cls);

            return LParam == IntPtr.Zero
                ? null
                : System.Runtime.InteropServices.Marshal.PtrToStructure (LParam, cls);
        }
    }

    /// <summary>Specifies the visual style state of the application.</summary>
    public enum VisualStyleState
    {
        /// <summary>Visual styles are not applied to any areas of application windows.</summary>
        NoneEnabled = 0,
        /// <summary>Visual styles are applied only to the client area.</summary>
        ClientAreaEnabled = 2,
        /// <summary>Visual styles are applied only to the non-client area.</summary>
        NonClientAreaEnabled = 1,
        /// <summary>Visual styles are applied to both client and non-client areas (default).</summary>
        ClientAndNonClientAreasEnabled = 3
    }

    /// <summary>Specifies how application exceptions are handled.</summary>
    public enum UnhandledExceptionMode
    {
        /// <summary>Throw the exception.</summary>
        ThrowException = 1,
        /// <summary>Catch the exception and notify the ThreadException handler.</summary>
        CatchException = 2,
        /// <summary>Automatically choose based on whether a handler is attached.</summary>
        Automatic = 0,
    }

    /// <summary>Specifies the application-wide color mode. WinForms compatibility.</summary>
    public enum SystemColorMode
    {
        /// <summary>Follow the operating system setting.</summary>
        System = 1,
        /// <summary>Use the classic (light) color set.</summary>
        Classic = 0,
        /// <summary>Use the dark color set.</summary>
        Dark = 2,
    }
}
