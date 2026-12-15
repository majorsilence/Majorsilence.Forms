using System.Drawing;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a MenuDropDown control.
    /// </summary>
    /// <remarks>
    /// Derives from <see cref="ToolStrip"/> so that <see cref="ContextMenu"/> and
    /// <see cref="ContextMenuStrip"/> expose the ToolStrip member surface real WinForms gives them
    /// (ContextMenuStrip : ToolStripDropDownMenu : ToolStripDropDown : ToolStrip upstream). The popup
    /// show/hide mechanism and the vertical drop-down layout below are unchanged.
    /// </remarks>
    public class MenuDropDown : ToolStrip
    {
        private WindowBase? parent_form;
        private PopupWindow? popup;

        // Whether this drop-down's own popup window currently holds activation.
        internal bool IsPopupActive => popup is { Visible: true, IsActive: true };
        private int width = 400;
        private int height = 400;

        /// <summary>
        /// Initializes a new instance of the MenuDropDown class.
        /// </summary>
        public MenuDropDown () : base ()
        {
            Dock = DockStyle.Fill;

            foreach (var item in Items)
                item.ParentControl = this;
        }

        /// <summary>
        /// Initializes a new instance of the MenuDropDown class with the provided root MenuItem.
        /// </summary>
        public MenuDropDown (MenuItem root) : base (root)
        {
            // NOTE: base (root) reaches MenuBase (MenuItem) through ToolStrip/ToolBar's protected
            // root-forwarding constructors -- this is the ctor MenuItem.ShowDropDown uses for submenus.
            Dock = DockStyle.Fill;

            foreach (var item in Items)
                item.ParentControl = this;
        }

        /// <inheritdoc/>
        internal override void Deactivate ()
        {
            base.Deactivate ();

            Hide ();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Restores Control's zero default: <see cref="ToolBar"/> (now an ancestor via ToolStrip)
        /// defaults to a 600x34 docked bar, which a drop-down is not. The popup's real size comes from
        /// <see cref="LayoutItems"/>. A ported app's ToolStripDropDown has upstream's 100 x 25, the size an empty one opens at.
        /// </remarks>
        protected override Size DefaultSize => SizesAsUpstreamStrip ? new Size (100, 25) : Size.Empty;

        /// <summary>
        /// Gets the collection of menu items in this drop down. Re-exposed past
        /// <see cref="ToolStrip"/>'s ToolStripItemCollection facade: MenuDropDownRenderer, LayoutItems
        /// and MenuBase's hit-testing all consume this collection.
        /// </summary>
        public new MenuItemCollection Items => RootItems;

        /// <inheritdoc/>
        /// <remarks>
        /// A plain drop down is never the top level menu -- it hangs off one. This restores MenuBase's
        /// default, which <see cref="ToolBar"/> (now an ancestor via ToolStrip) flips to true;
        /// <see cref="ContextMenu"/> deliberately sets it back to true because it IS the root.
        /// </remarks>
        protected override bool IsTopLevelMenu => false;

        /// <inheritdoc/>
        public new static ControlStyle DefaultStyle = new ControlStyle (Control.DefaultStyle,
            (style) => {
                style.BackgroundColor = Theme.ControlMidColor;
                style.Border.Width = 1;
            });

        // Part styles for the items (CSS `MenuDropDown::item` and `MenuDropDown::item:hover`). The hover style
        // layers on the item style, so an item text colour carries into the hovered state.

        /// <summary>The default style of an item: its text colour and background. CSS: <c>MenuDropDown::item</c>.</summary>
        public new static readonly ControlStyle DefaultItemStyle = new ControlStyle (null,
            (style) => { style.ForegroundColor = Theme.ForegroundColor; style.BackgroundColor = Theme.ControlLowColor; });

        /// <summary>The default style of a hovered (or open) item. CSS: <c>MenuDropDown::item:hover</c>.</summary>
        public new static readonly ControlStyle DefaultItemHoverStyle = new ControlStyle (DefaultItemStyle,
            (style) => style.BackgroundColor = Theme.ControlHighlightLowColor);

        /// <inheritdoc/>
        public override Form? FindForm ()
        {
            if (base.FindForm () is Form f)
                return f;

            return parent_form as Form;
        }

        /// <summary>
        /// Hides the drop down.
        /// </summary>
        public new void Hide ()
        {
            popup?.Hide ();
        }

        /// <inheritdoc/>
        protected override void LayoutItems ()
        {
            // The drop-down is created once and kept; items added since (an app rebuilding a menu, often from one
            // of its own items' Click) had no ParentControl, so they were measured and drawn as tool bar items --
            // a separator 8 wide, labels without their check margin -- and the drop-down came out too narrow.
            foreach (var item in Items)
                item.ParentControl = this;

            var visible_items = Items.Where (i => i.Visible).ToList ();

            if (visible_items.Count == 0) {
                // A ported app's empty drop-down opens at upstream's DefaultSize, 100 x 25; it opened 400 x 400.
                if (SizesAsUpstreamStrip) {
                    width = DefaultSize.Width;
                    height = DefaultSize.Height;
                }

                return;
            }

            // Columns (W6 mechanisms): an item with Break or BarBreak starts a new one, laid out to
            // the right of the previous; a BarBreak column also gets a bar in the gap before it. One
            // column is the layout every drop-down had before.
            var columns = new List<List<MenuItem>> ();
            var bars = new List<int> ();
            var current = new List<MenuItem> ();

            foreach (var item in visible_items) {
                if (current.Count > 0 && (item.Break || item.BarBreak)) {
                    columns.Add (current);
                    current = new List<MenuItem> ();
                }

                current.Add (item);
            }

            columns.Add (current);

            // Under the upstream look, ToolStripDropDownMenu's layout: items from x 0 (the border is drawn over their
            // first column), 2px down, as wide as they ask; the drop-down a pixel wider than its items and 4px taller. Its
            // items were inset a pixel each way and 2px narrower, so the drop-down came out a pixel narrower and 2px
            // shorter than upstream's, and its selection and separators a pixel out.
            var upstream = Renderers.MenuUpstreamLook.Applies;
            var x = upstream ? 0 : 1;
            var top = upstream ? 2 : 1;
            var tallest = 0;

            foreach (var column in columns) {
                if (column[0].BarBreak && x > 1) {
                    bars.Add (x + 1);
                    x += BarBreakGap;
                }

                var sizes = column.Select (i => i.GetPreferredSize (Size.Empty)).ToList ();
                var column_width = sizes.Max (s => s.Width) - (upstream ? 0 : 2);
                var column_height = sizes.Sum (s => s.Height);

                StackLayoutEngine.VerticalExpand.Layout (new Rectangle (x, top, column_width, column_height), column.Cast<ILayoutable> ());

                x += column_width;
                tallest = Math.Max (tallest, column_height);
            }

            width = x + 1;
            height = tallest + 2 * top;
            column_bars = bars;
        }

        // The logical width a BarBreak gap takes, with the bar drawn down its middle.
        internal const int BarBreakGap = 3;

        private IReadOnlyList<int> column_bars = Array.Empty<int> ();

        /// <summary>The logical x of every BarBreak bar, for the renderer (W6 mechanisms).</summary>
        internal IReadOnlyList<int> ColumnBars => column_bars;

        /// <summary>The size the popup needs for its items, laid out fresh (W6 mechanisms).</summary>
        internal Size PreferredPopupSize {
            get {
                LayoutItems ();
                return new Size (width, height);
            }
        }

        /// <inheritdoc/>
        /// <remarks>A ported app's drop-down prefers the size it opens at for its items, as upstream's does.</remarks>
        internal override Size GetPreferredSizeCore (Size proposedSize)
            => SizesAsUpstreamStrip && AutoSize && Items.Any (i => i.Visible) ? PreferredPopupSize : base.GetPreferredSizeCore (proposedSize);

        /// <summary>The screen point the drop-down was last shown at (W6 mechanisms; tests).</summary>
        internal Point LastShowLocation { get; private set; }

        /// <inheritdoc/>
        protected override void OnMouseClick (MouseEventArgs e)
        {
            var clicked_item = GetItemAtLocation (e.Location);

            // The Enabled gate has to be here too. MenuBase.OnMouseClick has one, but a drop-down --
            // a context menu, or any sub-menu, which is where disabled items overwhelmingly live --
            // is routed through THIS override and never reaches it. Removing the `new Enabled` shadow
            // (TSM-01) was therefore not on its own enough to stop a disabled item from firing Click:
            // found by driving a click through a real MenuDropDown rather than by reading the setter.
            if (clicked_item != null && !clicked_item.HasItems && clicked_item.Enabled) {

                // One physical release can be delivered to both this popup and the menu bar on X11
                // (see MenuBase.TryBeginLeafClick); only the first delivery raises the click.
                if (!TryBeginLeafClick (clicked_item))
                    return;

                try {
                    // ItemClicked is the reason the menu's Closing sees; AutoClose off keeps the menu
                    // open on an item click, as upstream's ToolStripDropDown.OnItemClicked closes only
                    // `if (AutoClose)` (TSM-21).
                    if (Application.ActiveMenu is not ContextMenu { AutoCloseCore: false })
                        Application.ClosePopups (reason: ToolStripDropDownCloseReason.ItemClicked);

                    clicked_item.OnClick (e);
                    OnItemClicked (e, clicked_item);
                } finally {
                    EndLeafClick ();
                }
            }
        }

        /// <inheritdoc/>
        protected override void OnHoverChanged (MenuItem? oldItem, MenuItem? newItem)
        {
            if (newItem != null) {
                oldItem?.HideDropDown ();

                Items.FirstOrDefault (i => i.IsDropDownOpened)?.HideDropDown ();
            }

            newItem?.ShowDropDown ();
        }

        /// <summary>
        /// Shows the drop down at the specified location.
        /// </summary>
        public virtual void Show (Control parent, Point location)
        {
            // A ported app's drop-down with AutoSize turned off keeps the Size it was given, as upstream's does; an
            // AutoSize one (the default) is as big as its items, whatever its Size said. Read before the drop-down
            // first goes into its popup, which docks it to the popup's own size.
            var fixed_size = SizesAsUpstreamStrip && !AutoSize && Width > 0 && Height > 0 ? Size : Size.Empty;

            if (popup == null) {
                if (parent.FindWindow () is not WindowBase parent_window)
                    throw new InvalidOperationException ("Control 'parent' must belong to a window.");

                this.parent_form = parent_window;
                popup = new PopupWindow (parent_window);
                popup.Controls.Add (this);
            }

            popup.ScopeOwner = parent;

            LayoutItems ();

            if (!fixed_size.IsEmpty) {
                width = fixed_size.Width;
                height = fixed_size.Height;
            }

            // width/height come from the items' preferred sizes, which are already logical (each is run
            // through DeviceToLogicalUnits by MenuItem.GetPreferredSize). Window Size is logical too --
            // ComboBox and ToolTip set their popups the same way. This line used to divide by Scaling,
            // which at scale 1 was identity but at scale 2 handed the popup half the size its items
            // were laid into: the click hit-test (which runs in logical space) then landed off the
            // bottom-right item and the menu did nothing.
            popup.Size = new Size (width, height);

            Invalidate ();

            // The popup is given the place the drop-down was asked for and the way to keep it on screen, not
            // the result: it places itself again when its window is moved, and the pull-back that suited the
            // screen it opened on is wrong for the one it arrives at (#775).
            popup.KeepOnScreen = wanted => KeepOnScreen (wanted, parent);
            LastShowLocation = KeepOnScreen (location, parent);
            popup.Show (location);
        }

        // Pulled back inside the working area of the screen it opens on, as WinForms' drop-downs are: a menu opened
        // from a button near the right edge (a phone's toolbar) otherwise ran off the screen. Location is in
        // desktop units and the size logical, so the size is scaled by the window's desktop scaling first.
        //
        // "The screen it opens on" is one the drop-down would actually touch there, never just any screen.
        // Screen.FromPoint answers the primary screen for a point on none, and clamping to that carried the
        // drop-down clean out of its window: into a corner or against an edge of the display (#775). A point is
        // on no reported screen whenever the list is behind the desktop, which it is on macOS for a while after
        // a laptop's lid opens or closes -- Avalonia refreshes its screens on CoreGraphics' reconfiguration
        // callback, which can run before AppKit's own list has changed -- while the window's position is always
        // live. Held to a screen it overlaps, a stale list can move a drop-down by its own size at most.
        private Point KeepOnScreen (Point location, Control parent)
        {
            var scale = parent.FindWindow () is WindowBase window ? window.DesktopScaling : 1;
            var w = (int) Math.Ceiling (width * scale);
            var h = (int) Math.Ceiling (height * scale);

            if (ScreenOpenedOn (new Rectangle (location.X, location.Y, w, h)) is not { } screen)
                return location;

            var area = screen.WorkingArea;
            var x = Math.Max (area.Left, Math.Min (location.X, area.Right - w));
            var y = Math.Max (area.Top, Math.Min (location.Y, area.Bottom - h));
            return new Point (x, y);
        }

        // The screen holding the drop-down's top-left corner, else the one showing most of it, else none.
        private static Screen? ScreenOpenedOn (Rectangle popup)
        {
            Screen? best = null;
            long best_area = 0;

            foreach (var screen in Screen.AllScreens) {
                if (screen.Bounds.Contains (popup.Location))
                    return screen;

                var shared = Rectangle.Intersect (screen.Bounds, popup);
                var area = (long) shared.Width * shared.Height;

                if (area > best_area) {
                    best = screen;
                    best_area = area;
                }
            }

            return best;
        }

        /// <inheritdoc/>
        /// <remarks>Items stack downwards here, so Up/Down navigate within this menu rather than along
        /// a bar (finding <c>TSM-13</c>).</remarks>
        protected override bool IsVertical => true;

        /// <inheritdoc/>
        /// <remarks>The item this drop-down hangs off, which is what Escape and Left close back to. It
        /// is the root the menu was built around: see the <c>MenuDropDown (MenuItem)</c> constructor.</remarks>
        internal override MenuItem? DropDownOwnerItem => RootMenuItem.Parent is null ? null : RootMenuItem;

        /// <inheritdoc/>
        /// <remarks>A drop-down is its own popup, not part of the form: it underlines access keys when the
        /// strip that opened it does.</remarks>
        protected internal override bool ShowKeyboardCues
            => DropDownOwnerItem?.OwnerControl is { } owner ? owner.ShowKeyboardCues : base.ShowKeyboardCues;

        /// <inheritdoc/>
        public override ControlStyle Style { get; } = new ControlStyle (DefaultStyle);

        /// <inheritdoc/>
        public override bool Visible {
            get => popup?.Visible ?? false;
            set => popup?.Show ();
        }
    }
}
