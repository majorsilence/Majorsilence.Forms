using System.ComponentModel;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents the base class for windows, like Form and PopupWindow.
    /// </summary>
    public abstract partial class WindowBase : Component, IBindableComponent
    {
        private const int DOUBLE_CLICK_TIME = 500;
        private const int DOUBLE_CLICK_MOVEMENT = 4;

        // The window's platform backend (the Avalonia host today; a Uno host in future). WindowBase
        // performs all of its window operations through this seam so it stays fully backend-neutral.
        internal Majorsilence.Forms.Backends.IWindowBackend Backend = null!;
        internal ControlAdapter adapter = null!;

        private DateTime last_click_time;
        private System.Drawing.Point last_click_point;
        // The cursor being shown: the hovered control's (SetCursor, RefreshHoverCursor) or the window's own.
        private Cursor? current_cursor;
        // The window's own Cursor property. Kept apart from current_cursor because hovering a control
        // wrote that control's cursor over it, so form.Cursor read back whatever the pointer was over, and
        // over the empty client area -- whose cursor came from the root adapter, which had no parent to
        // inherit from -- the arrow replaced the form's cursor on the next mouse move or Cursor.Show.
        private Cursor? window_cursor;
        internal bool shown;

        // True when this window is embedded inside another UI toolkit (see HostedSurface) rather than
        // owning a top-level OS window. Used to suppress top-level-only behaviour (chrome, etc.).
        internal bool IsHosted;

        /// <summary>
        /// Initializes the platform backend. Subclasses must call <see cref="InitWindow"/> before
        /// accessing any window or adapter members.
        /// </summary>
        protected WindowBase ()
        {
            Majorsilence.Forms.Backends.Platform.Backend.Initialize ();

            // A dialog or message box is created by the handler that opens it, which runs under the
            // opener's ThemeScope; see ResolveThemeScope.
            opened_under_scope = Majorsilence.Forms.ThemeScope.Current;
        }

        /// <summary>
        /// Creates the backend window, on the backend's UI thread.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Constructing a window creates a native one, and on macOS AppKit refuses to build an NSWindow
        /// anywhere but the main thread: it raises NSInternalInconsistencyException, the throw unwinds
        /// through C++ with no handler, and the process is killed by abort(). Not an exception the
        /// application can catch -- the whole process goes, with no managed stack to show for it.
        /// </para>
        /// <para>
        /// This is not an exotic path. Any exception escaping on a pool, timer or finalizer thread
        /// raises AppDomain.UnhandledException on THAT thread, and a handler that reports the failure by
        /// showing a form is an ordinary shape. That is how this was found, on the finalizer thread, and
        /// it is the worst version of it: the process dies while reporting a fault, so the original
        /// exception is never seen and the failure looks like a silent disappearance.
        /// </para>
        /// <para>
        /// Windows has no such rule -- a window created on a background thread simply gets its own
        /// message pump -- so application code doing this has always been correct there, and nothing in
        /// the WinForms contract says otherwise. The asymmetry is the platform's, so this layer absorbs
        /// it rather than asking every caller to.
        /// </para>
        /// <para>
        /// Blocking rather than posting, because a constructor must return a usable object: the caller
        /// gets a window it can immediately show. The HasMessageLoop half is the same guard
        /// <see cref="Invalidate()"/> carries, for the same reason -- with no loop running there is
        /// nothing to drain a posted call, so Invoke would wait forever. Creating on the calling thread
        /// is right in that case anyway: with no loop yet, this thread is the one about to become the
        /// UI thread.
        /// </para>
        /// </remarks>
        private protected static Majorsilence.Forms.Backends.IWindowBackend CreateBackendWindow (
            WindowBase owner, bool isPopup)
        {
            var backend = Majorsilence.Forms.Backends.Platform.Backend;

            if (backend.CheckAccess () || !Application.HasMessageLoop)
                return backend.CreateWindow (owner, isPopup);

            return backend.Invoke (() => backend.CreateWindow (owner, isPopup));
        }

        /// <summary>
        /// Completes window initialisation. Must be called in subclass constructors before accessing
        /// Controls, adapter, or any window property.
        /// </summary>
        internal void InitWindow (Majorsilence.Forms.Backends.IWindowBackend backend)
        {
            Backend = backend;
            adapter = new ControlAdapter (this);
            _softKeyboardObserver = new SoftKeyboardObserver (this);
        }

        // Watches the focus choke-point and drives the backend's on-screen keyboard. One event
        // subscription; the backend call is a no-op on desktop, so this costs effectively nothing there.
        private SoftKeyboardObserver? _softKeyboardObserver;

        // ── Lifecycle callbacks (the platform backend invokes these; no platform types involved) ──
        /// <summary>Called by the backend after the window is closed.</summary>
        // Set for the duration of OnBackendClosed. Several paths drive that method -- a programmatic
        // Close, the window's own close button, MDI removal -- and since a non-modal form now disposes
        // itself at the end of the sequence, and disposing tears the window down, the sequence can
        // re-enter itself. Without this guard a single close raised Closed, FormClosed and
        // HandleDestroyed twice and notified ApplicationContext twice.
        private bool in_backend_closed;

        // Whether the window is on its way out; it reads Visible until its FormClosed has run.
        internal bool IsBackendClosing => in_backend_closed || backend_teardown_begun;

        // A backend that takes the window down itself raises Deactivate and LostFocus before it reports the close.
        // A handler of those that closed a popup opened from this one handed the active popup back to it.
        private bool backend_teardown_begun;

        /// <summary>Called by a backend that tears the window down before <see cref="OnBackendClosed"/>.</summary>
        internal void BeginBackendClosing () => backend_teardown_begun = true;

        internal void OnBackendClosed ()
        {
            if (in_backend_closed)
                return;

            in_backend_closed = true;

            try {
                RunBackendClosed ();
            } finally {
                in_backend_closed = false;
                backend_teardown_begun = false;
            }
        }

        private void RunBackendClosed ()
        {
            // Captured before CompleteClose clears it.
            var wasModal = (this as Form)?.IsModalDialog ?? false;

            // A window takes what it owns with it. Before its own FormClosed, so an owner's cleanup
            // handler sees its tool windows already gone rather than half-closed.
            (this as Form)?.CloseOwnedForms ();

            // A form closed by its own close button never goes through Close(), so this is the only
            // place the bookkeeping Close() does can happen for it: leaving it out kept the form in
            // OpenForms for the life of the process and, for a modal one, left ShowDialog awaiting a
            // result that never arrived.
            if (this is Form closed)
                Application.OpenForms.Remove (closed);

            // A closed popup is no longer the active one. Hide and Dispose already say so; Close ran
            // neither, so a popup closed through Close() stayed registered until something else took
            // its place (W6; found through an order-dependent test).
            Application.ForgetActivePopup (this);

            // Disposing is not closing: upstream raises Closed and FormClosed from WmClose only, and
            // Dispose destroys the handle without one (Form.cs Dispose). A form built, filled and
            // thrown away -- or disposed by a `using` -- ran FormClosed handlers that persist state
            // and detach services, for a close that never happened (FRM-29).
            var closed_by_dispose = disposing_without_close;

            if (!closed_by_dispose)
                OnClosed (EventArgs.Empty);

            // What the library itself hangs off a window's going -- Application.Run's loop, the
            // ApplicationContext's main form, a popup's parent -- follows the window, closed or
            // disposed, as upstream's follows HandleDestroyed.
            WindowGone?.Invoke (this, EventArgs.Empty);

            // WinForms raises FormClosed after the form has closed, for every close path -- programmatic
            // Close(), the window's close button, MDI child removal -- not just dialogs. Fire it once here
            // (FormClosing already fired before the close via OnClosing/OnBackendClosing) so ordinary forms
            // get FormClosed too, in FormClosing-then-FormClosed order.
            (this as Form)?.RaiseFormClosed (raise_event: !closed_by_dispose);

            // A closed window is not visible, but only once FormClosed has run: upstream's window is
            // still shown through Closing, Closed and FormClosed, so a handler there reads Visible ==
            // true and setting it to true does nothing. Cleared any earlier, a `Visible = true` in a
            // FormClosed handler re-showed the closing form, and an MDI child stayed in the MDI area
            // after it was disposed. Upstream raises VisibleChanged here for an MDI child only; a
            // top-level form just stops being visible as its window is destroyed. It is cleared at all
            // because otherwise a closed form reported Visible == true, which broke the common
            // "if (!find.Visible) find.Show (); else find.Activate ();" guard, and made a re-shown form
            // skip EnsureShownBookkeeping entirely so it never re-joined OpenForms.
            if (visible) {
                visible = false;

                if (this is Form { IsMdiChild: true })
                    OnVisibleChanged (EventArgs.Empty);
            }

            // An active window loses activation as it goes: upstream's DestroyWindow sends the closing
            // form WM_ACTIVATE (WA_INACTIVE) after FormClosed and before WM_DESTROY, so Deactivate falls
            // between FormClosed and HandleDestroyed (EVT-12). A save-on-deactivate handler used to be
            // skipped by every close.
            if (IsActive) {
                IsActive = false;
                OnDeactivate (EventArgs.Empty);
                OnLostFocus (EventArgs.Empty);
            }

            // A closed window holds no activation. Whatever the platform activates next reports itself.
            ForgetActivation ();

            // After FormClosed, so ShowDialog returns to its caller only once the form is fully closed.
            (this as Form)?.CompleteClose ();

            // Last of all: the handle is what a form's window ultimately is, so its destruction is the
            // final notification a form sends. Code that tracks the set of live forms keys on this rather
            // than on Closed, because it is the point after which the form can safely be forgotten.
            // Routed through Form.DestroyHandle (which itself calls OnHandleDestroyed) so an override of
            // that WinForms-standard hook still runs; other WindowBase subtypes have no such override
            // point, so they still just raise the event directly.
            if (this is Form form)
                form.RaiseDestroyHandle ();
            else
                OnHandleDestroyed (EventArgs.Empty);

            // The handle is gone, so the window is back to its pre-show state: WinForms models the
            // HANDLE as the unit of lifetime and destroys it on every close, which is what makes Load,
            // Shown and FormClosed fire again on the next show. These flags modelled the INSTANCE as
            // shown-once, so a dialog kept as a field and reopened raised neither Load nor Shown, and
            // its second close raised no FormClosed -- a reused Options dialog showed stale data
            // because the Load handler that repopulates it never ran again.
            shown = false;
            (this as Form)?.ResetLifecycleForReshow ();

            // A non-modal form is disposed by its own close, as upstream's WmClose does; a modal one is
            // not, because its caller still has to read DialogResult and may show it again. Without
            // this the designer's `components` -- Timers, BindingSources, ToolTips -- were never
            // disposed, so a Timer started by a closed form went on ticking against it, and Disposed
            // handlers used for cleanup never ran.
            //
            // Decided here rather than in CompleteClose because Form.Close calls CompleteClose a
            // second time after the backend sequence has already cleared dialog_task -- so asking
            // "was this modal?" there answered no for a dialog and disposed it out from under the
            // caller about to read its result. `wasModal` is captured at the top of this method,
            // before anything clears it.
            if (!wasModal && this is Form { IsDisposed: false } closing)
                closing.Dispose ();
        }

        // Set while a programmatic Close() is running so the backend's own closing callback doesn't
        // re-raise Closing/FormClosing: WinForms raises FormClosing exactly once per close.
        private bool _closingHandled;

        // Set while Dispose takes the window down, so the closed sequence knows no close happened.
        private bool disposing_without_close;

        /// <summary>
        /// Raised when the window goes, whether it was closed or disposed: the library's own hook for
        /// what upstream ties to the handle's destruction. <see cref="Closed"/> is the user's event and is
        /// not raised by a plain Dispose.
        /// </summary>
        internal event EventHandler? WindowGone;

        /// <summary>Called by the backend when the window is about to close. Returns true to cancel.</summary>
        internal bool OnBackendClosing ()
        {
            // A programmatic Close() already ran the closing sequence (and would have returned early if it
            // was cancelled), so don't fire it again when Backend.Close() calls back into here.
            if (_closingHandled)
                return false;

            if (this is Form f) {
                var args = new System.ComponentModel.CancelEventArgs ();
                f.RaiseClosing (args);
                return args.Cancel;
            }

            return false;
        }

        /// <summary>
        /// Gets whether the backend currently considers this window active. Tracked directly (rather
        /// than inferred from event ordering) because a brand-new popup's real Activated notification
        /// was empirically observed arriving BEFORE its parent's Deactivated on at least one real
        /// desktop (Linux/Mutter/XWayland) -- the opposite of what a naive "deactivate now, activate
        /// later" assumption expects. See <see cref="Application.ScheduleClosePopupsOnDeactivate"/>,
        /// which reads this directly instead of comparing an activation counter against a snapshot.
        /// </summary>
        internal bool IsActive { get; private set; }

        // The form that most recently took activation, for Form.ActiveForm (FRM-11). Upstream asks
        // Win32 for the foreground window (Form.cs: `FromHandle (GetForegroundWindow ()) as Form`);
        // the nearest thing a backend reports is the order of its Activated callbacks. The newest
        // OPENED form, which is what ActiveForm returned, stops being the active one the moment the
        // user clicks back to the main window -- and every command routed through ActiveForm then went
        // to the tool window. IsActive alone cannot answer either: a backend need not deactivate the
        // previous window (headless never does), so several can claim it at once.
        private static Form? active_form;

        /// <summary>The form that holds activation, or null when none of this application's does.</summary>
        internal static Form? ActiveFormWindow => active_form;

        private void NoteActivated ()
        {
            if (this is Form form) {
                active_form = form;
                NoteThreadActive (form);
            }
        }

        // The forms in the order they were last activated -- shown with activation, activated by the platform, or
        // asked to with Activate -- for upstream's GetActiveWindow, the window a MessageBox or FileDialog shown with
        // no owner belongs to. Unlike ActiveForm (the foreground window), it is not cleared when another application
        // takes the foreground: measured on WinForms with another app in front, two forms shown A then B give B, A
        // activated again gives A, and B closed gives A. A form whose activation the OS refused (another app held the
        // foreground) cleared ActiveForm, and an error box raised from it then went to the first form opened -- behind
        // the form it was about, leaving the application disabled with no visible dialog.
        private static readonly List<Form> thread_activation_order = new ();

        internal static void NoteThreadActive (Form form)
        {
            thread_activation_order.Remove (form);
            thread_activation_order.Add (form);
        }

        /// <summary>The thread's active top-level form: the last one activated that is still shown, or null.</summary>
        internal static Form? ThreadActiveForm {
            get {
                for (var i = thread_activation_order.Count - 1; i >= 0; i--) {
                    var form = thread_activation_order[i];

                    if (form.Visible && !form.IsFrameHosted && !form.IsDisposed)
                        return form;
                }

                return null;
            }
        }

        // Activation that leaves for one of this application's own popups -- a menu or a drop-down --
        // has not left the form: on Windows those never take the foreground, so upstream's ActiveForm
        // still names the form while one is open. Only a real loss of activation clears it.
        private void NoteDeactivated ()
        {
            if (ReferenceEquals (active_form, this) && Application.ActivePopupWindow is null)
                active_form = null;
        }

        private void ForgetActivation ()
        {
            if (ReferenceEquals (active_form, this))
                active_form = null;

            if (this is Form form)
                thread_activation_order.Remove (form);
        }

        /// <summary>Called by the backend when the window is activated.</summary>
        internal void OnBackendActivated ()
        {
            IsActive = true;
            NoteActivated ();

            // Mid-show (or before it): held back until after Load and VisibleChanged (EVT-10).
            if (in_show_bookkeeping || !visible) {
                pending_activation = true;
                return;
            }

            RaiseActivated ();
        }

        private void RaiseActivated ()
        {
            OnActivated (EventArgs.Empty);
            OnGotFocus (EventArgs.Empty);
        }

        /// <summary>Raises the Activated event.</summary>
        protected virtual void OnActivated (EventArgs e) => Activated?.Invoke (this, e);

        /// <summary>Raises the Deactivate event.</summary>
        protected virtual void OnDeactivate (EventArgs e) => Deactivated?.Invoke (this, e);

        /// <summary>Raises the Closed event.</summary>
        protected virtual void OnClosed (EventArgs e) => Closed?.Invoke (this, e);

        /// <summary>
        /// Raises the Resize event. <c>Resize</c> is an alias of <c>SizeChanged</c> here, so this
        /// forwards rather than raising a second time.
        /// </summary>
        protected virtual void OnResize (EventArgs e) => OnSizeChanged (e);

        /// <summary>
        /// Raises the Move event. <c>Move</c> is an alias of <c>LocationChanged</c> here, so this
        /// forwards rather than raising a second time -- same shape as <see cref="OnResize"/>.
        /// </summary>
        /// <remarks>
        /// Present because <c>Form</c> derives from <c>Control</c> in WinForms and so inherits its
        /// overridable hooks; WindowBase is not a Control, so each one ported code overrides has to be
        /// declared here explicitly.
        /// </remarks>
        protected virtual void OnMove (EventArgs e) => OnLocationChanged (e);

        /// <summary>
        /// Gets the height, in pixels, of one line of text in the window's current font.
        /// </summary>
        /// <remarks>
        /// WinForms puts this on Control, which Form inherits; WindowBase is not a Control, so it is
        /// declared here as well. Ported layout arithmetic uses it as a scale-aware unit (a resize
        /// gripper sized <c>FontHeight / 3</c>, for instance).
        /// </remarks>
        protected int FontHeight => Font?.Height ?? Majorsilence.Forms.SystemFonts.DefaultFont.Height;

        /// <summary>Raised when the window gains focus.</summary>
        public event EventHandler? GotFocus;

        /// <summary>Raised when the window loses focus.</summary>
        public event EventHandler? LostFocus;

        /// <summary>Raises the GotFocus event.</summary>
        /// <remarks>
        /// A top-level window has no focus state separate from activation on these backends, so this
        /// rides on activation -- which is also when WinForms raises it for a Form in practice. Code
        /// that pauses on focus loss (a media player dimming when you switch away, say) behaves the
        /// same; code that distinguishes activation from focus does not.
        /// </remarks>
        protected virtual void OnGotFocus (EventArgs e) => GotFocus?.Invoke (this, e);

        /// <summary>Raises the LostFocus event.</summary>
        /// <inheritdoc cref="OnGotFocus"/>
        protected virtual void OnLostFocus (EventArgs e) => LostFocus?.Invoke (this, e);

        /// <summary>Called by the backend when the window is deactivated.</summary>
        internal void OnBackendDeactivated ()
        {
            // A closed window already raised its Deactivate as it closed (EVT-12); a backend that also
            // reports the deactivation afterwards must not raise a second one.
            if (!IsActive && !visible)
                return;

            IsActive = false;
            NoteDeactivated ();
            (adapter.SelectedControl as ButtonBase)?.ForgetKeyPresses ();

            // Don't dismiss synchronously: showing a popup deactivates its parent (and a submenu
            // deactivates its parent popup). See Application.ScheduleClosePopupsOnDeactivate.
            Application.ScheduleClosePopupsOnDeactivate ();
            OnDeactivate (EventArgs.Empty);
            OnLostFocus (EventArgs.Empty);
        }

        // For a popup the backend takes down itself and gets no deactivation report for: what OnBackendDeactivated does,
        // but without the pass that closes menus, which hiding a submenu must not start on the menu above it.
        internal void DeactivateHidden ()
        {
            if (!IsActive)
                return;

            IsActive = false;
            NoteDeactivated ();
            (adapter.SelectedControl as ButtonBase)?.ForgetKeyPresses ();
            OnDeactivate (EventArgs.Empty);
            OnLostFocus (EventArgs.Empty);
        }

        /// <summary>Gets the bounds of the Window.</summary>
        public System.Drawing.Rectangle Bounds => new System.Drawing.Rectangle (Location, Size);

        // Whether a press or release at this point falls within the double-click time and distance of the
        // last click. Read-only, so the press can ask without consuming the click the release records.
        private bool CompletesDoubleClick (System.Drawing.Point point)
            => DateTime.Now.Subtract (last_click_time).TotalMilliseconds < DOUBLE_CLICK_TIME && PointInDoubleClickRange (point);

        // Control.ModifierKeys is the keyboard state of the last real input event, recorded here where
        // the backend hands that event in. Upstream reads GetKeyState live (Control.cs ModifierKeys); no
        // backend exposes a live query, so the input handlers are the nearest equivalent. Constructing
        // a KeyEventArgs/MouseEventArgs (to call OnKeyDown by hand, say) no longer touches it (SVC-10).
        // Pointer-exit is left out: its callers (FormHost) do not carry the real modifiers.
        private static void TrackModifierKeys (Keys keys) => Control.ModifierKeys = keys & Keys.Modifiers;

        /// <summary>
        /// Rewrites a modifier key's own press or release into the key data WinForms reports for it.
        /// </summary>
        /// <remarks>
        /// Windows sends WM_KEYDOWN with the generic VK_SHIFT / VK_CONTROL / VK_MENU for a modifier, never
        /// the sided VK_LSHIFT..VK_RMENU, and upstream builds the key data as <c>wParam | ModifierKeys</c>
        /// (Control.cs, ProcessKeyEventArgs / PreProcessMessage), where ModifierKeys is GetKeyState as of
        /// that message: the key being pressed already counts as down, the key being released no longer
        /// does. So pressing Shift is <c>ShiftKey | Shift</c> and releasing it is <c>ShiftKey</c> alone.
        /// The backends report the sided key (Avalonia's LeftShift, GTK's Shift_L, ...) with the modifier
        /// state from before the event, which is what issue #773 saw as LShiftKey (160) in ProcessCmdKey.
        /// Doing it here, where every backend's key events enter, keeps it out of five key tables.
        /// The Windows keys are left alone: upstream reports LWin/RWin as they are, with no modifier flag.
        /// Releasing one side while the other is still held keeps the flag, as GetKeyState does: the sided
        /// presses are remembered here because the backends' modifier masks cannot say which side is down.
        /// </remarks>
        internal static Keys NormalizeModifierKey (Keys keys, bool down)
        {
            var key = keys & Keys.KeyCode;
            var (generic, flag) = key switch {
                Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey => (Keys.ShiftKey, Keys.Shift),
                Keys.ControlKey or Keys.LControlKey or Keys.RControlKey => (Keys.ControlKey, Keys.Control),
                Keys.Menu or Keys.LMenu or Keys.RMenu => (Keys.Menu, Keys.Alt),
                _ => (Keys.None, Keys.None),
            };

            var modifiers = keys & Keys.Modifiers;

            // A key-up can be lost (the window loses focus while a key is held), so any event whose mask
            // says a modifier is not down forgets that family's sides -- except the release of the family's
            // own key, whose mask may already describe the state after the release.
            ForgetReleasedSides (modifiers, down ? Keys.None : flag);

            if (generic == Keys.None)
                return keys;

            if (down) {
                if (key != generic)
                    held_sided_modifiers.Add (key);
                return generic | modifiers | flag;
            }

            var other_side_held = false;
            if (key == generic) {
                // A bare generic release carries no side, so it cannot leave the other side down.
                ForgetSides (flag);
            } else {
                held_sided_modifiers.Remove (key);
                other_side_held = held_sided_modifiers.Contains (OtherSide (key));
            }

            return generic | (other_side_held ? modifiers | flag : modifiers & ~flag);
        }

        // The sided modifier keys (LShiftKey .. RMenu) currently held, process-wide like Control.ModifierKeys.
        private static readonly System.Collections.Generic.HashSet<Keys> held_sided_modifiers = new ();

        private static Keys OtherSide (Keys sided) => sided switch {
            Keys.LShiftKey => Keys.RShiftKey,
            Keys.RShiftKey => Keys.LShiftKey,
            Keys.LControlKey => Keys.RControlKey,
            Keys.RControlKey => Keys.LControlKey,
            Keys.LMenu => Keys.RMenu,
            Keys.RMenu => Keys.LMenu,
            _ => Keys.None,
        };

        private static void ForgetReleasedSides (Keys modifiers, Keys except_flag)
        {
            ForgetIfUp (Keys.Shift);
            ForgetIfUp (Keys.Control);
            ForgetIfUp (Keys.Alt);

            void ForgetIfUp (Keys flag)
            {
                if (flag != except_flag && (modifiers & flag) == 0)
                    ForgetSides (flag);
            }
        }

        private static void ForgetSides (Keys flag)
        {
            var (left, right) = flag switch {
                Keys.Shift => (Keys.LShiftKey, Keys.RShiftKey),
                Keys.Control => (Keys.LControlKey, Keys.RControlKey),
                _ => (Keys.LMenu, Keys.RMenu),
            };
            held_sided_modifiers.Remove (left);
            held_sided_modifiers.Remove (right);
        }

        private MouseEventArgs BuildMouseClickArgs (MouseButtons buttons, System.Drawing.Point point, Keys keyData)
        {
            var click_count = CompletesDoubleClick (point) ? 2 : 1;

            var e = new MouseEventArgs (buttons, click_count, point.X, point.Y, System.Drawing.Point.Empty, keyData: keyData);

            last_click_time = click_count > 1 ? DateTime.MinValue : DateTime.Now;
            last_click_point = click_count > 1 ? System.Drawing.Point.Empty : point;

            return e;
        }

        /// <summary>Closes and destroys the window.</summary>
        public virtual void Close ()
        {
            if (this is Form f) {
                var args = new System.ComponentModel.CancelEventArgs ();

                f.RaiseClosing (args);

                if (args.Cancel)
                    return;

                Application.OpenForms.Remove (f);
            }

            // Closing already ran above; suppress the backend's re-entrant OnBackendClosing so
            // FormClosing isn't raised a second time (WinForms raises it once per close).
            _closingHandled = true;
            try {
                Backend.Close ();
            } finally {
                _closingHandled = false;
            }
        }

        /// <summary>
        /// Releases the window's resources. Disposing a window also detaches it from global window
        /// state (Application.OpenForms and the active-popup tracking) so a window that is disposed
        /// without an explicit <see cref="Close"/> — e.g. a <c>using</c>-scoped form — does not leak
        /// into that shared state. Mirrors WinForms, where disposing a Form removes it from
        /// Application.OpenForms.
        /// </summary>
        protected override void Dispose (bool disposing)
        {
            var wasDisposed = IsDisposed;

            Disposing = true;
            IsDisposed = true;

            if (disposing) {
                _softKeyboardObserver?.Dispose ();
                _softKeyboardObserver = null;

                if (this is Form f)
                    Application.OpenForms.Remove (f);

                ForgetActivation ();

                Application.ForgetActivePopup (this);

                // WinForms destroys the window handle when a form is disposed, so the window leaves the
                // screen whether or not anything called Close first -- and popups are routinely
                // dismissed by disposing them. Without this the backend window stayed up with nothing
                // painting into it, leaving a blank rectangle on screen after the popup had gone.
                //
                // FormClosing is deliberately not raised: disposing is not closing, and WinForms does
                // not raise it either. _closingHandled suppresses the backend's own closing callback
                // for the same reason Close() does.
                // The window is gone, so it is no longer visible -- WinForms clears this when the
                // handle is destroyed, and the paint pipeline reads it. Set before the backend call so
                // it holds even for a backend whose Close is a no-op.
                visible = false;
                shown = false;

                if (!wasDisposed && Backend is not null) {
                    _closingHandled = true;
                    disposing_without_close = true;

                    try {
                        Backend.Close ();
                    } catch (Exception) {
                        // A backend window that is already gone is the expected case here, not a
                        // failure -- and throwing out of Dispose would strand the rest of the teardown.
                    } finally {
                        _closingHandled = false;
                        disposing_without_close = false;
                    }
                }

                // Upstream's Control.Dispose disposes every child after destroying the handle, and a
                // Form is a Control. The adapter is the root this window's controls hang from, so
                // disposing it takes them all down: their Disposed handlers run, their timers and
                // animations stop, and a control that held a resource released it. Left alone, a
                // disposed form's controls lived on -- an animated PictureBox kept its animator running
                // until its next frame noticed the window had gone (#424).
                if (!wasDisposed)
                    adapter.Dispose ();

                if (keyed_paint_depth == 0)
                    ReleaseKeyedFrame ();
            }

            base.Dispose (disposing);

            Disposing = false;
        }

        /// <summary>Gets whether the window has been disposed. Mirrors WinForms Control.IsDisposed.</summary>
        public bool IsDisposed { get; private set; }

        /// <summary>Gets whether the window is currently executing its dispose logic. Mirrors WinForms Form.Disposing.</summary>
        public bool Disposing { get; private set; }

        /// <summary>
        /// Gets whether the caller must marshal to the UI thread to interact with this window.
        /// Mirrors WinForms Control.InvokeRequired (see the matching member on <see cref="Control"/>).
        /// </summary>
        public bool InvokeRequired => !Majorsilence.Forms.Backends.Platform.Backend.CheckAccess ();

        private bool enabled = true;

        /// <summary>
        /// Gets or sets whether the window accepts input. Mirrors WinForms Form.Enabled; delegates to
        /// the platform backend (the same seam modal dialogs use to disable their owner).
        /// </summary>
        public bool Enabled {
            get => enabled;
            set {
                if (enabled == value)
                    return;
                enabled = value;
                if (Backend is not null)
                    Backend.Enabled = value;
                OnEnabledChanged (EventArgs.Empty);
            }
        }

        /// <summary>Raises the EnabledChanged event.</summary>
        /// <remarks>
        /// Control declares this as a protected virtual and ported window code overrides it (to repaint
        /// disabled chrome, typically); it is declared here because a window is not a Control.
        /// </remarks>
        protected virtual void OnEnabledChanged (EventArgs e) => EnabledChanged?.Invoke (this, e);

        /// <summary>
        /// Sets the window's bounds, honouring which components <paramref name="specified"/> selects.
        /// Mirrors Control.SetBoundsCore, the single choke-point WinForms code overrides to constrain
        /// or snap a window's geometry.
        /// </summary>
        protected virtual void SetBoundsCore (int x, int y, int width, int height, BoundsSpecified specified)
        {
            var location = Location;
            var size = Size;

            var newX = specified.HasFlag (BoundsSpecified.X) ? x : location.X;
            var newY = specified.HasFlag (BoundsSpecified.Y) ? y : location.Y;
            var newWidth = specified.HasFlag (BoundsSpecified.Width) ? width : size.Width;
            var newHeight = specified.HasFlag (BoundsSpecified.Height) ? height : size.Height;

            if (newX != location.X || newY != location.Y)
                Location = new System.Drawing.Point (newX, newY);

            if (newWidth != size.Width || newHeight != size.Height) {
                Backend.Size = new System.Drawing.Size (newWidth, newHeight);

                // Synchronously, as upstream's UpdateBounds (see Form.Size, FRM-37).
                SyncAdapterBounds ();
            }
        }

        /// <summary>Raised when <see cref="Enabled"/> changes. Mirrors WinForms Control.EnabledChanged (modal dialogs toggle their owner through this property).</summary>
        public event EventHandler? EnabledChanged;

        /// <summary>Raised when the window is closed.</summary>
        public event EventHandler? Closed;

        /// <summary>
        /// The control standing in for the window's CLIENT surface — what application code puts
        /// controls on, and what the window-level members that describe the client area forward to.
        /// </summary>
        /// <remarks>
        /// The root <c>adapter</c> spans the whole window, chrome included. On a <see cref="Form"/>
        /// that chrome is a title bar this library draws itself, so the two differ, and it is the
        /// client half that <c>Padding</c>, the ambient properties, the context menu and the forwarded
        /// control events mean. Everything genuinely about the window as a whole — bounds, painting,
        /// the input entry point, the focus root — stays on <c>adapter</c>.
        /// </remarks>
        internal virtual Control ContentRoot => adapter;

        /// <summary>
        /// <see cref="ContentRoot"/> as a <see cref="ScrollableControl"/>, for the <c>AutoScroll</c>
        /// surface.
        /// </summary>
        internal ScrollableControl ContentScrollRoot => ContentRoot as ScrollableControl ?? adapter;

        /// <summary>Gets the collection of controls contained by the window.</summary>
        /// <remarks>
        /// Virtual because <see cref="Form"/> separates client from non-client: the title bar it draws
        /// must not appear in — or take space from — the collection application code sees.
        /// </remarks>
        public virtual Control.ControlCollection Controls => adapter.Controls;

        /// <summary>Gets or sets the window's default font. Mirrors WinForms Form.Font; forwarded to
        /// the root control adapter so child controls inherit it.</summary>
        public virtual Majorsilence.Forms.Drawing.Font? Font {
            get => adapter?.Font;
            set {
                if (adapter is null || value is null)
                    return;

                adapter.Font = value;
                OnFontChanged (EventArgs.Empty);
            }
        }

        /// <summary>Gets or sets the cursor shown over the window. Mirrors WinForms Form.Cursor.</summary>
        /// <remarks>Inherited by every control on the window that has no cursor of its own, as a Form's
        /// children inherit it upstream, where the form is their parent control.</remarks>
        public Cursor? Cursor {
            get => window_cursor;
            set {
                if (window_cursor == value)
                    return;

                window_cursor = value;

                // Over a control, what shows is that control's cursor, which now inherits this one
                // unless it has its own; anywhere else, this one.
                if (HoveredControl is { } hovered && hovered.FindForm () == this) {
                    RefreshHoverCursor ();
                } else {
                    current_cursor = value;

                    if (override_cursor is null)
                        ApplyBackendCursor (value?.CursorType ?? Backends.CursorType.Arrow);
                }

                cursor_changed?.Invoke (this, EventArgs.Empty);
            }
        }

        private Cursor? override_cursor;

        /// <summary>
        /// Gets or sets a cursor that takes priority over <see cref="Cursor"/> while it is set, without
        /// disturbing the configured value underneath. Mirrors <c>Control.OverrideCursor</c> -- see its
        /// remarks for why a control (or, here, a window's own content) needs this rather than writing
        /// and restoring <see cref="Cursor"/> itself.
        /// </summary>
        protected Cursor? OverrideCursor {
            get => override_cursor;
            set {
                override_cursor = value;
                ApplyBackendCursor ((value ?? current_cursor)?.CursorType ?? Backends.CursorType.Arrow);
            }
        }

        /// <summary>WinForms compatibility. Majorsilence.Forms always renders double-buffered; the
        /// value is stored but has no effect.</summary>
        public bool DoubleBuffered { get; set; } = true;

        private Padding margin = new Padding (3);

        /// <summary>WinForms compatibility: the window's outer margin. Stored for designer parity;
        /// top-level windows have no layout parent to consume it.</summary>
        public Padding Margin {
            get => margin;
            set {
                if (margin == value)
                    return;

                margin = value;
                OnMarginChangedCore ();
            }
        }

        /// <summary>Raised when the window's client area is double-clicked. Mirrors WinForms
        /// Form.DoubleClick; forwards to the root control adapter.</summary>
        public event EventHandler? DoubleClick {
            add => adapter.DoubleClick += value;
            remove => adapter.DoubleClick -= value;
        }

        /// <summary>Gets the current style of this window instance.</summary>
        public virtual ControlStyle CurrentStyle => Style;

        /// <summary>
        /// Renders one frame of the Majorsilence.Forms scene into the supplied canvas. This is the
        /// backend-neutral paint pipeline: a platform backend creates/locks a surface at the physical
        /// pixel size and calls this. <paramref name="physW"/>/<paramref name="physH"/> are physical
        /// pixels; <paramref name="scaling"/> is the device scale factor.
        /// </summary>
        internal void RenderFrame (Majorsilence.Forms.Drawing.Rendering.RenderCanvas canvas, int physW, int physH, double scaling)
        {
            // A keyed window is painted off to one side, so its key colour can be taken out before the
            // frame reaches the window (FRM-38).
            if (!IsDisposed && this is Form { IsMdiChild: false } form && !form.TransparencyKey.IsEmpty && physW > 0 && physH > 0
                && Backend is Backends.ITransparencyKeyBackend { ClearsKeyedPixels: true }) {
                // A paint inside a paint (a handler that pumps or captures) gets a buffer of its own;
                // the cached one is still being drawn into.
                var nested = keyed_paint_depth > 0;

                if (!nested && (keyed_frame is null || keyed_frame.Width != physW || keyed_frame.Height != physH)) {
                    keyed_frame?.Dispose ();
                    keyed_frame = new Majorsilence.Forms.Drawing.Rendering.RenderBuffer (physW, physH, Majorsilence.Forms.Drawing.Rendering.RenderPixelFormat.Bgra8888);
                }

                var frame = nested
                    ? new Majorsilence.Forms.Drawing.Rendering.RenderBuffer (physW, physH, Majorsilence.Forms.Drawing.Rendering.RenderPixelFormat.Bgra8888)
                    : keyed_frame!;
                keyed_paint_depth++;

                try {
                    using (var paint = frame.Open (subpixelText: false)) {
                        paint.Render.Clear ();
                        PaintFrame (paint.Render, physW, physH, scaling);
                    }

                    ClearKeyColor (frame, form.TransparencyKey);
                    canvas.Clear ();
                    canvas.DrawBuffer (frame, 0, 0);
                    canvas.Flush ();
                } finally {
                    keyed_paint_depth--;

                    if (nested)
                        frame.Dispose ();

                    // A paint handler disposed the form; Dispose left the buffer to this paint.
                    if (IsDisposed && keyed_paint_depth == 0)
                        ReleaseKeyedFrame ();
                }
            } else {
                if (keyed_paint_depth == 0)
                    ReleaseKeyedFrame ();

                PaintFrame (canvas, physW, physH, scaling);
            }

            FrameRendered?.Invoke (this);
        }

        private Majorsilence.Forms.Drawing.Rendering.RenderBuffer? keyed_frame;
        private int keyed_paint_depth;

        /// <summary>Whether a keyed frame buffer is held; for tests.</summary>
        internal bool HoldsKeyedFrame => keyed_frame is not null;

        private void ReleaseKeyedFrame ()
        {
            keyed_frame?.Dispose ();
            keyed_frame = null;
        }

        // Every pixel of exactly the key colour becomes fully transparent, as upstream's colour key does:
        // an antialiased edge that only approaches the colour stays.
        private static void ClearKeyColor (Majorsilence.Forms.Drawing.Rendering.RenderBuffer buffer, System.Drawing.Color key)
        {
            var opaque_key = unchecked((int)0xFF000000) | (key.ToArgb () & 0x00FFFFFF);
            var row = new int[buffer.Width];

            for (var y = 0; y < buffer.Height; y++) {
                var address = IntPtr.Add (buffer.Pixels, y * buffer.RowBytes);
                System.Runtime.InteropServices.Marshal.Copy (address, row, 0, row.Length);

                var changed = false;

                for (var x = 0; x < row.Length; x++) {
                    if (row[x] == opaque_key) {
                        row[x] = 0;
                        changed = true;
                    }
                }

                if (changed)
                    System.Runtime.InteropServices.Marshal.Copy (row, 0, address, row.Length);
            }
        }

        private void PaintFrame (Majorsilence.Forms.Drawing.Rendering.RenderCanvas canvas, int physW, int physH, double scaling)
        {
            using var theme_scope_entered = Majorsilence.Forms.ThemeScope.EnterFor (this);
            // Every backend reaches here with the window's current scale, so this is where a move to a
            // monitor of another scale is first seen -- ahead of the frame, so handlers that rescale
            // fonts or cached art do it before anything is drawn.
            CheckDpiChanged ();

            var surface = new Majorsilence.Forms.Drawing.Rendering.RenderSurfaceInfo (physW, physH, Majorsilence.Forms.Drawing.Rendering.RenderPixelFormat.Bgra8888);

            // Adapter and border widths are in LOGICAL pixels; canvas draws in PHYSICAL pixels.
            var logicalW = (int)Math.Round (physW / scaling);
            var logicalH = (int)Math.Round (physH / scaling);

            var border = CurrentStyle.Border;
            var borderLeft = border.Left.GetWidth ();
            var borderTop = border.Top.GetWidth ();
            var physBorderLeft = (int)(borderLeft * scaling);
            var physBorderTop = (int)(borderTop * scaling);
            var physBorderRight = (int)(border.Right.GetWidth () * scaling);
            var physBorderBottom = (int)(border.Bottom.GetWidth () * scaling);

            SyncAdapterBounds (logicalW, logicalH);

            // A shaped window paints only inside its region. The region is in logical units and the
            // canvas in physical ones, so the boundary path is scaled across rather than clipped raw.
            var clipped = false;

            if (Region is { } shape) {
                canvas.Save ();
                clipped = true;

                // An empty region means "paint nothing" -- how a drag overlay is built before it has any guides to
                // show -- which the clip spells out, as clipping to the empty path would clip nothing.
                canvas.ClipWindowRegion (shape, (float) scaling, 0, 0);
            }

            var e = new PaintEventArgs (surface, canvas, scaling);

            // A Form's OnPaintBackground / OnPaint overrides and Paint handlers draw in logical units,
            // like a control's (EVT-37); the window's own background and border are device pixels.
            using (e.LogicalSpace ())
                OnPaintBackground (e);

            e.Render.DrawBorder (new System.Drawing.Rectangle (0, 0, physW, physH), CurrentStyle);

            using (e.LogicalSpace ()) {
                // The client area is the origin and the clip, as upstream's WM_PAINT DC is for a Form
                // (EVT-38): (0, 0) is inside the border and below a caption this library draws, so a
                // watermark or grid drawn in Paint lines up with the controls rather than sliding
                // under the title bar. Translated by the device offset the children are composited at
                // (ControlAdapter.ChildPaintOffset plus the content root's own), so the two agree at
                // any scale.
                var client = ContentRoot;
                var client_x = physBorderLeft + (ReferenceEquals (client, adapter) ? 0 : client.ScaledLeft);
                var client_y = physBorderTop + (ReferenceEquals (client, adapter) ? 0 : client.ScaledTop);

                canvas.Translate ((float) (client_x / scaling), (float) (client_y / scaling));
                canvas.ClipRectLTRB (0, 0, client.Width, client.Height);

                // WinForms' Form derives from Control, so a Form.Paint handler runs immediately after
                // OnPaint and before the child controls are drawn. WindowBase is not a Control, so the
                // Paint event it declares has to be raised by hand here, mirroring Control.RaisePaint:
                // only when the base OnPaint was reached, since upstream that is what invokes it (EVT-20).
                // Without this, `form.Paint += handler` compiles and silently never fires.
                //
                // Drawing here survives: the client area's own background pass below is a no-op, because
                // Control.OnPaintBackground returns early for ControlAdapter, so nothing repaints over
                // this before the children go down on top.
                e.PaintEventRequested = false;
                OnPaint (e);

                if (e.PaintEventRequested)
                    Paint?.Invoke (this, e);

                PaintSizeGrip (e);
            }

            // Clip canvas to the inner client area (excludes borders). The right and bottom edges are
            // exclusive, so the inner area ends at physW - physBorderRight. It used to end one pixel
            // further, which with a one-pixel border excluded nothing on those two sides: the adapter is
            // laid out at the window's full size from the top-left border inward, so anything filling the
            // client area -- a docked panel, a message box's button strip -- painted over the right and
            // bottom frame while the left and top stayed, and the frame looked cut off on two sides.
            canvas.ClipRectLTRB (physBorderLeft, physBorderTop, physW - physBorderRight, physH - physBorderBottom);

            adapter.RaisePaintBackground (e);
            adapter.RaisePaint (e);

            if (clipped)
                canvas.Restore ();

            canvas.Flush ();
        }

        /// <summary>
        /// Renders the window's current scene offscreen and returns it as PNG bytes, at the window's
        /// client size and its current <see cref="Scaling"/> (so a 2x display yields a 2x image).
        /// </summary>
        /// <remarks>
        /// Works on every backend, not only Headless: the scene is drawn by this library into a Skia
        /// surface on every host, so rendering it into a surface of our own is the same pipeline the
        /// host's frame loop runs, without asking the host toolkit (or the OS) for its pixels. That is
        /// also its limit: what the host draws itself is not in the image -- native title bar and
        /// decorations, and natively hosted controls such as a web view. Call it on the UI thread.
        /// </remarks>
        public byte[] CapturePng ()
        {
            var scaling = Scaling > 0 ? Scaling : 1;
            var client = Backend.ClientSize;
            var physW = Math.Max (1, (int) Math.Round (client.Width * scaling));
            var physH = Math.Max (1, (int) Math.Round (client.Height * scaling));

            using (var buffer = new Majorsilence.Forms.Drawing.Rendering.RenderBuffer (physW, physH, Majorsilence.Forms.Drawing.Rendering.RenderPixelFormat.Bgra8888)) {
                using (var paint = buffer.Open (subpixelText: false))
                    RenderFrame (paint.Render, physW, physH, scaling);

                var png = buffer.EncodePng ();

                // Painting clears the controls' dirty flags, and a host frame loop that skips clean
                // frames (Avalonia's does) would then never present a change that arrived just before
                // the capture. Asking for a frame keeps the screen in step with what was captured.
                Backend.Invalidate ();

                return png;
            }
        }

        /// <summary>
        /// Raised after any window draws a frame. The browser's accessibility DOM (AriaDomMirror) follows
        /// the UI by it: whatever a reader would notice changing also repaints.
        /// </summary>
        internal static event Action<WindowBase>? FrameRendered;

        // The scale the controls last heard about; zero until the first frame establishes one.
        private double dpi_scaling;

        /// <summary>
        /// Tells the window and its controls the DPI has changed, when <see cref="Scaling"/> differs from
        /// what they last heard (EVT-32).
        /// </summary>
        /// <remarks>
        /// The order is Windows' for a per-monitor-v2 window: WM_DPICHANGED_BEFOREPARENT to the child
        /// tree bottom-up, WM_DPICHANGED to the form, then WM_DPICHANGED_AFTERPARENT top-down. The
        /// backends report no change themselves, so this compares on each frame and when
        /// <see cref="Application.UiScale"/> is set.
        /// </remarks>
        internal void CheckDpiChanged ()
        {
            var previous = dpi_scaling;
            var current = Scaling;
            dpi_scaling = current;

            if (previous == 0 || previous == current)
                return;

            foreach (var child in adapter.Controls.GetAllControls ().ToArray ())
                child.RaiseDpiChangedBeforeParent ();

            OnWindowDpiChanged ((int) (previous * 96), (int) (current * 96));

            foreach (var child in adapter.Controls.GetAllControls ().ToArray ())
                child.RaiseDpiChangedAfterParent ();
        }

        // Form raises its DpiChanged event from here; a bare window has none.
        private protected virtual void OnWindowDpiChanged (int deviceDpiOld, int deviceDpiNew) { }

        /// <summary>
        /// Gives the root adapter the window's own client bounds and lays the child controls out against
        /// them, ahead of anything painting.
        /// </summary>
        /// <remarks>
        /// <see cref="RenderFrame"/> sizes the adapter from the surface it is handed, and for a long time
        /// that was the only thing that sized it at all: until the first frame was painted the adapter
        /// stayed 0x0, so every docked or anchored child laid out before then measured against nothing.
        /// A <c>Load</c> handler reading a docked panel's Width got 0, an explicit <c>PerformLayout</c>
        /// produced a layout the first paint then silently redid, and headless code -- which never paints
        /// -- could not lay a window out at all without reaching in and sizing the adapter itself.
        /// WinForms has no such window: a form's client rectangle is real as soon as it has a size, well
        /// before anything is drawn.
        /// </remarks>
        internal void SyncAdapterBounds ()
        {
            // A form hosted inside another window (MDI child, panel host) is drawn at whatever size its host
            // allots it, which is not this window's client size. It used to stand aside here and leave the
            // host's paint pass to size it, so a hosted form laid out only when painted: an MDI child kept
            // the layout it was shown with through maximize, a parent resize and a ClientSize assignment
            // (issue #682), its ClientSize reporting the new size and its Dock = Fill controls the old.
            if (IsFrameHosted) {
                if (HostedContentSize is { } hosted)
                    SyncAdapterBounds (hosted.Width, hosted.Height);
                return;
            }

            SyncAdapterBounds (Backend.ClientSize.Width, Backend.ClientSize.Height);
        }

        // Both callers share the resize bookkeeping so the events fire exactly once per real size change,
        // whichever path notices it first.
        private void SyncAdapterBounds (int logicalW, int logicalH)
        {
            var border = CurrentStyle.Border;
            var borderLeft = border.Left.GetWidth ();
            var borderTop = border.Top.GetWidth ();

            if (adapter.Left == borderLeft && adapter.Top == borderTop &&
                adapter.Width == logicalW && adapter.Height == logicalH)
                return;

            adapter.SetBounds (borderLeft, borderTop, logicalW, logicalH);
            OnGeometryChanged ();
            adapter.PerformLayout ();

            // The adapter's pass places the chrome and the client area; the controls the application
            // added live one level further in and need their own. A no-op when the two are the same.
            if (!ReferenceEquals (ContentRoot, adapter))
                ContentRoot.PerformLayout ();
            OnClientLayoutChanged ();
            OnResize (EventArgs.Empty);
            KeepOverlaysOnScreen ();
        }

        // On a phone or in a browser a dialog lies on top of the one window there is. When that turns or is resized nothing else
        // moves the dialog, and its buttons could be left off the screen.
        private void KeepOverlaysOnScreen ()
        {
            if (!Backend.IsSingleView || Backend is Backends.IOverlayWindowBackend { IsOverlay: true })
                return;

            foreach (var form in Application.OpenForms.ToArray ())
                if (form != this && form.Backend is Backends.IOverlayWindowBackend { IsOverlay: true })
                    form.ReturnToScreen ();
        }

        // Whether this window's content is drawn inside another window rather than into a surface of its
        // own. Overridden by Form, which can be an MDI child or panel-hosted.
        internal virtual bool IsFrameHosted => false;

        // The logical size the host of a frame-hosted window gives its content, or null when there is none
        // to lay out against (not hosted, or minimized to a caption). Overridden by Form.
        internal virtual System.Drawing.Size? HostedContentSize => null;

        // Where a point in this window's client area is on the desktop, when the window is drawn inside another
        // window and so has no on-screen window of its own; false for a window that has one. Overridden by Form.
        internal virtual bool TryHostedPointToScreen (System.Drawing.Point client, out System.Drawing.Point screen)
        {
            screen = default;
            return false;
        }

        /// <summary>Raised when the window is deactivated.</summary>
        public event EventHandler? Deactivated;

        /// <summary>Raised when the window becomes the active window.</summary>
        public event EventHandler? Activated;

        /// <summary>
        /// Raised when the platform's back button or gesture is pressed (register item F11) -- a mobile
        /// concept, real on Android and iOS, with no desktop equivalent to raise it from. Set
        /// <see cref="System.ComponentModel.CancelEventArgs.Cancel"/> to keep the app open (closing a
        /// sheet, stepping back a screen within the app) instead of the platform's own default back
        /// behaviour, which proceeds unhandled -- popping the activity, or exiting the app if nothing is
        /// left to pop.
        /// </summary>
        public event EventHandler<System.ComponentModel.CancelEventArgs>? BackRequested;

        /// <summary>
        /// Called by a backend when the platform back button/gesture fires. Returns whether a handler
        /// asked to stay (cancelled it). Public, like <see cref="Application.RaiseSuspended"/> -- the only
        /// caller (<c>AvaloniaPlatformBackend.RaiseBackRequested</c>) lives in a separate backend assembly,
        /// not this one. With a modal dialog open the press is the dialog's, not that of the form it has disabled:
        /// unless a handler of the dialog's own keeps it open, Back cancels it as Escape does.
        /// </summary>
        public bool RaiseBackRequested ()
        {
            if (this is Form && Application.ActiveModalForm is { IsModalDialog: true } modal) {
                if (!modal.RaiseOwnBackRequested ())
                    modal.CancelDialog ();
                return true;
            }

            return RaiseOwnBackRequested ();
        }

        private bool RaiseOwnBackRequested ()
        {
            var args = new System.ComponentModel.CancelEventArgs ();
            BackRequested?.Invoke (this, args);
            return args.Cancel;
        }

        /// <summary>Gets the default size of the window.</summary>
        protected virtual System.Drawing.Size DefaultSize => new System.Drawing.Size (100, 100);

        /// <summary>Gets the default style for all windows of this type.</summary>
        public static ControlStyle DefaultStyle = new ControlStyle (Control.DefaultStyle,
            (style) => {
                style.BackgroundColor = Theme.BackgroundColor;
            });

        /// <summary>Gets the unscaled bounds of the form not including borders.</summary>
        public System.Drawing.Rectangle DisplayRectangle {
            get {
                // A hosted window's backend is never shown, and its client size is the one it had when it was
                // hosted; the area it is laid out in is the root adapter's, which its host sizes (#682).
                var size = IsFrameHosted ? adapter.Size : Backend.ClientSize;
                var border = CurrentStyle.Border;

                return new System.Drawing.Rectangle (
                    border.Left.GetWidth (),
                    border.Top.GetWidth (),
                    size.Width - border.Right.GetWidth () - border.Left.GetWidth (),
                    size.Height - border.Top.GetWidth () - border.Bottom.GetWidth ());
            }
        }

        /// <summary>
        /// Gets the client area of the window, as WinForms' <c>Control.ClientRectangle</c> does: the size
        /// of the client area at the origin. A form paints and hit-tests against this constantly, and it
        /// is inherited for free on a WinForms Form; here Form derives from this type rather than from
        /// Control, so it has to be declared.
        /// </summary>
        /// <remarks>
        /// The client region, so on a <see cref="Form"/> drawing its own caption this excludes it —
        /// the same region <see cref="Form.ClientSize"/> reports and the one a child at (0, 0) sits in.
        /// </remarks>
        public System.Drawing.Rectangle ClientRectangle =>
            new System.Drawing.Rectangle (System.Drawing.Point.Empty, ClientAreaSize);

        // Backend.ClientSize spans the whole window; Form narrows it to exclude the caption it draws.
        private protected virtual System.Drawing.Size ClientAreaSize => Backend.ClientSize;

        /// <summary>
        /// The device safe-area insets in logical pixels — the strips along the window edges covered by
        /// a status bar, camera notch, rounded corner or home indicator. <see cref="Padding.Empty"/> on
        /// desktop and in the browser; non-empty only on Android/iOS, where the backend pushes it in via
        /// <see cref="HandleSafeAreaChanged"/>. <see cref="Form"/> deflates its client layout by this so
        /// docked and anchored controls stay clear of the unsafe strips.
        /// </summary>
        public Padding SafeArea { get; private set; }

        // ── Neutral single-view push handlers (backend-specific; called only by a backend that has a
        // device safe area or an on-screen keyboard -- the Avalonia single-view host. Same pattern as
        // the gesture handlers below: not part of the IWindowBackend/IPlatformBackend seam, so a backend
        // that never calls them just never insets, with nothing to implement) ──

        /// <summary>Called by the backend when the device safe-area insets change (rotation, keyboard, …).</summary>
        internal void HandleSafeAreaChanged (Padding safeAreaLogical)
        {
            if (SafeArea == safeAreaLogical)
                return;

            SafeArea = safeAreaLogical;
            OnSafeAreaChanged ();
            SyncAdapterBounds ();
        }

        /// <summary>Lets <see cref="Form"/> react to a safe-area change before the relayout.</summary>
        private protected virtual void OnSafeAreaChanged () { }

        /// <summary>
        /// Called by the backend when the on-screen keyboard opens or closes. <paramref name="occludedRectLogical"/>
        /// is the window-relative rectangle the keyboard now covers, or <see cref="System.Drawing.Rectangle.Empty"/>
        /// when it closed. Scrolls the focused control clear of the keyboard.
        /// </summary>
        internal void HandleInputPaneChanged (System.Drawing.Rectangle occludedRectLogical)
        {
            // Shrink the form's client area by the keyboard, the way Android's adjustResize would. Scrolling
            // alone is not enough: the scroller's viewport still reaches behind the keyboard, so a field near
            // the end of the content has nowhere to scroll to and stays covered.
            var inset = occludedRectLogical.IsEmpty ? 0 : occludedRectLogical.Height;
            if (inset != KeyboardInset) {
                KeyboardInset = inset;
                OnSafeAreaChanged ();
                SyncAdapterBounds ();
            }

            // The control holding focus, not Form.ActiveControl: that names a nested container rather
            // than the field inside it.
            var focused = adapter.SelectedControl;
            if (focused is null)
                return;

            // The viewport already excludes the keyboard, so nothing extra is kept clear at the bottom.
            focused.ScrollControlIntoView (focused, 0);
        }

        /// <summary>True on a touch single-view host (Android, iOS, browser).</summary>
        internal bool IsSingleViewHost => Backend.IsSingleView;

        /// <summary>
        /// True when the point (device pixels, window space) lies over a scroll bar. The single-view host
        /// uses it to let a finger drag the thumb instead of treating the drag as a swipe of the content.
        /// </summary>
        internal bool CapturesTouchDragAt (int xDevice, int yDevice)
        {
            Control control = adapter;
            var local = new System.Drawing.Point (DeviceToLogical (xDevice), DeviceToLogical (yDevice));
            while (control.Controls.FindVisibleChildAt (local) is { } child) {
                local = new System.Drawing.Point (local.X - child.Left, local.Y - child.Top);
                control = child;
                if (control is ScrollBar || control.CapturesTouchDrag)
                    return true;
            }
            return false;
        }

        /// <summary>Logical height of the on-screen keyboard currently covering the bottom of the window; 0 when it is closed.</summary>
        internal int KeyboardInset { get; private set; }

        /// <summary>The safe area plus the on-screen keyboard: what a form's client area is deflated by.</summary>
        internal Padding SafeAreaWithKeyboard =>
            KeyboardInset <= SafeArea.Bottom
                ? SafeArea
                : new Padding (SafeArea.Left, SafeArea.Top, SafeArea.Right, KeyboardInset);

        /// <summary>
        /// The caret rectangle of the focused text control in logical window coordinates, or null when
        /// no text control is focused. A single-view backend uses it to place the on-screen keyboard's
        /// suggestion strip and to keep the caret visible above the keyboard.
        /// </summary>
        internal System.Drawing.Rectangle? TryGetCaretRectangleLogical ()
        {
            // The control holding focus, not Form.ActiveControl: that names a nested container rather
            // than the field inside it.
            var focused = adapter.SelectedControl;
            if (focused is ITextInputControl custom && focused is not TextBoxBase) {
                var caret = custom.CaretBounds;
                for (Control? c = focused; c is not null and not ControlAdapter; c = c.Parent)
                    caret.Offset (c.Bounds.Location);
                return caret;
            }

            if (focused is not TextBox tb)
                return null;

            // Accumulate logical offsets up to the adapter -- Control.PointToScreen's non-top branch
            // without the desktop-scale conversion, since we want logical window coordinates.
            var p = tb.GetPositionFromCharIndex (tb.SelectionStart);
            for (Control? c = tb; c is not null and not ControlAdapter; c = c.Parent)
                p.Offset (c.Bounds.Location);

            return new System.Drawing.Rectangle (p.X, p.Y, 1, System.Math.Min (tb.Height, 22));
        }

        internal virtual bool HandleMouseDown (int x, int y) => false;

        // The form's size grip (Form.SizeGripStyle), drawn in the client area's logical space after Paint.
        internal virtual void PaintSizeGrip (PaintEventArgs e) { }

        // The end of a size or move drag the window itself started; Form raises ResizeEnd here.
        internal virtual void EndSizeMove () { }

        // The drag-and-drop session's cursor feedback: the backend cursor, not a control's Cursor
        // property, so nothing an application set is disturbed.
        internal void SetDragCursor (Cursor cursor) => ApplyBackendCursor (cursor.CursorType);

        internal virtual bool HandleMouseMove (int x, int y)
        {
            // WM_SETCURSOR: the move puts the control's own cursor back, ending a Cursor.Current override.
            ApplyBackendCursor (current_cursor?.CursorType ?? Backends.CursorType.Arrow);
            Majorsilence.Forms.Cursor.Track (current_cursor);
            return false;
        }

        /// <summary>Hides the window without destroying it.</summary>
        public void Hide ()
        {
            // Not visible yet while Load runs, so upstream's Hide () there changes nothing and the form is shown as
            // usual. Here it took down the native window, which the rest of the show sequence never put back.
            if (raising_load && !visible)
                return;

            visible = false;

            // A frame-hosted form has no OS window to hide -- hiding it means hiding the frame that
            // composites it. Calling Backend.Hide would be a no-op at best on a window that was never
            // shown, leaving the form still painted inside its host. The popup bookkeeping below is
            // shared: it tracks a window that is going away regardless of how it was displayed.
            if (this is Form { PanelHost: { } frame })
                frame.Visible = false;
            else
                Backend.Hide ();

            Application.ForgetActivePopup (this);

            OnVisibleChanged (EventArgs.Empty);

            // Hiding a modal dialog ends it. Upstream's modal loop tests CheckCloseDialog, which exits
            // as soon as the form is not Visible and hands back Cancel. Here the loop only watched
            // dialog_task, so a dialog written as `this.Hide ()` -- older code, and wizards that hide
            // themselves before opening the next window -- left ShowDialog pumping forever with the
            // owner still disabled, which presents as a hung application.
            if (this is Form { dialog_task: not null } dialog) {
                if (dialog.DialogResult == DialogResult.None)
                    dialog.DialogResult = DialogResult.Cancel;

                dialog.CompleteClose ();
            }
        }

        /// <summary>Marks the entire window as needing to be redrawn.</summary>
        public virtual void Invalidate ()
        {
            // The backend schedules the repaint via Avalonia's InvalidateVisual, which must run on the
            // UI thread. WinForms code frequently invalidates from an async continuation that -- absent a
            // UI SynchronizationContext -- resumes on a thread-pool thread (e.g. a grid rebound after
            // awaiting its data). Calling the backend directly from there would no-op, leaving freshly
            // loaded content unpainted until the next input event. Marshal to the UI thread when needed;
            // Post is fire-and-forget, so this never blocks (and cannot deadlock sync-over-async code).
            //
            // HasMessageLoop is the second, load-bearing half, for the same reason it is in
            // ControlAndFormParity.Dispatch: posting only enqueues, and the queue is drained by the
            // message loop. With no loop running, posting drops the repaint on the floor for good --
            // and silently, which is worse than repainting on the "wrong" thread. That is not a corner
            // case: the backend's UI thread is pinned by whichever thread constructs the first window
            // (WindowBase's constructor calls Platform.Backend.Initialize), so any host -- or test --
            // that creates a window on one thread and invalidates from another before Application.Run
            // lands here. It cost a red CI gate, where a theme change repainted nothing at all because
            // the invalidate went into a queue nobody would ever drain.
            if (Majorsilence.Forms.Backends.Platform.Backend.CheckAccess () || !Application.HasMessageLoop)
                Backend.Invalidate ();
            else
                Majorsilence.Forms.Backends.Platform.Backend.Post (Backend.Invalidate);
        }

        /// <summary>Marks the specified portion of the window as needing to be redrawn.</summary>
        public void Invalidate (System.Drawing.Rectangle rectangle) => Invalidate ();

        /// <summary>Marks the window as needing to be redrawn. Mirrors WinForms Invalidate(bool);
        /// children repaint with the window here regardless.</summary>
        public void Invalidate (bool invalidateChildren) => Invalidate ();

        /// <summary>Forces the window and every control on it to repaint, painting the controls before
        /// this returns. Mirrors WinForms Control.Refresh.</summary>
        /// <remarks>Upstream is <c>Invalidate (true); Update ();</c> (Control.cs Refresh); see
        /// <see cref="Update"/> for what is synchronous here.</remarks>
        public void Refresh ()
        {
            Invalidate ();
            adapter.Invalidate (true);
            Update ();
        }

        // Validate lives with the rest of the validation members below. It used to `return true` here
        // without raising anything, so a form that gated a Save button on Validate () always saved.

        /// <summary>Executes the specified delegate asynchronously on the window's UI thread.</summary>
        public void BeginInvoke (Action action)
        {
            Guard.ThrowIfNull (action);
            Majorsilence.Forms.Backends.Platform.Backend.Post (action);
        }

        /// <summary>Executes the specified delegate asynchronously on the window's UI thread with the given arguments. Mirrors WinForms Control.BeginInvoke(Delegate, Object[]).</summary>
        public void BeginInvoke (Delegate method, params object?[]? args)
        {
            Guard.ThrowIfNull (method);
            Majorsilence.Forms.Backends.Platform.Backend.Post (() => method.DynamicInvoke (args));
        }

        /// <summary>Executes the specified delegate synchronously on the window's UI thread.</summary>
        public void Invoke (Action action)
        {
            Guard.ThrowIfNull (action);
            Majorsilence.Forms.Backends.Platform.Backend.Invoke (action);
        }

        /// <summary>Executes the specified delegate synchronously on the window's UI thread with the given arguments and returns its result. Mirrors WinForms Control.Invoke(Delegate, Object[]).</summary>
        public object? Invoke (Delegate method, params object?[]? args)
        {
            Guard.ThrowIfNull (method);
            object? result = null;
            Majorsilence.Forms.Backends.Platform.Backend.Invoke (() => result = method.DynamicInvoke (args));
            return result;
        }

        /// <summary>
        /// Executes the specified delegate synchronously on the window's UI thread and returns its
        /// result, typed. Mirrors <see cref="Control.Invoke{T}(Func{T})"/> -- Form isn't a Control here,
        /// so it needs its own copy; ported code that overrides a Form/window-hierarchy method and calls
        /// <c>Invoke(() => someTypedExpression)</c> otherwise silently binds to the void-returning
        /// <see cref="Invoke(Action)"/> overload instead (the lambda converts to either), discarding the
        /// value rather than failing to compile.
        /// </summary>
        public T Invoke<T> (Func<T> func)
        {
            Guard.ThrowIfNull (func);
            T result = default!;
            Majorsilence.Forms.Backends.Platform.Backend.Invoke (() => result = func ());
            return result;
        }

        /// <summary>
        /// Gets an opaque nonzero token standing in for the native window handle. WinForms code
        /// reads Handle to force handle creation before Invoke; the compat window has no HWND.
        /// </summary>
        public IntPtr Handle => (IntPtr)(GetHashCode () | 1);

        /// <summary>Gets or sets the image drawn behind the window's controls.</summary>
        /// <remarks>
        /// Forwarded to the root adapter, which fills the window's client area and already knows how to
        /// paint a background image. Previously the layout below was stored and ignored, so a form with
        /// a background image simply showed none.
        /// </remarks>
        public virtual Majorsilence.Forms.Drawing.Image? BackgroundImage {
            get => adapter.BackgroundImage;
            set => adapter.BackgroundImage = value;
        }

        /// <summary>Gets or sets how <see cref="BackgroundImage"/> is laid out.</summary>
        public virtual ImageLayout BackgroundImageLayout {
            get => adapter.BackgroundImageLayout;
            set => adapter.BackgroundImageLayout = value;
        }

        /// <summary>Gets or sets user data associated with the window. Mirrors WinForms Control.Tag.</summary>
        public object? Tag { get; set; }

        /// <summary>Raised when the window surface is painted. Declared for WinForms source compat; the compat window paints through its root adapter and does not raise this yet.</summary>
#pragma warning disable CS0067
        public event PaintEventHandler? Paint;
#pragma warning restore CS0067

        /// <summary>
        /// Gets or sets the context menu shown when the window itself is right-clicked.
        /// </summary>
        /// <remarks>
        /// Forwarded to the root adapter, which is both the right object and what makes this WORK: the
        /// adapter is the window's client surface, so a right-click on the window's background lands on it,
        /// and <see cref="Control.RaiseClick"/> already opens a control's own context menu there. This
        /// used to be a stored value nothing read, so a form with a ContextMenuStrip assigned in the
        /// designer showed nothing when right-clicked while its child controls' menus worked -- which
        /// reads as the form's menu being broken rather than absent.
        /// </remarks>
        public ContextMenuStrip? ContextMenuStrip {
            get => ContentRoot.ContextMenuStrip;
            set => ContentRoot.ContextMenuStrip = value;
        }

        /// <summary>Gets or sets the legacy context menu shown when the window is right-clicked.</summary>
        /// <inheritdoc cref="ContextMenuStrip" path="/remarks"/>
        public virtual ContextMenu? ContextMenu {
            get => ContentRoot.ContextMenu;
            set => ContentRoot.ContextMenu = value;
        }

        /// <summary>Raised when <see cref="ContextMenu"/> changes.</summary>
        public event EventHandler? ContextMenuChanged {
            add => ContentRoot.ContextMenuChanged += value;
            remove => ContentRoot.ContextMenuChanged -= value;
        }

        /// <summary>Raised when <see cref="ContextMenuStrip"/> changes.</summary>
        public event EventHandler? ContextMenuStripChanged {
            add => ContentRoot.ContextMenuStripChanged += value;
            remove => ContentRoot.ContextMenuStripChanged -= value;
        }

        /// <summary>Gets or sets the input method editor mode for the window.</summary>
        /// <remarks>Forwarded to the root adapter so the window's children inherit it through the same
        /// chain they inherit a parent control's.</remarks>
        public ImeMode ImeMode {
            get => ContentRoot.ImeMode;
            set => ContentRoot.ImeMode = value;
        }

        /// <summary>Gets the default IME mode for this window type, used by <see cref="ResetImeMode"/>.</summary>
        protected virtual ImeMode DefaultImeMode => ImeMode.NoControl;

        /// <summary>Raised when <see cref="ImeMode"/> changes.</summary>
        public event EventHandler? ImeModeChanged {
            add => ContentRoot.ImeModeChanged += value;
            remove => ContentRoot.ImeModeChanged -= value;
        }

        /// <summary>Resets <see cref="ImeMode"/> to its default. Part of the designer Reset* pattern.</summary>
        public void ResetImeMode () => ImeMode = DefaultImeMode;

        // ── The rest of the designer Reset* pattern ──────────────────────────────
        // Every designer file emits these, and each one has to clear the SAME storage the corresponding
        // property writes, or "reset" leaves the explicit value in place and the property keeps reporting
        // it. That is why these are not one-liners forwarded blindly: BackColor and ForeColor live on the
        // window's own ControlStyle, Cursor in its own field, while Font and RightToLeft belong to the
        // root adapter.

        /// <summary>Clears any explicitly-set background colour so the window resolves it from the theme again.</summary>
        public virtual void ResetBackColor ()
        {
            if (Style.BackgroundColor is null)
                return;

            Style.BackgroundColor = null;
            Invalidate ();
        }

        /// <summary>Clears any explicitly-set foreground colour so the window resolves it from the theme again.</summary>
        public virtual void ResetForeColor ()
        {
            if (Style.ForegroundColor is null)
                return;

            Style.ForegroundColor = null;
            Invalidate ();
        }

        /// <summary>Clears any explicitly-set cursor, so the window shows the default arrow again.</summary>
        public virtual void ResetCursor () => Cursor = null;

        /// <summary>Clears any explicitly-set font, so the window and its children resolve it ambiently.</summary>
        public virtual void ResetFont () => adapter.ResetFont ();

        /// <summary>Resets the window's reading order so it follows the system default again.</summary>
        public virtual void ResetRightToLeft () => RightToLeft = RightToLeft.Inherit;

        /// <summary>Gets the default font a window and its children use. Matches <see cref="Control.DefaultFont"/>.</summary>
        public static Majorsilence.Forms.Drawing.Font DefaultFont => Control.DefaultFont;

        /// <summary>Gets the default foreground colour of a window. Matches <see cref="Control.DefaultForeColor"/>.</summary>
        public static System.Drawing.Color DefaultForeColor => Control.DefaultForeColor;

        /// <summary>Gets the company name from the application's assembly metadata.</summary>
        public string CompanyName => Application.CompanyName ?? string.Empty;

        /// <summary>Gets the product name from the application's assembly metadata.</summary>
        public string ProductName => Application.ProductName ?? string.Empty;

        /// <summary>Gets the product version from the application's assembly metadata.</summary>
        public string ProductVersion => Application.ProductVersion ?? string.Empty;

        // ── Validation and tab handling ──────────────────────────────────────────

        /// <summary>Raised while the window is validating, so a handler can cancel it.</summary>
        /// <remarks>Forwarded to the root adapter, as <see cref="Validated"/> is -- the pair has to come
        /// from the same object or a handler can see one without the other. It was previously a
        /// discarding stub on Form, so handlers attached to it were thrown away.</remarks>
        public event System.ComponentModel.CancelEventHandler? Validating {
            add => adapter.Validating += value;
            remove => adapter.Validating -= value;
        }

        /// <summary>Runs the window's validation cycle, returning false when a handler cancelled it.</summary>
        public bool Validate () => adapter.Validate ();

        /// <summary>Runs the window's validation cycle, returning false when a handler cancelled it.</summary>
        public bool Validate (bool checkAutoValidate) => adapter.Validate (checkAutoValidate);

        /// <summary>Moves focus to the next or previous control that can take it.</summary>
        /// <remarks>The hook a form overrides to take over Tab handling; it really moves focus rather
        /// than reporting false, so an override that calls base gets the standard behaviour.</remarks>
        protected virtual bool ProcessTabKey (bool forward)
            => adapter.SelectNextControl (adapter.SelectedControl, forward,
                tabStopOnly: true, nested: true, wrap: true);

        /// <summary>Suspends redrawing and layout while a batch of changes is applied.</summary>
        public void BeginUpdate () => SuspendLayout ();

        /// <summary>Resumes redrawing and layout after <see cref="BeginUpdate"/>, and repaints once.</summary>
        public void EndUpdate ()
        {
            ResumeLayout (false);
            Invalidate ();
        }

        /// <summary>Gets or sets the unscaled location of the window. Mirrors WinForms Form.Location.</summary>
        public System.Drawing.Point Location {
            get => Backend.Location;
            set {
                if (Backend.Location == value)
                    return;
                Backend.Location = value;

                // Through OnMove, which forwards to OnLocationChanged -- mirroring how the size setter
                // goes through OnResize. Raising OnLocationChanged directly would leave an override of
                // OnMove unreachable.
                OnMove (EventArgs.Empty);
            }
        }

        /// <summary>Gets or sets the x-coordinate of the window's left edge. Mirrors WinForms Form.Left.</summary>
        public int Left {
            get => Location.X;
            set => Location = new System.Drawing.Point (value, Location.Y);
        }

        /// <summary>Gets or sets the y-coordinate of the window's top edge. Mirrors WinForms Form.Top.</summary>
        public int Top {
            get => Location.Y;
            set => Location = new System.Drawing.Point (Location.X, value);
        }

        /// <summary>Raised when the window's location changes. Mirrors WinForms Form.LocationChanged.
        /// Raised for programmatic moves; backend-driven moves raise it via OnBackendMoved.</summary>
        public event EventHandler? LocationChanged;

        /// <summary>Raises the LocationChanged event.</summary>
        protected virtual void OnLocationChanged (EventArgs e) => LocationChanged?.Invoke (this, e);

        /// <summary>Called by the backend when the OS window is moved.</summary>
        internal void OnBackendMoved ()
        {
            OnGeometryChanged ();

            // A drop-down is its own top-level window, placed once in screen coordinates; nothing else carries
            // it along when its window is moved out from under it. That is what a laptop's lid does to an
            // open menu on macOS: the desktop is rearranged, the window lands on the other display and the
            // menu was left where it had been, well outside the window (#775).
            PopupWindow.FollowMoved (this);

            OnMove (EventArgs.Empty);
        }

        /// <summary>Called by the backend when the display factor of the window's screen changes.</summary>
        /// <remarks>
        /// Where the desktop is in device pixels (Windows, X11) a popup's distance from the window scales with
        /// that factor, and the new one can arrive after the move that caused it, so the popups are placed again.
        /// </remarks>
        internal void OnBackendScalingChanged () => PopupWindow.FollowMoved (this);

        // The window's size or position changed, by the program or the platform. Form keeps its
        // RestoreBounds from it; internal so an override of OnResize/OnMove that skips base cannot
        // starve it.
        internal virtual void OnGeometryChanged () { }

        /// <summary>Raised when the window's client size changes. Mirrors WinForms Form.SizeChanged.
        /// Raised from the layout pipeline whenever the client area takes a new size.</summary>
        public event EventHandler? SizeChanged;

        /// <summary>Raises the SizeChanged event.</summary>
        protected virtual void OnSizeChanged (EventArgs e)
        {
            // A window that asked for ResizeRedraw wants its WHOLE surface repainted on every resize, not
            // just the strip the OS uncovered -- which is what a form drawing its own border and caption
            // needs, or the old border stays drawn along the edge that moved. Mirrors what Control.cs does
            // for the ControlStyles.ResizeRedraw flag.
            if (ResizeRedraw)
                Invalidate ();

            SizeChanged?.Invoke (this, e);

            // The window's client area always changes with its size here (there is no style change that
            // resizes the frame alone), so the two notifications are raised together -- code that docks a
            // companion window against a form's client edge (a ribbon's floating windows, say) subscribes
            // to this one.
            ClientSizeChanged?.Invoke (this, e);
        }

        /// <summary>Raised when the size of the window's client area changes. Mirrors Control.ClientSizeChanged.</summary>
        public event EventHandler? ClientSizeChanged;

        /// <summary>Raised when the window is resized. Mirrors WinForms Form.Resize (alias of SizeChanged).</summary>
        public event EventHandler? Resize {
            add => SizeChanged += value;
            remove => SizeChanged -= value;
        }

        /// <summary>
        /// Gets the native OS window handle (HWND on Windows), or <see cref="System.IntPtr.Zero"/> if the
        /// backend can't provide one. Used by platform accessibility bridges to attach to the host window.
        /// </summary>
        public System.IntPtr PlatformHandle => Backend.TryGetPlatformHandle ();

        /// <summary>Raised when the MaximumSize property is changed.</summary>
        public event EventHandler? MaximumSizeChanged;

        /// <summary>Raised when the MinimumSize property is changed.</summary>
        public event EventHandler? MinimumSizeChanged;

        // ── Neutral input handlers (the platform backend translates native input and calls these) ──

        // Offers input to Application's message filters before it reaches a control, the way a Win32
        // message loop does. A filter returning true consumes the input.
        private bool Filtered (int msg, System.IntPtr wParam, System.IntPtr lParam)
        {
            var m = new Message { HWnd = Handle, Msg = msg, WParam = wParam, LParam = lParam };
            return Application.FilterMessage (ref m);
        }

        /// <summary>
        /// Where this window's CLIENT (0, 0) sits on the desktop, in screen pixels.
        /// </summary>
        /// <remarks>
        /// Not the window's <see cref="Location"/>: on a window with a native title bar the two differ by
        /// the height of that bar. Measured on a real window, the backend put client (0,0) at (1115, 62)
        /// while the window sat at (1115, 30).
        ///
        /// Everything that crosses between a control and the desktop goes through here, so the whole
        /// application agrees on one screen space. Using the window's own Location instead made
        /// Control.MousePosition a title bar's worth off from true screen coordinates -- self-consistent
        /// for the window the pointer was over, and wrong for every other window converting it. A drag
        /// overlay hit-testing its drop guides against the cursor is exactly that case: the guides tested
        /// ~32px above where they were drawn, so dropping on one never registered and a document could
        /// not be docked by hand.
        ///
        /// Backends without chrome (headless) answer with the window location, which is what this did
        /// before, so their coordinates are unchanged at any scale.
        /// </remarks>
        internal System.Drawing.Point ClientOriginOnScreen {
            get {
                if (TryHostedPointToScreen (System.Drawing.Point.Empty, out var hosted))
                    return hosted;

                try {
                    return Backend.PointToScreen (System.Drawing.Point.Empty);
                } catch (System.Exception) {
                    return Location;   // no platform window yet
                }
            }
        }

        // Keeps Cursor.Position/Control.MousePosition current.
        //
        // Converted through the ROOT ADAPTER, not through the window backend. The two disagree on where
        // the origin is: measured on a real window, the backend put client (0,0) at screen (1115, 62)
        // while the adapter put it at (1115, 30) -- the window's own Location. The 32px gap is the
        // title bar, because Avalonia's PointToScreen measures from the client area and
        // Control.PointToScreen measures from the window. Small, but a tab strip is ~21px tall, so
        // every hit test against Control.MousePosition landed clean outside it and matched nothing.
        //
        // Control.PointToScreen also consumes exactly the coordinates these handlers deliver, and is
        // the same path the controls reading Control.MousePosition use to convert it back with
        // PointToClient -- so the round trip is exact by construction rather than by coincidence.
        private void TrackCursorPosition (int logicalX, int logicalY)
        {
            try {
                Cursor.TrackPosition (adapter.PointToScreen (new System.Drawing.Point (logicalX, logicalY)));
            } catch (System.Exception) {
                // A backend that cannot map coordinates yet (no platform window) must not break input
                // routing; the stale value is better than a thrown pointer event.
            }
        }

        // The backends deliver device pixels. Everything public -- Bounds, MouseEventArgs, the lParam a
        // message filter reads, PointToClient/PointToScreen -- is in logical units, so the conversion
        // belongs here, once, at the boundary. Identity at scaling 1, which is why input that was routed
        // in device space worked until a scaled display was simulated: a control then hit-tested device
        // coordinates against its logical Bounds and matched the wrong child, or none.
        private int DeviceToLogical (int value)
        {
            var scaling = Scaling;
            return scaling is <= 0 or 1 ? value : (int)System.Math.Round (value / scaling);
        }

        /// <summary>
        /// The inverse of <see cref="DeviceToLogical"/>, for a host that has a point in logical units and
        /// passes it to this window's pointer handlers, which take device pixels.
        /// </summary>
        internal int LogicalToDevice (int value)
        {
            var scaling = Scaling;
            return scaling is <= 0 or 1 ? value : (int)System.Math.Round (value * scaling);
        }

        /// <summary>
        /// Whether the capture holder sits in a form that is <em>hosted inside this window</em> — its own
        /// WindowBase, so this window's dispatch will not reach it, yet visually part of this window and
        /// so entitled to this window's pointer input.
        /// </summary>
        /// <remarks>
        /// Deliberately narrower than "any other window". Capture in WinForms is per-thread and does hold
        /// across unrelated top-level windows, but honouring that here would let one window's unreleased
        /// capture swallow input to every other window in the process — a much worse failure than the one
        /// being fixed, and one nothing in a hosted-form drag needs.
        /// </remarks>
        private bool HostsInAnotherWindow (Control holder)
        {
            var root = holder.RootControl;

            // Walk out of each hosted form into the control that hosts it, up to this window's own tree.
            for (var hops = 0; hops < 32; hops++) {
                if (ReferenceEquals (root, adapter))
                    return hops > 0;   // hops == 0 means it is already ours; normal dispatch handles it.

                if (root is not ControlAdapter { ParentForm: Form hosted } || hosted.HostingControl is not { } frame)
                    return false;

                root = frame.RootControl;
            }

            return false;
        }

        /// <summary>
        /// Hands a mouse event to the control holding the capture when that control lives in a
        /// <em>different</em> window, and reports whether it did.
        /// </summary>
        /// <remarks>
        /// Capture belongs to the pointer, not to a window: while a control holds it, every mouse event
        /// is that control's, even when the pointer is somewhere else entirely. This window's own
        /// dispatch already routes to a holder inside its own tree, so only the cross-window case is
        /// handled here.
        ///
        /// That case is how WinForms code takes over a drag one of its children began — the child
        /// captures on mouse-down, then the library hands capture to a form. In a docking library that
        /// form is the *document* being dragged, which is a separate window hosted inside the main one.
        /// Left unrouted, the main window went on hit-testing as usual and delivered every move straight
        /// back to the tab strip, which restarted the drag on each one: ~30 full-screen drag-outline
        /// windows stacked up over the screen, and the app looked hung.
        /// </remarks>
        private bool RoutedToCaptureHolder (MouseButtons button, int clicks, Keys keys,
                                            System.Action<Control, MouseEventArgs> raise)
        {
            var holder = Control.CaptureHolder;

            if (holder is null || !HostsInAnotherWindow (holder))
                return false;

            System.Drawing.Point local;
            try {
                // Cursor.Position was just updated from this event, and is in screen units.
                local = holder.PointToClient (Cursor.Position);
            } catch (System.Exception) {
                return false;   // can't map (no platform window yet) -- fall back to normal dispatch.
            }

            raise (holder, new MouseEventArgs (button, clicks, local.X, local.Y,
                                               System.Drawing.Point.Empty, keyData: keys));
            return true;
        }

        // The exception boundary (W6 mechanisms): an exception escaping an event handler is reported
        // through Application.ThreadException when a handler is attached, and propagates otherwise.
        internal void HandlePointerPressed (MouseButtons button, int x, int y, Keys keys)
        {
            using var theme_scope_entered = Majorsilence.Forms.ThemeScope.EnterFor (this);
            TrackModifierKeys (keys);
            try {
                HandlePointerPressedCore (button, x, y, keys);
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
            
            }
        }

        private void HandlePointerPressedCore (MouseButtons button, int x, int y, Keys keys)
        {
            left_press_down = button == MouseButtons.Left;
            pan_took_press = false;

            Control.MouseButtons |= button; // the process-wide button state Control.MouseButtons reports (W6.2 sweep)
            int lx = DeviceToLogical (x), ly = DeviceToLogical (y);

            TrackCursorPosition (lx, ly);

            if (Filtered (WindowMessages.ButtonDownMessage (button), System.IntPtr.Zero, WindowMessages.MakeMouseLParam (lx, ly)))
                return;

            if (RoutedToCaptureHolder (button, 1, keys, static (c, e) => { Control.BeginPress (); c.RaiseMouseDown (e); }))
                return;

            // A press can be the first pointer event a window sees (click-through onto an inactive
            // window), so it counts as an entry too.
            TrackPointerInside ();

            if (Resizeable && HandleMouseDown (x, y))
                return;

            // The second press of a double-click is a MouseDown with Clicks == 2, the press-time way to
            // detect one: upstream WM_LBUTTONDBLCLK calls WmMouseDown (ref m, button, 2) (Control.cs WndProc).
            var clicks = CompletesDoubleClick (new System.Drawing.Point (lx, ly)) ? 2 : 1;
            var ev = new MouseEventArgs (button, clicks, lx, ly, System.Drawing.Point.Empty, keyData: keys);
            // Only a press the window dispatches starts a press its release can end (EVT-19).
            Control.BeginPress ();
            adapter.RaiseMouseDown (ev);
        }

        // The exception boundary (W6 mechanisms): an exception escaping an event handler is reported
        // through Application.ThreadException when a handler is attached, and propagates otherwise.
        internal void HandlePointerReleased (MouseButtons button, int x, int y, Keys keys)
        {
            // The press was already ended when the drag became a pan.
            if (pan_took_press) {
                pan_took_press = false;
                return;
            }

            left_press_down = false;

            using var theme_scope_entered = Majorsilence.Forms.ThemeScope.EnterFor (this);
            TrackModifierKeys (keys);
            try {
                Control.BeginRelease ();
                HandlePointerReleasedCore (button, x, y, keys);
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
            
            } finally {
                // Every release ends the press, whichever path dispatched it (EVT-19).
                Control.EndPress ();
            }
        }

        private void HandlePointerReleasedCore (MouseButtons button, int x, int y, Keys keys)
        {
            Control.MouseButtons &= ~button;

            // A size or move drag that began on this window ends with the button (Form.ResizeEnd).
            EndSizeMove ();

            // The release that ends a drag-and-drop is the drop, not a MouseUp or a Click (W6).
            if (DragDropSession.Active is { } drag) {
                drag.Release (this, new System.Drawing.Point (DeviceToLogical (x), DeviceToLogical (y)), keys);
                return;
            }
            int lx = DeviceToLogical (x), ly = DeviceToLogical (y);

            TrackCursorPosition (lx, ly);

            if (Filtered (WindowMessages.ButtonUpMessage (button), System.IntPtr.Zero, WindowMessages.MakeMouseLParam (lx, ly)))
                return;

            // Mouse-up before Click, matching WinForms (WmMouseUp releases the capture and raises
            // MouseUp, then raises Click). Raising Click first is a trap: a Click handler that opens a
            // modal dialog blocks in the nested loop, so the MouseUp that would have dropped this
            // control's mouse capture never runs -- and every pointer release inside the modal is
            // then routed straight back to the still-captured control, re-firing its Click. Found
            // running ReportDesigner: clicking the report-warnings button opened its dialog, and
            // clicking OK on that dialog opened another copy instead of closing it.
            if (RoutedToCaptureHolder (button, 1, keys, static (c, e) => { c.RaiseMouseUp (e); c.RaiseClick (e); }))
                return;

            var ev = BuildMouseClickArgs (button, new System.Drawing.Point (lx, ly), keys);

            // RaiseClick decides at the target whether this release is a Click or, for the second release
            // of a double-click, a DoubleClick -- one or the other, as upstream does (EVT-01). After
            // MouseUp, for the capture reason above; a DoubleClick that opens a dialog has the same trap.
            adapter.RaiseMouseUp (ev);
            adapter.RaiseClick (ev);
        }

        // ── Drags from outside the application (files from Finder/Explorer, text from another app) ──
        // The backend calls these with the operating system's drag-over, drop and leave, in device
        // pixels like the pointer entry points; targets see DragEnter/DragOver/DragDrop/DragLeave as
        // they do for an in-process DoDragDrop (DragDropSession.BeginExternal).

        /// <summary>
        /// An operating-system drag entered or moved over the window. Returns the effect the control
        /// under the pointer accepts, for the backend to report back (None shows the no-drop cursor).
        /// </summary>
        internal DragDropEffects HandleExternalDragOver (IDataObject data, DragDropEffects allowedEffects, int x, int y, Keys keys)
        {
            TrackModifierKeys (keys);
            try {
                var session = DragDropSession.Active is { IsExternal: true } active ? active : DragDropSession.BeginExternal (this, data, allowedEffects);
                session.Track (this, new System.Drawing.Point (DeviceToLogical (x), DeviceToLogical (y)), MouseButtons.Left, keys);
                return ReferenceEquals (DragDropSession.Active, session) ? session.CurrentEffect : DragDropEffects.None;
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
                return DragDropEffects.None;
            }
        }

        /// <summary>An operating-system drag was dropped on the window. Returns the effect of the drop.</summary>
        internal DragDropEffects HandleExternalDrop (IDataObject data, DragDropEffects allowedEffects, int x, int y, Keys keys)
        {
            TrackModifierKeys (keys);
            try {
                // A drop with no drag-over before it (some platforms skip it) starts the session here.
                var session = DragDropSession.Active is { IsExternal: true } active ? active : DragDropSession.BeginExternal (this, data, allowedEffects);
                session.Release (this, new System.Drawing.Point (DeviceToLogical (x), DeviceToLogical (y)), keys);
                return session.Result ?? DragDropEffects.None;
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
                return DragDropEffects.None;
            }
        }

        /// <summary>An operating-system drag left the window, or was cancelled.</summary>
        internal void HandleExternalDragLeave ()
        {
            try {
                if (DragDropSession.Active is { IsExternal: true } session)
                    session.Leave ();
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
            }
        }

        // The exception boundary (W6 mechanisms): an exception escaping an event handler is reported
        // through Application.ThreadException when a handler is attached, and propagates otherwise.
        internal void HandlePointerMoved (MouseButtons buttons, int x, int y, Keys keys)
        {
            // The rest of a drag that is panning. A move with no button is a mouse, and is let through:
            // the release of a contact whose capture was lost may never arrive.
            if (pan_took_press && buttons != MouseButtons.None)
                return;

            using var theme_scope_entered = Majorsilence.Forms.ThemeScope.EnterFor (this);
            TrackModifierKeys (keys);
            try {
                HandlePointerMovedCore (buttons, x, y, keys);
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
            
            }
        }

        private void HandlePointerMovedCore (MouseButtons buttons, int x, int y, Keys keys)
        {
            int lx = DeviceToLogical (x), ly = DeviceToLogical (y);

            TrackCursorPosition (lx, ly);

            // A drag in progress owns the pointer: its targets see DragOver, not MouseMove (W6).
            if (DragDropSession.Active is { } drag) {
                drag.Track (this, new System.Drawing.Point (lx, ly), buttons, keys);
                return;
            }

            if (Filtered (WindowMessages.WM_MOUSEMOVE, System.IntPtr.Zero, WindowMessages.MakeMouseLParam (lx, ly)))
                return;

            if (RoutedToCaptureHolder (buttons, 0, keys, static (c, e) => c.RaiseMouseMove (e)))
                return;

            // Raise MouseEnter before the resize-border shortcut below returns: the window chrome is
            // part of the window, so entering over a border edge is still an entry.
            TrackPointerInside ();

            if (Resizeable && HandleMouseMove (x, y))
                return;

            var ev = new MouseEventArgs (buttons, 0, lx, ly, System.Drawing.Point.Empty, keyData: keys);
            adapter.RaiseMouseMove (ev);
        }

        // The exception boundary (W6 mechanisms): an exception escaping an event handler is reported
        // through Application.ThreadException when a handler is attached, and propagates otherwise.
        internal void HandlePointerWheel (MouseButtons buttons, int x, int y, System.Drawing.Point delta, Keys keys)
        {
            using var theme_scope_entered = Majorsilence.Forms.ThemeScope.EnterFor (this);
            TrackModifierKeys (keys);
            try {
                HandlePointerWheelCore (buttons, x, y, delta, keys);
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
            
            }
        }

        private void HandlePointerWheelCore (MouseButtons buttons, int x, int y, System.Drawing.Point delta, Keys keys)
        {
            // Convert device pixels to logical units here, once, like the other pointer handlers --
            // otherwise on a scaled display the wheel event hit-tests device coordinates against
            // logical Bounds and reaches the wrong child, or none.
            int lx = DeviceToLogical (x), ly = DeviceToLogical (y);
            TrackPointerInside ();

            var ev = new HandledMouseEventArgs (new MouseEventArgs (buttons, 0, lx, ly, delta, keyData: keys));
            adapter.RaiseMouseWheel (ev);

            // A control that marked it handled keeps it from the window too, as upstream.
            if (ev.Handled)
                return;

            // WinForms delivers the wheel to the window itself as well, which is how a form scrolls or
            // zooms a view it owns without every child having to forward. Declared here because Form
            // does not derive from Control and so inherits nothing from it.
            OnMouseWheel (ev);
        }

        /// <summary>Raised when the window's Text changes. Mirrors Control.TextChanged.</summary>
        public event EventHandler? TextChanged;

        /// <summary>Raises the <see cref="TextChanged"/> event.</summary>
        protected virtual void OnTextChanged (EventArgs e) => TextChanged?.Invoke (this, e);

        /// <summary>Raised when the window lays out its children. Mirrors Control.Layout.</summary>
        public event LayoutEventHandler? Layout {
            add => adapter.Layout += value;
            remove => adapter.Layout -= value;
        }

        // ── Control events a WinForms Form inherits ───────────────────────────────
        // Form is not a Control here, so none of these come for free, and `form.MouseClick += ...` on
        // migrated code simply did not compile. Each forwards to the root ControlAdapter, which IS the
        // window's client surface -- the same shape as DoubleClick and Layout above. Members that have no
        // meaning for a top-level window (Dock, Anchor, TabIndex and friends) are deliberately still
        // absent; see ControlWindowParityBaseline.txt, which records that split.
        //
        // MouseClick itself is declared on Form instead (with an OnMouseClick hook), not here -- see
        // the comment above Form.MouseClick.

        /// <summary>Raised when the window's client area is double-clicked. Mirrors <c>Control.MouseDoubleClick</c>; forwards to the root control adapter.</summary>
        public event MouseEventHandler? MouseDoubleClick {
            add => adapter.MouseDoubleClick += value;
            remove => adapter.MouseDoubleClick -= value;
        }

        /// <summary>Raised when the mouse rests over the window's client area. Mirrors <c>Control.MouseHover</c>; forwards to the root control adapter.</summary>
        public event EventHandler? MouseHover {
            add => adapter.MouseHover += value;
            remove => adapter.MouseHover -= value;
        }

        /// <summary>Raised when the window's client area gains or loses mouse capture. Mirrors <c>Control.MouseCaptureChanged</c>; forwards to the root control adapter.</summary>
        public event EventHandler? MouseCaptureChanged {
            add => adapter.MouseCaptureChanged += value;
            remove => adapter.MouseCaptureChanged -= value;
        }

        // Subscribes both the window's own list and the root content control's. The window's
        // BackColor writes the WINDOW's own state (its style, its cursor) while the old forward listened
        // only to the content control's, so `form.BackColor = x` never reached a `form.BackColorChanged` subscriber,
        // on any Form, ever (W6.1). A change on the content root still arrives as it always did.
        /// <summary>Raised when <see cref="BackColor"/> changes, or the root content control's does.</summary>
        public event EventHandler? BackColorChanged {
            add { back_color_changed += value; ContentRoot.BackColorChanged += value; }
            remove { back_color_changed -= value; ContentRoot.BackColorChanged -= value; }
        }

        private EventHandler? back_color_changed;

        // Subscribes both the window's own list and the root content control's. The window's
        // ForeColor writes the WINDOW's own state (its style, its cursor) while the old forward listened
        // only to the content control's, so `form.ForeColor = x` never reached a `form.ForeColorChanged` subscriber,
        // on any Form, ever (W6.1). A change on the content root still arrives as it always did.
        /// <summary>Raised when <see cref="ForeColor"/> changes, or the root content control's does.</summary>
        public event EventHandler? ForeColorChanged {
            add { fore_color_changed += value; ContentRoot.ForeColorChanged += value; }
            remove { fore_color_changed -= value; ContentRoot.ForeColorChanged -= value; }
        }

        private EventHandler? fore_color_changed;

        // Subscribes both the window's own list and the root content control's. The window's
        // Cursor writes the WINDOW's own state (its style, its cursor) while the old forward listened
        // only to the content control's, so `form.Cursor = x` never reached a `form.CursorChanged` subscriber,
        // on any Form, ever (W6.1). A change on the content root still arrives as it always did.
        /// <summary>Raised when <see cref="Cursor"/> changes, or the root content control's does.</summary>
        public event EventHandler? CursorChanged {
            add { cursor_changed += value; adapter.CursorChanged += value; }
            remove { cursor_changed -= value; adapter.CursorChanged -= value; }
        }

        private EventHandler? cursor_changed;

        /// <summary>Raised when the padding changes. Mirrors <c>Control.PaddingChanged</c>; forwards to the root control adapter.</summary>
        public event EventHandler? PaddingChanged {
            add => ContentRoot.PaddingChanged += value;
            remove => ContentRoot.PaddingChanged -= value;
        }

        /// <summary>Raised when the RightToLeft value changes. Mirrors <c>Control.RightToLeftChanged</c>; forwards to the root control adapter.</summary>
        public event EventHandler? RightToLeftChanged {
            add => adapter.RightToLeftChanged += value;
            remove => adapter.RightToLeftChanged -= value;
        }

        /// <summary>Raised when the system colours change. Mirrors <c>Control.SystemColorsChanged</c>; forwards to the root control adapter.</summary>
        public event EventHandler? SystemColorsChanged {
            add => adapter.SystemColorsChanged += value;
            remove => adapter.SystemColorsChanged -= value;
        }

        /// <summary>Raised when the binding context changes. Mirrors <c>Control.BindingContextChanged</c>; forwards to the root control adapter.</summary>
        public event EventHandler? BindingContextChanged {
            add => adapter.BindingContextChanged += value;
            remove => adapter.BindingContextChanged -= value;
        }

        /// <summary>Raised when the CausesValidation value changes. Mirrors <c>Control.CausesValidationChanged</c>; forwards to the root control adapter.</summary>
        public event EventHandler? CausesValidationChanged {
            add => adapter.CausesValidationChanged += value;
            remove => adapter.CausesValidationChanged -= value;
        }

        /// <summary>Raised when the background image changes. Mirrors <c>Control.BackgroundImageChanged</c>; forwards to the root control adapter.</summary>
        public event EventHandler? BackgroundImageChanged {
            add => adapter.BackgroundImageChanged += value;
            remove => adapter.BackgroundImageChanged -= value;
        }

        /// <summary>Raised when the background image layout changes. Mirrors <c>Control.BackgroundImageLayoutChanged</c>; forwards to the root control adapter.</summary>
        public event EventHandler? BackgroundImageLayoutChanged {
            add => adapter.BackgroundImageLayoutChanged += value;
            remove => adapter.BackgroundImageLayoutChanged -= value;
        }

        /// <summary>Raised when the region changes. Mirrors <c>Control.RegionChanged</c>; forwards to the root control adapter.</summary>
        public event EventHandler? RegionChanged {
            add => adapter.RegionChanged += value;
            remove => adapter.RegionChanged -= value;
        }

        /// <summary>Raised when the control style changes. Mirrors <c>Control.StyleChanged</c>; forwards to the root control adapter.</summary>
        public event EventHandler? StyleChanged {
            add => adapter.StyleChanged += value;
            remove => adapter.StyleChanged -= value;
        }

        /// <summary>Raised when a drag operation leaves the window. Mirrors <c>Control.DragLeave</c>; forwards to the root control adapter.</summary>
        public event EventHandler? DragLeave {
            add => adapter.DragLeave += value;
            remove => adapter.DragLeave -= value;
        }

        /// <summary>Raised when the window's client area is entered. Mirrors <c>Control.Enter</c>; forwards to the root control adapter.</summary>
        public event EventHandler? Enter {
            add => adapter.Enter += value;
            remove => adapter.Enter -= value;
        }

        /// <summary>Raised when validation of the client area finishes. Mirrors <c>Control.Validated</c>; forwards to the root control adapter.</summary>
        public event EventHandler? Validated {
            add => adapter.Validated += value;
            remove => adapter.Validated -= value;
        }

        /// <summary>Raised when part of the window is invalidated. Mirrors <c>Control.Invalidated</c>; forwards to the root control adapter.</summary>
        public event InvalidateEventHandler? Invalidated {
            add => adapter.Invalidated += value;
            remove => adapter.Invalidated -= value;
        }

        /// <summary>Raised when a drag operation is asked whether to continue. Mirrors <c>Control.QueryContinueDrag</c>; forwards to the root control adapter.</summary>
        public event QueryContinueDragEventHandler? QueryContinueDrag {
            add => adapter.QueryContinueDrag += value;
            remove => adapter.QueryContinueDrag -= value;
        }

        /// <summary>Raised when the focus or keyboard UI cues change. Mirrors <c>Control.ChangeUICues</c>; forwards to the root control adapter.</summary>
        public event UICuesEventHandler? ChangeUICues {
            add => adapter.ChangeUICues += value;
            remove => adapter.ChangeUICues -= value;
        }

        /// <summary>Raised when a control is added to the window. Mirrors <c>Control.ControlAdded</c>; forwards to the root control adapter.</summary>
        public event ControlEventHandler? ControlAdded {
            add => ContentRoot.ControlAdded += value;
            remove => ContentRoot.ControlAdded -= value;
        }

        /// <summary>Raised when a control is removed from the window. Mirrors <c>Control.ControlRemoved</c>; forwards to the root control adapter.</summary>
        public event ControlEventHandler? ControlRemoved {
            add => ContentRoot.ControlRemoved += value;
            remove => ContentRoot.ControlRemoved -= value;
        }

        /// <summary>Raised when a key is previewed before being processed. Mirrors <c>Control.PreviewKeyDown</c>; forwards to the root control adapter.</summary>
        public event PreviewKeyDownEventHandler? PreviewKeyDown {
            add => adapter.PreviewKeyDown += value;
            remove => adapter.PreviewKeyDown -= value;
        }

        /// <summary>Raises the <see cref="MouseWheel"/> event.</summary>
        protected virtual void OnMouseWheel (MouseEventArgs e) => MouseWheel?.Invoke (this, e);

        /// <summary>Raised when the mouse wheel turns over this window.</summary>
        public event MouseEventHandler? MouseWheel;

        // The exception boundary (W6 mechanisms): an exception escaping an event handler is reported
        // through Application.ThreadException when a handler is attached, and propagates otherwise.
        internal void HandlePointerExited (MouseButtons buttons, int x, int y, Keys keys)
        {
            using var theme_scope_entered = Majorsilence.Forms.ThemeScope.EnterFor (this);
            try {
                HandlePointerExitedCore (buttons, x, y, keys);
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
            
            }
        }

        private void HandlePointerExitedCore (MouseButtons buttons, int x, int y, Keys keys)
        {
            var ev = new MouseEventArgs (buttons, 0, x, y, System.Drawing.Point.Empty, keyData: keys);
            adapter.RaiseMouseLeave (ev);

            // After the children have been told, raise the window's own MouseLeave (WinForms leaves the
            // innermost control first and unwinds outwards).
            TrackPointerOutside ();
        }

        // ── Neutral gesture handlers (backend-specific; called only by backends that detect these,
        // e.g. the Avalonia backend's attached GestureRecognizers -- see AvaloniaGestureWiring. Not
        // part of IWindowBackend/IPlatformBackend, so a backend that doesn't call these simply never
        // raises gesture events, with no interface to implement and no effect on its own behavior) ──

        // Backends deliver device pixels here, exactly like HandlePointerPressed and friends; the
        // routing below hit-tests against logical Bounds and the Translate* helpers subtract logical
        // offsets, so the point (and, for a scroll/swipe, the movement and velocity) is converted at
        // this boundary once. Identity at scaling 1, which is why routing device coordinates against
        // logical Bounds went unnoticed until Android (RenderScaling ~2.6) exercised these paths.

        // The exception boundary (W6 mechanisms): an exception escaping an event handler is reported
        // through Application.ThreadException when a handler is attached, and propagates otherwise.
        internal void HandleLongPress (int x, int y)
        {
            try {
                HandleLongPressCore (x, y);
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
            
            }
        }

        private void HandleLongPressCore (int x, int y)
            => adapter.RaiseLongPress (new LongPressEventArgs (DeviceToLogical (x), DeviceToLogical (y)));

        // The exception boundary (W6 mechanisms): an exception escaping an event handler is reported
        // through Application.ThreadException when a handler is attached, and propagates otherwise.
        internal void HandlePinch (int x, int y, double scale, double angle, double angleDelta)
        {
            try {
                HandlePinchCore (x, y, scale, angle, angleDelta);
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
            
            }
        }

        private void HandlePinchCore (int x, int y, double scale, double angle, double angleDelta)
            => adapter.RaisePinch (new PinchGestureEventArgs (DeviceToLogical (x), DeviceToLogical (y), scale, angle, angleDelta));

        // The exception boundary (W6 mechanisms): an exception escaping an event handler is reported
        // through Application.ThreadException when a handler is attached, and propagates otherwise.
        internal void HandleSwipe (int x, int y, double velocityX, double velocityY, SwipeDirection direction)
        {
            try {
                HandleSwipeCore (x, y, velocityX, velocityY, direction);
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
            
            }
        }

        private void HandleSwipeCore (int x, int y, double velocityX, double velocityY, SwipeDirection direction)
            => adapter.RaiseSwipe (new SwipeGestureEventArgs (
                DeviceToLogical (x), DeviceToLogical (y),
                velocityX / DeviceScaleOrOne, velocityY / DeviceScaleOrOne, direction));

        private double _scrollGestureRemainderX, _scrollGestureRemainderY;

        // The exception boundary (W6 mechanisms): an exception escaping an event handler is reported
        // through Application.ThreadException when a handler is attached, and propagates otherwise.
        internal void HandleScrollGesture (int x, int y, int deltaX, int deltaY)
        {
            try {
                HandleScrollGestureCore (x, y, deltaX, deltaY);
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
            
            }
        }

        private void HandleScrollGestureCore (int x, int y, int deltaX, int deltaY)
        {
            // The delta arrives in device pixels and a touch drag delivers it a few pixels at a time,
            // so rounding each fragment to a whole logical pixel on its own loses a large fraction of a
            // slow drag (and drops a 1px-device move entirely on a HiDPI screen). Carry the sub-pixel
            // remainder between events instead: the running sum then tracks the finger to within a
            // pixel. The carry is self-bounded to (-1, 1) and needs no reset between gestures.
            var scaling = DeviceScaleOrOne;
            _scrollGestureRemainderX += deltaX / scaling;
            _scrollGestureRemainderY += deltaY / scaling;
            var ldx = (int) _scrollGestureRemainderX;
            var ldy = (int) _scrollGestureRemainderY;
            _scrollGestureRemainderX -= ldx;
            _scrollGestureRemainderY -= ldy;

            var e = new ScrollGestureEventArgs (DeviceToLogical (x), DeviceToLogical (y), new System.Drawing.Point (ldx, ldy));
            adapter.RaiseScrollGesture (e);

            // The finger's press reached the control under it before the drag was known to be one. Once
            // something pans with the drag, that press must not also select text or a row, or click.
            if (e.Handled && left_press_down && DragDropSession.Active is null) {
                CancelPress ();
                pan_took_press = true;
            }
        }

        private bool left_press_down;
        private bool pan_took_press;

        // No real screen is a million pixels wide.
        private const int CancelledPressPosition = -1_000_000;

        /// <summary>
        /// Ends a press that turned out to be a pan: a release far outside every control drops the pressed
        /// control's capture without hit-testing onto, and so clicking, anything.
        /// </summary>
        internal void CancelPress () => HandlePointerReleased (MouseButtons.Left, CancelledPressPosition, CancelledPressPosition, Keys.None);

        /// <summary>Whether a MouseUp came from <see cref="CancelPress"/>. The position has been scaled and made relative to the control.</summary>
        internal static bool IsCancelledPress (MouseEventArgs e) => e.X < CancelledPressPosition / 10 && e.Y < CancelledPressPosition / 10;

        private double DeviceScaleOrOne => Scaling is <= 0 or 1 ? 1 : Scaling;

        // WinForms parity: without KeyPreview a form's own key events fire only when no child
        // control has focus; keys otherwise go straight to the focused control. With KeyPreview
        // the form sees (and may handle) the key before the focused control does.
        private bool FormSeesKeyFirst => this is not Form form || form.KeyPreview || adapter.SelectedControl is null;

        /// <summary>
        /// Runs the keyboard pre-processing chain for a key-down, starting at the focused control and
        /// bubbling outward to this window.
        /// </summary>
        /// <returns>True when the key was consumed and no key event should follow.</returns>
        /// <remarks>
        /// The chain begins at the deepest focused control rather than at the window, because
        /// <c>IsInputKey</c> is that control's decision to make: a multiline text box claims Enter, a
        /// grid claims the arrows, and only a key nobody claims becomes a dialog key. Starting at the
        /// window instead is what made <see cref="Form.AcceptButton"/> swallow Enter everywhere.
        /// </remarks>
        private bool PreProcessKey (Keys keys)
        {
            // The adapter is the root control, and it forwards into this window at the end of its own
            // chain -- so starting there covers the no-focus case as well.
            var start = adapter.SelectedControl ?? adapter;

            // PreviewKeyDown comes first and can claim the key outright (EVT-08). Upstream's
            // PreProcessControlMessageInternal raises it ahead of ProcessCmdKey and, when a handler sets
            // IsInputKey, dispatches the key without running any of the chain -- the documented way to
            // let a control have Tab, Enter or the arrows. A hosted form previews in its own window.
            if (start is not FormHost) {
                var preview = new PreviewKeyDownEventArgs (keys);
                start.RaisePreviewKeyDown (preview);

                if (preview.IsInputKey)
                    return false;
            }

            return start.PreProcessKeyMessage (keys);
        }

        /// <summary>Routes a key-down. Returns true if handled (the backend should suppress further native processing).</summary>
        // The exception boundary (W6 mechanisms): an exception escaping an event handler is reported
        // through Application.ThreadException when a handler is attached, and propagates otherwise.
        internal bool HandleKeyDown (Keys keys)
        {
            using var theme_scope_entered = Majorsilence.Forms.ThemeScope.EnterFor (this);
            keys = NormalizeModifierKey (keys, down: true);
            TrackModifierKeys (keys);
            try {
                return HandleKeyDownCore (keys);
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
                return false;
            }
        }

        private bool HandleKeyDownCore (Keys keys)
        {
            // Escape during a drag-and-drop cancels it (through the source's QueryContinueDrag), as
            // the OLE loop does; no other key reaches the controls while the drag owns the pointer.
            if (DragDropSession.Active is { } drag && (keys & Keys.KeyCode) == Keys.Escape) {
                drag.Escape ();
                return true;
            }

            // wParam is the virtual-key code on Windows, which is what Keys already encodes.
            if (Filtered (WindowMessages.WM_KEYDOWN, (System.IntPtr)(int)(keys & Keys.KeyCode), System.IntPtr.Zero))
                return true;

            // A bare Alt toggles menu mode when it is RELEASED with no other key pressed in between, as
            // upstream's does (see HandleKeyUpCore); Alt+letter is a mnemonic instead. The auto-repeat of
            // a held Alt keeps the tap alive.
            alt_tapped = IsAltKey (keys);

            // An open menu owns the keyboard, which is what upstream's ModalMenuFilter arranges: with a
            // menu on screen, Escape closes it and the arrows walk it, whatever holds focus underneath.
            // Nothing routed keys to a menu at all before, so keyboard-only operation was impossible
            // and an accidentally opened menu could not be dismissed (finding TSM-13). Ahead of the
            // pre-processing chain, because a control that wants arrows -- a text box, a grid -- must
            // not eat them while a menu is up.
            // Only a menu belonging to THIS window: Application.ActiveMenu is global, and a menu open
            // on another window has no claim on these keys. Without the check, a stale or foreign
            // active menu swallowed Escape here -- which is what took Form.CancelButton out under
            // MF_FORCE_CUSTOM_CHROME, where the test ordering leaves one set.
            // Its own drop-down's popup counts as its window too: a drop-down is shown in a popup window
            // of its own, which can hold the keyboard while it is open, and keys typed there reached nothing.
            if (Application.ActiveMenu is { } active
                && (ReferenceEquals (active.FindWindow (), this) || (this is PopupWindow && ReferenceEquals (Application.ActivePopupWindow, this)))
                && active.HandleNavigationKey (keys))
                return true;

            var kd_e = new KeyEventArgs (keys);

            // The WinForms pre-processing chain, in WinForms' order: ProcessCmdKey (shortcuts win over
            // everything) -> IsInputKey (the focused control claiming the key for itself) ->
            // ProcessDialogKey (Tab/Enter/Escape/arrows). It starts at the focused control and bubbles
            // outward to this window, so AcceptButton and CancelButton are reached last -- which is the
            // whole point. Running them first, as this method used to, meant Enter in a multiline text
            // box submitted the dialog and Tab could never reach a control that wanted it.
            if (PreProcessKey (keys))
                return true;

            if (FormSeesKeyFirst) {
                OnKeyDown (kd_e);

                if (kd_e.Handled)
                    return true;
            }

            if (TryRouteToActiveMdiChild (child => child.HandleKeyDown (keys), out var mdiHandled))
                return mdiHandled;

            adapter.RaiseKeyDown (kd_e);
            return kd_e.Handled;
        }

        /// <summary>
        /// An MDI child never owns an on-screen window — its frame composites the child's content into
        /// the container's, and <see cref="MdiChildWindow"/> forwards pointer input inward. Keyboard has
        /// to make the same trip: the container is the only window the backend delivers key events to,
        /// so without this the active child's focused control never hears a keystroke.
        ///
        /// Only when the container itself has nothing focused. A container is free to own focusable
        /// chrome of its own (a toolbar's text box, say), and while that holds focus the keys are its
        /// own — matching WinForms, where focus is genuinely in one place or the other.
        /// </summary>
        private bool TryRouteToActiveMdiChild (Func<Form, bool> dispatch, out bool handled)
        {
            handled = false;

            if (this is not Form { ActiveMdiChild: { } child } || ReferenceEquals (child, this))
                return false;

            if (adapter.SelectedControl is not null)
                return false;

            handled = dispatch (child);
            return true;
        }

        /// <summary>Routes a key-up. Returns true if handled.</summary>
        // The exception boundary (W6 mechanisms): an exception escaping an event handler is reported
        // through Application.ThreadException when a handler is attached, and propagates otherwise.
        internal bool HandleKeyUp (Keys keys)
        {
            using var theme_scope_entered = Majorsilence.Forms.ThemeScope.EnterFor (this);
            keys = NormalizeModifierKey (keys, down: false);
            TrackModifierKeys (keys);
            try {
                return HandleKeyUpCore (keys);
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
                return false;
            }
        }

        // Set by an Alt key-down, cleared by any other key: whether releasing Alt toggles menu mode.
        private bool alt_tapped;

        // The Alt key itself. HandleKeyDown/HandleKeyUp have already folded a backend's LMenu/RMenu into
        // Menu (NormalizeModifierKey); the sided names stay accepted for any caller that skips them.
        internal static bool IsAltKey (Keys keys) => (keys & Keys.KeyCode) is Keys.Menu or Keys.LMenu or Keys.RMenu;

        private bool HandleKeyUpCore (Keys keys)
        {
            if (Filtered (WindowMessages.WM_KEYUP, (System.IntPtr)(int)(keys & Keys.KeyCode), System.IntPtr.Zero))
                return true;

            // Alt released with nothing pressed while it was down: enter menu mode, or leave it if a menu
            // of this window is already active. Entering on the key-DOWN, as this used to, selected (and so
            // opened) the File menu before the letter of an Alt+T arrived, and the T was then looked for
            // among File's items: a real keyboard could not open any menu but File by its access key.
            if (IsAltKey (keys) && alt_tapped) {
                alt_tapped = false;

                if (Application.ActiveMenu is { } active && ReferenceEquals (active.FindWindow (), this)) {
                    active.Deactivate ();
                    return true;
                }

                if (this is Form form && KeyboardShortcuts.TryEnterMenuMode (form))
                    return true;
            }

            var ku_e = new KeyEventArgs (keys);

            if (FormSeesKeyFirst) {
                OnKeyUp (ku_e);

                if (ku_e.Handled)
                    return true;
            }

            if (TryRouteToActiveMdiChild (child => child.HandleKeyUp (keys), out var mdiHandled))
                return mdiHandled;

            adapter.RaiseKeyUp (ku_e);
            return ku_e.Handled;
        }

        /// <summary>Routes text input. Returns true if handled.</summary>
        // See HandlePointerPressed: the same exception boundary, for text input.
        internal bool HandleTextInput (string text)
        {
            using var theme_scope_entered = Majorsilence.Forms.ThemeScope.EnterFor (this);
            try {
                return HandleTextInputCore (text);
            } catch (Exception ex) when (Application.RaiseThreadException (ex)) {
                return false;
            }
        }

        private bool HandleTextInputCore (string text)
        {
            if (string.IsNullOrEmpty (text))
                return false;

            // WM_CHAR carries one character; report the first, matching how a filter would see a run
            // of native WM_CHARs begin.
            if (Filtered (WindowMessages.WM_CHAR, (System.IntPtr)text[0], System.IntPtr.Zero))
                return true;

            var kp_e = new KeyPressEventArgs (text, Keys.None);

            if (FormSeesKeyFirst) {
                OnKeyPress (kp_e);

                if (kp_e.Handled)
                    return true;
            }

            if (TryRouteToActiveMdiChild (child => child.HandleTextInput (text), out var mdiHandled))
                return mdiHandled;

            adapter.RaiseKeyPress (kp_e);
            return kp_e.Handled;
        }

        /// <summary>Called after the client area is (re)laid out due to a size change. Override to react to resizes.</summary>
        protected virtual void OnClientLayoutChanged () { }

        /// <summary>Raises the MaximumSizeChanged event.</summary>
        protected virtual void OnMaximumSizeChanged (EventArgs e) => MaximumSizeChanged?.Invoke (this, e);

        /// <summary>Raises the MinimumSizeChanged event.</summary>
        protected virtual void OnMinimumSizeChanged (EventArgs e) => MinimumSizeChanged?.Invoke (this, e);

        /// <summary>Paints the Form.</summary>
        /// <remarks>Raises <see cref="Paint"/> once it returns: an override that does not call base
        /// suppresses the handlers, as upstream.</remarks>
        protected internal virtual void OnPaint (PaintEventArgs e) => e.PaintEventRequested = true;

        /// <summary>Paints the Form's background.</summary>
        protected internal virtual void OnPaintBackground (PaintEventArgs e)
        {
            // The window's own background, drawn as it always was; overrides draw in logical units.
            using var device = e.DeviceSpace ();
            e.Render.DrawBackground (Bounds, CurrentStyle);
        }

        /// <summary>Raises the Shown event.</summary>
        protected virtual void OnShown (EventArgs e) => Shown?.Invoke (this, e);

        /// <summary>Raised when <see cref="Visible"/> changes. Mirrors WinForms Control.VisibleChanged.</summary>
        public event EventHandler? VisibleChanged;

        /// <summary>Raises the VisibleChanged event and propagates it to the window's children.</summary>
        protected virtual void OnVisibleChanged (EventArgs e)
        {
            adapter.RaiseParentVisibleChanged (e);
            VisibleChanged?.Invoke (this, e);
        }

        /// <summary>
        /// Raised when the window moves. A WinForms alias of <see cref="LocationChanged"/>, which is
        /// what ported code that repositions satellite windows (drop shadows, tool windows) hooks.
        /// </summary>
        public event EventHandler? Move {
            add => LocationChanged += value;
            remove => LocationChanged -= value;
        }

        /// <summary>
        /// Paints every invalidated control on the window before returning, raising their
        /// <c>Paint</c> events.
        /// </summary>
        /// <remarks>
        /// Upstream's UpdateWindow paints synchronously (Control.cs Update). This used to be an
        /// <see cref="Invalidate()"/> (EVT-18), so <c>form.Refresh ()</c> inside a long loop painted
        /// nothing until the loop returned. The controls now paint into their surfaces here, as
        /// <see cref="Control.Update"/> does. The window's own <see cref="Paint"/> event and putting
        /// the result on screen remain the backend's next frame: the window draws straight into a
        /// surface the backend hands it, and no backend can present synchronously.
        /// </remarks>
        public void Update ()
        {
            adapter.UpdateDirtyDescendants ();
            Invalidate ();
        }

        /// <summary>Sets the specified <see cref="ControlStyles"/> flag on the window's root adapter.</summary>
        /// <remarks>
        /// Control declares this and ported window code calls it in its constructor (opting into
        /// double-buffering and user paint, typically). A window is not a Control here, so it forwards
        /// to the adapter that actually hosts the control tree.
        /// </remarks>
        public void SetStyle (ControlStyles flag, bool value) => adapter.SetStyle (flag, value);

        private bool PointInDoubleClickRange (System.Drawing.Point point)
        {
            if (Math.Abs (point.X - last_click_point.X) > DOUBLE_CLICK_MOVEMENT)
                return false;

            return Math.Abs (point.Y - last_click_point.Y) <= DOUBLE_CLICK_MOVEMENT;
        }

        /// <summary>Converts a point from screen coordinates to window coordinates.</summary>
        /// <remarks>
        /// A form drawn inside another window -- an MDI child, a panel-hosted form -- converts through the control
        /// drawing it, as <see cref="PointToScreen"/> does.
        /// </remarks>
        public System.Drawing.Point PointToClient (System.Drawing.Point point)
        {
            if (!TryHostedPointToScreen (System.Drawing.Point.Empty, out var origin))
                return Backend.PointToClient (point);

            var scale = PresentationWindow.DesktopScaling;
            var delta = new System.Drawing.Point (point.X - origin.X, point.Y - origin.Y);

            return scale is 0 or 1
                ? delta
                : new System.Drawing.Point ((int) Math.Round (delta.X / scale), (int) Math.Round (delta.Y / scale));
        }

        /// <summary>Converts a point from window coordinates to screen coordinates.</summary>
        /// <remarks>
        /// A form drawn inside another window -- an MDI child, a panel-hosted form -- has no on-screen window of
        /// its own: its point is where the control drawing it puts it, as upstream's child window is placed by
        /// its parent. Its own backend window is never shown, and its position is only whatever was last
        /// assigned to it before it was hosted: a centred MDI child reported the client's top-left, so its
        /// combo boxes, tool tips and context menus opened there instead of over the form.
        /// </remarks>
        public System.Drawing.Point PointToScreen (System.Drawing.Point point)
            => TryHostedPointToScreen (point, out var screen) ? screen : Backend.PointToScreen (point);

        /// <summary>
        /// Converts a rectangle from client to screen coordinates. The companion to
        /// <see cref="PointToScreen"/>, and the shape a form measuring its own chrome uses
        /// (<c>RectangleToScreen (ClientRectangle)</c>). Inherited from Control on a WinForms Form;
        /// declared here because Form derives from this type instead.
        /// </summary>
        public System.Drawing.Rectangle RectangleToScreen (System.Drawing.Rectangle rect)
        {
            var origin = PointToScreen (System.Drawing.Point.Empty);
            return new System.Drawing.Rectangle (rect.X + origin.X, rect.Y + origin.Y, rect.Width, rect.Height);
        }

        /// <summary>
        /// Raised when the user starts dragging the window by its caption, before the window begins to
        /// move. Setting <see cref="CaptionDragStartingEventArgs.Cancel"/> stops the move, leaving the
        /// gesture to the application.
        /// </summary>
        /// <remarks>
        /// The portable stand-in for intercepting <c>WM_NCLBUTTONDOWN</c> over <c>HTCAPTION</c>, which is
        /// how WinForms code takes over a title-bar drag — a docking library does it so dragging a
        /// floating window re-docks it instead of moving it around the desktop. There are no non-client
        /// messages here, so without this the gesture was unreachable.
        ///
        /// Only raised for a caption this library draws. A window using the operating system's title bar
        /// (<see cref="Form.UseSystemDecorations"/>, the default on macOS) never sees the press at all —
        /// the OS moves the window itself — so a window that wants this must own its caption.
        /// </remarks>
        public event EventHandler<CaptionDragStartingEventArgs>? CaptionDragStarting;

        /// <summary>Raises <see cref="CaptionDragStarting"/>.</summary>
        protected virtual void OnCaptionDragStarting (CaptionDragStartingEventArgs e)
            => CaptionDragStarting?.Invoke (this, e);

        // Returns true when a handler claimed the gesture, in which case the window must not move.
        internal bool RaiseCaptionDragStarting (System.Drawing.Point location)
        {
            var e = new CaptionDragStartingEventArgs (location);
            OnCaptionDragStarting (e);
            return e.Cancel;
        }

        /// <summary>Gets or sets whether the window is resizable.</summary>
        public bool Resizeable { get; set; }

        // Two more members a WinForms Form gets by inheriting Control, which this one cannot. Both read
        // exactly as they do on Control -- ModifierKeys is static state shared by the whole app, and the
        // cursor default is the arrow -- so they simply forward rather than duplicating anything.

        /// <summary>Gets the modifier keys currently held down. Mirrors <see cref="Control.ModifierKeys"/>.</summary>
        public static Keys ModifierKeys => Control.ModifierKeys;

        /// <summary>Gets the cursor used when none is set. Mirrors <see cref="Control.DefaultCursor"/>.</summary>
        protected virtual Cursor DefaultCursor => Cursor.Default;

        /// <summary>
        /// Notifies the window of Windows messages. Declared so a form that overrides it compiles; never
        /// called, because there is no Win32 message pump here. Present on both Control and WindowBase
        /// because a Form does not inherit from Control -- and a form is the usual thing to override it on.
        /// </summary>
        protected virtual void OnNotifyMessage (Message m) { }

        /// <summary>Gets the pointer position in screen coordinates. Mirrors <see cref="Control.MousePosition"/>.</summary>
        public static System.Drawing.Point MousePosition => Control.MousePosition;

        /// <summary>Gets whether the window can receive focus. Mirrors <see cref="Control.CanFocus"/>.</summary>
        public bool CanFocus => Visible && Enabled;

        /// <summary>Reapplies the window's styles. Mirrors <see cref="Control.UpdateStyles"/>: the root
        /// control's <see cref="StyleChanged"/> is raised and the window repaints (W6 mechanisms).</summary>
        public void UpdateStyles () => adapter.UpdateStyles ();

        /// <summary>Starts a drag-and-drop operation. Mirrors <see cref="Control.DoDragDrop(object, DragDropEffects)"/>; forwards to
        /// the root adapter, and so returns None until the backend grows a drag source.</summary>
        public DragDropEffects DoDragDrop (object data, DragDropEffects allowedEffects)
            => adapter.DoDragDrop (data, allowedEffects);

        /// <summary>Raised while a drag is over this window, to set the cursor. Forwards to the root adapter.</summary>
        public event GiveFeedbackEventHandler? GiveFeedback {
            add => adapter.GiveFeedback += value;
            remove => adapter.GiveFeedback -= value;
        }

        private System.Drawing.Size ScaledClientSize => new System.Drawing.Size (
            (int)(Backend.ClientSize.Width * Scaling),
            (int)(Backend.ClientSize.Height * Scaling));

        /// <summary>Gets the scaled bounds of the form not including borders.</summary>
        public System.Drawing.Rectangle ScaledDisplayRectangle => new System.Drawing.Rectangle (
            CurrentStyle.Border.Left.GetWidth (),
            CurrentStyle.Border.Top.GetWidth (),
            ScaledClientSize.Width - CurrentStyle.Border.Right.GetWidth () - CurrentStyle.Border.Left.GetWidth (),
            ScaledClientSize.Height - CurrentStyle.Border.Top.GetWidth () - CurrentStyle.Border.Bottom.GetWidth ());

        /// <summary>Gets or sets the scaled size of the window.</summary>
        public System.Drawing.Size ScaledSize => ScaledClientSize;

        /// <summary>Gets the current scale factor of the window.</summary>
        /// <remarks>
        /// The display's factor times <see cref="Application.UiScale"/>. This is the single point the
        /// whole UI scales from -- <c>Control.DeviceDpi</c> is derived from it and every
        /// <c>LogicalToDeviceUnits</c> conversion follows.
        /// </remarks>
        public double Scaling => Backend.Scaling * Application.UiScale;

        /// <summary>Gets the current scale factor of the desktop.</summary>
        /// <remarks>
        /// The real display factor, deliberately WITHOUT <see cref="Application.UiScale"/>: the desktop
        /// does not zoom just because this app does. <c>Control.PointToScreen</c> converts control
        /// coordinates to desktop ones through <c>DesktopScaling / Scaling</c>, so keeping this
        /// unzoomed makes that ratio undo the zoom exactly.
        /// <para>The desktop's own factor, which is not always the display's: macOS lays its desktop out in
        /// points, so on a Retina display this is 1 while <see cref="Scaling"/> is 2. A backend says so
        /// through <see cref="Backends.IDesktopScalingBackend"/>; one that does not has a desktop in device
        /// pixels, and this is its display factor.</para>
        /// </remarks>
        public double DesktopScaling => DesktopScalingOf (Backend);

        // Read live, never cached: moving a window to a display of another scale changes it (#775).
        internal static double DesktopScalingOf (Backends.IWindowBackend backend)
            => backend is Backends.IDesktopScalingBackend { DesktopScaling: > 0 and var desktop } ? desktop : backend.Scaling;

        /// <summary>
        /// The window's rectangle on the desktop, in the desktop pixels <see cref="Location"/> and
        /// <see cref="Screen"/> use. <see cref="Size"/> is logical, so it is scaled by the display
        /// factor -- not by <see cref="Application.UiScale"/>, as the desktop does not zoom with the app.
        /// </summary>
        internal System.Drawing.Rectangle ScreenBounds => new System.Drawing.Rectangle (
            Backend.Location,
            new System.Drawing.Size (
                (int) Math.Round (Backend.ClientSize.Width * DesktopScaling),
                (int) Math.Round (Backend.ClientSize.Height * DesktopScaling)));

        internal void SetCursor (Cursor cursor) => current_cursor = cursor;

        // The cursor this window shows over its content right now: an override, else the hovered
        // control's, else its own. A host frame (MdiChildWindow) mirrors it onto the presenting window.
        internal Cursor? ShownCursor => override_cursor ?? current_cursor ?? window_cursor;

        // The control the pointer last entered, so a change to its cursor while the pointer is over it
        // (UseWaitCursor, say) can be shown without waiting for a mouse move.
        internal Control? HoveredControl { get; set; }

        // Shows a cursor on this window now, without changing what any control is set to (Cursor.Current).
        internal void ShowCursor (Cursor cursor) => ApplyBackendCursor (cursor.CursorType);

        // Every cursor this window shows goes through here, so Cursor.Hide wins over all of them: upstream's
        // ShowCursor counter hides whatever SetCursor last chose (Input/Cursor.cs), and the choice comes
        // back with Cursor.Show (SVC-38).
        //
        // A cursor loaded from .cur/.ico data arrives as its id (Cursor.CursorType) like any other, and is
        // resolved to its image only here, so every path above shows it without knowing about images. Once
        // the loading cursor is disposed the id resolves to nothing and the window shows the arrow.
        internal void ApplyBackendCursor (Backends.CursorType cursor)
        {
            // A hosted form's own backend is never shown (see PresentationWindow), so a cursor set there
            // went nowhere: an MDI child's Cursor read back Hand while the pointer stayed an arrow (#748).
            if (PresentationWindow is var presenter && presenter != this) {
                presenter.ApplyBackendCursor (cursor);
                return;
            }

            if (Backend is not { } backend)
                return;

            if (Majorsilence.Forms.Cursor.IsHidden)
                backend.SetCursor (Backends.CursorType.None);
            else if (!Majorsilence.Forms.Cursor.IsCustom (cursor))
                backend.SetCursor (cursor);
            else if (Majorsilence.Forms.Cursor.CustomImage (cursor, out var hotSpot) is { } image)
                backend.SetCustomCursor (image, hotSpot);
            else
                backend.SetCursor (Backends.CursorType.Arrow);
        }

        // Cursor.Hide/Show flipped: show this window's cursor again, hidden or not.
        internal void ReapplyCursor ()
            => ApplyBackendCursor ((override_cursor ?? current_cursor)?.CursorType ?? Backends.CursorType.Arrow);

        // Re-reads the hovered control's cursor and shows it: called when a control's cursor changes while
        // the pointer may be over it.
        internal void RefreshHoverCursor ()
        {
            if (HoveredControl is not { } hovered || hovered.FindForm () != this)
                return;

            current_cursor = hovered.Cursor;

            if (override_cursor is null)
                ApplyBackendCursor (current_cursor.CursorType);

            Majorsilence.Forms.Cursor.Track (current_cursor);
        }

        internal virtual void SetWindowStartupLocation (WindowBase? owner = null) { }

        /// <summary>
        /// The window that actually presents this one on screen. Normally itself; a <see cref="Form"/>
        /// hosted in someone else's control tree (an MDI child, or one placed via Controls.Add) returns
        /// the top-level window it is hosted in.
        /// </summary>
        /// <remarks>
        /// A hosted form's own <see cref="Backend"/> is constructed but never shown -- its content is
        /// rendered into the host's frame instead. Operating on that unused backend is not the no-op it
        /// looks like: <c>Backend.Activate ()</c> maps to the platform's "make key and order front",
        /// which puts an empty window on screen. Anything reaching for a window to enable, activate or
        /// measure must go through here rather than <c>Backend</c> directly.
        /// </remarks>
        internal virtual WindowBase PresentationWindow => this;

        // Lets a subclass (Form) divert Show() into being hosted inside another window — an MDI child is
        // placed in its parent's MDI client area rather than getting its own top-level OS window.
        internal virtual bool TryShowHosted () => false;

        // Whether Show() should also activate this window. Form overrides it from the WinForms-shaped
        // ShowWithoutActivation hook; see that property.
        internal virtual bool ShowsActivated => true;

        /// <summary>
        /// Last chance to change the window's own geometry, before the backend opens it.
        /// </summary>
        /// <remarks>
        /// Every Show path runs this exactly once, on the first show only. It exists because
        /// <c>Form.AutoScaleMode</c> resizes the form and its children, and the backend takes the
        /// window's size from the form as it opens -- so this work cannot wait for
        /// <see cref="EnsureShownBookkeeping"/>, which runs after <c>Backend.Show ()</c> has already
        /// presented the window at the unscaled size.
        /// </remarks>
        internal virtual void PrepareForFirstShow () { }

        // `shown` is set from MarkHandleCreated during EnsureShownBookkeeping, so it is still false here
        // on the first show and true on every later one.
        private void PrepareForFirstShowIfNeeded ()
        {
            if (!shown)
                PrepareForFirstShow ();
        }

        /// <summary>Displays the window to the user.</summary>
        public void Show ()
        {
            // A closed modeless form is disposed, and upstream refuses to show it again: Show and Visible = true
            // try to create a handle and throw ObjectDisposedException. Here the form came back -- an MDI child
            // as an empty frame in its parent -- with its data already torn down, so code that closes a form
            // and then shows it in a Finally block left a blank window and failed later somewhere unrelated.
            Guard.ThrowIfDisposed (IsDisposed, this);

            // Upstream, showing a window that is already shown does nothing -- Form.Show sets Visible,
            // which is already true. Here it used to run the whole first-show path again and hand one
            // form a SECOND backend window. Both surfaces stay alive: input goes to the newer one on
            // top while the controls keep painting into the first, so the top window looks like an
            // empty shadow and typing into it appears in the one underneath. Calling Show twice is
            // ordinary in application code -- a factory that shows the form and a configure callback
            // that also calls Show -- and is harmless upstream.
            if (visible || in_show_bookkeeping)
                return;

            // Before hosting too: upstream scales a form on its first layout whatever it is shown in, so an
            // MDI child or a form parented into a panel takes its AutoScaleMode and legacy
            // AutoScaleBaseSize scale as a top-level window does. Hosted, it skipped both and opened at
            // its designed size -- a legacy 6x16 dialog under a 12pt default font 30% smaller than in
            // WinForms.
            PrepareForFirstShowIfNeeded ();

            if (TryShowHosted ())
                return;

            SetWindowStartupLocation ();
            Backend.ShowActivated = ShowsActivated;
            Backend.Show ();
            EnsureShownBookkeeping (activated: ShowsActivated);
        }

        /// <summary>
        /// Shows the window modally with no owner to disable — the first dialog of an application,
        /// before any other window exists.
        /// </summary>
        /// <remarks>
        /// There is no owner to disable, but the window must still be shown and the caller must still
        /// block. This path used to fall back to a plain <c>Show ()</c> returning
        /// <see cref="DialogResult.OK"/>, which broke the near-universal
        /// <c>if (new LoginForm ().ShowDialog () != DialogResult.OK) return;</c> shape before
        /// <c>Application.Run</c>: it saw OK instantly with nothing filled in and carried on into the
        /// main form, leaving the login window floating.
        /// </remarks>
        internal void ShowDialogOwnerless ()
        {
            PrepareForFirstShowIfNeeded ();
            SetWindowStartupLocation (null);
            Backend.Show ();
            EnsureShownBookkeeping ();
        }

        internal void ShowDialog (WindowBase parent)
        {
            // Disable and measure against the window presenting the parent: when the parent is an MDI
            // child it has no window of its own, and its unrealized backend reports a meaningless
            // position (so CenterParent placed the dialog somewhere arbitrary) while leaving the real
            // window it lives in still accepting input.
            var parentWindow = parent.PresentationWindow;
            scope_dialog_parent = parent;

            // A window that is not on screen cannot hold the native owner link: Avalonia throws ("Cannot
            // show window with non-visible owner"), WPF too. The dialog is still modal against it -- every
            // other window is disabled below -- it is just shown, and placed, without a native owner.
            var nativeOwner = parentWindow.CanOwnWindows ? parentWindow : null;

            PrepareForFirstShowIfNeeded ();
            SetWindowStartupLocation (nativeOwner);
            DisableWindowsForModalLoop ();
            Backend.ShowActivated = ShowsActivated;

            // Owned show (NOT a nested native modal loop -- that is RunModalLoop's job). The backend
            // establishes the native owner link so the window manager keeps this dialog above its
            // parent and raises it together with the parent; a plain Show() left it a detached
            // top-level that alt-tab could bury behind the main window with no way back to it.
            Backend.ShowDialog (nativeOwner?.Backend);
            EnsureShownBookkeeping ();
        }

        /// <summary>
        /// Whether this window is on screen and so can own another: shown, or in the middle of being shown
        /// (Load runs before <see cref="Visible"/> is set, as upstream, but the window is already up).
        /// </summary>
        internal bool CanOwnWindows => !IsDisposed && (visible || in_show_bookkeeping);

        // The windows this dialog disabled, so CompleteClose can restore exactly those and leave alone
        // any that were already disabled for another reason.
        private List<WindowBase>? _disabledForModal;

        /// <summary>
        /// Disables every other top-level window for the duration of a modal dialog.
        /// </summary>
        /// <remarks>
        /// Only the dialog's own owner used to be disabled, so with two forms open a dialog raised from
        /// A left B fully interactive — B could open a second dialog, close A out from under the modal
        /// loop, or call <c>Application.Exit</c> mid-modal. Typical in an MDI shell with floating tool
        /// windows. Upstream disables the whole thread's window set
        /// (<c>Application.ThreadContext.DisableWindowsForModalLoop</c>).
        /// </remarks>
        private void DisableWindowsForModalLoop ()
        {
            _disabledForModal = [];

            foreach (var form in Application.OpenForms.Cast<Form> ().ToArray ()) {
                var window = form.PresentationWindow;

                // Not this dialog, and not a window already disabled by an outer modal loop -- nested
                // dialogs must not re-enable each other's windows on the way out.
                if (ReferenceEquals (window, this) || !window.Backend.Enabled)
                    continue;

                window.Backend.Enabled = false;
                _disabledForModal.Add (window);
            }
        }

        /// <summary>Re-enables the windows this dialog disabled.</summary>
        internal void RestoreWindowsAfterModalLoop ()
        {
            if (_disabledForModal is null)
                return;

            foreach (var window in _disabledForModal)
                window.Backend.Enabled = true;

            _disabledForModal = null;
        }

        // Runs the WinForms-compat "window just became visible" bookkeeping exactly once: Load/Shown
        // events, Application.OpenForms membership, and the initial IsActive assumption. Called by
        // Show()/ShowDialog() above, and also by a host app's own native window becoming visible when
        // a Form is handed out via AvaloniaHostInterop.ToAvaloniaWindow/UnoHostInterop.ToUnoWindow
        // instead of being shown through Form.Show() -- so behaviour is identical regardless of which
        // side actually triggered the native show. Guarded by `visible` so calling it more than once
        // (e.g. a host window's Opened/Activated firing repeatedly) is harmless.
        internal void EnsureShownBookkeeping (bool activated = true)
        {
            if (visible || in_show_bookkeeping)
                return;

            in_show_bookkeeping = true;
            try {
                ShowBookkeeping (activated);
            } finally {
                in_show_bookkeeping = false;
            }
        }

        // Set while the first-show sequence runs (Load included), so a Show () from a Load handler does
        // not start a second one -- `visible` is not set until after Load, as upstream.
        private bool in_show_bookkeeping;

        // An activation the backend delivered before the show sequence finished. Some backends activate
        // inside Backend.Show, before Load has run; upstream's order is Load, VisibleChanged, Activated
        // (EVT-10), so it is held back and raised at that point instead.
        private bool pending_activation;

        private void ShowBookkeeping (bool activated)
        {
            // Join OpenForms BEFORE Load is raised. Form.ShowDialog and MessageBox.Show pick their
            // modal owner out of Application.OpenForms and fall back to a non-blocking Show() when it
            // is empty, so registering afterwards made every dialog opened from a Load handler -- the
            // standard WinForms "prompt for missing configuration on startup" shape -- silently
            // non-modal on the first form: it flashed up and the handler ran straight on with nothing
            // filled in.
            if (this is Form f)
                Application.OpenForms.Add (f);

            // A real client rectangle before Load, as in WinForms -- where the handle (and with it the
            // client size) exists by the time Load is raised, so a handler that reads a docked child's
            // Width gets its settled value. Nothing has painted yet at this point.
            SyncAdapterBounds ();

            // The handle exists BEFORE Load, as it does upstream: OnCreateControl runs after
            // CreateHandle and is what raises OnLoad (Form.cs). This used to run after EnsureLoaded,
            // so IsHandleCreated was false throughout Load -- and the common guard
            // `if (!IsHandleCreated) return;` in a refresh routine shared with a timer silently skipped
            // the whole handler. It also meant an OnHandleCreated override and a HandleCreated
            // subscriber fired at two different moments.
            //
            // MarkHandleCreated is what sets `shown`, so the first-show test has to be taken before it
            // rather than read off the flag afterwards.
            var firstShow = !shown;

            if (firstShow) {
                MarkHandleCreated ();

                // The HandleCreated EVENT is a different object from the OnHandleCreated method: the
                // event is forwarded to the root adapter and raised by Control.CreateControl, while the
                // method is raised by MarkHandleCreated above. Creating the adapter here keeps the two
                // together -- an override and a subscription used to fire at two different moments,
                // with the event landing after Load.
                adapter.CreateControl ();
            }

            RaiseLoadDeferringFocus ();  // WinForms raises Load around the window's first display.

            // A Load handler that closed the form ends the show here, as upstream does. (Close takes a
            // form out of OpenForms; IsDisposed cannot be the test, because a closed form may be shown
            // again here and Close disposes a modeless one.)
            if (this is Form loaded && !Application.OpenForms.Contains (loaded))
                return;

            // VisibleChanged AFTER Load (EVT-10). Upstream's Form.SetVisibleCore raises OnLoad before
            // base.SetVisibleCore, which is what flips the state and raises VisibleChanged -- so Visible
            // is false inside a Load handler, and a VisibleChanged handler sees a loaded form.
            visible = true;
            OnVisibleChanged (EventArgs.Empty);

            // Assume active the moment we ask the backend to show one of our own windows, rather than
            // waiting for its real Activated event (which, empirically, can arrive either before or
            // after this call returns depending on the platform) -- see IsActive's doc comment. The
            // real event still fires and reconfirms this when it eventually arrives. A window shown
            // without activation is the exception: it never becomes active, so assuming it did would
            // make the window it appeared over look deactivated to the app.
            if (activated) {
                IsActive = true;
                NoteActivated ();

                if (firstShow && this is Form shown_form)
                    shown_form.FocusFirstControlIfNone ();
            }

            if (pending_activation) {
                pending_activation = false;
                RaiseActivated ();
            }

            if (firstShow) {
                // The pass above could not reach this window's own OnLayout: the adapter forwards its
                // layout only once `shown` is set (see ControlAdapter.OnLayout, which explains why).
                // Now that it is, run the pass the first painted frame used to be responsible for.
                adapter.PerformLayout ();

                // Shown is POSTED, as upstream's OnLoad does (BeginInvoke (CallShownEvent)), so it runs
                // on a later turn of the message loop, after Show () has returned and the form has had
                // a chance to paint (EVT-11). Raised inline, the standard "do the slow work in Shown so
                // the user sees the form first" handler ran over an unpainted window and held up Show.
                // Like upstream's CallShownEvent it is not withdrawn if the form closes first: a dialog
                // whose result arrives before the posted call still raises Shown.
                BeginInvoke (() => OnShown (EventArgs.Empty));
            }
        }

        // Raises the one-time Load event before the window is first displayed. WinForms fires Load during
        // the show sequence, before the form is painted/shown -- not coupled to Shown (which fires after
        // first display). Overridden by Form; a no-op for non-Form windows.
        internal virtual void EnsureLoaded () { }

        /// <summary>Raised when the window is shown.</summary>
        public event EventHandler? Shown;

        /// <summary>Gets the unscaled size of the window.</summary>
        public System.Drawing.Size Size => new System.Drawing.Size (
            Backend.ClientSize.Width,
            Backend.ClientSize.Height);

        /// <summary>Gets or sets the startup location of the window.</summary>
        public FormStartPosition StartPosition { get; set; } = FormStartPosition.CenterScreen;

        /// <summary>Gets the ControlStyle properties for this instance of the window.</summary>
        public virtual ControlStyle Style { get; } = new ControlStyle (DefaultStyle);

        /// <summary>Gets or sets whether the window is displayed to the user.</summary>
        internal bool visible;

        /// <summary>True while this window is raising Load. Focus changes are held until it returns.</summary>
        internal bool raising_load;

        /// <summary>
        /// Raise Load with focus changes held, then apply the one the handler asked for.
        /// </summary>
        /// <remarks>
        /// Load is raised with <c>visible</c> already true, which is deliberate -- a Load handler should
        /// see a real client rectangle -- but it leaves one upstream behaviour unreachable: there a
        /// control cannot take focus while the form is not displayed yet, so Focus() inside Load is a
        /// no-op and the focus events land after the window is up. Raising them synchronously runs them
        /// against a handler's half-initialised state, and raises LostFocus for a control that never
        /// actually held focus.
        ///
        /// Every path that raises Load must come through here. There is more than one: a hosted,
        /// non-top-level form never reaches EnsureShownBookkeeping and loads from
        /// <see cref="Form.TryShowHosted"/> instead -- which is the path every MDI child takes, so
        /// guarding only the top-level path left the common case unguarded.
        /// </remarks>
        internal void RaiseLoadDeferringFocus ()
        {
            raising_load = true;

            try {
                EnsureLoaded ();
            } finally {
                raising_load = false;
            }

            adapter.ApplyDeferredFocus ();
        }

        /// <summary>Gets or sets whether the window is displayed. Setting mirrors WinForms semantics:
        /// true shows the window, false hides it.</summary>
        public bool Visible {
            get => visible;
            set {
                if (visible == value)
                    return;
                SetVisibleCore (value);
            }
        }

        /// <summary>Shows or hides the window.</summary>
        /// <remarks>
        /// The choke point every visibility change routes through, as in WinForms -- which is the entire
        /// value of the member: a popup that suppresses being shown until it has content overrides this,
        /// and an override only intercepts anything if <see cref="Visible"/> actually goes through it.
        /// </remarks>
        protected virtual void SetVisibleCore (bool value)
        {
            if (value)
                Show ();
            else
                Hide ();
        }

        // ── WinForms layout/handle/color compatibility ───────────────────────────
        // Form sits on a separate inheritance branch from Control (Form : WindowBase, not
        // Form : ContainerControl as in WinForms), so it does not inherit Control's layout
        // members. These shims forward to the root ControlAdapter — which IS a Control and
        // already hosts the window's children — so migrated WinForms code that calls
        // SuspendLayout/ResumeLayout/PerformLayout on a Form compiles and behaves correctly.

        // Suspension goes to the container of the window's controls (a form's client area), not to
        // the adapter that places the chrome and that container. Upstream suspends the layout of a
        // form's children; its client rectangle still follows every ClientSize assignment. Suspending
        // the adapter held the client area at its previous size instead, so a control added inside
        // InitializeComponent took its anchor distances from the size a base form's constructor had
        // set, and grew by the difference.
        /// <summary>Temporarily suspends the layout logic for the window's controls.</summary>
        public void SuspendLayout () => ContentRoot.SuspendLayout ();

        /// <summary>Resumes normal layout logic, optionally forcing an immediate layout.</summary>
        public void ResumeLayout (bool performLayout = true)
        {
            if (performLayout)
                SyncAdapterBounds ();

            ContentRoot.ResumeLayout (performLayout);

            if (performLayout)
                RaiseLayoutForExplicitRequest ();
        }

        /// <summary>Forces the window's controls to apply layout logic.</summary>
        public void PerformLayout ()
        {
            // Before the pass, not after: laying out against a stale adapter is what made an explicit
            // PerformLayout on a not-yet-painted window produce nothing usable.
            SyncAdapterBounds ();
            adapter.PerformLayout ();

            if (!ReferenceEquals (ContentRoot, adapter))
                ContentRoot.PerformLayout ();

            RaiseLayoutForExplicitRequest ();
        }

        /// <summary>Forces the window's controls to apply layout logic, naming what changed.</summary>
        /// <remarks>The overload designer-generated and container code actually calls.</remarks>
        public void PerformLayout (Control? affectedControl, string? affectedProperty)
        {
            using var theme_scope_entered = Majorsilence.Forms.ThemeScope.EnterFor (this);
            SyncAdapterBounds ();
            adapter.PerformLayout (affectedControl, affectedProperty);

            if (!ReferenceEquals (ContentRoot, adapter))
                ContentRoot.PerformLayout (affectedControl, affectedProperty);
            RaiseLayoutForExplicitRequest ();
        }

        // ── Control state and geometry a WinForms Form inherits ──────────────────
        // Form is not a Control here, so none of this comes for free. Each forwards to the root
        // ControlAdapter, which IS the window's client surface, so the answers are about the same
        // rectangle a WinForms Form would answer about. See ControlWindowParityBaseline.txt for the
        // members deliberately still absent and why.

        /// <summary>Gets whether the window has been created. Mirrors <c>Control.Created</c>.</summary>
        /// <remarks>Answers from the same flag as <see cref="IsHandleCreated"/> -- there is no handle
        /// here, and "has been shown" is the closest true statement.</remarks>
        public bool Created => shown;

        /// <summary>Forces the creation of the window's client surface. Mirrors <c>Control.CreateControl</c>.</summary>
        public void CreateControl ()
        {
            adapter.CreateControl ();
            OnCreateControl ();
        }

        /// <summary>Called when the window's client surface is created.</summary>
        protected virtual void OnCreateControl () { }

        /// <summary>Gets whether the given control is a child or deeper descendant of this window.</summary>
        public bool Contains (Control control) => ContentRoot.Contains (control);

        /// <summary>Gets whether the window has any child controls.</summary>
        public bool HasChildren => ContentRoot.HasChildren;

        /// <summary>Gets the size the window's contents would like to be.</summary>
        /// <remarks>Answers <see cref="GetPreferredSize"/> with no constraint, as upstream's
        /// <c>Control.PreferredSize</c> does, so a window that measures its content (Form) answers here too.</remarks>
        public System.Drawing.Size PreferredSize => GetPreferredSize (System.Drawing.Size.Empty);

        /// <summary>Gets the size the window's contents would like to be within the given bounds.</summary>
        public virtual System.Drawing.Size GetPreferredSize (System.Drawing.Size proposedSize)
            => adapter.GetPreferredSize (proposedSize);

        /// <summary>Gets the innermost container control of the window's contents.</summary>
        public IContainerControl? GetContainerControl () => adapter.GetContainerControl ();

        /// <summary>Gets the value of the specified <see cref="ControlStyles"/> flag.</summary>
        /// <remarks>The counterpart of <see cref="SetStyle"/>, which already forwarded here.</remarks>
        public bool GetStyle (ControlStyles flag) => adapter.GetStyle (flag);

        /// <summary>Gets or sets whether the wait cursor is shown for the window and its contents.</summary>
        public bool UseWaitCursor {
            get => adapter.UseWaitCursor;
            set => adapter.UseWaitCursor = value;
        }

        /// <summary>Converts a logical DPI value to the window's device DPI.</summary>
        public int LogicalToDeviceUnits (int value) => adapter.LogicalToDeviceUnits (value);

        /// <summary>Converts a device DPI value to logical units.</summary>
        public int DeviceToLogicalUnits (int value) => adapter.DeviceToLogicalUnits (value);

        /// <summary>Scales a bitmap to the window's device DPI.</summary>
        public void ScaleBitmapLogicalToDevice (ref Majorsilence.Forms.Drawing.Bitmap logicalBitmap)
            => adapter.ScaleBitmapLogicalToDevice (ref logicalBitmap);

        /// <summary>Invalidates a region of the window, optionally including its children.</summary>
        public void Invalidate (System.Drawing.Rectangle rectangle, bool invalidateChildren) => Invalidate ();

        /// <summary>Invalidates a region of the window, optionally including its children.</summary>
        public void Invalidate (Majorsilence.Forms.Drawing.Region region, bool invalidateChildren) => Invalidate ();

        /// <summary>Gets the container this window is a component of. Always null, as on Control.</summary>
        public new System.ComponentModel.IContainer? Container => null;

        /// <summary>Gets whether the window is in design mode. Always false, as on Control.</summary>
        public new bool DesignMode => false;

        // ── Data binding ─────────────────────────────────────────────────────────
        // Binding is live (BindingRuntime.cs): a binding on a Form reads its source into the window's own
        // property and follows changes, and A_form_can_bind_its_own_properties pins that. These members are
        // wired to the window, not to its root adapter, so a binding names the property a user sees.

        /// <summary>Gets the data bindings for the window's own properties.</summary>
        /// <remarks>
        /// Bound to the WINDOW, not to its root adapter, because that is what the collection is for:
        /// `form.DataBindings.Add ("Text", source, "Title")` is a statement about the window's title.
        /// Handing back the adapter's collection would compile and quietly bind the adapter's Text --
        /// a different property that nothing displays.
        /// </remarks>
        public ControlBindingsCollection DataBindings => data_bindings ??= new ControlBindingsCollection (this);

        private ControlBindingsCollection? data_bindings;

        /// <summary>Re-reads every bound property of the window from its data source.</summary>
        public void ResetBindings ()
        {
            foreach (var binding in DataBindings)
                binding.WriteValue ();
        }

        /// <summary>Gets or sets an arbitrary object shared with the window's children for binding.</summary>
        /// <remarks>
        /// Forwards to the root adapter, and here that IS the right object: the value's purpose is to be
        /// inherited by descendants, and a child with none of its own reads its parent's -- a chain that
        /// terminates at the adapter. Setting it on the adapter is therefore what makes every control on
        /// the window see it.
        /// </remarks>
        public virtual object? DataContext {
            get => adapter.DataContext;
            set => adapter.DataContext = value;
        }

        /// <summary>Raised when <see cref="DataContext"/> changes.</summary>
        public event EventHandler? DataContextChanged {
            add => adapter.DataContextChanged += value;
            remove => adapter.DataContextChanged -= value;
        }

        // The window's binding context. Form declares a public, non-nullable BindingContext of its own
        // (as WinForms does on Form), so the interface member routes through this hook instead of a second
        // property that would shadow it and then disagree with it.
        internal virtual BindingContext? BindingContextCore {
            get => binding_context ??= new BindingContext ();
            set {
                if (ReferenceEquals (binding_context, value))
                    return;

                binding_context = value;
                OnWindowBindingContextChanged ();
            }
        }

        private BindingContext? binding_context;

        // The window's context was replaced. Upstream the form is a Control, so its BindingContext setter
        // raises OnBindingContextChanged, which re-homes the form's own bindings (UpdateBindings) and
        // passes the change to every child (Control.cs). Here the form's bindings are the window's and its
        // children hang off the root adapter, so both halves are driven from here.
        internal void OnWindowBindingContextChanged ()
        {
            if (data_bindings is { Count: > 0 } bindings && BindingContextCore is { } context) {
                foreach (var binding in bindings.ToArray ())
                    Majorsilence.Forms.BindingContext.UpdateBinding (context, binding);
            }

            adapter.RaiseBindingContextChanged ();
        }

        BindingContext? IBindableComponent.BindingContext {
            get => BindingContextCore;
            set => BindingContextCore = value;
        }

        // ── Accessibility ────────────────────────────────────────────────────────
        // Window-owned rather than forwarded to the adapter: a screen reader addresses the WINDOW, and
        // these describe it. Like Control's, they are currently a described surface rather than a live one
        // -- nothing here is published to a platform accessibility API yet -- so they store and return what
        // they are told, which is what lets migrated code that sets them compile and keep its intent.

        /// <summary>Gets the accessible object that represents this window.</summary>
        public AccessibleObject AccessibilityObject => accessibility_object ??= CreateAccessibilityInstance ();

        private AccessibleObject? accessibility_object;

        /// <summary>Creates the accessible object for this window.</summary>
        /// <remarks>The default answers <see cref="AccessibleObject.Help"/> and
        /// <see cref="AccessibleObject.GetHelpTopic"/> from <see cref="QueryAccessibilityHelp"/>, as a Form's
        /// does upstream, where it is a <c>ControlAccessibleObject</c>.</remarks>
        protected virtual AccessibleObject CreateAccessibilityInstance () => new WindowAccessibleObject (this);

        // Upstream's Form is a Control, so its accessible object is a ControlAccessibleObject whose Help
        // and GetHelpTopic raise QueryAccessibilityHelp (Control.ControlAccessibleObject). A window is not
        // a Control here, so the same two members live on this one.
        private sealed class WindowAccessibleObject (WindowBase owner) : AccessibleObject
        {
            public override string? Help
                => owner.QueryAccessibilityHelpFromHandlers () is { } args ? args.HelpString : base.Help;

            public override int GetHelpTopic (out string? fileName)
            {
                if (owner.QueryAccessibilityHelpFromHandlers () is not { } args)
                    return base.GetHelpTopic (out fileName);

                fileName = args.HelpNamespace;
                int.TryParse (args.HelpKeyword, System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var topic);
                return topic;
            }
        }

        /// <summary>Notifies accessibility clients of a change. A no-op, as on Control.</summary>
        public void AccessibilityNotifyClients (AccessibleEvents accEvent, int childID)
            => adapter.AccessibilityNotifyClients (accEvent, childID);

        /// <summary>Gets or sets the description of the window's default action.</summary>
        public string? AccessibleDefaultActionDescription { get; set; }

        /// <summary>Gets or sets the accessible role of the window.</summary>
        public AccessibleRole AccessibleRole { get; set; } = AccessibleRole.Default;

        /// <summary>Gets or sets whether the window is visible to accessibility clients.</summary>
        public bool IsAccessible { get; set; } = true;

        /// <summary>Raised when an accessibility client requests help for the window.</summary>
        /// <remarks>Raised by the window's accessible object when its <see cref="AccessibleObject.Help"/> or
        /// <see cref="AccessibleObject.GetHelpTopic"/> is read -- the automation tree's root
        /// <see cref="Automation.AutomationElement.HelpText"/>, which the UI Automation bridge reports as the
        /// window's HelpText -- as upstream's Form raises it through its <c>ControlAccessibleObject</c>.</remarks>
        public event QueryAccessibilityHelpEventHandler? QueryAccessibilityHelp;

        // Asks the QueryAccessibilityHelp handlers, or null when there are none (see Control's).
        internal QueryAccessibilityHelpEventArgs? QueryAccessibilityHelpFromHandlers ()
        {
            if (QueryAccessibilityHelp is not { } handler)
                return null;

            var args = new QueryAccessibilityHelpEventArgs ();
            handler (this, args);
            return args;
        }

        // The adapter forwards its layout pass to this window only once the window has been shown (see
        // ControlAdapter.OnLayout, which explains why). An explicit PerformLayout/ResumeLayout from the
        // consumer is a different thing entirely and has to reach the window's own OnLayout whether it is
        // on screen yet or not: a window that decides its visibility there -- DockPanelSuite's
        // FloatWindow sets `Visible = VisibleNestedPanes.Count > 0` in OnLayout, and constructs itself
        // inside SuspendLayout/ResumeLayout precisely so that runs -- can never become visible otherwise.
        // Left unraised, a document dragged out to float went into a window that was never shown, which
        // read as the document simply vanishing.
        private void RaiseLayoutForExplicitRequest ()
        {
            // Already forwarded by the adapter's own pass, and a re-entrant raise would let an OnLayout
            // that triggers layout recurse without end.
            if (shown || raising_layout)
                return;

            raising_layout = true;

            try {
                RaiseLayout (new LayoutEventArgs (adapter, null));
            } finally {
                raising_layout = false;
            }
        }

        private bool raising_layout;

        // The rest of this block is the same story as SuspendLayout/ResumeLayout above: members a
        // WinForms Form inherits from Control, which a Majorsilence.Forms Form cannot because it is not
        // one. Each forwards to the root adapter, which IS a Control and does host the children, so the
        // answers are the real ones rather than placeholders.

        /// <summary>
        /// Gets the <see cref="Control"/> that hosts this window's children.
        /// </summary>
        /// <remarks>
        /// In WinForms the Form *is* that control, so code passes a Form wherever a Control is wanted --
        /// as a drag source, as a parent to reparent onto, as the thing a Parent-walk expects to reach.
        /// A Majorsilence.Forms Form is not a Control, so this names the control it delegates to and
        /// gives such code somewhere real to point. <see cref="Control.FindForm"/> maps back the other
        /// way.
        /// </remarks>
        public Control ContentControl => adapter;

        /// <summary>Gets whether the window or one of its children currently has input focus.</summary>
        public bool ContainsFocus => adapter.ContainsFocus;

        /// <summary>Gets or sets whether the window has captured the mouse.</summary>
        public bool Capture {
            get => adapter.Capture;
            set => adapter.Capture = value;
        }

        /// <summary>Occurs when the window's handle is created.</summary>
        public event EventHandler? HandleCreated {
            add => adapter.HandleCreated += value;
            remove => adapter.HandleCreated -= value;
        }

        /// <summary>Occurs when the window's parent changes.</summary>
        public event EventHandler? ParentChanged {
            add => adapter.ParentChanged += value;
            remove => adapter.ParentChanged -= value;
        }

        /// <summary>Converts a screen rectangle to window client coordinates.</summary>
        public System.Drawing.Rectangle RectangleToClient (System.Drawing.Rectangle rect)
            => adapter.RectangleToClient (rect);

        /// <summary>Moves focus to the next control in the tab order.</summary>
        public bool SelectNextControl (Control? start, bool forward, bool tabStopOnly, bool nested, bool wrap)
            => adapter.SelectNextControl (start, forward, tabStopOnly, nested, wrap);

        /// <summary>
        /// Called when the window lays its controls out.
        /// </summary>
        /// <remarks>
        /// In WinForms a Form is a Control and inherits this from it. Here a Form is not a Control --
        /// its children live on the root ControlAdapter -- so the adapter forwards its own layout pass
        /// up to the window. Without it a Form could not override OnLayout at all, which is how a
        /// window that positions its children itself (a docking host, a splitter frame) does that work.
        ///
        /// This deliberately does not raise <see cref="Layout"/>: that event is forwarded straight to
        /// the adapter's own, which the adapter has already raised by the time it calls this. Raising it
        /// here too would deliver every layout to subscribers twice.
        /// </remarks>
        protected internal virtual void OnLayout (LayoutEventArgs e) { }

        // Called by the root adapter when it lays out, so the window's own OnLayout override runs as
        // part of the same pass rather than needing a separate trigger.
        internal void RaiseLayout (LayoutEventArgs e) => OnLayout (e);

        /// <summary>
        /// Gets whether the window's backing handle has been created. In Majorsilence.Forms the
        /// platform handle exists once the window has been shown; migrated code uses this to guard
        /// cross-thread Invoke/BeginInvoke calls.
        /// </summary>
        public bool IsHandleCreated => shown;

        /// <summary>
        /// Gets or sets the background color of the window. Convenience wrapper over
        /// <see cref="ControlStyle.BackgroundColor"/>, mirroring <see cref="Control.BackColor"/>.
        /// </summary>
        public virtual System.Drawing.Color BackColor {
            get => Style.BackgroundPaintColor ?? Style.GetBackgroundColor ();
            set {
                // Compare the stored SKColor, not the System.Drawing.Color: Color.Red and the same ARGB read
                // back from the style are not Equal (named vs. unnamed), so the Color compare never matched.
                if (Style.BackgroundPaintColor == value.ToPaintColor ())
                    return;

                Style.BackgroundPaintColor = value.ToPaintColor ();
                Invalidate ();
                back_color_changed?.Invoke (this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Gets or sets the foreground (text) color of the window. Convenience wrapper over
        /// <see cref="ControlStyle.ForegroundColor"/>, mirroring <see cref="Control.ForeColor"/>.
        /// </summary>
        public virtual System.Drawing.Color ForeColor {
            get => Style.ForegroundPaintColor ?? Style.GetForegroundColor ();
            set {
                if (Style.ForegroundPaintColor == value.ToPaintColor ())
                    return;

                Style.ForegroundPaintColor = value.ToPaintColor ();
                Invalidate ();
                fore_color_changed?.Invoke (this, EventArgs.Empty);
            }
        }

        /// <summary>Gets the default background color of a window. Matches <see cref="Control.DefaultBackColor"/>.</summary>
        public static System.Drawing.Color DefaultBackColor => SystemColors.Control;

        private bool auto_size;

        /// <summary>Gets or sets whether the window automatically sizes itself to fit its content.</summary>
        /// <remarks>A <see cref="Form"/> sizes itself to its client-area content as its layout runs, by
        /// <see cref="Form.AutoSizeMode"/>; other windows store the value.</remarks>
        public bool AutoSize {
            get => auto_size;
            set {
                if (auto_size == value)
                    return;

                auto_size = value;
                OnAutoSizeChangedCore ();
            }
        }

        // ── Control-parity surface ───────────────────────────────────────────────
        // Form sits on a separate inheritance branch from Control (see the layout/handle/color
        // shims above), so plain Control members have to exist here to be reachable from a Form.
        // Members that have a meaningful equivalent forward to the root ControlAdapter -- which IS
        // a Control (a ScrollableControl) and already hosts the window's children -- so they behave
        // rather than merely compile. The rest are stored properties per the documented stub policy:
        // Anchor/Dock/TabIndex describe how a control is placed inside a *parent*, and a top-level
        // window has none, so they do nothing meaningful even in real WinForms.

        /// <summary>
        /// Gets or sets the edges of the container the window is anchored to. Stored for designer and
        /// source parity; a top-level window has no layout parent to anchor against.
        /// </summary>
        public AnchorStyles Anchor { get; set; } = AnchorStyles.Top | AnchorStyles.Left;

        private DockStyle dock = DockStyle.None;

        /// <summary>
        /// Gets or sets which container edge the window is docked to. Stored for designer and source
        /// parity; a top-level window has no layout parent to dock into.
        /// </summary>
        public DockStyle Dock {
            get => dock;
            set {
                if (dock == value)
                    return;

                dock = value;
                OnDockChangedCore ();
            }
        }

        private int tab_index;

        /// <summary>
        /// Gets or sets the tab order of the window within its container. Stored for designer and
        /// source parity; a top-level window is not part of a parent's tab order (use the child
        /// controls' own <see cref="Control.TabIndex"/> for tabbing inside the window).
        /// </summary>
        public int TabIndex {
            get => tab_index;
            set {
                if (tab_index == value)
                    return;

                tab_index = value;
                OnTabIndexChangedCore ();
            }
        }

        // Stored properties whose *Changed events live on a subclass (Form declares AutoSizeChanged,
        // MarginChanged and TabIndexChanged; PrintPreviewDialog declares DockChanged). The setters
        // above notify through these seams so the events fire without hoisting them up here, where
        // WinForms does not declare them either.
        internal virtual void OnAutoSizeChangedCore () { }
        internal virtual void OnMarginChangedCore () { }
        internal virtual void OnDockChangedCore () { }
        internal virtual void OnTabIndexChangedCore () { }

        /// <summary>
        /// Gets or sets the padding inside the window's client area. Forwarded to the root control
        /// adapter, whose <see cref="Control.DisplayRectangle"/> it deflates — so, as in WinForms,
        /// docked and anchored child controls really are inset by it.
        /// </summary>
        public Padding Padding {
            get => adapter is null ? Padding.Empty : ContentRoot.Padding;
            set { if (adapter is not null) ContentRoot.Padding = value; }
        }

        /// <summary>
        /// Gets or sets the window region. Stored for source parity, matching
        /// <see cref="Control.Region"/> (also stored) — Majorsilence.Forms does not clip a window to
        /// a non-rectangular region yet.
        /// </summary>
        /// <remarks>
        /// A window with a region is SHAPED: it paints only inside the region, and the rest of it reads
        /// through to whatever is behind. Both halves are needed — clipping alone would only expose the
        /// window's own opaque backdrop — so the backend is told to stop filling that backdrop (see
        /// <see cref="Backends.IWindowBackend.SetShaped"/>) and <see cref="RenderFrame"/> clips to the
        /// region.
        ///
        /// This is how a drag overlay draws just its guides: a full-screen, input-transparent window
        /// whose region is a handful of small shapes. Stored and never read, it produced the opposite —
        /// a screen-sized opaque rectangle over everything for the duration of a drag.
        /// </remarks>
        public Majorsilence.Forms.Drawing.Region? Region {
            get => region;
            set {
                if (ReferenceEquals (region, value))
                    return;

                region = value;

                Backend.SetShaped (value is not null);
                Invalidate ();
            }
        }

        private Majorsilence.Forms.Drawing.Region? region;

        /// <summary>
        /// Gets or sets the reading order of the window. Forwarded to the root control adapter, which
        /// is the parent of every child control, so children left on
        /// <see cref="Majorsilence.Forms.RightToLeft.Inherit"/> resolve through this the same way they
        /// resolve through a parent Control in WinForms.
        /// </summary>
        public virtual RightToLeft RightToLeft {
            get => adapter is null ? RightToLeft.No : adapter.RightToLeft;
            set { if (adapter is not null) adapter.RightToLeft = value; }
        }

        /// <summary>
        /// Gets or sets whether the window shows scrollbars when its children don't fit. Forwarded to
        /// the root control adapter (a <see cref="ScrollableControl"/>), so this really scrolls.
        /// </summary>
        public bool AutoScroll {
            get => adapter is not null && ContentScrollRoot.AutoScroll;
            set { if (adapter is not null) ContentScrollRoot.AutoScroll = value; }
        }

        /// <summary>Gets or sets the auto-scroll margin. Forwarded to the root control adapter.</summary>
        public System.Drawing.Size AutoScrollMargin {
            get => adapter is null ? System.Drawing.Size.Empty : ContentScrollRoot.AutoScrollMargin;
            set { if (adapter is not null) ContentScrollRoot.AutoScrollMargin = value; }
        }

        /// <summary>Gets or sets the minimum size of the auto-scroll area. Forwarded to the root control adapter.</summary>
        public System.Drawing.Size AutoScrollMinSize {
            get => adapter is null ? System.Drawing.Size.Empty : ContentScrollRoot.AutoScrollMinSize;
            set { if (adapter is not null) ContentScrollRoot.AutoScrollMinSize = value; }
        }

        /// <summary>Gets or sets the current scroll position. Forwarded to the root control adapter.</summary>
        public System.Drawing.Point AutoScrollPosition {
            get => adapter is null ? System.Drawing.Point.Empty : ContentScrollRoot.AutoScrollPosition;
            set { if (adapter is not null) ContentScrollRoot.AutoScrollPosition = value; }
        }

        /// <summary>Sets the auto-scroll margin. Mirrors WinForms ScrollableControl.SetAutoScrollMargin.</summary>
        public void SetAutoScrollMargin (int x, int y) => AutoScrollMargin = new System.Drawing.Size (x, y);

        // ── Window-level mouse enter/leave ───────────────────────────────────────
        // Real, not a stub: every backend already reports pointer exit into HandlePointerExited, and
        // any pointer press/move/wheel arriving means the pointer is over this window. There is no
        // matching "pointer entered" backend callback, so entry is inferred from the first pointer
        // event that arrives while the pointer is recorded as outside -- the same edge-triggered
        // state machine Control uses for its children (see Control.RaiseMouseMove).

        private bool mouse_inside;

        /// <summary>
        /// Raised when the mouse pointer enters the window. Mirrors WinForms Control.MouseEnter as it
        /// applies to a top-level window: it tracks the pointer entering the window's whole surface
        /// (chrome included), so it fires once per entry and not again when the pointer crosses
        /// between the window's child controls.
        /// </summary>
        public event EventHandler? MouseEnter;

        /// <summary>
        /// Raised when the mouse pointer leaves the window. Mirrors WinForms Control.MouseLeave as it
        /// applies to a top-level window (see <see cref="MouseEnter"/> for the tracking scope).
        /// </summary>
        public event EventHandler? MouseLeave;

        /// <summary>Gets whether the mouse pointer is currently over the window.</summary>
        internal bool IsMouseOver => mouse_inside;

        /// <summary>Raises the <see cref="MouseEnter"/> event.</summary>
        protected virtual void OnMouseEnter (EventArgs e) => MouseEnter?.Invoke (this, e);

        /// <summary>Raises the <see cref="MouseLeave"/> event.</summary>
        protected virtual void OnMouseLeave (EventArgs e) => MouseLeave?.Invoke (this, e);

        // Records the pointer as being over the window, raising MouseEnter on the outside→inside edge.
        private void TrackPointerInside ()
        {
            if (mouse_inside)
                return;

            mouse_inside = true;
            OnMouseEnter (EventArgs.Empty);
        }

        // Records the pointer as having left the window, raising MouseLeave on the inside→outside edge.
        private void TrackPointerOutside ()
        {
            if (!mouse_inside)
                return;

            mouse_inside = false;
            OnMouseLeave (EventArgs.Empty);
        }
    }
}
