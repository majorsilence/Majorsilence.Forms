using System.Drawing;
using Majorsilence.Forms.Renderers;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a MenuItem menu item.
    /// </summary>
    public partial class MenuItem : ILayoutable
    {
        private MenuItemCollection? items;
        private MenuDropDown? dropdown;
        private bool enabled = true;
        private bool selected;

        /// <summary>
        /// Initializes a new instance of the MenuItem class.
        /// </summary>
        public MenuItem ()
        {
        }

        /// <summary>
        /// Initializes a new instance of the MenuItem class with the specified text.
        /// </summary>
        public MenuItem (string text) : this (text, (Majorsilence.Forms.Drawing.Bitmap?) null)
        {
        }

        internal MenuItem (string text, Majorsilence.Forms.Drawing.Bitmap? image = null, EventHandler? onClick = null)
        {
            Text = text;
            SetImageSK (image);
            Click += onClick;
        }

        /// <summary>
        /// Initializes a new instance of the MenuItem class (WinForms compatibility overload).
        /// </summary>
#pragma warning disable CA1416
        public MenuItem (string text, Majorsilence.Forms.Drawing.Image? image, EventHandler? onClick = null)
        {
            Text = text;
            Image = image;
            Click += onClick;
        }
#pragma warning restore CA1416

        /// <summary>
        /// Gets the bounding box of this menu item.
        /// </summary>
        public Rectangle Bounds { get; private set; }

        /// <summary>
        /// The item's laid-out box in DEVICE pixels -- the space the strip renderers paint in.
        /// </summary>
        /// <remarks>
        /// <para><see cref="Bounds"/> is LOGICAL, because it is also the hit-test space (<c>W6.3</c>,
        /// <c>TSM-22</c>). The renderers measure at the device font size and position everything with
        /// device-converted offsets -- see the note on <c>GetPreferredSize</c> below, which converts
        /// their result back at one boundary. Paint had no such boundary: it handed the logical box
        /// straight to a device canvas, so at scaling 2 every item was drawn at half its size in the
        /// strip's top-left quadrant (<c>TSM-41</c>).</para>
        /// <para>Identity at scaling 1, which is why it went unnoticed for so long.</para>
        /// </remarks>
        internal Rectangle DeviceBounds
            => OwnerControl is { } owner
                ? new Rectangle (
                    owner.LogicalToDeviceUnits (Bounds.Left), owner.LogicalToDeviceUnits (Bounds.Top),
                    owner.LogicalToDeviceUnits (Bounds.Width), owner.LogicalToDeviceUnits (Bounds.Height))
                : Bounds;

        /// <summary>Gets the width of this menu item's bounding box.</summary>
        public int Width => Bounds.Width;

        /// <summary>Gets the height of this menu item's bounding box.</summary>
        public int Height => Bounds.Height;

        /// <summary>
        /// Raised when the menu item is clicked. Carries <see cref="EventArgs"/>, as WinForms'
        /// <c>ToolStripItem.Click</c> does — designer code wires this up with a plain
        /// <c>new EventHandler(...)</c>, which a typed delegate would reject.
        /// </summary>
        public event EventHandler? Click;

        /// <summary>
        /// Gets or sets a value indicating whether the menu item is enabled.
        /// </summary>
        /// <remarks>
        /// Virtual so <see cref="ToolStripItem"/> can announce a change instead of shadowing this with
        /// a second store. It used to hide it with <c>public new bool Enabled</c>, and every consumer
        /// -- the click gate, the hover gate and all four renderers -- holds items as
        /// <see cref="MenuItem"/> and read THIS one, which stayed true: so
        /// <c>saveToolStripMenuItem.Enabled = false</c>, the commonest menu operation there is, left
        /// the item painted normally, highlighted on hover, and clickable (finding <c>TSM-01</c>, P0).
        /// </remarks>
        public virtual bool Enabled {
            get => enabled && (OwnerControl?.Enabled ?? true);
            set {
                // Compared against the FIELD, not the property: the getter folds in the owner's own
                // Enabled, so a disabled strip would make every assignment here look like a no-op.
                if (enabled == value)
                    return;

                enabled = value;
                OnEnabledChanged (EventArgs.Empty);
                OwnerControl?.Invalidate ();
            }
        }

        // This item's own flag, without the owner's: what a command should remember and give back.
        internal bool EnabledSelf => enabled;

        /// <summary>Called when <see cref="Enabled"/> changes, before the owner is invalidated.</summary>
        /// <remarks>A hook rather than an event: this type has no <c>EnabledChanged</c>, and
        /// <see cref="ToolStripItem"/> -- which does -- overrides this to raise it.</remarks>
        protected virtual void OnEnabledChanged (EventArgs e) { }

        /// <summary>Re-lays out and repaints the owning strip after a change that affects the item's box.</summary>
        /// <remarks>
        /// The <see cref="Control.Invalidate()"/> is the half that moves the item: strips lay their items
        /// out in <c>OnPaint</c> (see <c>MenuBase.OnPaint</c>), so scheduling a repaint IS scheduling an
        /// item layout. <see cref="Control.PerformLayout()"/> is for the strip's own size, which is
        /// measured from its items (<c>ToolStripPanelRowLayout.GetPreferredSizeCore</c>) and so can
        /// change when one of them does. A stored value that reaches neither is invisible until
        /// something unrelated repaints the strip (finding <c>TSM-31</c>).
        /// </remarks>
        protected void InvalidateItemLayout ()
        {
            (OwnerControl as ToolStrip)?.LayoutParentForItems ();
            OwnerControl?.PerformLayout ();
            OwnerControl?.Invalidate ();
        }

        /// <summary>
        /// Returns a preferred size the menu item would like to be.
        /// </summary>
        public virtual Size GetPreferredSize (Size proposedSize)
        {
            var owner = OwnerControl;

            if (owner is null)
                return proposedSize;

            var renderer = RenderManager.GetRenderer<Renderer> (owner);

            // Ordered most-derived first: Menu and MenuDropDown both derive from ToolStrip (and so from
            // ToolBar), so the ToolBar arm has to come last or it would swallow them.
            // Every renderer below measures text at the DEVICE font size, because that is what produces
            // correct glyph metrics, and returns a size in those units. Item bounds are logical, so the
            // result is converted back (rounded up, so the item still holds its text) here rather than in each renderer -- one place, and it cannot be
            // forgotten by the next renderer added. Identity at scaling 1, which is why device-sized
            // items looked right until a scaled display made them overflow the bar they sit in.
            if (owner is Menu menu && renderer is MenuRenderer menu_renderer)
                return owner.DeviceToLogicalUnitsCovering (menu_renderer.GetPreferredItemSize (menu, this, proposedSize));

            if (owner is MenuDropDown mdd && renderer is MenuDropDownRenderer mdd_renderer)
                return MeasureOwnerDrawn (owner.DeviceToLogicalUnitsCovering (mdd_renderer.GetPreferredItemSize (mdd, this, proposedSize)));

            // A ported app's status strip measures its items itself, in logical units, as upstream's do.
            if (owner is StatusStrip { LaysOutAsUpstream: true } status)
                return status.UpstreamStatusItemSize (this);

            if (owner is ToolBar tb && renderer is ToolBarRenderer tb_renderer)
                return owner.DeviceToLogicalUnitsCovering (tb_renderer.GetPreferredItemSize (tb, this, proposedSize));

            if (owner is Ribbon rb && renderer is RibbonRenderer rb_renderer)
                return owner.DeviceToLogicalUnitsCovering (rb_renderer.GetPreferredItemSize (rb, this, proposedSize));

            return proposedSize;
        }

        // Traverses MenuItems and MenuDropDowns to get the top menu
        internal MenuBase? GetTopMenu ()
        {
            var root = this;

            while (root.Parent != null)
                root = root.Parent;

            return (root.OwnerControl as MenuBase);
        }

        /// <summary>
        /// Gets a value indicating if this menu item has any child items.
        /// </summary>
        public bool HasItems => items?.Count > 0;

        /// <summary>
        /// Closes the menu item's drop down.
        /// </summary>
        /// <remarks>
        /// Virtual for the same reason as <see cref="ShowDropDown"/>: see the note there.
        /// </remarks>
        public virtual void HideDropDown ()
        {
            selected = false;
            dropdown?.Hide ();
            IsDropDownOpened = false;

            // Recursively close any child dropdowns
            foreach (var child in Items)
                child.HideDropDown ();
        }

        private bool hovered;

        /// <summary>
        /// Gets a value indicating the mouse cursor is currently hovering over this menu item.
        /// </summary>
        /// <remarks>
        /// Notifies on change so <c>ToolStripItem.SelectedChanged</c> can fire: upstream's
        /// <c>Selected</c> IS the hovered/keyboard-selected state, and its event was declared here and
        /// raised by nothing (W6.1). Both transitions notify, as upstream does.
        /// </remarks>
        public bool Hovered {
            get => hovered;
            internal set {
                if (hovered == value)
                    return;

                hovered = value;
                OnHoveredChangedCore ();
            }
        }

        // The notification seams. MenuItem is this library's base type and ToolStripItem the
        // WinForms-facing one; the events live on the latter, the state on the former, so the former
        // announces and the latter raises. No-ops here -- a plain MenuItem has no subscribers to tell.
        internal virtual void OnTextChangedCore () { }
        internal virtual void OnLocationChangedCore () { }
        internal virtual void OnHoveredChangedCore () { }
        internal virtual void OnParentChangedCore () { }

        private Majorsilence.Forms.Drawing.Image? _image;
        private Majorsilence.Forms.Drawing.Bitmap? _imageSK;

        /// <summary>
        /// Gets or sets an image to be displayed on the menu item. Accepts <see cref="Majorsilence.Forms.Drawing.Image"/> for WinForms compatibility.
        /// </summary>
#pragma warning disable CA1416
        public Majorsilence.Forms.Drawing.Image? Image {
            get => _image;
            set {
                _image = value;
                _imageSK?.Dispose ();
                _imageSK = value?.ToSKBitmap ();
            }
        }
#pragma warning restore CA1416

        /// <summary>
        /// Gets the SKBitmap representation of the image (used by renderers, for both measuring and
        /// drawing). Virtual so <see cref="ToolStripItem"/> can fall back to the image its
        /// <see cref="ToolStripItem.ImageIndex"/> names in the owning strip's ImageList.
        /// </summary>
        internal virtual Majorsilence.Forms.Drawing.Bitmap? ImageSK => _imageSK;

        /// <summary>Sets the image directly from an SKBitmap (internal use).</summary>
        internal void SetImageSK (Majorsilence.Forms.Drawing.Bitmap? bmp) { _image = null; _imageSK = bmp; }

        /// <summary>
        /// Gets a value indicating this menu item's drop down is currently open.
        /// </summary>
        public bool IsDropDownOpened { get; private set; }

        // The drop-down this item owns, once it has been opened at least once. Keyboard navigation
        // needs to reach INTO it -- Up/Down move within the open menu, not along the bar that owns it
        // (finding TSM-13).
        internal MenuDropDown? OpenDropDown => IsDropDownOpened ? dropdown : null;

        /// <summary>
        /// Gets the collection of menu items contained by this menu item.
        /// </summary>
        public MenuItemCollection Items => items ??= new MenuItemCollection (this);

        // Told by the collection above as children come and go; ToolStripDropDownItem relays their
        // clicks as DropDownItemClicked (W6.1 sweep).
        internal virtual void OnChildItemAddedCore (MenuItem child) { }
        internal virtual void OnChildItemRemovedCore (MenuItem child) { }

        /// <summary>
        /// Gets or sets the margin of this menu item.
        /// </summary>
        /// <remarks>Until assigned it reads <see cref="DefaultMargin"/>, which may depend on the strip the item is on.</remarks>
        public Padding Margin {
            get => margin ?? DefaultMargin;
            set => margin = value;
        }

        private Padding? margin;

        /// <summary>Gets the margin this item has until one is assigned.</summary>
        protected virtual Padding DefaultMargin => Padding.Empty;

        /// <summary>
        /// Gets whether this item is being used at design time.
        /// </summary>
        /// <remarks>
        /// Always false, matching <see cref="Control.DesignMode"/>: there is no designer host here, so
        /// every item is live. Menu items read this to skip design-time-only work, and false is the answer
        /// that makes them do their normal runtime thing.
        /// </remarks>
        protected static bool DesignMode => false;

        /// <summary>
        /// Raises the Click event.
        /// </summary>
        /// <remarks>
        /// The mouse-typed entry point, kept because this layer dispatches clicks with the originating
        /// MouseEventArgs. It funnels into the <see cref="OnClick(EventArgs)"/> overload below rather than
        /// raising Click itself, so an override of either one sees every click. The cast is load-bearing:
        /// without it the call binds back to this method and recurses.
        /// </remarks>
        protected internal virtual void OnClick (MouseEventArgs e) => OnClick ((EventArgs)e);

        /// <summary>
        /// Raises the Click event.
        /// </summary>
        /// <remarks>
        /// WinForms declares ToolStripItem.OnClick with this signature, and ported menu items override it
        /// to intercept their own clicks -- so it has to be the one that actually raises Click.
        /// </remarks>
        protected virtual void OnClick (EventArgs e)
        {
            Click?.Invoke (this, e);
        }

        // The Control that owns this menu item. Internal rather than private because
        // ToolStripItem.Owner reports it -- an item reached through a root item's chain has no
        // ParentControl of its own.
        internal Control? OwnerControl {
            get {
                if (ParentControl != null)
                    return ParentControl;

                if (this is MenuRootItem root)
                    return root.Control;

                return Parent?.OwnerControl;
            }
        }

        private Padding? padding;

        /// <summary>
        /// Gets or sets the amount of padding to apply to the menu item.
        /// </summary>
        /// <remarks>Until assigned it reads <see cref="DefaultPadding"/>, which may depend on the strip the
        /// item sits on.</remarks>
        public Padding Padding {
            get => padding ?? DefaultPadding;
            set => padding = value;
        }

        // The padding the application assigned, or null while the item reads its default.
        internal Padding? AssignedPadding => padding;

        /// <summary>
        /// Gets the padding used when <see cref="Padding"/> has not been assigned.
        /// </summary>
        protected virtual Padding DefaultPadding => new Padding (14, 3, 14, 3);

        /// <summary>
        /// The parent menu item this item belongs to, if any.
        /// </summary>
        private MenuItem? parent;

        /// <summary>Gets the item this one belongs to, or null for a root.</summary>
        /// <remarks>
        /// Notifies on change so <c>ToolStripItem.OwnerChanged</c> can fire: an item's owning strip is
        /// reached through this chain, so moving between strips is a Parent change (W6.1).
        /// </remarks>
        public MenuItem? Parent {
            get => parent;
            internal set {
                if (ReferenceEquals (parent, value))
                    return;

                parent = value;
                OnParentChangedCore ();
            }
        }

        // The control this MenuItem is parented to, for example a MenuDropDown or a Menu
        internal Control? ParentControl { get; set; }

        /// <summary>
        /// Gets a value indicating if this menu item is currently selected.
        /// </summary>
        public bool Selected {
            get => selected;
            internal set {
                if (selected != value) {
                    selected = value;

                    if (value)
                        ShowDropDown ();
                    else
                        HideDropDown ();
                }
            }
        }

        /// <summary>
        /// Sets the bounds of the menu item. This API is considered internal and is not intended for public use.
        /// </summary>
        /// <remarks>
        /// Virtual because an item that hosts a real Control has to move that control whenever the strip
        /// lays the item out -- see <see cref="ToolStripControlHost"/>. WinForms' ToolStripItem.SetBounds
        /// is virtual for the same reason.
        /// </remarks>
        public virtual void SetBounds (int x, int y, int width, int height, BoundsSpecified specified = BoundsSpecified.All)
        {
            var moved = Bounds.Location != new Point (x, y);

            Bounds = new Rectangle (x, y, width, height);

            // Location only, as upstream: a resize that leaves the top-left where it was is not a
            // move, and layout re-runs SetBounds on every pass, so anything looser would fire on
            // every paint.
            if (moved)
                OnLocationChangedCore ();
        }

        /// <summary>
        /// Shows this menu items drop down, if any.
        /// </summary>
        /// <remarks>
        /// Virtual because <see cref="ToolStripDropDownItem"/> refines it to raise
        /// <c>DropDownOpening</c>/<c>DropDownOpened</c> and to honour a cancelled open. It used to hide
        /// this method with `new`, and every caller that actually opens a menu -- the
        /// <see cref="Selected"/> setter below, <c>MenuDropDown</c>'s selection tracking,
        /// <c>ToolStripDropDown</c>'s Visible setter -- holds the item as a <see cref="MenuItem"/>, so
        /// they all bound to THIS method and the events only ever fired for code that called
        /// <c>ShowDropDown</c> on the derived type by hand. Opening a menu by clicking it raised nothing.
        /// </remarks>
        public virtual void ShowDropDown ()
        {
            // The MDI window list (W6 mechanisms), rebuilt before the menu opens so it always shows
            // the children that exist right now. Done before HasItems is tested: a Window menu whose
            // only contents are the generated entries has none until this runs.
            PopulateMdiWindowList ();

            if (HasItems && OwnerControl != null) {
                // The legacy per-item counterpart of ContextMenu.Popup: raised before the sub-menu is
                // built, which is where an application fills or enables its contents (TSM-30).
                Popup?.Invoke (this, EventArgs.Empty);

                dropdown = dropdown ??= new MenuDropDown (this);

                var dropdown_location = Point.Empty;

                // DropDownDirection (W6 mechanisms): the item's own, else the strip's default, decides
                // which way the drop-down opens. Default keeps the rule below: a submenu opens to the
                // SIDE of its parent drop down, everything else opens BELOW its host bar. MenuDropDown
                // must be tested first: it now derives from ToolStrip (and so from ToolBar), so the
                // bar arm would otherwise claim it and drop submenus downwards.
                var direction = (this as ToolStripDropDownItem)?.DropDownDirection ?? ToolStripDropDownDirection.Default;

                if (direction == ToolStripDropDownDirection.Default && OwnerControl is ToolStrip { DefaultDropDownDirection: var strip_default })
                    direction = strip_default;

                if (direction != ToolStripDropDownDirection.Default)
                    dropdown_location = OwnerControl.PointToScreen (DropDownAnchor (direction, dropdown.PreferredPopupSize));
                else if (OwnerControl is MenuDropDown)
                    dropdown_location = OwnerControl.PointToScreen (new Point (Bounds.Right - 1, Bounds.Top));
                else if (OwnerControl is Menu || OwnerControl is ToolBar || OwnerControl is Ribbon)
                    dropdown_location = OwnerControl.PointToScreen (new Point (Bounds.Left + 1, Bounds.Bottom));

                dropdown.Show (OwnerControl, dropdown_location);
                IsDropDownOpened = true;
            }
        }

        /// <summary>
        /// Refills this item with the MDI child windows when it is a window-list item: the legacy
        /// <see cref="MdiList"/> flag, or the strip's <c>MenuStrip.MdiWindowListItem</c> (W6 mechanisms).
        /// </summary>
        /// <remarks>
        /// Each child gets an entry showing its caption, checked for the active one and activating it
        /// when clicked; the entries are separated from the item's own contents by a divider, and are
        /// replaced wholesale on every open, so closed windows disappear. An item that is neither kind
        /// of window list is left alone.
        /// </remarks>
        internal void PopulateMdiWindowList ()
        {
            var is_window_list = MdiList
                || (OwnerControl is MenuStrip strip && ReferenceEquals (strip.MdiWindowListItem, this));

            if (!is_window_list)
                return;

            // Drop the entries the last open generated, along with their divider.
            for (var i = Items.Count - 1; i >= 0; i--)
                if (Items[i] is { IsGeneratedWindowListEntry: true })
                    Items.RemoveAt (i);

            var container = OwnerControl?.FindForm ();
            var children = container?.MdiChildren ?? [];

            if (children.Length == 0)
                return;

            if (Items.Count > 0)
                Items.Add (new MenuSeparatorItem { IsGeneratedWindowListEntry = true });

            foreach (var child in children) {
                var entry = new ToolStripMenuItem (child.Text) {
                    IsGeneratedWindowListEntry = true,
                    Checked = ReferenceEquals (child, container?.ActiveMdiChild),
                };

                var captured = child;
                entry.Click += (_, _) => container?.ActivateMdiChild (captured);
                Items.Add (entry);
            }
        }

        /// <summary>Whether this item is one of the generated MDI window-list entries (W6 mechanisms).</summary>
        internal bool IsGeneratedWindowListEntry { get; set; }

        // Where a drop-down of the given size goes for a direction, in the owner's client space: the
        // corner of the item the direction names, less the drop-down's extent when it opens left or up.
        private Point DropDownAnchor (ToolStripDropDownDirection direction, Size size) => direction switch {
            ToolStripDropDownDirection.AboveLeft => new Point (Bounds.Right - size.Width, Bounds.Top - size.Height),
            ToolStripDropDownDirection.AboveRight => new Point (Bounds.Left + 1, Bounds.Top - size.Height),
            ToolStripDropDownDirection.BelowLeft => new Point (Bounds.Right - size.Width, Bounds.Bottom),
            ToolStripDropDownDirection.Left => new Point (Bounds.Left - size.Width, Bounds.Top),
            ToolStripDropDownDirection.Right => new Point (Bounds.Right - 1, Bounds.Top),
            _ => new Point (Bounds.Left + 1, Bounds.Bottom),
        };

        private string text = string.Empty;

        /// <summary>
        /// Gets or sets the text of the menu item.
        /// </summary>
        /// <remarks>
        /// Assigning this repaints the owner, as every other visible property here does. As a plain
        /// auto-property it changed nothing on screen: a status-bar label updated from a key handler kept
        /// showing its old text until something *else* happened to invalidate the control, so a caret
        /// position indicator appeared to lag a keystroke behind. The owner is laid out as well as
        /// invalidated because an item's width is measured from its text.
        /// </remarks>
        public virtual string Text {
            get => text;
            set {
                if (text == value)
                    return;

                text = value;

                OwnerControl?.PerformLayout ();
                OwnerControl?.Invalidate ();
                OnTextChangedCore ();
            }
        }

        /// <summary>Gets or sets whether the item has a check mark. WinForms compat — use sub-classes for implementation.</summary>
        /// <remarks>Virtual, and the single store for the check state: <c>ToolStripMenuItem</c> and
        /// <c>ToolStripButton</c> each shadowed it with a private field of their own, so the renderers
        /// -- which read this -- could never see a checked item (finding <c>TSM-06</c>).</remarks>
        public virtual bool Checked {
            get => is_checked;
            set {
                if (is_checked == value)
                    return;

                is_checked = value;
                OwnerControl?.Invalidate ();
            }
        }

        private bool is_checked;

        /// <summary>Gets or sets whether this is the default item. Stub in Majorsilence.Forms.</summary>
        public bool DefaultItem { get; set; }

        /// <summary>Gets or sets whether the item is drawn by the owner.</summary>
        /// <remarks>Read as of W6 mechanisms: an owner-drawn item on a drop-down is painted through
        /// <see cref="DrawItem"/> and measured through <see cref="MeasureItem"/>.</remarks>
        public bool OwnerDraw {
            get => owner_draw;
            set {
                if (owner_draw == value)
                    return;

                owner_draw = value;
                OwnerControl?.Invalidate ();
            }
        }

        private bool owner_draw;

        /// <summary>Gets or sets whether the item appears as a radio button when checked. Stub in Majorsilence.Forms.</summary>
        public bool RadioCheck { get; set; }

        /// <summary>Gets or sets whether the shortcut key is shown in the label. Stub in Majorsilence.Forms.</summary>
        public bool ShowShortcut { get; set; } = true;

        /// <summary>Gets or sets the merge order for menu merging. Stub in Majorsilence.Forms.</summary>
        public int MergeOrder { get; set; }

        /// <summary>Gets or sets the tag object. Stub in Majorsilence.Forms.</summary>
        public object? Tag { get; set; }

        /// <summary>
        /// Gets or sets whether the menu item is visible. Hidden items are skipped during layout,
        /// hit-testing, and rendering by <see cref="Menu"/>/<see cref="MenuDropDown"/> (WinForms compat).
        /// </summary>
        /// <remarks>Virtual, and it re-lays the strip out: a hidden item used to keep its box on a
        /// <see cref="ToolBar"/> -- painted, but skipped by hit-testing, so it became a dead visible
        /// button -- and on a menu it disappeared only after some unrelated repaint
        /// (finding <c>TSM-04</c>).</remarks>
        public virtual bool Visible {
            get => visible;
            set {
                if (visible == value)
                    return;

                visible = value;
                OnVisibleChanged (EventArgs.Empty);
                InvalidateItemLayout ();
            }
        }

        private bool visible = true;

        /// <summary>Called when <see cref="Visible"/> changes.</summary>
        /// <inheritdoc cref="OnEnabledChanged" path="/remarks"/>
        protected virtual void OnVisibleChanged (EventArgs e) { }

        /// <summary>Whether the item is displayed. WinForms alias of <see cref="Visible"/>.</summary>
        /// <remarks>
        /// ToolStripItem overrides this to raise AvailableChanged; here it is a plain alias.
        /// </remarks>
        public virtual bool Available {
            get => Visible;
            set => Visible = value;
        }
    }
}
