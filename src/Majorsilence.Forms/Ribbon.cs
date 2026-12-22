using System.Drawing;
using Majorsilence.Forms.Renderers;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a Ribbon control: a strip of tabs, each showing a row of captioned groups of commands.
    /// </summary>
    public class Ribbon : Control
    {
        private readonly TabStrip tab_strip;
        private MenuItem? mouse_in_item;

        /// <summary>
        /// Initializes a new instance of the Ribbon class.
        /// </summary>
        public Ribbon ()
        {
            // Not docked: the tab row is shared with the application button, so the ribbon places the
            // strip itself (LayoutHeader).
            tab_strip = Controls.AddImplicitControl (new TabStrip ());

            tab_strip.SelectedTabChanged += TabStrip_SelectedTabChanged;
            tab_strip.KeyDown += TabStrip_KeyDown;

            TabPages = new RibbonTabPageCollection (this, tab_strip);

            // Parented to a root item so the button knows which control it is on -- the same way a
            // group's items do.
            ApplicationButton = new ToolStripDropDownButton { Text = "File", Visible = false, ShowDropDownArrow = false };
            ApplicationButton.Parent = new MenuRootItem (this);

            OverflowButton = new ToolStripDropDownButton { ToolTipText = "More commands", ShowDropDownArrow = false };
            OverflowButton.Parent = new MenuRootItem (this);

            Dock = DockStyle.Top;
        }

        /// <summary>
        /// Gets the application button: the button at the left-hand end of the tab row that opens the
        /// application's own menu -- New, Open, Save, Print, Options, Exit.
        /// </summary>
        /// <remarks>
        /// <para>Hidden until its <see cref="MenuItem.Visible"/> is set. Its label is "File" unless
        /// <see cref="MenuItem.Text"/> says otherwise.</para>
        /// <para>Fill <see cref="ToolStripDropDownItem.DropDownItems"/> and a click opens them as a
        /// menu under the button; leave it empty and a click only raises <see cref="MenuItem.Click"/>,
        /// for an application that shows something of its own.</para>
        /// </remarks>
        public ToolStripDropDownButton ApplicationButton { get; }

        // The button at the right-hand end of a page whose groups do not all fit. Its menu lists the
        // commands of the groups that were left out, and is rebuilt each time it opens.
        internal ToolStripDropDownButton OverflowButton { get; }

        // True when the selected page has groups that did not fit, so the overflow button takes part
        // in layout, painting and hit-testing.
        internal bool ShowsOverflowButton => SelectedTabPage?.HasOverflow == true;

        // The tab strip, for tests: where the ribbon put it.
        internal TabStrip TabStrip => tab_strip;

        // True when the application button takes part in layout, painting and hit-testing. It lives
        // in the tab row, so it goes when the tabs do.
        internal bool ShowsApplicationButton => ApplicationButton.Visible && ShowTabs;

        /// <inheritdoc/>
        protected override Size DefaultSize => new Size (600, 111);

        /// <inheritdoc/>
        public new static ControlStyle DefaultStyle = new ControlStyle (Control.DefaultStyle,
            (style) => {
                style.Border.Bottom.Width = 1;
            });

        // The item under a LOGICAL point, which is what a mouse handler supplies. Item bounds are
        // logical too (they are laid out against the ribbon's own Width and Height), so the two are
        // compared directly and the renderer converts to device pixels once, when it paints.
        //
        // They used to be laid out against the DEVICE size and compared against a device-converted
        // point, which agreed with each other but not with the renderer: it scales the box again, so
        // at 2x every item was painted at twice its size and ran off the bottom of the ribbon.
        // Part styles (CSS `Ribbon::item`, `::item:hover`, `::checked`, `::group`,
        // `::application-button` and `::application-button:hover`). Hover and checked layer on the
        // item style, so a text colour set on `::item` carries into both.

        /// <summary>The default style of an item: its text colour (the background is the ribbon itself unless set). CSS: <c>Ribbon::item</c>.</summary>
        public static readonly ControlStyle DefaultItemStyle = new ControlStyle (null,
            (style) => { style.ForegroundColor = Theme.ForegroundColor; });

        /// <summary>The default style of the item under the pointer. CSS: <c>Ribbon::item:hover</c>.</summary>
        public static readonly ControlStyle DefaultItemHoverStyle = new ControlStyle (DefaultItemStyle,
            (style) => style.BackgroundColor = Theme.ControlHighlightLowColor);

        /// <summary>
        /// The default style of a checked (latched) item, and of an item whose drop-down is open: its
        /// fill, text colour and outline. CSS: <c>Ribbon::checked</c>.
        /// </summary>
        public static readonly ControlStyle DefaultCheckedItemStyle = new ControlStyle (DefaultItemStyle,
            (style) => {
                style.BackgroundColor = Theme.ControlHighlightMidColor;
                style.Border.Color = Theme.AccentColor;
                style.Border.Width = 1;
            });

        /// <summary>
        /// The default style of a group: <c>color</c> is its caption (unset = the text colour toned
        /// down towards the background) and <c>border-right</c> the line that separates it from the
        /// next group. CSS: <c>Ribbon::group</c>.
        /// </summary>
        public static readonly ControlStyle DefaultGroupStyle = new ControlStyle (null,
            (style) => {
                style.Border.Right.Color = Theme.BorderLowColor;
                style.Border.Right.Width = 1;
            });

        /// <summary>The default style of the application button: an accent fill with the text colour that goes on it. CSS: <c>Ribbon::application-button</c>.</summary>
        public static readonly ControlStyle DefaultApplicationButtonStyle = new ControlStyle (null,
            (style) => {
                style.BackgroundColor = Theme.AccentColor;
                style.ForegroundColor = Theme.ForegroundColorOnAccent;
            });

        /// <summary>
        /// The default style of the application button under the pointer or with its menu open: the
        /// accent, a little darker. CSS: <c>Ribbon::application-button:hover</c>.
        /// </summary>
        public static readonly ControlStyle DefaultApplicationButtonHoverStyle = new ControlStyle (DefaultApplicationButtonStyle,
            (style) => {
                var accent = Theme.AccentColor;

                style.BackgroundColor = Color.FromArgb (accent.A, accent.R * 85 / 100, accent.G * 85 / 100, accent.B * 85 / 100);
            });

        private MenuItem? GetItemAtLocation (Point location)
        {
            // Not only on paint: a click or a hover can arrive before the first frame, and until the
            // page is laid out every item sits at an empty rectangle.
            LayoutSelectedPage ();

            if (ShowsApplicationButton && ApplicationButton.Bounds.Contains (location))
                return ApplicationButton;

            if (ShowsOverflowButton && OverflowButton.Bounds.Contains (location))
                return OverflowButton;

            // Not a hosted control's item: the control takes its own mouse input, and the box around
            // it is not a command.
            return SelectedTabPage?.Groups.SelectMany (g => g.LeafItems).FirstOrDefault (item => item is not ToolStripControlHost && item.Bounds.Contains (location));
        }

        // Whether an item is one of the small items of a RibbonItemStack row, and not a large item
        // sitting directly in a group.
        internal static bool IsSmallItem (MenuItem item) => item.Parent is RibbonItemRow;

        // The width of the arrow half at the right-hand end of a small split button, in logical
        // units: the arrow (RibbonRenderer.ARROW_SIZE) and a little room either side of it.
        internal const int SmallArrowAreaWidth = 14;

        // The height of the picture area at the top of a large item, in logical units. The label (and
        // the drop-down arrow) sit under it. RibbonRenderer.MINIMUM_ITEM_SIZE is the same number.
        internal const int LargeImageAreaHeight = 40;

        // The part of an item that opens its drop-down, in logical units: for a split button the
        // label-and-arrow row under the picture, for anything else the whole item.
        internal Rectangle GetDropDownHalfBounds (MenuItem item)
        {
            if (item is not ToolStripSplitButton)
                return item.Bounds;

            // A small item's arrow is at its right-hand end.
            if (IsSmallItem (item))
                return Rectangle.FromLTRB (Math.Max (item.Bounds.Right - SmallArrowAreaWidth, item.Bounds.Left), item.Bounds.Top, item.Bounds.Right, item.Bounds.Bottom);

            var top = Math.Min (item.Bounds.Top + item.Padding.Top + LargeImageAreaHeight, item.Bounds.Bottom);

            return Rectangle.FromLTRB (item.Bounds.Left, top, item.Bounds.Right, item.Bounds.Bottom);
        }

        // The item whose drop-down this ribbon opened and has not yet seen close.
        private MenuItem? open_item;

        // True while OpenDropDown is showing the popup: the popup announces itself before the item
        // records that it is open, and that announcement must not be read as "it closed".
        private bool opening_drop_down;

        // The item whose drop-down a focus change last closed, and when. See OnMouseClick.
        private MenuItem? focus_dismissed_item;
        private long focus_dismissed_ticks;
        private static readonly TimeSpan FocusDismissalWindow = TimeSpan.FromMilliseconds (500);

        // Opens an item's drop-down under it, closing any other this ribbon has open.
        private void OpenDropDown (MenuItem item)
        {
            CloseDropDown ();

            // Left over from a drop-down that was closed behind the ribbon's back.
            if (item.Selected)
                item.Selected = false;

            opening_drop_down = true;

            try {
                // Selecting an item is what opens its drop-down, and what the renderer draws as open.
                item.Selected = true;
            } finally {
                opening_drop_down = false;
            }

            // An Opening handler can cancel, and an item can turn out to have nothing to show.
            if (!item.IsDropDownOpened) {
                item.Selected = false;
                Invalidate ();
                return;
            }

            open_item = item;

            // The ribbon is not a menu, so nothing tells it when the application closes its popup --
            // an entry was chosen, the user clicked elsewhere. It watches the popups instead, only
            // for as long as it has one open.
            PopupWindow.ShownPopupsChanged += OnShownPopupsChanged;

            Invalidate ();
        }

        // Closes the drop-down this ribbon has open, if any.
        private void CloseDropDown ()
        {
            if (open_item is null)
                return;

            var item = open_item;

            open_item = null;
            PopupWindow.ShownPopupsChanged -= OnShownPopupsChanged;

            item.Selected = false;
            Invalidate ();
        }

        // A popup was shown or hidden somewhere. If it was this ribbon's drop-down going away, the
        // item is brought back in step with it.
        private void OnShownPopupsChanged ()
        {
            if (opening_drop_down || open_item is null)
                return;

            if (open_item.OpenDropDown is { Visible: true })
                return;

            // Remembered only for a focus change: that is the close a press back on the item causes.
            // After choosing an entry, clicking the item again straight away should open it.
            if (Application.ClosePopupsReason == ToolStripDropDownCloseReason.AppFocusChange) {
                focus_dismissed_item = open_item;
                focus_dismissed_ticks = DateTime.UtcNow.Ticks;
            }

            CloseDropDown ();
        }

        /// <inheritdoc/>
        protected override void Dispose (bool disposing)
        {
            if (disposing)
                PopupWindow.ShownPopupsChanged -= OnShownPopupsChanged;

            base.Dispose (disposing);
        }

        /// <inheritdoc/>
        /// <remarks><see cref="ShowItemToolTips"/> and <see cref="ToolStripItem.ToolTipText"/>.</remarks>
        internal override string? GetToolTipText (Point location)
        {
            if (!ShowItemToolTips || GetItemAtLocation (location) is not ToolStripItem item)
                return null;

            // AutoToolTip: an item with no ToolTipText of its own shows its Text, as on a ToolStrip.
            return !string.IsNullOrEmpty (item.ToolTipText) ? item.ToolTipText
                : item.AutoToolTip && !string.IsNullOrEmpty (item.Text) ? item.Text
                : null;
        }

        // Whether an item's label / picture is drawn, from its DisplayStyle. An item that is not a
        // ToolStripItem has no DisplayStyle and shows both.
        internal static bool ShowsText (MenuItem item)
            => item is not ToolStripItem { DisplayStyle: ToolStripItemDisplayStyle.Image or ToolStripItemDisplayStyle.None };

        internal static bool ShowsImage (MenuItem item)
            => item is not ToolStripItem { DisplayStyle: ToolStripItemDisplayStyle.Text or ToolStripItemDisplayStyle.None };

        // Whether an item draws the arrow that says it opens a drop-down. A drop-down button draws
        // it even while empty -- its entries may only arrive when it opens -- unless its own
        // ShowDropDownArrow says not to; anything else draws it when it has entries.
        internal static bool ShowsDropDownArrow (MenuItem item)
            => item is ToolStripDropDownButton button ? button.ShowDropDownArrow : item.HasItems;

        // Fills the overflow button's menu with the commands of the selected page's overflowed
        // groups: each group's name as a heading, then an entry for each of its items.
        private void PopulateOverflowMenu ()
        {
            var entries = OverflowButton.DropDownItems;

            entries.Clear ();

            if (SelectedTabPage is not { } page)
                return;

            foreach (var group in page.Groups) {
                if (!group.IsOverflowed)
                    continue;

                if (entries.Count > 0)
                    entries.Add (new ToolStripSeparator ());

                if (!string.IsNullOrWhiteSpace (group.Text))
                    entries.Add (new ToolStripMenuItem (group.Text) { Enabled = false });

                // A hosted control cannot be shown in a menu, and a separator between large items
                // means nothing in a list.
                foreach (var item in group.VisibleLeafItems)
                    if (item is not ToolStripControlHost && item is not MenuSeparatorItem && item is not ToolStripSeparator)
                        entries.Add (CreateOverflowEntry (item));
            }
        }

        // A menu entry standing in for a ribbon item: the same label, picture and state, and
        // choosing it runs the item. An item with a drop-down becomes a sub-menu of its entries.
        private static ToolStripMenuItem CreateOverflowEntry (MenuItem item)
        {
            var text = !string.IsNullOrEmpty (item.Text) ? item.Text
                : item is ToolStripItem { ToolTipText.Length: > 0 } strip_item ? strip_item.ToolTipText
                : string.Empty;

            var entry = new ToolStripMenuItem (text) { Enabled = item.Enabled, Checked = item.Checked };

            entry.SetImageSK (item.ImageSK);

            // Its chance to fill or refresh its entries, as it gets before its own drop-down opens.
            (item as ToolStripDropDownItem)?.RaiseDropDownOpeningForHost ();

            if (!item.HasItems) {
                entry.Click += (_, _) => item.PerformClick ();
                return entry;
            }

            // A split button is a command as well as a menu: the command leads its sub-menu.
            if (item is ToolStripSplitButton split) {
                var button_entry = new ToolStripMenuItem (text) { Enabled = item.Enabled };

                button_entry.Click += (_, _) => split.PerformButtonClick ();
                entry.DropDownItems.Add (button_entry);
                entry.DropDownItems.Add (new ToolStripSeparator ());
            }

            foreach (var child in item.Items) {
                if (!child.Visible)
                    continue;

                if (child is MenuSeparatorItem || child is ToolStripSeparator)
                    entry.DropDownItems.Add (new ToolStripSeparator ());
                else
                    entry.DropDownItems.Add (CreateOverflowEntry (child));
            }

            return entry;
        }

        private RibbonTabPage? GetPageFromTab (TabStripItem? item) => TabPages.FirstOrDefault (p => p.TabStripItem == item);

        /// <inheritdoc/>
        // A test seam: OnMouseClick is protected, and Ribbon has no other way to drive a click.
        internal void DriveClick (Point location)
            => OnMouseClick (new MouseEventArgs (MouseButtons.Left, 1, location.X, location.Y, Point.Empty));

        /// <inheritdoc/>
        protected override void OnMouseClick (MouseEventArgs e)
        {
            base.OnMouseClick (e);

            var clicked_item = GetItemAtLocation (e.Location);

            // A disabled item is still found, so the hover code can tell "over a disabled item" from
            // "over nothing", but it does not act. A separator is not a command at all.
            if (clicked_item is null || !clicked_item.Enabled || clicked_item is MenuSeparatorItem)
                return;

            // A split button is two targets in one box: its picture is a plain button that raises
            // ButtonClick, and only its label-and-arrow half opens the drop-down.
            var button_half = clicked_item is ToolStripSplitButton && !GetDropDownHalfBounds (clicked_item).Contains (e.Location);

            ActivateItem (clicked_item, button_half, e);
        }

        // Does what choosing an item does, from the mouse or the keyboard: opens or closes its
        // drop-down, or raises its Click. `button_half` is true for the command half of a split button.
        private void ActivateItem (MenuItem clicked_item, bool button_half, MouseEventArgs e)
        {
            var split = clicked_item as ToolStripSplitButton;

            // Filled when it is about to open, so it lists the groups that are hidden right now.
            if (ReferenceEquals (clicked_item, OverflowButton) && !ReferenceEquals (open_item, OverflowButton))
                PopulateOverflowMenu ();

            // A drop-down button counts even while it is empty: one that fills itself in
            // DropDownOpening has nothing in it until it is asked to open.
            if ((clicked_item.HasItems || clicked_item is ToolStripDropDownButton) && !button_half) {
                // The press that lands on an open item first takes focus from its popup, which closes
                // it; this click then finds it closed. It is still the click that CLOSES the
                // drop-down, not one that opens it again (#737, as MenuBase.ClickItemAt).
                var dismissed = focus_dismissed_item;
                focus_dismissed_item = null;

                if (ReferenceEquals (clicked_item, dismissed) && DateTime.UtcNow.Ticks - focus_dismissed_ticks < FocusDismissalWindow.Ticks)
                    return;

                if (ReferenceEquals (clicked_item, open_item)) {
                    CloseDropDown ();
                    return;
                }

                OpenDropDown (clicked_item);
                clicked_item.OnClick (e);
                return;
            }

            CloseDropDown ();
            clicked_item.OnClick (e);

            // Click first, then ButtonClick, the order a ToolStrip raises them in.
            if (button_half)
                split!.RaiseButtonClickFromStrip ();
        }

        /// <inheritdoc/>
        protected override void OnMouseLeave (EventArgs e)
        {
            base.OnMouseLeave (e);

            SetHover (null);
        }

        /// <inheritdoc/>
        protected override void OnMouseMove (MouseEventArgs e)
        {
            base.OnMouseMove (e);

            SetHover (GetItemAtLocation (e.Location));
        }

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            base.OnPaint (e);

            LayoutSelectedPage ();

            RenderManager.Render (this, e);
        }

        // Gives the selected page the area under the tab strip and lays its groups and items out in
        // it. Everything here is in LOGICAL units -- the ribbon's own coordinate space, and the one
        // mouse events arrive in.
        internal void LayoutSelectedPage ()
        {
            LayoutHeader ();

            var selected_tab = SelectedTabPage;

            if (selected_tab is null)
                return;

            var top = ShowTabs ? tab_strip.Height : 0;

            // The last row is the ribbon's own bottom border.
            selected_tab.SetBounds (0, top, Width, Math.Max (Height - top - 1, 0));
            selected_tab.LayoutItems ();

            if (selected_tab.HasOverflow) {
                var page = selected_tab.Bounds;

                OverflowButton.SetBounds (Math.Max (page.Right - RibbonTabPage.OverflowButtonWidth, page.Left), page.Top, Math.Min (RibbonTabPage.OverflowButtonWidth, page.Width), page.Height);
            } else
                OverflowButton.SetBounds (0, 0, 0, 0);

            HideHostedControlsNotShown (selected_tab);
        }

        // The tab row: the application button, when it is shown, and the tab strip in what is left.
        private void LayoutHeader ()
        {
            var button_width = 0;

            if (ShowsApplicationButton && RenderManager.GetRenderer<Renderer> (this) is RibbonRenderer renderer)
                button_width = Math.Min (DeviceToLogicalUnitsCovering (renderer.GetPreferredApplicationButtonSize (this)).Width, Width);

            ApplicationButton.SetBounds (0, 0, button_width, tab_strip.Height);

            var strip_bounds = new Rectangle (button_width, 0, Math.Max (Width - button_width, 0), tab_strip.Height);

            if (tab_strip.Bounds != strip_bounds)
                tab_strip.SetBounds (strip_bounds.X, strip_bounds.Y, strip_bounds.Width, strip_bounds.Height);
        }

        /// <inheritdoc/>
        protected override void OnSizeChanged (EventArgs e)
        {
            base.OnSizeChanged (e);

            // The strip is not docked, so it does not follow the ribbon's width by itself.
            LayoutHeader ();
        }

        // The item the keyboard is on, or null. Only an item that is still showing and usable counts:
        // one that has since been hidden, disabled or overflowed is forgotten.
        internal MenuItem? FocusedItem => focused_item is not null && KeyboardItems ().Contains (focused_item) ? focused_item : null;

        private MenuItem? focused_item;

        // The items the arrow keys visit, in order: every enabled command on the selected page. A
        // hosted control takes the keyboard itself, through Tab.
        private List<MenuItem> KeyboardItems ()
        {
            LayoutSelectedPage ();

            return SelectedTabPage is null ? [] : SelectedTabPage.Groups
                .SelectMany (g => g.LeafItems)
                .Where (item => item.Enabled && item is not (ToolStripControlHost or MenuSeparatorItem or ToolStripSeparator))
                .ToList ();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Left, Right, Home and End move along the selected page's items; Enter and Space run the
        /// item the keyboard is on; Down opens its drop-down; Escape closes an open drop-down; Up
        /// goes back to the tabs.
        /// </remarks>
        protected override void OnKeyDown (KeyEventArgs e)
        {
            var items = KeyboardItems ();
            var index = focused_item is null ? -1 : items.IndexOf (focused_item);

            switch (e.KeyCode) {
                case Keys.Right:
                case Keys.Left:
                case Keys.Home:
                case Keys.End:
                    if (items.Count > 0) {
                        var target = e.KeyCode switch {
                            Keys.Home => 0,
                            Keys.End => items.Count - 1,
                            // No wrapping; from "nowhere" either arrow lands on the first item.
                            Keys.Right => index < 0 ? 0 : Math.Min (index + 1, items.Count - 1),
                            _ => index < 0 ? 0 : Math.Max (index - 1, 0),
                        };

                        CloseDropDown ();
                        focused_item = items[target];
                        Invalidate ();
                    }

                    e.Handled = true;
                    return;

                case Keys.Enter:
                case Keys.Space:
                    if (index >= 0) {
                        // The command half of a split button; anything else as a click would.
                        ActivateItem (items[index], items[index] is ToolStripSplitButton, KeyboardClick ());
                        e.Handled = true;
                        return;
                    }

                    break;

                case Keys.Down:
                    if (index >= 0 && (items[index].HasItems || items[index] is ToolStripDropDownButton)) {
                        if (!ReferenceEquals (items[index], open_item))
                            ActivateItem (items[index], false, KeyboardClick ());

                        e.Handled = true;
                        return;
                    }

                    break;

                case Keys.Up:
                    if (ShowTabs) {
                        tab_strip.Select ();
                        e.Handled = true;
                        return;
                    }

                    break;

                case Keys.Escape:
                    if (open_item is not null) {
                        CloseDropDown ();
                        e.Handled = true;
                        return;
                    }

                    break;
            }

            base.OnKeyDown (e);
        }

        // What an item's Click carries when the keyboard chose it: a left click at no particular
        // place, as MenuItem.PerformClick sends.
        private static MouseEventArgs KeyboardClick () => new MouseEventArgs (MouseButtons.Left, 1, 0, 0, Point.Empty);

        // Down from the tabs steps into the page under them.
        private void TabStrip_KeyDown (object? sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Down || e.Handled)
                return;

            var items = KeyboardItems ();

            if (items.Count == 0)
                return;

            if (focused_item is null || !items.Contains (focused_item))
                focused_item = items[0];

            Select ();
            Invalidate ();
            e.Handled = true;
        }

        // Every item a shortcut key can reach, on every tab, with the entries of their drop-downs:
        // a shortcut works whichever tab happens to be showing.
        internal IEnumerable<MenuItem> ShortcutItems {
            get {
                var roots = TabPages.SelectMany (page => page.Groups).SelectMany (group => group.AllItems).Prepend (ApplicationButton);

                foreach (var root in roots)
                    foreach (var item in WithDescendants (root))
                        yield return item;
            }
        }

        private static IEnumerable<MenuItem> WithDescendants (MenuItem item)
        {
            yield return item;

            foreach (var child in item.Items)
                foreach (var descendant in WithDescendants (child))
                    yield return descendant;
        }

        // The items that are on screen now, for the automation tree: the application button, the
        // selected page's items and the overflow button.
        internal IEnumerable<MenuItem> ShownItems {
            get {
                LayoutSelectedPage ();

                if (ShowsApplicationButton)
                    yield return ApplicationButton;

                if (SelectedTabPage is { } page)
                    foreach (var item in page.Groups.SelectMany (g => g.LeafItems))
                        yield return item;

                if (ShowsOverflowButton)
                    yield return OverflowButton;
            }
        }

        // A hosted control is a child of the ribbon, placed when its item is laid out. One whose item
        // is NOT laid out -- it is on another tab, or in a hidden stack or row -- would stay where
        // the last layout put it, on top of whatever the ribbon shows now.
        private void HideHostedControlsNotShown (RibbonTabPage selected_tab)
        {
            foreach (var page in TabPages) {
                HashSet<MenuItem>? shown = null;

                if (ReferenceEquals (page, selected_tab))
                    shown = new HashSet<MenuItem> (page.Groups.SelectMany (g => g.LeafItems));

                foreach (var group in page.Groups)
                    foreach (var host in group.AllItems.OfType<ToolStripControlHost> ())
                        if ((shown is null || !shown.Contains (host)) && ReferenceEquals (host.Control.Parent, this))
                            host.Control.Visible = false;
            }
        }

        /// <summary>
        /// Raises the SelectedTabPageIndexChanged event.
        /// </summary>
        protected virtual void OnSelectedTabPageIndexChanged (EventArgs e) => SelectedTabPageIndexChanged?.Invoke (this, e);

        /// <summary>
        /// Gets or sets the currently selected tab page.
        /// </summary>
        public RibbonTabPage? SelectedTabPage {
            get => GetPageFromTab (tab_strip.SelectedTab);
            set {
                // We don't support deselecting all tabs
                if (value is null)
                    return;

                var index = TabPages.IndexOf (value);

                if (index == -1)
                    throw new ArgumentException ("RibbonTabPage is not part of this Ribbon");

                tab_strip.SelectedIndex = index;
            }
        }

        /// <summary>
        /// Gets or sets the index of the currently selected tab page. This value will be -1 if there is not a selected tab page;
        /// </summary>
        public int SelectedTabPageIndex {
            get => tab_strip.SelectedIndex;
            set => tab_strip.SelectedIndex = value;
        }

        /// <summary>
        /// Raised when the value of the SelectedTabPageIndex property changes.
        /// </summary>
        public event EventHandler? SelectedTabPageIndexChanged;

        // Sets the specified item (or none) as the active hover.
        private void SetHover (MenuItem? item)
        {
            if (item == mouse_in_item)
                return;

            // Clear any existing hovers
            if (item is null || item != mouse_in_item) {
                if (mouse_in_item != null) {
                    mouse_in_item.Hovered = false;
                    Invalidate ();
                    mouse_in_item = null;
                }

                if (item == null)
                    return;
            }

            mouse_in_item = item;

            if (item.Hovered || !item.Enabled)
                return;

            item.Hovered = true;

            Invalidate ();
        }

        /// <summary>
        /// Gets or sets whether an item's tooltip is shown while the pointer rests on it. The default is true.
        /// </summary>
        public bool ShowItemToolTips { get; set; } = true;

        /// <summary>
        /// Gets or sets a value indicating if the ribbon tabs are shown.
        /// </summary>
        public bool ShowTabs {
            get => tab_strip.Visible;
            set {
                if (ShowTabs == value)
                    return;

                tab_strip.Visible = value;

                // Height is logical, so it is the strip's logical height that comes off it.
                Height += value ? tab_strip.Height : -tab_strip.Height;
            }
        }

        /// <inheritdoc/>
        public override ControlStyle Style { get; } = new ControlStyle (DefaultStyle);

        /// <summary>
        /// Gets the collection of tab pages contained by this Ribbon.
        /// </summary>
        public RibbonTabPageCollection TabPages { get; }

        // Handles changes of the TabStrip's selected tab.
        private void TabStrip_SelectedTabChanged (object? sender, EventArgs e)
        {
            var old_selected = TabPages.FirstOrDefault (tp => tp.Selected);
            var new_selected = GetPageFromTab (tab_strip.SelectedTab);

            if (old_selected == new_selected)
                return;

            // Its item is about to leave the screen.
            CloseDropDown ();

            if (old_selected != null)
                old_selected.Selected = false;

            if (new_selected != null)
                new_selected.Selected = true;

            // Now, not at the next paint: the old tab's hosted controls must not outlive it on screen.
            LayoutSelectedPage ();

            Invalidate ();

            OnSelectedTabPageIndexChanged (EventArgs.Empty);
        }
    }
}
