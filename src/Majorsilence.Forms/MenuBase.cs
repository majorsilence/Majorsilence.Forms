using System;
﻿using System.Drawing;
using Majorsilence.Forms.Renderers;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a base class for all Menu related controls.
    /// </summary>
    // ScrollableControl rather than Control, matching WinForms' `ToolStrip : ScrollableControl`: every
    // strip in this hierarchy is one there, and code that passes a ToolStrip where a ScrollableControl is
    // expected relies on it. A pure insertion -- ScrollableControl derives from Control, so nothing that
    // worked against the old base stops working.
    public abstract class MenuBase : ScrollableControl
    {
        private readonly MenuItem root_item;

        /// <summary>
        /// Initializes a new instance of the MenuBase class.
        /// </summary>
        protected MenuBase ()
        {
            root_item = new MenuRootItem (this);
        }

        /// <summary>
        /// Initializes a new instance of the MenuBase class with the provided root MenuItem.
        /// </summary>
        protected MenuBase (MenuItem root)
        {
            root_item = root;
        }

        // Shows the Menu.
        private void Activate ()
        {
            IsActivated = true;

            if (IsTopLevelMenu)
                Application.ActiveMenu = this;

            OnActivated ();
        }

        /// <summary>Called when the menu becomes the active one.</summary>
        /// <remarks>
        /// A hook rather than an event: the WinForms-named events live on the derived strips
        /// (<c>MenuStrip.MenuActivate</c>, <c>ContextMenu.Popup</c>), and this is the moment they
        /// describe. They were declared and never raised even though this trigger existed
        /// (finding <c>TSM-30</c>) -- <c>ContextMenu.Popup</c> in particular is *the* legacy hook for
        /// enabling and disabling items just before the menu appears.
        /// </remarks>
        protected virtual void OnActivated () { }

        /// <inheritdoc cref="OnActivated"/>
        protected virtual void OnDeactivated () { }

        // Guards against one physical click raising a menu leaf item's Click twice. On X11 a single
        // button release can be delivered to BOTH the menu bar's window and the drop-down popup's
        // window -- two separate MajorsilenceFormsWindowHost instances -- and each routes it through
        // its OnMouseClick to the same leaf item. Found running the migrated ReportDesigner: one click
        // on File > "New Report from Database" opened its modal dialog twice, stacked at the same
        // spot, looking like a hang (dotnet-stack showed two nested modal loops, one entered from
        // MenuBase.OnMouseClick and one from MenuDropDown.OnMouseClick).
        //
        // Two cases, both covered:
        //  - the handler is modal (the reported one): the second delivery is dispatched by the modal
        //    loop while the first handler is still on the stack, so _leafClickDepth > 0 stops it;
        //  - the handler returns quickly: the second delivery lands right after, so the <50ms gap
        //    since the last leaf click stops it. 50ms is far below a deliberate second click (a fast
        //    mouse double-click is ~150ms) and far above the sub-millisecond duplicate-delivery gap.
        [ThreadStatic] private static int _leafClickDepth;
        [ThreadStatic] private static MenuItem? _lastLeafClickItem;
        [ThreadStatic] private static long _lastLeafClickTicks;

        // Returns false if raising this item's click now would be the duplicate delivery of one
        // already handled, otherwise records a leaf click as started. A caller that gets true MUST
        // pair it with EndLeafClick in a finally.
        private protected static bool TryBeginLeafClick (MenuItem item)
        {
            var now = DateTime.UtcNow.Ticks;

            // The modal case: the second delivery is dispatched by the first handler's own modal
            // loop, so its click is still on the stack.
            if (_leafClickDepth > 0 && ReferenceEquals (_lastLeafClickItem, item))
                return false;

            // The fast-return case: the second delivery lands immediately after the first handler
            // returns. 50ms is well under a deliberate second click (a fast mouse double-click is
            // ~150ms) and far over the sub-millisecond gap between the two deliveries of one release.
            if (ReferenceEquals (_lastLeafClickItem, item) &&
                _lastLeafClickTicks != 0 &&
                now - _lastLeafClickTicks < TimeSpan.FromMilliseconds (50).Ticks)
                return false;

            _leafClickDepth++;
            _lastLeafClickItem = item;
            _lastLeafClickTicks = now;
            return true;
        }

        private protected static void EndLeafClick ()
        {
            if (_leafClickDepth > 0)
                _leafClickDepth--;

            // A modal handler can sit here for seconds; the duplicate delivery is only queued behind
            // it now, so measure the 50ms gap from when the handler returned, not when it started.
            _lastLeafClickTicks = DateTime.UtcNow.Ticks;
        }

        // Hides the Menu.
        internal virtual void Deactivate ()
        {
            var was_activated = IsActivated;

            IsActivated = false;
            SelectedItem = null;

            root_item.HideDropDown ();

            // Only when it had actually been open: Deactivate runs on several paths that can find the
            // menu already closed, and a Collapse for a menu that never appeared is noise.
            if (was_activated)
                OnDeactivated ();

            if (IsTopLevelMenu)
                Application.ActiveMenu = null;
        }

        /// <summary>
        /// Get the MenuItem at the specified location.
        /// </summary>
        public MenuItem? GetItemAtLocation (Point location) => Items.FirstOrDefault (item => item.Visible && item.Bounds.Contains (location));

        /// <summary>
        /// Get the top level Menu control, if any.
        /// </summary>
        public MenuBase? GetTopLevelMenu ()
        {
            if (IsTopLevelMenu)
                return this;

            return root_item.GetTopMenu ();
        }

        /// <summary>
        /// Gets a value indicating if the Menu is currently visible.
        /// </summary>
        public bool IsActivated { get; private set; }

        /// <summary>
        /// Gets a value indicating the Menu should close on click.
        /// </summary>
        protected virtual bool IsReleaseOnClick => true;

        /// <summary>
        /// Gets a value indicating this is a top level menu.
        /// </summary>
        protected virtual bool IsTopLevelMenu => false;

        /// <summary>
        /// Gets the collection of menu items contained by this Menu.
        /// </summary>
        public virtual MenuItemCollection Items => root_item.Items;

        // The real, single item collection -- the one LayoutItems, the renderers and MenuBase's mouse
        // hit-testing all consume. ToolStrip hides Items with a ToolStripItemCollection facade (see
        // ToolStrip's constructor), so Menu/MenuDropDown re-expose this to keep `menu.Items` and
        // `contextMenu.Items` typed as MenuItemCollection the way they always were.
        internal MenuItemCollection RootItems => root_item.Items;

        // The item this menu was built around. For a bar that is a synthetic MenuRootItem with no
        // parent; for a drop-down it is the item that owns it, which is what DropDownOwnerItem reports.
        internal MenuItem RootMenuItem => root_item;

        /// <summary>Whether this is a horizontal menu BAR, as opposed to a drop-down or a toolbar.</summary>
        /// <remarks><see cref="IsTopLevelMenu"/> is true for a ToolBar too, which has no menu mode to
        /// enter; menu-mode entry (F10, bare Alt) needs the narrower question.</remarks>
        internal bool IsTopLevelMenuBar => IsTopLevelMenu && !IsVertical && this is Menu;

        /// <summary>Moves the selection to <paramref name="item"/> as a keyboard action.</summary>
        /// <remarks>The setter is internal to this assembly and this is the one place keyboard
        /// navigation needs, so it is named for what it means rather than exposing the setter further.</remarks>
        internal void SelectItemFromKeyboard (MenuItem? item) => SelectedItem = item;

        /// <summary>
        /// The client area in LOGICAL units, for laying items out.
        /// </summary>
        /// <remarks>
        /// <see cref="Control.ClientRectangle"/> is device-scaled while item Bounds are logical, so
        /// laying out directly into it stored device-sized geometry in logical fields: at scaling 2 a
        /// 28px menu bar produced 56px-tall items that then reported as spilling out of the bar they
        /// were laid into. Identity at scaling 1. (The wider mismatch between ClientRectangle's units
        /// and Bounds' is tracked in BACKLOG.md -- 81 call sites, so not something to flip in passing.)
        /// </remarks>
        protected Rectangle LogicalClientRectangle {
            get {
                var r = DeviceClientRectangle;
                return new Rectangle (
                    DeviceToLogicalUnits (r.X), DeviceToLogicalUnits (r.Y),
                    DeviceToLogicalUnits (r.Width), DeviceToLogicalUnits (r.Height));
            }
        }

        /// <summary>
        /// Lays out the child menu items.
        /// </summary>
        protected abstract void LayoutItems ();

        /// <inheritdoc/>
        protected override void OnMouseClick (MouseEventArgs e)
        {
            base.OnMouseClick (e);
            ClickItemAt (e);
        }

        // Clicks the item under the pointer -- for a click, and for the second release of a double-click
        // on an item that is not DoubleClickEnabled.
        private void ClickItemAt (MouseEventArgs e)
        {
            var clicked_item = GetItemAtLocation (e.Location);

            // A split button is two targets in one box (upstream ToolStripSplitButton.OnMouseDown/
            // OnMouseUp split on DropDownButtonBounds): only its arrow half opens the drop-down, and its
            // button half is a leaf click that raises ButtonClick. Treated as one target it both fired
            // ButtonClick and opened its menu on every press of "Save" (TSM-15).
            var split = clicked_item as ToolStripSplitButton;
            var button_half = split is not null && !split.DropDownButtonBounds.Contains (e.X - split.Bounds.X, e.Y - split.Bounds.Y);

            // The click that releases an open drop-down can find the menu already closed: the press on the
            // strip took activation from the drop-down's popup, whose focus-change close ran before the
            // release got here. Re-opening it then "blinked" the drop-down instead of closing it (#737);
            // upstream's second click on the open item closes it (ToolStripDropDownItem.OnMouseDown).
            var releases = closing_press_item;
            closing_press_item = null;

            if (!IsActivated && clicked_item is not null && ReferenceEquals (clicked_item, releases) && !button_half)
                return;

            // Clicking the currently dropped down item releases the menu. Only an item WITH a drop-down:
            // a leaf button that happens to be the selected item is being clicked again, not released --
            // the second click on the same toolbar button used to be swallowed here (W6 mechanisms).
            if (IsActivated && IsReleaseOnClick && clicked_item == SelectedItem && clicked_item is { HasItems: true } && !button_half) {
                Deactivate ();
                return;
            }

            // If we clicked an item, raise the Click events
            if (clicked_item != null) {
                if (clicked_item.Enabled) {
                    // A leaf item's click can reach here twice for one physical release (see
                    // TryBeginLeafClick); an item that opens a submenu is idempotent and not gated.
                    var leaf = !clicked_item.HasItems || button_half;

                    if (leaf && !TryBeginLeafClick (clicked_item))
                        return;

                    try {
                        // Selecting an item with a drop-down opens it, which the button half must not.
                        if (button_half) {
                            if (clicked_item.IsDropDownOpened)
                                SelectedItem = null;
                        } else
                            SelectedItem = clicked_item;

                        clicked_item.OnClick (e);

                        // Click first, then ButtonClick: upstream's HandleMouseUp raises Click through
                        // HandleClick and then calls OnMouseUp, which is where the split button raises it.
                        if (button_half)
                            split!.RaiseButtonClickFromStrip ();

                        OnItemClicked (e, clicked_item);
                        Activate ();
                    } finally {
                        if (leaf)
                            EndLeafClick ();
                    }
                }
            } else {
                Deactivate ();
            }
        }

        /// <summary>
        /// Raises the HoverChanged event.
        /// </summary>
        protected virtual void OnHoverChanged (MenuItem? oldItem, MenuItem? newItem) { }

        /// <summary>
        /// Raises the ItemClicked event.
        /// </summary>
        protected virtual void OnItemClicked (MouseEventArgs e, MenuItem item) { }

        /// <inheritdoc/>
        protected override void OnDoubleClick (MouseEventArgs e)
        {
            base.OnDoubleClick (e);

            // The strip's second release is a DoubleClick (EVT-01), but its items keep their own rule:
            // upstream ToolStripItem.HandleMouseUp raises DoubleClick only on a DoubleClickEnabled item and
            // a plain Click on any other, so a fast second click on a toolbar button still clicks it.
            if (GetItemAtLocation (e.Location) is ToolStripItem { DoubleClickEnabled: true } item)
                item.RaiseDoubleClick (e);
            else
                ClickItemAt (e);
        }

        /// <inheritdoc/>
        protected override void OnMouseLeave (EventArgs e)
        {
            base.OnMouseLeave (e);

            SetHover (null);
        }

        // ── drag-and-drop over the strip (W6 mechanisms) ──────────────────────────────────────────
        // The strip is the Control the session targets; the item under the pointer that AllowDrop is
        // who the application subscribed on, so the four drag events are forwarded to it, with enter and
        // leave raised as the item under the pointer changes. A dragged ToolStripItem from a strip that
        // allows reordering is the strip's own affair: it is accepted as a Move and dropped into place.
        private ToolStripItem? drag_over_item;

        // The pointer in this strip's client coordinates: the session's own figure while it is the
        // one delivering the event, the screen round trip otherwise (a test driving OnDragEnter directly).
        private Point DragClientPoint (DragEventArgs e)
            => DragDropSession.Active is { } session ? session.TargetClientPoint : PointToClient (new Point (e.X, e.Y));

        private ToolStripItem? DropItemAt (DragEventArgs e)
            => GetItemAtLocation (DragClientPoint (e)) is ToolStripItem { AllowDrop: true } item ? item : null;

        private static bool IsReorderDrag (DragEventArgs e)
            => e.Data?.GetData (typeof (ToolStripItem)) is ToolStripItem { OwnerControl: ToolStrip { AllowItemReorder: true } };

        /// <inheritdoc/>
        protected override void OnDragEnter (DragEventArgs e)
        {
            base.OnDragEnter (e);
            ForwardDrag (e, entering: true);
        }

        /// <inheritdoc/>
        protected override void OnDragOver (DragEventArgs e)
        {
            base.OnDragOver (e);
            ForwardDrag (e, entering: false);
        }

        private void ForwardDrag (DragEventArgs e, bool entering)
        {
            if (this is ToolStrip { AllowItemReorder: true } && IsReorderDrag (e))
                e.Effect = DragDropEffects.Move & (e.AllowedEffect | DragDropEffects.Move);

            var item = DropItemAt (e);

            if (!ReferenceEquals (item, drag_over_item)) {
                drag_over_item?.RaiseDragLeave ();
                drag_over_item = item;
                item?.RaiseDragEnter (e);
            } else if (item is not null && !entering)
                item.RaiseDragOver (e);
        }

        /// <inheritdoc/>
        protected override void OnDragLeave (EventArgs e)
        {
            base.OnDragLeave (e);
            drag_over_item?.RaiseDragLeave ();
            drag_over_item = null;
        }

        /// <inheritdoc/>
        protected override void OnDragDrop (DragEventArgs e)
        {
            base.OnDragDrop (e);

            var item = drag_over_item ?? DropItemAt (e);
            drag_over_item = null;

            if (this is ToolStrip { AllowItemReorder: true } && e.Data?.GetData (typeof (ToolStripItem)) is ToolStripItem dragged
                && dragged.OwnerControl is ToolStrip { AllowItemReorder: true } from) {
                MoveItemTo (dragged, from, DragClientPoint (e));
                e.Effect = DragDropEffects.Move;
                return;
            }

            item?.RaiseDragDrop (e);
        }

        // The slot under a strip-logical point: before the item there, or at the end past the last.
        private void MoveItemTo (ToolStripItem dragged, MenuBase from, Point location)
        {
            var target = Items.FirstOrDefault (i => i.Visible && !ReferenceEquals (i, dragged) && i.Bounds.Contains (location));
            var index = target is null ? Items.Count : Items.IndexOf (target);

            var current = Items.IndexOf (dragged);

            if (ReferenceEquals (from, this) && current >= 0 && current < index)
                index--;

            // Through the ToolStrip facade where there is one: applications read that collection,
            // and it mirrors into this one, not the other way round (TSM-47).
            RemoveFromStrip (from, dragged);
            InsertIntoStrip (this, Math.Max (0, Math.Min (index, Items.Count)), dragged);
            Invalidate ();
        }

        private static void RemoveFromStrip (MenuBase strip, MenuItem item)
        {
            if (strip is ToolStrip facade)
                facade.Items.Remove (item);
            else
                strip.Items.Remove (item);
        }

        private static void InsertIntoStrip (MenuBase strip, int index, MenuItem item)
        {
            if (strip is ToolStrip facade)
                facade.Items.Insert (index, item);
            else
                strip.Items.Insert (index, item);
        }

        // Alt + drag on an item starts the reorder drag once the pointer has moved past the threshold.
        private ToolStripItem? reorder_candidate;
        private Point reorder_origin;

        /// <inheritdoc/>
        protected override void OnMouseDown (MouseEventArgs e)
        {
            base.OnMouseDown (e);

            var hit = GetItemAtLocation (e.Location) as ToolStripItem;

            // A press on the item whose drop-down is open -- or was open until this press's own focus change
            // closed it a moment ago -- is the press that releases it (see ClickItemAt).
            var dismissed = focus_dismissed_item;
            focus_dismissed_item = null;

            closing_press_item = hit switch {
                { HasItems: true, IsDropDownOpened: true } when IsActivated && IsReleaseOnClick && hit == SelectedItem => hit,
                { HasItems: true } when !IsActivated && IsReleaseOnClick && ReferenceEquals (hit, dismissed)
                    && DateTime.UtcNow.Ticks - focus_dismissed_ticks < FocusDismissalWindow.Ticks => hit,
                _ => null,
            };

            // The pressed item (W6 mechanisms): held until the release, whichever item that lands on.
            if (e.Button == MouseButtons.Left) {
                pressed_item = hit;
                pressed_item?.SetPressed (true);
            }

            // The item-level MouseDown, for any button, as upstream's ToolStrip.OnMouseDown hands it to
            // the item under the pointer (FireEvent MouseDown, which an item drops while disabled).
            // Declared and raised by nothing here, so drag-initiation from an item's MouseDown never
            // started (TSM-18).
            mouse_down_item = hit;

            if (hit is { Enabled: true })
                hit.RaiseMouseDown (e);

            reorder_candidate = this is ToolStrip { AllowItemReorder: true } && e.Button == MouseButtons.Left
                && (e.Modifiers & Keys.Alt) == Keys.Alt
                ? GetItemAtLocation (e.Location) as ToolStripItem
                : null;
            reorder_origin = e.Location;
        }

        /// <inheritdoc/>
        protected override void OnMouseUp (MouseEventArgs e)
        {
            base.OnMouseUp (e);
            reorder_candidate = null;

            // A focus-change close that ran between the press and this release belongs to this click, which
            // closing_press_item already covers; left behind it would swallow the next click's opening press.
            focus_dismissed_item = null;
            ReleasePressedItem ();

            // The item-level MouseUp goes to the item under the pointer -- on a strip only when the
            // press began on it, in a drop-down whichever item the release lands on, as upstream's
            // ToolStripItem.HandleMouseUp decides with MouseDownAndUpMustBeInSameItem (TSM-18).
            var hit = GetItemAtLocation (e.Location) as ToolStripItem;
            var pressed_here = ReferenceEquals (hit, mouse_down_item);

            mouse_down_item = null;

            if (hit is { Enabled: true } && (pressed_here || this is MenuDropDown))
                hit.RaiseMouseUp (e);
        }

        private ToolStripItem? pressed_item;

        // The item a press found open (or just closed by its focus change), whose click must close it, not re-open it.
        private MenuItem? closing_press_item;

        // The item whose drop-down the application's focus change last closed, and when (#737). Clicking back on the
        // menu bar activates its window, so the drop-down's popup deactivates and its posted close
        // (Application.ScheduleClosePopupsOnDeactivate) can run before the press reaches the strip. The window keeps
        // that close from being read as "this press" once the moment has passed: alt-tabbing away and back, then
        // clicking the item, opens it.
        private MenuItem? focus_dismissed_item;
        private long focus_dismissed_ticks;
        private static readonly TimeSpan FocusDismissalWindow = TimeSpan.FromMilliseconds (500);

        // Called as focus leaving the menu closes it: remembers the item whose drop-down was open.
        internal void NoteFocusDismissal ()
        {
            if (IsActivated && SelectedItem is { HasItems: true, IsDropDownOpened: true } item) {
                focus_dismissed_item = item;
                focus_dismissed_ticks = DateTime.UtcNow.Ticks;
            }
        }

        // The item the last mouse-down landed on, whatever the button (upstream's LastMouseDownedItem).
        private ToolStripItem? mouse_down_item;

        private void ReleasePressedItem ()
        {
            pressed_item?.SetPressed (false);
            pressed_item = null;
        }

        private void TrackItemReorder (MouseEventArgs e)
        {
            if (reorder_candidate is not { } item || e.Button == MouseButtons.None)
                return;

            var threshold = SystemInformation.DragSize;

            if (Math.Abs (e.X - reorder_origin.X) <= threshold.Width && Math.Abs (e.Y - reorder_origin.Y) <= threshold.Height)
                return;

            reorder_candidate = null;

            // Non-blocking on purpose: the strip needs no result, it handles the drop itself.
            var data = new DataObject ();
            data.SetData (typeof (ToolStripItem), item);
            DragDropSession.Begin (this, data, DragDropEffects.Move, item);
        }

        /// <inheritdoc/>
        protected override void OnMouseMove (MouseEventArgs e)
        {
            base.OnMouseMove (e);

            TrackItemReorder (e);

            var item = GetItemAtLocation (e.Location);

            SetHover (item);

            // The per-item MouseMove, declared on ToolStripItem and raised by nothing (W6.1). After
            // SetHover so a handler that reads Selected sees the state the pointer just produced.
            (item as ToolStripItem)?.RaiseMouseMove (e);
        }

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            base.OnPaint (e);

            LayoutItems ();

            RenderManager.Render (this, e);
        }

        // The render above is the strip's one paint; ScrollableControl's would be a second (W6).
        internal override bool RendersInOnPaint => false;

        /// <summary>
        /// Gets or sets the currently selected menu item.
        /// </summary>
        public MenuItem? SelectedItem {
            get => Items.FirstOrDefault (tp => tp.Selected);
            internal set {
                var old = SelectedItem;

                // Nothing is changing
                if (old == value)
                    return;

                if (old != null)
                    old.Selected = false;

                if (value != null) {
                    value.Selected = true;
                    Activate ();
                }

                Invalidate ();
            }
        }

        /// <summary>
        /// Routes a key pressed while this menu is the active one. Returns whether it was consumed.
        /// </summary>
        /// <remarks>
        /// The keyboard half of menu mode (finding <c>TSM-13</c>): with a menu open, the keys belong to
        /// the menu rather than to whatever holds focus, which is what upstream's ModalMenuFilter
        /// arranges. Nothing here existed -- there was no <c>OnKeyDown</c> in this class or any of its
        /// derivatives -- so an accidentally opened menu could not even be dismissed with Escape, and
        /// keyboard-only operation was impossible.
        /// <para>
        /// Mnemonics and accelerators (<c>Alt+F</c> reaching an item, <c>ShortcutKeys</c>) are a
        /// different mechanism and were done in W1.3; this is navigation once the menu is on screen.
        /// </para>
        /// </remarks>
        internal bool HandleNavigationKey (Keys keys)
        {
            // The deepest open drop-down owns the keys: with File > Recent open, Up/Down move within
            // Recent, not within File.
            var open = DeepestOpenDropDown ();

            switch (keys & Keys.KeyCode) {
                case Keys.Escape:
                    // One level at a time, as upstream does: Escape out of a submenu returns to its
                    // parent menu rather than dismissing the lot.
                    if (open.IsNestedDropDown) {
                        open.DropDownOwnerItem?.HideDropDown ();
                        return true;
                    }

                    (this as ContextMenu)?.SetCloseReason (ToolStripDropDownCloseReason.Keyboard);
                    Deactivate ();
                    return true;

                case Keys.Down:
                    if (!ReferenceEquals (open, this))
                        return open.MoveSelection (open.SelectedItem, 1);

                    // On a bar, Down opens the selected item instead of moving along it.
                    if (IsTopLevelMenu && !IsVertical) {
                        SelectedItem ??= FirstSelectable ();
                        SelectedItem?.ShowDropDown ();
                        (SelectedItem?.OpenDropDown)?.MoveSelection (null, 1);
                        return true;
                    }

                    return MoveSelection (SelectedItem, 1);

                case Keys.Up:
                    if (!ReferenceEquals (open, this))
                        return open.MoveSelection (open.SelectedItem, -1);

                    return !IsVertical && IsTopLevelMenu ? false : MoveSelection (SelectedItem, -1);

                case Keys.Right:
                case Keys.Left:
                    var forward = (keys & Keys.KeyCode) == Keys.Right;

                    // Inside a drop-down, Right opens a submenu of the current item and Left closes
                    // back to the parent; on a bar, both walk along it.
                    if (!ReferenceEquals (open, this)) {
                        // Right opens a submenu of the current item...
                        if (forward && open.SelectedItem is { } candidate && candidate.HasItems) {
                            // Selecting the item may already have opened it; showing an open popup
                            // again re-shows it, which deactivates the menu (see the note below).
                            if (!candidate.IsDropDownOpened)
                                candidate.ShowDropDown ();

                            candidate.OpenDropDown?.MoveSelection (null, 1);
                            return true;
                        }

                        // ...and Left closes back to the parent -- but ONLY from a nested one. From a
                        // menu hanging off the BAR, Left means "the menu to the left", so it has to
                        // fall through to the walk below. Asking DropDownOwnerItem alone cannot tell the
                        // two apart: every drop-down has an owning item, including a top-level one,
                        // whose parent is the bar's own synthetic root.
                        if (!forward && open.IsNestedDropDown) {
                            open.DropDownOwnerItem?.HideDropDown ();
                            return true;
                        }
                    }

                    if (!IsTopLevelMenu)
                        return false;

                    // Just move the selection. Because selection and "open" are one state here (see
                    // MoveSelection's note), the SelectedItem setter closes the menu being left and
                    // opens the one being entered by itself -- which is exactly the behaviour that
                    // makes Left/Right feel like moving between menus. Closing the old one by hand
                    // first and re-opening the new one afterwards ALSO worked for one step and then
                    // left the selection null on the next, because the second ShowDropDown on an
                    // already-open item re-shows its popup, and a popup re-show deactivates the menu
                    // through Application.ScheduleClosePopupsOnDeactivate.
                    return MoveSelection (SelectedItem, forward ? 1 : -1);

                // Space activates the selected item as Enter does -- the keyboard press a
                // ToolStripLabel was recorded as lacking (W6 mechanisms). It cannot show a HELD state:
                // the window routes key-downs into the menu and no key-up, so there is no release to
                // pair a press with; ActiveLinkColor stays a mouse-only colour.
                case Keys.Space:
                case Keys.Enter:
                    var target = ReferenceEquals (open, this) ? SelectedItem : open.SelectedItem;

                    if (target is null || !target.Enabled)
                        return false;

                    if (target.HasItems) {
                        if (!target.IsDropDownOpened)
                            target.ShowDropDown ();

                        target.OpenDropDown?.MoveSelection (null, 1);
                        return true;
                    }

                    // Enter on an item is an item click to the menu's Closing, as upstream (TSM-21).
                    Application.ClosePopups (reason: ToolStripDropDownCloseReason.ItemClicked);

                    // PerformClick, so a keyboard activation is the same operation as a mouse one --
                    // including CheckOnClick toggling and the ItemClicked relay.
                    target.PerformClick ();
                    return true;
            }

            // An access key in the open menu activates its item, as upstream's ToolStripDropDown
            // ProcessMnemonic does, with or without Alt held: Alt+T then O opens Tools > Options.
            // Letters fell through to nothing here, so an open menu could only be walked with the arrows.
            if ((keys & Keys.Control) == Keys.None && Control.MnemonicCharacterOf (keys) is var character and not '\0') {
                foreach (MenuItem item in open.RootItems) {
                    if (!item.Visible || !item.Enabled || !Control.IsMnemonic (character, item.Text ?? string.Empty))
                        continue;

                    if (item.HasItems) {
                        open.SelectItemFromKeyboard (item);

                        if (!item.IsDropDownOpened)
                            item.ShowDropDown ();

                        item.OpenDropDown?.MoveSelection (null, 1);
                        return true;
                    }

                    Application.ClosePopups (reason: ToolStripDropDownCloseReason.ItemClicked);
                    item.PerformClick ();
                    return true;
                }
            }

            return false;
        }

        // The innermost menu with something open below it, or this one when nothing is.
        private MenuBase DeepestOpenDropDown ()
        {
            var menu = this;

            // A submenu opens as soon as its item is selected, before the user has moved into it. Until
            // something inside it is selected it has not been ENTERED, and its parent still owns the
            // keys: Down moves on past the item, and Right is what enters the submenu. Descending into it
            // regardless sent a second Down into the submenu's items and made Right, finding nothing
            // selected there, walk the bar instead -- closing the menu (found writing #95's tests). The
            // menu hanging off the bar is entered by opening it, so it always owns the keys.
            while (menu.SelectedItem?.OpenDropDown is { } child && (child.SelectedItem is not null || !child.IsNestedDropDown))
                menu = child;

            return menu;
        }

        /// <summary>
        /// Moves the selection one selectable item along, wrapping at the ends.
        /// </summary>
        /// <remarks>
        /// In this framework selecting a menu item OPENS it: <c>MenuItem.Selected</c>'s setter calls
        /// <c>ShowDropDown</c>/<c>HideDropDown</c> directly, which is how click-to-open works. Upstream
        /// separates "highlighted on the bar" from "dropped down", so its F10 highlights without
        /// opening; here the two are one state, and moving the selection to a menu opens it. Splitting
        /// them would change every mouse path into a menu, so this navigation lives with the coupling.
        /// </remarks>
        private bool MoveSelection (MenuItem? from, int step)
        {
            var selectable = Items.Where (i => i.Visible && i.Enabled && i is not MenuSeparatorItem).ToList ();

            if (selectable.Count == 0)
                return false;

            var current = from is null ? -1 : selectable.IndexOf (from);
            var next = current < 0 ? (step > 0 ? 0 : selectable.Count - 1)
                                   : ((current + step) % selectable.Count + selectable.Count) % selectable.Count;

            SelectedItem = selectable[next];

            return true;
        }

        private MenuItem? FirstSelectable ()
            => Items.FirstOrDefault (i => i.Visible && i.Enabled && i is not MenuSeparatorItem);

        /// <summary>Whether items stack vertically, as in a drop-down, rather than along a bar.</summary>
        protected virtual bool IsVertical => false;

        /// <summary>The item this menu drops down from, when it is a drop-down.</summary>
        /// <remarks>Not called <c>OwnerMenuItem</c>: <see cref="ToolStripDropDown"/> already has a
        /// private member of that name meaning the same thing, and a base virtual with a colliding
        /// name is a CS0114 rather than an override.</remarks>
        internal virtual MenuItem? DropDownOwnerItem => null;

        /// <summary>Whether this drop-down hangs off an item that is itself inside another drop-down.</summary>
        /// <remarks>The question Left and Escape need: from a nested menu they close back to the parent,
        /// while from a menu hanging off the bar Left walks the bar and Escape leaves menu mode.</remarks>
        internal bool IsNestedDropDown => DropDownOwnerItem?.OwnerControl is MenuDropDown;

        /// <inheritdoc/>
        /// <remarks>The strip's rest timer names the hovered item: its MouseHover fires, as upstream's
        /// does (W6 mechanisms).</remarks>
        protected override void OnMouseHover (EventArgs e)
        {
            base.OnMouseHover (e);
            (Items.FirstOrDefault (i => i.Hovered) as ToolStripItem)?.RaiseMouseHover ();
        }

        // The hovered item changing is the item-level MouseLeave/MouseEnter pair (W6). Raised here, at
        // the hover seam, rather than in OnHoverChanged, which a subclass may override without calling
        // base. The unraised scan had credited these two to a same-named method on another type.
        private static void RaiseItemEnterLeave (MenuItem? old, MenuItem? item)
        {
            if (ReferenceEquals (old, item))
                return;

            (old as ToolStripItem)?.RaiseMouseLeave ();
            (item as ToolStripItem)?.RaiseMouseEnter ();
        }

        // Sets the specified item (or none) as the active hover.
        private void SetHover (MenuItem? item)
        {
            var old = Items.FirstOrDefault (tp => tp.Hovered);

            if (item is null || item != old) {
                // Clear any existing hovers
                if (old != null) {
                    old.Hovered = false;
                    Invalidate (old.Bounds);
                }

                if (item == null) {
                    RaiseItemEnterLeave (old, item);
                OnHoverChanged (old, item);
                    return;
                }
            }

            // CanSelect folds in a ToolStripSeparator, which is enabled and still not a target (TSM-23).
            if (item.Hovered || !item.Enabled || item is ToolStripItem { CanSelect: false })
                return;

            item.Hovered = true;

            Invalidate (item.Bounds);
            RaiseItemEnterLeave (old, item);
                OnHoverChanged (old, item);
        }
    }
}
