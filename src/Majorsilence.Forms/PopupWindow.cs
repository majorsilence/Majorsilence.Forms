namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a popup window used for things like ComboBoxes and context menus.
    /// </summary>
    public partial class PopupWindow : WindowBase
    {
        private readonly WindowBase parent_form;

        // The control the popup is showing for, when not its AccessibleOwner (a menu's drop-down); its
        // ThemeScope is the popup's.
        internal Control? ScopeOwner { get; set; }

        // False for a tool tip: it is never interacted with, so it must not take activation from the
        // window it describes. An activating tip popped up under the pointer on hover and the next
        // click on the control beneath was spent on the tip / on re-activating the parent (#367).
        private readonly bool activates = true;

        internal override bool ShowsActivated => activates;

        // True where the keys that drive the popup are handled by what opened it, in its window: a combo box
        // and its list. A backend whose popups never have the keyboard of their own leaves them there.
        internal bool OwnerHasKeyboard { get; init; }

        /// <summary>The window this popup was opened for.</summary>
        internal WindowBase ParentWindow => parent_form;

        /// <summary>
        /// Whether this popup is a tool tip, which the browser's accessibility DOM reads as one piece of
        /// text describing its owner. Set by <see cref="ToolTip"/>; not implied by showing without
        /// activating, which a combo box's suggestion list (a listbox) does too.
        /// </summary>
        internal bool IsToolTip { get; init; }

        /// <summary>
        /// What the popup was opened for -- the combo box, date picker or tool-tipped control -- so the
        /// browser's accessibility DOM can link the two (<c>aria-controls</c>, <c>aria-describedby</c>).
        /// Null when the popup's content says it itself (a menu drop-down knows its owner item).
        /// </summary>
        internal object? AccessibleOwner { get; set; }

        // The popups on screen, in the order they were shown, for the browser's accessibility DOM, which
        // mirrors them next to the forms. Application.OpenForms holds forms only.
        private static readonly System.Collections.Generic.List<PopupWindow> shown_popups = new ();

        /// <summary>The popups currently shown, oldest first.</summary>
        internal static PopupWindow[] ShownPopups {
            get {
                lock (shown_popups)
                    return shown_popups.ToArray ();
            }
        }

        /// <summary>Raised when a popup is shown or hidden. A popup's hiding paints nothing, so the
        /// accessibility DOM cannot learn of it from a frame.</summary>
        internal static event System.Action? ShownPopupsChanged;

        /// <inheritdoc/>
        protected override void OnVisibleChanged (System.EventArgs e)
        {
            lock (shown_popups) {
                shown_popups.Remove (this);
                if (Visible)
                    shown_popups.Add (this);
            }

            ShownPopupsChanged?.Invoke ();
            base.OnVisibleChanged (e);
        }

        /// <inheritdoc/>
        /// <remarks>Disposing takes the popup off screen without a VisibleChanged, so it leaves the
        /// list of shown popups here.</remarks>
        protected override void Dispose (bool disposing)
        {
            base.Dispose (disposing);

            bool removed;
            lock (shown_popups)
                removed = shown_popups.Remove (this);

            if (removed)
                ShownPopupsChanged?.Invoke ();
        }

        /// <summary>
        /// Initializes a new instance of the PopupWindow class.
        /// </summary>
        /// <param name="parentForm">
        /// The owning window. Usually a <see cref="Form"/>, but may be any <see cref="WindowBase"/>
        /// (e.g. a <see cref="HostedSurface"/> when Majorsilence.Forms is embedded in another toolkit).
        /// </param>
        public PopupWindow (WindowBase parentForm)
        {
            InitWindow (CreateBackendWindow (this, isPopup: true));

            StartPosition = FormStartPosition.Manual;

            parent_form = parentForm;

            // A popup dies with the window it was opened for, as a drop-down or tip does in WinForms.
            // Without this a grid's filter popup outlived its closed form and stayed registered as
            // Application.ActivePopupWindow (W6; it made an unrelated test order-dependent).
            parent_form.WindowGone += OnParentClosed;
            // NOTE: deliberately NOT dismissing on the parent's Deactivated. Opening this popup
            // deactivates the parent as a side effect, so that fires immediately and would close the
            // popup we just opened. Dismissal is handled generically by the posted, activation-
            // cancellable close in WindowBase.OnBackendDeactivated (see
            // Application.ScheduleClosePopupsOnDeactivate), driven by THIS popup's own deactivation.
        }

        private void OnParentClosed (object? sender, EventArgs e)
        {
            parent_form.WindowGone -= OnParentClosed;

            if (!IsDisposed)
                Close ();
        }

        /// <inheritdoc/>
        protected override System.Drawing.Size DefaultSize => new System.Drawing.Size (100, 100);

        /// <summary>Gets the default style for all controls of this type.</summary>
        public new static ControlStyle DefaultStyle = new ControlStyle (Control.DefaultStyle,
            (style) => {
                style.BackgroundColor = Theme.ControlMidColor;
            });

        // Where the popup was shown, as an offset from the client origin of the platform window it was opened
        // for, with the desktop factor that offset was measured in. A popup is placed in screen coordinates and
        // has no tie to that window afterwards; this is what puts it back when the window is moved (#775).
        private System.Drawing.Point anchor_offset;
        private double anchor_scale = 1;

        // How many more times the popup is put back after the platform moves it by itself. Only armed by a move
        // of its window: macOS relocates every window of a display that went away, in no promised order, so the
        // popup can be moved after it was already placed for its window's new position. Bounded, so a window
        // manager that insists on its own position wins after a couple of tries rather than being fought forever.
        private int corrections_left;
        private const int corrections_per_move = 2;

        /// <summary>
        /// The platform window the popup was opened for: out of a chain of drop-downs to the window that opened
        /// the first, and out of a form drawn inside another (an MDI child, a form in a panel) to the one showing it.
        /// </summary>
        internal WindowBase OwnerWindow {
            get {
                WindowBase owner = parent_form;

                // Bounded: as deep as the menus are nested, and must not spin on a cycle.
                for (var hops = 0; owner is PopupWindow popup && hops < 64; hops++)
                    owner = popup.parent_form;

                return owner.PresentationWindow;
            }
        }

        /// <summary>
        /// Pulls a screen location the popup is wanted at back onto the screen; null shows it exactly where
        /// asked. Set by whoever shows the popup and knows its size (a menu's drop-down).
        /// </summary>
        /// <remarks>
        /// Applied each time the popup is placed, to the place it was asked for and not the place it ended up:
        /// a menu pulled in from one screen's edge hangs straight off its item again once its window is
        /// somewhere with room, and one opened with room is pulled in when its window lands by an edge.
        /// </remarks>
        internal System.Func<System.Drawing.Point, System.Drawing.Point>? KeepOnScreen { get; set; }

        // A backend whose platform keeps popups on screen itself is given the place as asked: it has no screen
        // coordinates to hold it against.
        private System.Drawing.Point Constrain (System.Drawing.Point wanted)
            => Backend is Backends.ICompositorPlacedPopupBackend ? wanted : KeepOnScreen?.Invoke (wanted) ?? wanted;

        // The screen point the popup belongs at now: where it was asked for, carried along with its window.
        private System.Drawing.Point AnchoredLocation {
            get {
                var owner = OwnerWindow;
                var origin = owner.PointToScreen (System.Drawing.Point.Empty);

                // The offset is in desktop units. Those are points on macOS whatever the display, and device
                // pixels on Windows and X11, where it grows and shrinks with the display the window is on.
                var ratio = anchor_scale > 0 ? owner.DesktopScaling / anchor_scale : 1;

                var wanted = new System.Drawing.Point (
                    origin.X + (int) System.Math.Round (anchor_offset.X * ratio),
                    origin.Y + (int) System.Math.Round (anchor_offset.Y * ratio));

                return Constrain (wanted);
            }
        }

        /// <summary>
        /// The platform moved <paramref name="moved"/> (or changed its display factor): the popups shown for
        /// it are put back where they were relative to it, so an open menu stays on its item.
        /// </summary>
        /// <remarks>
        /// Every popup is placed from the window itself, not from the popup it opened from, so a submenu does
        /// not depend on its parent drop-down having arrived first. Another window's popups are left alone.
        /// </remarks>
        internal static void FollowMoved (WindowBase moved)
        {
            if (moved is PopupWindow self) {
                self.HoldPlace ();
                return;
            }

            foreach (var popup in ShownPopups) {
                if (!popup.Visible || !ReferenceEquals (popup.OwnerWindow, moved))
                    continue;

                popup.corrections_left = corrections_per_move;
                popup.Backend.Location = popup.AnchoredLocation;
            }
        }

        // The popup itself was moved. Its own placement reports here too, and so does a window manager that
        // adjusts where a popup opens, which is left alone: only a popup whose window has just been moved is
        // put back, and only while it is somewhere other than where it belongs.
        private void HoldPlace ()
        {
            if (!Visible || corrections_left <= 0)
                return;

            var at = AnchoredLocation;

            if (Backend.Location == at)
                return;

            corrections_left--;
            Backend.Location = at;
        }

        /// <summary>Show the PopupWindow at the specified screen coordinates.</summary>
        public void Show (int x, int y)
        {
            var owner = OwnerWindow;
            var origin = owner.PointToScreen (System.Drawing.Point.Empty);
            anchor_offset = new System.Drawing.Point (x - origin.X, y - origin.Y);
            anchor_scale = owner.DesktopScaling;
            corrections_left = 0;

            var wanted = new System.Drawing.Point (x, y);
            Backend.Location = Constrain (wanted);
            Backend.Size = Size;

            if (activates) {
                Application.ClosePopupsBeside (this);
                Application.ActivePopupWindow = this;
            }

            // Showing the popup deactivates the parent window; that deactivation must NOT dismiss the
            // popup we are opening. WindowBase.Show sets IsActive = true proactively before returning,
            // and Application.ScheduleClosePopupsOnDeactivate checks that flag directly rather than
            // inferring it from activate/deactivate ordering (which was found not to be reliable -- see
            // that method's doc comment). Works the same way for nested submenus, since each is shown
            // through this same path.
            Show ();
        }

        /// <summary>Show the PopupWindow at the specified screen coordinates.</summary>
        public void Show (System.Drawing.Point screenLocation) => Show (screenLocation.X, screenLocation.Y);

        /// <summary>Show the PopupWindow at the specified coordinates relative to the provided Control.</summary>
        public void Show (Control control, int x, int y)
        {
            var pos = control.GetPositionInForm ();

            Show (parent_form.PointToScreen (new System.Drawing.Point (pos.X + x, pos.Y + y)));
        }

        // A popup that shows without activating: a tool tip, or a combo box's suggestion list, which must
        // leave the keyboard in the edit box. Not registered as ActivePopupWindow either,
        // which would otherwise replace an open menu or drop-down with a tip and have it close that
        // popup on the next click.
        internal PopupWindow (WindowBase parentForm, bool activates) : this (parentForm)
        {
            this.activates = activates;
        }

        /// <summary>Gets or sets the unscaled size of the window.</summary>
        public new System.Drawing.Size Size { get; set; }

        /// <summary>Gets the ControlStyle properties for this instance of the Control.</summary>
        public override ControlStyle Style { get; } = new ControlStyle (DefaultStyle);
    }
}
