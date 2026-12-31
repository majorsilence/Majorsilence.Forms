using System.Drawing;
using System.Globalization;
using Majorsilence.Forms.Renderers;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a TreeView control.
    /// </summary>
    public partial class TreeView : Control
    {
        private TreeViewDrawMode draw_mode;
        private readonly TreeNode root_item;
        private int top_index;
        private TreeNode selected_item;
        private bool show_dropdown_glyph = true;
        private bool show_item_images = true;
        private bool virtual_mode;
        private readonly VerticalScrollBar vscrollbar;

        // Reused across paints to avoid per-frame List<> allocation.
        private readonly List<TreeNode> _layoutItems = new ();

        private static readonly object s_drawNode = new object ();

        /// <summary>
        /// Initializes a new instance of the TreeView class.
        /// </summary>
        public TreeView ()
        {
            ApplyBorderStyle (border_style);
            root_item = new TreeNode (this) {
                Expanded = true
            };

            selected_item = root_item;

            vscrollbar = Controls.AddImplicitControl (new VerticalScrollBar {
                Minimum = 0,
                Maximum = 0,
                SmallChange = 1,
                LargeChange = 1,
                Visible = false,
                Dock = DockStyle.Right
            });

            vscrollbar.ValueChanged += VerticalScrollBar_ValueChanged;

            hscrollbar = CreateHorizontalScrollBar ();
        }

        /// <summary>
        /// Raised before a node is expanded. Set Cancel=true to prevent expansion.
        /// </summary>
        public event EventHandler<TreeViewCancelEventArgs>? BeforeExpand;

        /// <summary>
        /// The default style of the selected node's highlight: its background and, when set, its text
        /// colour. The per-instance <see cref="TreeViewControlStyle.SelectedItemBackgroundColor"/> still
        /// wins. CSS: <c>TreeView::selection</c>.
        /// </summary>
        public static readonly ControlStyle DefaultSelectionStyle = new ControlStyle (null,
            (style) => style.BackgroundColor = Theme.ControlHighlightLowColor);

        /// <inheritdoc/>
        public new static readonly TreeViewControlStyle DefaultStyle = new TreeViewControlStyle (Control.DefaultStyle,
            (style) => {
                style.BackgroundColor = Theme.ControlLowColor;
                style.Border.Width = 1;

                if (style is TreeViewControlStyle s)
                    // Resolved through DefaultSelectionStyle (see GetSelectedItemBackgroundColor), so a CSS
                    // `TreeView::selection` rule reaches every tree that did not pin its own colour.
                    s.SelectedItemBackgroundColor = null;
            });

        /// <inheritdoc/>
        protected override Size DefaultSize => new Size (250, 500);

        /// <summary>
        /// Gets or sets a value indicating who will perform the tree node painting.
        /// </summary>
        public TreeViewDrawMode DrawMode {
            get => draw_mode;
            set {
                if (draw_mode != value) {
                    draw_mode = value;
                    Invalidate ();
                }
            }
        }

        /// <summary>
        /// Raised when TreeView needs an owner drawn node painted.
        /// </summary>
        /// <remarks>
        /// Typed with WinForms' own <see cref="DrawTreeNodeEventHandler"/>. It used to be
        /// <c>EventHandler&lt;TreeViewDrawEventArgs&gt;</c> -- this library's own args type -- so an
        /// owner-draw handler written the WinForms way could not be attached at all.
        /// </remarks>
        public event DrawTreeNodeEventHandler? DrawNode {
            add => Events.AddHandler (s_drawNode, value);
            remove => Events.RemoveHandler (s_drawNode, value);
        }

        // Whether expanding a node scrolls its children into view. Telerik's RadTreeView does not.
        internal virtual bool ScrollsChildrenIntoViewOnExpand => true;

        // Expanding a node scrolls the tree so its children show, as upstream's native tree does before it raises
        // AfterExpand -- by Expand (), ExpandAll (), a double-click or the plus/minus alike. Measured (.NET 10) on a
        // tree 25 rows high: expanding the 21st root's 10 children brought "Root 6" to the top, its last child on the
        // bottom row; with 40 children the expanded node went to the top. Here the tree stayed where it was, so a
        // menu node expanded near the bottom opened its children out of sight.
        internal void ScrollExpandedIntoView (TreeNode node)
        {
            if (!ScrollsChildrenIntoViewOnExpand)
                return;

            var rows = VisibleItemCount;

            if (rows <= 0)
                return;

            var all_items = root_item.GetVisibleItems ().Skip (1).ToList ();
            var index = all_items.IndexOf (node);

            if (index < 0)
                return;

            // The last row of the node's subtree.
            var last = index;

            while (last + 1 < all_items.Count && IsDescendant (all_items[last + 1], node))
                last++;

            var target = top_index;

            if (last >= top_index + rows)
                target = last - rows + 1;

            // The expanded node itself stays in view: a subtree taller than the tree puts it at the top.
            target = Math.Min (target, index);

            if (target == top_index)
                return;

            UpdateVerticalScrollBar ();

            target = MathCompat.Clamp (target, vscrollbar.Minimum, vscrollbar.EffectiveMaximum);
            top_index = target;
            _scrollOffsetPx = 0;
            vscrollbar.Value = target;
            Invalidate ();

            static bool IsDescendant (TreeNode item, TreeNode ancestor)
            {
                for (var parent = item.ParentOrRoot; parent is not null; parent = parent.ParentOrRoot)
                    if (ReferenceEquals (parent, ancestor))
                        return true;

                return false;
            }
        }

        internal void EnsureItemVisible (TreeNode item)
        {
            // Make sure all parent are expanded so this node is shown
            var parent = item.ParentOrRoot;

            while (parent != null && parent != root_item) {
                parent.Expand ();
                parent = parent.ParentOrRoot;
            }

            // If the control hasn't been laid out yet (e.g. SelectedItem set in a constructor),
            // there's no viewport to scroll within. The next layout pass (SetBoundsCore ->
            // UpdateVerticalScrollBar) reconciles the scroll position, so just bail out.
            if (VisibleItemCount <= 0)
                return;

            var all_items = root_item.GetVisibleItems ().Skip (1).ToList ();

            if (all_items.Count <= VisibleItemCount)
                return;

            var index = all_items.IndexOf (item);

            if (index < 0)
                return;

            int target;

            if (index < top_index)
                target = index;
            else if (index >= top_index + VisibleItemCount - 1)
                target = index - (VisibleItemCount - 1);
            else
                return;

            // Make sure the scrollbar's range reflects the current item count, then clamp to the last
            // top_index a scroll can actually reach (EffectiveMaximum, not the raw Maximum -- see its
            // remarks) so target lands in the same range ScrollByDevicePixels itself clamps to.
            UpdateVerticalScrollBar ();

            target = MathCompat.Clamp (target, vscrollbar.Minimum, vscrollbar.EffectiveMaximum);
            top_index = target;
            _scrollOffsetPx = 0;
            vscrollbar.Value = target;
        }

        /// <summary>
        /// Finds the index of the next item after startIndex that begins with the specified string. This search is case-insensitive.
        /// </summary>
        [System.Diagnostics.CodeAnalysis.SuppressMessage ("Globalization", "CA1309:Use ordinal string comparison", Justification = "This should be culture aware.")]
        private TreeNode? FindString (string s, TreeNode startItem)
        {
            var all_items = GetVisibleItems ().ToList ();
            var start_index = all_items.IndexOf (startItem);

            if (s is null || all_items.Count == 0)
                return null;

            // We actually look for matches AFTER the start index
            start_index = (start_index == all_items.Count - 1) ? 0 : start_index + 1;
            var current = start_index;

            while (true) {
                var item = all_items[current];

                if (string.Compare (s, 0, item.Text, 0, s.Length, true, CultureInfo.CurrentCulture) == 0)
                    return item;

                current++;

                if (current == all_items.Count)
                    current = 0;

                if (current == start_index)
                    return null;
            }
        }

        // ShowNodeToolTips and TreeNode.ToolTipText, both stored and read by nothing before (LST-59).
        internal override string? GetToolTipText (Point location)
            => ShowNodeToolTips ? GetItemAtLocation (location)?.ToolTipText : null;

        /// <summary>
        /// Returns the TreeNode at the specified location.
        /// </summary>
        public TreeNode? GetItemAtLocation (Point location)
        {
            // Mouse coordinates are logical (MouseEventArgs, like Bounds), while the laid-out node bounds
            // come from LayoutItems() against ClientRectangle and the items' device-pixel GetPreferredSize
            // and are therefore in device pixels. Comparing the two directly picks the node at index x scale
            // -- on a phone at scale ~2.6 a tap on the second row selects one two or three rows down -- so
            // the point is converted before it is tested. Mirrors ListBox.GetIndexAtLocation.
            var device = new Point (LogicalToDeviceUnits (location.X), LogicalToDeviceUnits (location.Y));

            // Use the already-laid-out list from the most recent LayoutItems() call instead of
            // re-traversing the whole visible tree.
            // A row partly under the horizontal bar is not under the pointer there: the bar is upstream's
            // non-client area, which a client point never reaches.
            if (IsUnderHorizontalScrollBar (device))
                return null;

            for (var i = 0; i < _layoutItems.Count; i++)
                if (_layoutItems[i].DeviceBounds.Contains (device)) return _layoutItems[i];

            return null;
        }

        // Enumerates through every visible TreeNode. Note items may not be in the currently shown part.
        internal IEnumerable<TreeNode> GetVisibleItems (bool skipOffscreen = false) => root_item.GetVisibleItems ().Skip (1 + (skipOffscreen ? top_index : 0));

        /// <summary>
        /// Gets the collection of items contained by this TreeView.
        /// </summary>
        public TreeViewItemCollection Items => root_item.Items;

        /// <summary>
        /// Raised when an item is selected.
        /// </summary>
        public event EventHandler<EventArgs<TreeNode>>? ItemSelected;

        /// <summary>WinForms compatibility: raised after an item is selected (alias for ItemSelected).</summary>
        /// <remarks>Typed with WinForms' <see cref="TreeViewEventHandler"/> rather than
        /// <c>EventHandler&lt;TreeViewEventArgs&gt;</c>: the delegate types are not interchangeable, so
        /// code forwarding this event on (<c>add =&gt; tree.AfterSelect += value;</c> with a
        /// <c>TreeViewEventHandler</c> parameter) did not compile.</remarks>
        public event TreeViewEventHandler? AfterSelect;

        /// <summary>WinForms compatibility: raised after an item is expanded.</summary>
        public event EventHandler<TreeViewEventArgs>? AfterExpand;

        /// <summary>WinForms compatibility: raised after an item is collapsed.</summary>
        public event EventHandler<TreeViewEventArgs>? AfterCollapse;

        /// <summary>Raised before an item is selected; set <c>Cancel</c> to prevent it.</summary>
        /// <remarks>Real as of W5.9 (<c>LST-23</c>). These four were declared
        /// <c>add { } remove { }</c>, so the "unsaved changes, really switch?" prompt every editor
        /// tree hangs off <see cref="BeforeSelect"/> silently never ran.</remarks>
        public event EventHandler<TreeViewCancelEventArgs>? BeforeSelect;

        /// <summary>Raises the <see cref="BeforeSelect"/> event, returning false when cancelled.</summary>
        protected virtual bool OnBeforeSelect (TreeViewCancelEventArgs e)
        {
            BeforeSelect?.Invoke (this, e);

            return !e.Cancel;
        }

        /// <summary>Raised before an item is collapsed; set <c>Cancel</c> to prevent it.</summary>
        public event EventHandler<TreeViewCancelEventArgs>? BeforeCollapse;

        /// <summary>Raises the <see cref="BeforeCollapse"/> event, returning false when cancelled.</summary>
        protected virtual bool OnBeforeCollapse (TreeViewCancelEventArgs e)
        {
            BeforeCollapse?.Invoke (this, e);

            return !e.Cancel;
        }

        /// <summary>Raised after an item's check state changes.</summary>
        public event EventHandler<TreeViewEventArgs>? AfterCheck;

        /// <summary>Raises the <see cref="AfterCheck"/> event.</summary>
        protected virtual void OnAfterCheck (TreeViewEventArgs e) => AfterCheck?.Invoke (this, e);

        /// <summary>Raised before an item's check state changes; set <c>Cancel</c> to prevent it.</summary>
        public event EventHandler<TreeViewCancelEventArgs>? BeforeCheck;

        /// <summary>Raises the <see cref="BeforeCheck"/> event, returning false when cancelled.</summary>
        protected virtual bool OnBeforeCheck (TreeViewCancelEventArgs e)
        {
            BeforeCheck?.Invoke (this, e);

            return !e.Cancel;
        }

        // Called by TreeNode.Checked's setter: asks first, then reports, and answers whether the
        // change may proceed (LST-24).
        internal bool RaiseBeforeCheck (TreeNode node, TreeViewAction action)
            => OnBeforeCheck (new TreeViewCancelEventArgs (node, false, action));

        internal void RaiseAfterCheck (TreeNode node, TreeViewAction action)
        {
            OnAfterCheck (new TreeViewEventArgs (node, action));
            Invalidate ();
        }

        /// <summary>Raised after a node label is edited, with the new text -- or a null
        /// <see cref="NodeLabelEditEventArgs.Label"/> for a cancelled edit, as upstream passes.</summary>
        /// <remarks>Real as of W6 mechanisms; <see cref="NodeLabelEditEventArgs.CancelEdit"/> keeps the old text.</remarks>
        public event EventHandler<NodeLabelEditEventArgs>? AfterLabelEdit;

        /// <summary>Raised before a node label is edited; <see cref="NodeLabelEditEventArgs.CancelEdit"/> refuses.</summary>
        /// <remarks>Real as of W6 mechanisms; see <see cref="LabelEdit"/>.</remarks>
        public event EventHandler<NodeLabelEditEventArgs>? BeforeLabelEdit;

        /// <summary>Raises the <see cref="BeforeLabelEdit"/> event.</summary>
        protected virtual void OnBeforeLabelEdit (NodeLabelEditEventArgs e) => BeforeLabelEdit?.Invoke (this, e);

        /// <summary>Raises the <see cref="AfterLabelEdit"/> event.</summary>
        protected virtual void OnAfterLabelEdit (NodeLabelEditEventArgs e) => AfterLabelEdit?.Invoke (this, e);

        // ── label editing (W6 mechanisms) ─────────────────────────────────────────────────────────
        // TreeNode.BeginEdit and F2 put a LabelEditBox over the node's text; TreeNode.EndEdit and the
        // editor's own keys end it. Same shape as ListView's.
        private LabelEditBox? label_editor;
        private TreeNode? editing_node;

        /// <summary>The in-place editor while a label is being edited; null otherwise.</summary>
        internal TextBox? LabelEditor => editing_node is null ? null : label_editor;

        /// <summary>The node whose label is being edited, or null.</summary>
        internal TreeNode? EditingNode => editing_node;

        internal void BeginLabelEdit (TreeNode node)
        {
            if (!LabelEdit)
                throw new InvalidOperationException ("LabelEdit must be true to edit a node's label.");

            if (!ReferenceEquals (node.TreeView, this))
                return;

            EndLabelEdit (commit: true);
            CancelPendingLabelEdit ();

            var before = new NodeLabelEditEventArgs (node);
            OnBeforeLabelEdit (before);

            if (before.CancelEdit)
                return;

            LayoutItems ();

            if (label_editor is null) {
                label_editor = new LabelEditBox { Visible = false, Owner = this };
                label_editor.Commit = () => EndLabelEdit (commit: true);
                label_editor.Cancel = () => EndLabelEdit (commit: false);
                label_editor.TextChanged += (_, _) => SizeUpstreamLabelEditor (grow_only: true);
                Controls.Add (label_editor);
            }

            var text_bounds = RenderManager.GetRenderer<Renderers.TreeViewRenderer> ()!.TextBoundsFor (this, node);

            editing_node = node;
            label_editor.Bounds = DeviceToLogicalUnits (text_bounds);
            label_editor.Text = node.Text;
            SizeUpstreamLabelEditor (grow_only: false);
            label_editor.Visible = true;
            label_editor.SelectAll ();
            label_editor.Focus ();
        }

        // Upstream's label is its text plus 4px, so an empty node's is 4px wide, and the editor took that
        // rectangle as is: a slit nothing typed could be seen in (#729). comctl32 sizes its edit control from
        // the text instead -- two widest characters of room to type into, never under three, clipped to the
        // client area -- and widens it as the text grows (EN_UPDATE), so the editor does the same. The
        // themed look's label already runs to the row's end, so only the upstream look needs it.
        private void SizeUpstreamLabelEditor (bool grow_only)
        {
            if (editing_node is not { } node || label_editor is null || !UsesUpstreamLook || NodeLayout is not null)
                return;

            var label = RenderManager.GetRenderer<Renderers.TreeViewRenderer> ()!.TextBoundsFor (this, node);
            var (font, font_size) = Renderers.TreeViewRenderer.TextFont (this, node);
            var text = label_editor.Text;
            // tmMaxCharWidth, near enough: the widest common glyph.
            var char_width = (int) System.Math.Ceiling (TextMeasurer.MeasureText ("W", font, font_size).Width);
            var text_width = string.IsNullOrEmpty (text) ? 0 : (int) System.Math.Ceiling (TextMeasurer.MeasureText (text, font, font_size).Width);

            var width = System.Math.Max (text_width + 2 * char_width, 3 * char_width);
            width = System.Math.Min (width, DeviceClientRectangle.Right - label.Left + LogicalToDeviceUnits (2));

            var bounds = DeviceToLogicalUnits (new System.Drawing.Rectangle (label.Left, label.Top, System.Math.Max (width, label.Width), label.Height));

            if (grow_only && bounds.Width <= label_editor.Width)
                return;

            label_editor.Bounds = bounds;
        }

        internal void EndLabelEdit (bool commit)
        {
            if (editing_node is null || label_editor is null)
                return;

            // Cleared first: hiding the editor drops its focus, which would otherwise re-enter here.
            var node = editing_node;
            var text = label_editor.Text;

            editing_node = null;
            label_editor.Visible = false;

            // comctl32 sends TVN_ENDLABELEDIT with a null pszText when the edit is cancelled or the text is
            // unchanged, and upstream TreeView.TvnEndLabelEdit passes it straight through, so Enter on an
            // untouched label reports a null Label rather than the node's text (#730).
            var label = commit && !string.Equals (text, node.Text, StringComparison.Ordinal) ? text : null;
            var after = new NodeLabelEditEventArgs (node, label);

            raising_after_label_edit = true;
            try {
                OnAfterLabelEdit (after);
            } finally {
                raising_after_label_edit = false;
            }

            if (commit && !after.CancelEdit && after.Label is { } edited)
                node.Text = edited;

            Invalidate ();

            // A handler that began editing another node keeps its editor focused: taking the focus back to
            // the tree here made the editor's focus loss commit that edit as soon as it opened (#720).
            if (editing_node is null)
                Focus ();
        }

        // ── click-to-edit (#894) ──────────────────────────────────────────────────────────────────
        // comctl32's tree (TV_ButtonDown) starts a label edit from the mouse: a left press on the label of
        // the node that is ALREADY the selection, in a tree that already had the focus, arms a timer of
        // GetDoubleClickTime (IDT_NAME, fNameEditPending), and the edit begins when it fires. The wait is
        // what tells this click from the first half of a double-click, which expands the node instead; a
        // drag, a key, a scroll, a selection change or losing the focus drop it too.
        private Timer? label_edit_timer;
        private TreeNode? label_edit_candidate;     // pressed, not yet released
        private TreeNode? pending_label_edit;       // released, waiting out the double-click time
        private bool focused_by_this_press;

        /// <summary>Whether a click on the selected node's label is waiting out the double-click time
        /// before it begins an edit.</summary>
        internal bool IsLabelEditPending => pending_label_edit is not null;

        private void ArmLabelEdit (MouseEventArgs e)
        {
            var took_focus = focused_by_this_press;
            focused_by_this_press = false;

            CancelPendingLabelEdit ();

            // The second press of a double-click is not a new click on the label. Focused is asked as well
            // as took_focus: a press whose focus change another control's Validating refused never raised
            // GotFocus here, and must not open an editor in a tree that does not have the focus.
            if (!LabelEdit || e.Button != MouseButtons.Left || e.Clicks > 1 || took_focus || !Focused || editing_node is not null)
                return;

            if (GetNodeAt (e.Location) is not { } node || !ReferenceEquals (node, selected_item))
                return;

            // The label only (TVHT_ONITEMLABEL): the glyph, the check box and the image are other targets.
            var device = new Point (LogicalToDeviceUnits (e.Location.X), LogicalToDeviceUnits (e.Location.Y));

            // The themed look's label rectangle can start where the check column does, and a click on the
            // box toggles it without moving the selection, so the box is excluded by name.
            if (CheckBoxes && CheckBounds (node).Contains (device))
                return;

            if (RenderManager.GetRenderer<Renderers.TreeViewRenderer> ()!.TextBoundsFor (this, node).Contains (device))
                label_edit_candidate = node;
        }

        private void StartPendingLabelEdit ()
        {
            if (label_edit_candidate is not { } node)
                return;

            label_edit_candidate = null;
            pending_label_edit = node;

            label_edit_timer ??= new Timer ();
            label_edit_timer.Interval = SystemInformation.DoubleClickTime;
            label_edit_timer.Tick -= OnLabelEditTimerTick;
            label_edit_timer.Tick += OnLabelEditTimerTick;
            label_edit_timer.Stop ();
            label_edit_timer.Start ();
        }

        private void CancelPendingLabelEdit ()
        {
            label_edit_candidate = null;
            pending_label_edit = null;
            label_edit_timer?.Stop ();
        }

        private void OnLabelEditTimerTick (object? sender, EventArgs e) => RaiseLabelEditTimerElapsed ();

        // The double-click time has passed (or a test says so) with nothing to cancel the edit.
        internal void RaiseLabelEditTimerElapsed ()
        {
            var node = pending_label_edit;
            CancelPendingLabelEdit ();

            if (node is null || !LabelEdit || IsDisposed || !Focused || !ReferenceEquals (node.TreeView, this) || !ReferenceEquals (node, selected_item))
                return;

            BeginLabelEdit (node);
        }

        /// <inheritdoc/>
        protected override void OnLostFocus (EventArgs e)
        {
            CancelPendingLabelEdit ();
            base.OnLostFocus (e);
        }

        /// <inheritdoc/>
        /// <remarks>Any key drops a pending click-to-edit, and here rather than only in
        /// <see cref="OnKeyDown"/>: Enter and Escape are taken by the form's accept and cancel buttons in
        /// dialog processing, before a KeyDown is raised.</remarks>
        protected override bool ProcessCmdKey (ref Message msg, Keys keyData)
        {
            CancelPendingLabelEdit ();
            return base.ProcessCmdKey (ref msg, keyData);
        }

        /// <inheritdoc/>
        protected override void Dispose (bool disposing)
        {
            if (disposing) {
                CancelPendingLabelEdit ();
                label_edit_timer?.Dispose ();
                label_edit_timer = null;
            }

            base.Dispose (disposing);
        }

        // Set while AfterLabelEdit runs. Upstream raises it from TVN_ENDLABELEDIT, while comctl32 still has
        // the edit control, so to TreeNode.Realize the tree is still editing then.
        private bool raising_after_label_edit;

        /// <summary>A node was added to this tree. Upstream's TreeNode.Realize, when the tree has an edit
        /// control, ends that edit and posts TVM_EDITLABEL for the new node, so a node added while a label is
        /// being edited -- or from AfterLabelEdit, the usual "add another" -- is the one edited next (#720).</summary>
        internal void OnNodeInserted (TreeNode node)
        {
            if (editing_node is null && !raising_after_label_edit)
                return;

            EndLabelEdit (commit: true);

            // Posted, as upstream posts it: the edit starts once the code adding the node has returned. A
            // handler that already called BeginEdit on the node keeps that edit rather than having it ended
            // and begun again.
            Backends.Platform.Backend.Post (() => {
                if (LabelEdit && !IsDisposed && ReferenceEquals (node.TreeView, this) && !ReferenceEquals (editing_node, node))
                    BeginLabelEdit (node);
            });
        }

        /// <summary>WinForms compatibility: raised when the user clicks a node with the mouse.</summary>
        public event TreeNodeMouseClickEventHandler? NodeMouseClick;

        /// <summary>WinForms compatibility: raised when the user double-clicks a node with the mouse.</summary>
        public event TreeNodeMouseClickEventHandler? NodeMouseDoubleClick;

        /// <summary>WinForms compatibility: raised when the mouse enters a node.</summary>
        public event EventHandler<TreeNodeMouseHoverEventArgs>? NodeMouseHover;

        /// <inheritdoc/>
        /// <remarks>The rested pointer names a node: NodeMouseHover, once for each node the pointer
        /// rests on, while MouseHover itself is raised once per visit -- as upstream does (TreeView.cs,
        /// OnMouseHover: _prevHoveredNode, _hoveredAlready, ResetMouseEventArgs). Hover used to be armed
        /// once per visit, so moving on to another node raised nothing (#736).</remarks>
        protected override void OnMouseHover (EventArgs e)
        {
            try {
                if (GetNodeAt (LastMousePosition) is { } node && !ReferenceEquals (node, prev_hovered_node)) {
                    prev_hovered_node = node;
                    NodeMouseHover?.Invoke (this, new TreeNodeMouseHoverEventArgs (node));
                }

                if (!hovered_already) {
                    hovered_already = true;
                    base.OnMouseHover (e);
                }
            } finally {
                // Keep tracking: the next rest after a move asks again which node is under the pointer.
                // In a finally because a handler that throws -- reported through ThreadException and
                // swallowed -- otherwise left hover un-armed, so NodeMouseHover went quiet until the
                // pointer left the tree and came back (#755). Upstream's re-arm is per message, so
                // one failing handler never stops the next.
                ResetMouseEventArgs ();
            }
        }

        // The node NodeMouseHover last named, and whether MouseHover has been raised, this visit.
        // Both reset when the pointer leaves (upstream: WM_MOUSELEAVE / OnMouseLeave).
        private TreeNode? prev_hovered_node;
        private bool hovered_already;

        /// <summary>Raised when the user begins dragging a node.</summary>
        /// <remarks>Real as of W6 mechanisms: raised once per press when the pointer moves past
        /// <see cref="SystemInformation.DragSize"/> with a button held over a node.</remarks>
        public event EventHandler<ItemDragEventArgs>? ItemDrag;

        /// <summary>Raises the <see cref="ItemDrag"/> event.</summary>
        protected virtual void OnItemDrag (ItemDragEventArgs e) => ItemDrag?.Invoke (this, e);

        // ItemDrag (W6 mechanisms): the pressed node, and whether this press has already announced.
        private TreeNode? drag_candidate;
        private Point drag_origin;
        private bool item_drag_raised;

        // The native tree view takes focus on a right press too (WM_RBUTTONDOWN), so a
        // context menu opened on it acts on it (CTL-26; see Control.TakesFocusOnPress).
        internal override bool TakesFocusOnPress (MouseButtons button)
            => button is MouseButtons.Left or MouseButtons.Right;

        // Whether gaining the focus with nothing selected selects the node at the top of the view, as
        // upstream's tree does. A derived tree that leaves the selection alone (Telerik's) says no.
        internal virtual bool SelectsTopNodeOnFocus => true;

        /// <inheritdoc/>
        /// <remarks>A tree that gains the focus with no node selected selects the node at the top of its
        /// view first, as upstream's does (measured: <see cref="BeforeSelect"/> and <see cref="AfterSelect"/>
        /// with <see cref="TreeViewAction.Unknown"/>, before <see cref="Control.GotFocus"/>). A mouse press
        /// that focuses the tree selects the pressed node instead.</remarks>
        protected override void OnGotFocus (EventArgs e)
        {
            if (SelectsTopNodeOnFocus && !FocusingByPress && SelectedNode is null && GetVisibleItems (skipOffscreen: true).FirstOrDefault () is { } top)
                SelectItem (top, TreeViewAction.Unknown);

            // A press that brings the focus here only selects; it never begins a label edit (#894).
            if (FocusingByPress)
                focused_by_this_press = true;

            base.OnGotFocus (e);
        }

        /// <inheritdoc/>
        protected override void OnMouseDown (MouseEventArgs e)
        {
            // Ahead of the MouseDown handlers: one that selects the pressed node (the usual right-click
            // pattern, also written for the left button) would otherwise make it look already selected.
            // The selection change it makes then drops what was armed here.
            ArmLabelEdit (e);

            base.OnMouseDown (e);

            drag_candidate = GetNodeAt (e.Location);
            drag_origin = e.Location;
            item_drag_raised = false;
        }

        /// <inheritdoc/>
        protected override void OnMouseUp (MouseEventArgs e)
        {
            base.OnMouseUp (e);

            // A press that turned into a drag is not a click on the label.
            if (item_drag_raised)
                CancelPendingLabelEdit ();
            else
                StartPendingLabelEdit ();

            drag_candidate = null;
            item_drag_raised = false;
        }

        private void TrackItemDrag (MouseEventArgs e)
        {
            if (drag_candidate is null || item_drag_raised || e.Button == MouseButtons.None)
                return;

            var threshold = SystemInformation.DragSize;

            if (Math.Abs (e.X - drag_origin.X) <= threshold.Width && Math.Abs (e.Y - drag_origin.Y) <= threshold.Height)
                return;

            item_drag_raised = true;
            OnItemDrag (new ItemDragEventArgs (e.Button, drag_candidate));
        }

        /// <summary>Gets or sets whether check boxes appear next to tree items.</summary>
        /// <remarks>Takes effect at once on a tree already shown, as upstream's does: its setter
        /// re-creates the handle with the new <c>TVS_CHECKBOXES</c> style (dotnet/winforms TreeView.cs).
        /// This was a plain auto-property, so a painted tree kept its old look -- boxes stayed hidden
        /// after turning it on, or stale after turning it off -- until something else repainted it (#741).</remarks>
        public bool CheckBoxes {
            get => check_boxes;
            set {
                if (check_boxes == value)
                    return;

                check_boxes = value;

                // The check column shifts every node's image and label, so the whole tree repaints.
                Invalidate ();
            }
        }

        private bool check_boxes;

        /// <summary>Gets or sets whether clicking a tree node selects the full row. Stub in Majorsilence.Forms.</summary>
        public bool FullRowSelect { get; set; }

        /// <summary>Gets or sets whether selections remain highlighted when the control loses focus. Stub in Majorsilence.Forms.</summary>
        public bool HideSelection { get; set; } = true;

        /// <summary>Gets or sets the height of each tree node row in pixels.</summary>
        /// <remarks>Drives the row height when set to a positive value (<c>LST-26</c>): it was stored
        /// and the renderer measured every row from the node's own preferred size, so taller rows for
        /// touch were silently ignored -- and <c>VisibleCount</c> divided by this while the drawing
        /// divided by the measured height, so the two disagreed.
        /// In an app that chose its font with <c>Application.SetDefaultFont</c>, an unset ItemHeight is
        /// upstream's: see <see cref="UpstreamItemHeight"/>.</remarks>
        public int ItemHeight {
            get => !item_height_set && SizesItemHeightToFont ? UpstreamItemHeight : item_height;
            set {
                item_height = value;
                item_height_set = true;
            }
        }

        private int item_height = 20;
        private bool item_height_set;

        // Whether an unset ItemHeight is upstream's, sized to the font. A derived tree whose rows keep their
        // own default height whatever the font (Telerik's) says no.
        internal virtual bool SizesItemHeightToFont => ControlPaint.UsesUpstreamGlyphs;

        /// <summary>
        /// The row height upstream's tree gives an unset ItemHeight: the font's GDI line height plus 2, or
        /// the ImageList's image height when that is taller, rounded up to an even number. Measured on
        /// WinForms: 22 for Microsoft Sans Serif 12pt, 18 for Segoe UI 9pt and Arial 10pt, 16 for Tahoma
        /// 8.25pt, and 22 for Segoe UI 9pt with 21px images.
        /// </summary>
        internal int UpstreamItemHeight {
            get {
                var height = System.Math.Max (TextLineHeight.Of (Font) + 2, ImageList?.ImageSize.Height ?? 0);
                return height % 2 == 0 ? height : height + 1;
            }
        }

        /// <summary>The logical pixel size the tree draws and measures its nodes' text at, when a node has no
        /// <see cref="TreeNode.NodeFont"/>. A ported app draws at the tree's own font size, as upstream does;
        /// otherwise a font set on the tree (or reaching it from a parent or a theme rule) wins, and only an
        /// unset one draws at the theme's size. That last case was every case outside a ported app, so
        /// setting <c>tree.Font</c> changed the face but not the size (#723).</summary>
        internal int TextFontSize
            => ControlPaint.UsesUpstreamGlyphs ? (int) System.Math.Round (Font.PixelSize)
             : TryGetEffectiveFontSize () ?? Theme.FontSize;

        /// <summary>The logical row height this tree fixes for every node, or null when each row is
        /// measured from its node. A ported app (one that chose its font) always has one, upstream's
        /// unless ItemHeight was set; otherwise a set ItemHeight other than the default 20 does.</summary>
        /// <remarks>Upstream's tree draws an odd ItemHeight above 1 a pixel shorter, as the native control rounds
        /// it down to even, while ItemHeight reads back what was set. Measured on WinForms: 19 is drawn 18, 21 20,
        /// 25 24 and 3 2; 1 stays 1.</remarks>
        internal virtual int? FixedItemHeight
            => ControlPaint.UsesUpstreamGlyphs ? item_height_set && item_height > 0 ? (item_height > 1 ? item_height & ~1 : item_height) : UpstreamItemHeight
             : item_height > 0 && item_height != 20 ? item_height
             : null;

        /// <summary>Gets or sets whether in-place label editing is enabled.</summary>
        /// <remarks>Read as of W6 mechanisms: <see cref="TreeNode.BeginEdit"/>, F2 on the selected node, and
        /// a click on the label of the node that is already selected (in a tree that already has the focus;
        /// the edit begins once <see cref="SystemInformation.DoubleClickTime"/> has passed without a second
        /// click) open an editor over the label, asking <see cref="BeforeLabelEdit"/> first and reporting
        /// through <see cref="AfterLabelEdit"/>.</remarks>
        public bool LabelEdit { get; set; }

        /// <summary>Gets or sets the separator character used in node paths.</summary>
        public string PathSeparator { get; set; } = "\\";

        /// <summary>Gets or sets whether lines are drawn between tree nodes.</summary>
        /// <remarks>Honoured by <see cref="Renderers.TreeViewRenderer.RenderLines"/>.</remarks>
        public bool ShowLines { get; set; } = true;

        /// <summary>Gets or sets whether expand/collapse buttons are shown. Stub in Majorsilence.Forms.</summary>
        /// <remarks>The same knob as <see cref="ShowDropdownGlyph"/>, which is this library's own name
        /// for it -- they were separate properties for one piece of state, so a designer setting the
        /// WinForms one changed nothing (<c>LST-26</c>).</remarks>
        public bool ShowPlusMinus {
            get => ShowDropdownGlyph;
            set => ShowDropdownGlyph = value;
        }

        /// <summary>Gets or sets whether root-level tree lines are drawn.</summary>
        /// <remarks>Suppresses the lines at root level. Unlike upstream it does not also hide the root
        /// glyphs or re-indent the children; see <c>LST-61</c>.</remarks>
        public bool ShowRootLines { get; set; } = true;

        /// <summary>Gets or sets the ImageList for tree item images.</summary>
        public ImageList? ImageList { get; set; }

        /// <summary>Gets or sets the default image index for items.</summary>
        /// <remarks>As upstream's: -1 without an <see cref="ImageList"/>; with one, 0 until set, and an index
        /// past the last image reads as the last. Measured on WinForms, a tree given an ImageList and no
        /// indices shows its first image on every node, selected or not; it was -1 here, so such a tree
        /// showed no images at all.</remarks>
        public int ImageIndex {
            get => ListIndex (image_index);
            set => image_index = value;
        }

        /// <summary>Gets or sets the image index shown for selected items.</summary>
        /// <remarks>Read as <see cref="ImageIndex"/> is: 0 until set when there is an ImageList.</remarks>
        public int SelectedImageIndex {
            get => ListIndex (selected_image_index);
            set => selected_image_index = value;
        }

        private int image_index;
        private int selected_image_index;

        private int ListIndex (int index)
            => ImageList is not { } images ? -1
             : index >= images.Images.Count ? System.Math.Max (0, images.Images.Count - 1)
             : index;

        /// <summary>Gets or sets whether nodes are highlighted when the mouse pointer hovers over them. Stub in Majorsilence.Forms.</summary>
        public bool HotTracking { get; set; }

        /// <summary>Gets or sets the ImageList used for state images. Stub in Majorsilence.Forms.</summary>
        public ImageList? StateImageList { get; set; }

        /// <summary>Gets or sets the indentation width in pixels for child items.</summary>
        public int Indent { get; set; } = 19;

        /// <summary>Returns the tree node at the specified client coordinates, or null if none.</summary>
        public TreeNode? GetNodeAt (int x, int y) => GetNodeAt (new System.Drawing.Point (x, y));

        /// <summary>Returns the tree node at the specified client point, or null if none.</summary>
        /// <remarks>
        /// The same answer the control itself uses (finding <c>LST-21</c>). It used to walk a
        /// <c>Stack</c>-based traversal that yielded siblings in REVERSE order and compare against
        /// rectangles synthesised from the stored <see cref="ItemHeight"/>, ignoring the scroll
        /// position and the client origin -- so <c>tree.GetNodeAt (e.X, e.Y)</c> in a MouseDown
        /// handler (the canonical right-click-select and drag-drop pattern) returned a different node
        /// from the one the tree had just selected on that very click.
        /// </remarks>
        public TreeNode? GetNodeAt (System.Drawing.Point pt)
        {
            // A caller can hit-test before the first paint, when the laid-out list is still empty.
            if (_layoutItems.Count == 0)
                LayoutItems ();

            return GetItemAtLocation (pt);
        }

        /// <summary>Gets or sets the selected tree node, or null when nothing is selected.</summary>
        /// <remarks>
        /// Null-correct as of W5.9 (finding <c>LST-05</c>, P0). This used to return
        /// <see cref="SelectedItem"/> unfiltered, and that is seeded with the hidden synthetic root --
        /// so with nothing selected it handed back a non-null node whose <c>Text</c> was <c>""</c> and
        /// whose <c>Nodes</c> were the tree's own top-level nodes. Every
        /// <c>if (tree.SelectedNode == null) return;</c> guard failed to fire, callers read
        /// <c>SelectedNode.Tag</c> (null) and carried on, and <c>SelectedNode.Nodes.Add (...)</c> added
        /// a top-level node. Assigning null was ignored outright, so the standard way to clear a
        /// selection did nothing.
        /// </remarks>
        public TreeNode? SelectedNode {
            get => selected_item == root_item || selected_item.TreeView != this ? null : selected_item;
            set {
                if (value is null) {
                    ClearSelectedNode ();
                    return;
                }

                SelectedItem = value;
            }
        }

        // Back to the synthetic root, which is this control's representation of "nothing selected".
        // No AfterSelect: upstream's TVN_SELCHANGED with a null handle skips OnAfterSelect too.
        internal void ClearSelectedNode ()
        {
            if (selected_item == root_item)
                return;

            selected_item = root_item;
            CancelPendingLabelEdit ();
            Invalidate ();
        }

        /// <summary>Gets the root tree nodes (WinForms compatibility alias for Items).</summary>
        public TreeViewItemCollection Nodes => Items;

        /// <summary>Gets or sets the first fully visible node in the tree.</summary>
        /// <remarks>
        /// The node at the scroll position, as upstream's <c>TVGN_FIRSTVISIBLE</c> answers, and settable,
        /// which scrolls the tree so the node is at the top -- or as near it as the end of the tree
        /// allows. It returned the first root node whatever the scroll, and the setter was empty, so
        /// saving and restoring a tree's scroll position through it did nothing (<c>LST-42</c>). A node
        /// of another tree, or null, is ignored.
        /// </remarks>
        public TreeNode? TopNode {
            get => GetVisibleItems (skipOffscreen: true).FirstOrDefault ();
            set {
                if (value is null || !ReferenceEquals (value.TreeView, this))
                    return;

                for (var parent = value.ParentOrRoot; parent is not null && parent != root_item; parent = parent.ParentOrRoot)
                    parent.Expand ();

                var index = GetVisibleItems ().ToList ().IndexOf (value);

                if (index < 0)
                    return;

                // The bar's range has to reflect the expansion above before the clamp means anything.
                UpdateVerticalScrollBar ();

                if (!vscrollbar.Visible)
                    return;

                var target = MathCompat.Clamp (index, vscrollbar.Minimum, vscrollbar.EffectiveMaximum);
                _scrollOffsetPx = 0;
                vscrollbar.Value = target;
                top_index = target;
                Invalidate ();
            }
        }

        // Whether the node has a row at least partly inside the client area at the current scroll,
        // which is what upstream's TreeNode.IsVisible asks of TVM_GETITEMRECT.
        internal bool IsNodeOnScreen (TreeNode node)
        {
            var index = GetVisibleItems ().ToList ().IndexOf (node);

            if (index < top_index)
                return false;

            var row_top = (index - top_index) * ScaledItemHeight - (int) System.Math.Round (_scrollOffsetPx);

            return row_top < DeviceClientRectangle.Height;
        }

        /// <summary>Gets or sets the object used to sort tree nodes. Stub in Majorsilence.Forms.</summary>
        public System.Collections.IComparer? TreeViewNodeSorter {
            get => node_sorter;
            set {
                if (ReferenceEquals (node_sorter, value))
                    return;

                node_sorter = value;
                Sort ();
            }
        }

        private System.Collections.IComparer? node_sorter;

        /// <summary>Sorts all nodes in the tree using the default string comparison. Stub in Majorsilence.Forms.</summary>
        /// <summary>Sorts every level of the tree, by <see cref="TreeViewNodeSorter"/> if one is set,
        /// else by node text.</summary>
        /// <remarks>
        /// Real as of W5.9 (<c>LST-11</c>). It was an empty method and <see cref="Sorted"/> was a
        /// stored flag, so a folder or category tree appeared in load order however the designer had
        /// set it up, and the canonical <c>TreeViewNodeSorter = comparer; Sort ();</c> pair did
        /// nothing.
        /// </remarks>
        public void Sort () => SortNodes (root_item);

        private void SortNodes (TreeNode parent)
        {
            var comparer = node_sorter ?? (Sorted ? TextComparer.Instance : null);

            if (comparer is null)
                return;

            SortLevel (parent, comparer);

            foreach (var child in parent.Items)
                SortNodes (child);

            Invalidate ();
        }

        // Re-inserting rather than sorting in place: the collection maintains each node's Parent as
        // items move, and OrderBy is a stable sort where List.Sort is not -- two nodes comparing equal
        // must not swap on every re-sort.
        private static void SortLevel (TreeNode parent, System.Collections.IComparer comparer)
        {
            if (parent.Items.Count < 2)
                return;

            var ordered = parent.Items.OrderBy (n => n, new ComparerAdapter (comparer)).ToList ();

            // Remove-then-insert rather than a Move the collection does not have: RemoveItem clears
            // each node's Parent and InsertItem restores it, so the nodes stay correctly owned.
            for (var i = 0; i < ordered.Count; i++) {
                var current = parent.Items.IndexOf (ordered[i]);

                if (current == i)
                    continue;

                parent.Items.RemoveAt (current);
                parent.Items.Insert (i, ordered[i]);
            }
        }

        private sealed class ComparerAdapter : IComparer<TreeNode>
        {
            private readonly System.Collections.IComparer inner;

            internal ComparerAdapter (System.Collections.IComparer inner) => this.inner = inner;

            public int Compare (TreeNode? x, TreeNode? y) => inner.Compare (x, y);
        }

        private sealed class TextComparer : System.Collections.IComparer
        {
            internal static readonly TextComparer Instance = new TextComparer ();

            public int Compare (object? x, object? y)
                => string.Compare ((x as TreeNode)?.Text, (y as TreeNode)?.Text, StringComparison.CurrentCulture);
        }

        /// <summary>Returns the number of tree nodes in the collection, optionally including subnodes.</summary>
        public int GetNodeCount (bool includeSubTrees)
        {
            if (!includeSubTrees) return Items.Count;
            var count = 0;
            CountNodes (Items, ref count);
            return count;
        }

        private static void CountNodes (TreeViewItemCollection items, ref int count)
        {
            count += items.Count;
            foreach (var item in items)
                CountNodes (item.Items, ref count);
        }

        /// <summary>Expands all tree nodes.</summary>
        public void ExpandAll ()
        {
            foreach (var item in Items)
                ExpandRecursive (item);

            Invalidate ();
        }

        /// <summary>Collapses all tree nodes.</summary>
        public void CollapseAll ()
        {
            foreach (var item in Items)
                CollapseRecursive (item);

            Invalidate ();
        }

        private static void ExpandRecursive (TreeNode item)
        {
            item.Expand ();

            foreach (var child in item.Items)
                ExpandRecursive (child);
        }

        private static void CollapseRecursive (TreeNode item)
        {
            foreach (var child in item.Items)
                CollapseRecursive (child);

            item.Collapse ();
        }

        /// <summary>Gets the item with the specified full path, or null if not found.</summary>
        public TreeNode? FindNodeByFullPath (string fullPath)
        {
            foreach (var item in Items) {
                var found = FindNodeByFullPathRecursive (item, fullPath);

                if (found != null)
                    return found;
            }

            return null;
        }

        private static TreeNode? FindNodeByFullPathRecursive (TreeNode item, string fullPath)
        {
            if (item.FullPath == fullPath)
                return item;

            foreach (var child in item.Items) {
                var found = FindNodeByFullPathRecursive (child, fullPath);

                if (found != null)
                    return found;
            }

            return null;
        }

        // The items laid out by the most recent LayoutItems() call.
        // Exposed internally so the renderer can use it without a separate tree traversal.
        internal IReadOnlyList<TreeNode> LayoutedItems => _layoutItems;

        // Runs a layout pass on all visible TreeViewItems.
        // Single tree traversal: simultaneously counts all visible items (for the scrollbar) and
        // collects the items on the current page (for layout and rendering).
        // Internal, not private: GetNodeAt has to be able to lay out before the first paint, and a
        // test asserting node bounds needs the same.
        internal List<TreeNode> LayoutItems ()
        {
            _layoutItems.Clear ();

            int totalVisible = 0;    // all visible nodes excluding root
            var extent = 0;          // the widest visible node, for the horizontal scrollbar
            var measure = ContentExtentMeasure ();

            foreach (var item in root_item.GetVisibleItems ()) {
                if (totalVisible == 0) { totalVisible++; continue; }  // skip the synthetic root

                // Items below the scroll offset are still counted but not added to the page.
                if (totalVisible > top_index)
                    _layoutItems.Add (item);

                extent = System.Math.Max (extent, measure (item));
                totalVisible++;
            }

            UpdateScrollBars (totalVisible - 1, extent);  // -1 to exclude root

            var client_rect = DeviceClientRectangle;

            if (vscrollbar.Visible)
                client_rect.Width -= (client_rect.Width - vscrollbar.ScaledLeft + 1);

            ApplyHorizontalScroll (ref client_rect, extent);

            // Push the whole stack up by the sub-row scroll offset; item[top_index] is then partly
            // clipped at the top and one extra row peeks in at the bottom (drawn by TreeViewRenderer).
            client_rect.Y -= (int) System.Math.Round (_scrollOffsetPx);

            StackLayoutEngine.VerticalExpand.Layout (client_rect, _layoutItems.Cast<ILayoutable> ());

            return _layoutItems;
        }

        // Called from TreeNode.Collapse, so a programmatic collapse is announced like a clicked one.
        internal bool RaiseBeforeCollapse (TreeNode node)
            => OnBeforeCollapse (new TreeViewCancelEventArgs (node, false, TreeViewAction.Collapse));

        internal void RaiseAfterExpandCollapse (TreeNode node, bool expanded)
        {
            if (expanded)
                AfterExpand?.Invoke (this, new TreeViewEventArgs (node, TreeViewAction.Expand));
            else
                AfterCollapse?.Invoke (this, new TreeViewEventArgs (node, TreeViewAction.Collapse));
        }

        /// <summary>
        /// Raises the <see cref="BeforeExpand"/> event.
        /// </summary>
        /// <param name="node">The node about to expand.</param>
        /// <returns><see langword="true"/> if expansion should proceed; <see langword="false"/> if a handler cancelled it.</returns>
        public bool OnBeforeExpand (TreeNode node)
        {
            if (node is not TreeNode treeNode)
                return true;
            var e = new TreeViewCancelEventArgs (treeNode, false, TreeViewAction.Expand);
            BeforeExpand?.Invoke (this, e);
            return !e.Cancel;
        }

        // The node under the pointer, for HotTracking's hot colour (W6).
        internal TreeNode? HotNode { get; private set; }

        /// <inheritdoc/>
        protected override void OnMouseMove (MouseEventArgs e)
        {
            base.OnMouseMove (e);
            TrackItemDrag (e);
            SetHotNode (HotTracking ? GetNodeAt (e.Location) : null);
        }

        /// <inheritdoc/>
        protected override void OnMouseLeave (EventArgs e)
        {
            prev_hovered_node = null;
            hovered_already = false;
            base.OnMouseLeave (e);
            SetHotNode (null);
        }

        private void SetHotNode (TreeNode? node)
        {
            if (ReferenceEquals (HotNode, node))
                return;

            HotNode = node;
            Invalidate ();
        }

        /// <inheritdoc/>
        protected override void OnMouseClick (MouseEventArgs e)
        {
            var item = GetItemAtLocation (e.Location);

            // If an item wasn't clicked, let the base run and nothing else
            if (item is null) {
                base.OnMouseClick (e);
                return;
            }

            // Any button reports the click, before the context-menu shortcut takes over: the standard
            // `NodeMouseClick += (s, e) => { if (e.Button == Right) { tree.SelectedNode = e.Node;
            // menu.Show (...); } }` never ran, because the right button returned above the only raise
            // (finding LST-22). Right-click deliberately does not change the selection -- upstream's
            // does not either -- so the handler above is what decides whether it should.
            if (e.Button == MouseButtons.Right) {
                OnNodeMouseClick (new TreeNodeMouseClickEventArgs (item, e.Button, e.Clicks, e.X, e.Y));

                if (item.ContextMenu != null) {
                    item.ContextMenu.Show (this, e.Location);   // client coordinates now: see TSM-03
                    return;
                }

                // Otherwise let the base handle any right-click
                base.OnMouseClick (e);
                return;
            }

            base.OnMouseClick (e);

            // The check box is its own hit target, ahead of the glyph and the label: clicking it
            // toggles and does not move the selection (LST-24).
            if (CheckBoxes) {
                var device = new Point (LogicalToDeviceUnits (e.Location.X), LogicalToDeviceUnits (e.Location.Y));

                if (CheckBounds (item).Contains (device)) {
                    item.SetChecked (!item.Checked, TreeViewAction.ByMouse);
                    return;
                }
            }

            var element = item.GetElementAtLocation (e.Location);

            if (element == TreeNode.TreeViewItemElement.Glyph) {
                var was_expanded = item.Expanded;
                if (!was_expanded && !OnBeforeExpand (item))
                    return;
                item.Expanded = !item.Expanded;
                RaiseExpandCollapseEvents (item, was_expanded);
            } else {
                SelectItem (item, TreeViewAction.ByMouse);
                OnNodeMouseClick (new TreeNodeMouseClickEventArgs (item, e.Button, e.Clicks, e.X, e.Y));
            }
        }

        /// <summary>Raises the <see cref="NodeMouseClick"/> event.</summary>
        protected virtual void OnNodeMouseClick (TreeNodeMouseClickEventArgs e) => NodeMouseClick?.Invoke (this, e);

        /// <summary>The width the check box column takes, in device pixels; zero when hidden.</summary>
        internal int ScaledCheckWidth => !CheckBoxes ? 0 : LogicalToDeviceUnits (UsesUpstreamLook ? UpstreamCheckWidth : CheckGlyphSize + 4);

        private const int CheckGlyphSize = 13;

        /// <summary>The check box rectangle for a node, in device pixels.</summary>
        internal System.Drawing.Rectangle CheckBounds (TreeNode node)
        {
            if (!CheckBoxes)
                return System.Drawing.Rectangle.Empty;

            var size = LogicalToDeviceUnits (CheckGlyphSize);
            var left = CheckColumnLeft (node);

            return new System.Drawing.Rectangle (left, node.DeviceBounds.Top + System.Math.Max (0, (node.DeviceBounds.Height - size) / 2), size, size);
        }

        // The check box sits after the indent and the glyph, before the image -- which is where
        // upstream's state image goes.
        internal int CheckColumnLeft (TreeNode node)
        {
            if (NodeLayout is { } layout)
                return layout.ContentLeft (node);

            if (UsesUpstreamLook)
                return UpstreamContentLeft (node);

            var indent = node.DeviceBounds.Left + node.IndentLevel * LogicalToDeviceUnits (Indent) + 2;

            return ShowPlusMinus ? indent + LogicalToDeviceUnits (CheckGlyphSize) : indent;
        }

        private void RaiseExpandCollapseEvents (TreeNode item, bool wasExpanded)
        {
            // TreeViewEventArgs.Node is TreeNode-typed for WinForms compat; skip for plain items.
            if (item is not TreeNode node)
                return;

            if (node.Expanded && !wasExpanded)
                AfterExpand?.Invoke (this, new TreeViewEventArgs (node, TreeViewAction.Expand));
            else if (!node.Expanded && wasExpanded)
                AfterCollapse?.Invoke (this, new TreeViewEventArgs (node, TreeViewAction.Collapse));
        }

        /// <inheritdoc/>
        protected override void OnDoubleClick (MouseEventArgs e)
        {
            // A double-click expands or collapses; it is never the click that edits the label (#894).
            CancelPendingLabelEdit ();
            base.OnDoubleClick (e);

            if (!e.Button.HasFlag (MouseButtons.Left))
                return;

            var item = GetItemAtLocation (e.Location);

            if (item is null)
                return;

            // Fire for every double-clicked node, independent of the expand/collapse glyph branch below
            // (mirrors the NodeMouseClick raise in OnClick).
            NodeMouseDoubleClick?.Invoke (this, new TreeNodeMouseClickEventArgs (item, e.Button, e.Clicks, e.X, e.Y));

            var element = item.GetElementAtLocation (e.Location);

            if (element != TreeNode.TreeViewItemElement.Glyph) {
                var was_expanded = item.Expanded;
                item.Expanded = !item.Expanded;
                RaiseExpandCollapseEvents (item, was_expanded);
            }
        }

        /// <summary>
        ///  Raises the <see cref='DrawNode'/> event from the renderer's paint pass.
        /// </summary>
        /// <remarks>
        /// Takes this library's <see cref="TreeViewDrawEventArgs"/> (which carries the Skia canvas the
        /// renderer is already painting into) and translates it into the WinForms-shaped
        /// <see cref="DrawTreeNodeEventArgs"/> that <see cref="OnDrawNode(DrawTreeNodeEventArgs)"/> -- the
        /// actual WinForms-shaped override point -- takes. <c>DrawDefault</c> is copied back afterwards,
        /// so a handler that sets it still suppresses the default painting -- that flag is the entire
        /// point of the event, and losing it would make every owner-draw handler double-paint. Named
        /// distinctly from <c>OnDrawNode</c> itself (which upstream WinForms declares as
        /// <c>protected virtual void OnDrawNode(DrawTreeNodeEventArgs e)</c>) so a ported control's own
        /// override of that real hook is reachable, rather than being shadowed by a same-named method
        /// taking this library's internal, Skia-carrying args type.
        /// </remarks>
        /// <summary>
        /// Called by the renderer for each node, before it is drawn, so a subclass can apply node-level
        /// formatting (data-driven colours, a per-row font). Default no-op.
        /// </summary>
        /// <param name="item">The node about to be painted.</param>
        /// <remarks>
        /// Deliberately separate from <see cref="RaiseDrawNode"/>, which only runs in the two
        /// <see cref="TreeViewDrawMode"/> owner-draw modes: a formatting hook has to run on every
        /// ordinary paint or it is not a formatting hook. Mirrors
        /// <c>DataGridView.RaiseRowFormatting</c>, which exists for exactly this reason.
        /// </remarks>
        protected internal virtual void RaiseNodeFormatting (TreeNode item) { }

        /// <inheritdoc cref="OnDrawNode"/>
        protected internal virtual void RaiseDrawNode (TreeViewDrawEventArgs e)
        {
            Guard.ThrowIfNull (e);

            var state = TreeNodeStates.Default;

            if (e.Item == SelectedItem)
                state |= TreeNodeStates.Selected;

            if (Focused && e.Item == SelectedItem)
                state |= TreeNodeStates.Focused;

            if (!Enabled)
                state |= TreeNodeStates.Grayed;

            var args = new DrawTreeNodeEventArgs (e.Graphics, e.Item, e.Item.DeviceBounds, state) {
                DrawDefault = e.DrawDefault,
                TreeView = this,
                Render = e.Render,
                Scaling = e.Scaling,
            };

            OnDrawNode (args);

            e.DrawDefault = args.DrawDefault;
        }

        /// <summary>Raises the <see cref="DrawNode"/> event. The real WinForms owner-draw override point.</summary>
        protected virtual void OnDrawNode (DrawTreeNodeEventArgs e)
        {
            Guard.ThrowIfNull (e);

            if (Events[s_drawNode] is DrawTreeNodeEventHandler handler)
                handler (this, e);
        }

        /// <summary>
        /// Raises the ItemSelected event.
        /// </summary>
        protected virtual void OnItemSelected (EventArgs<TreeNode> e) => OnItemSelected (e, TreeViewAction.Unknown);

        // The action-carrying overload. Kept separate so the public virtual above stays the shape a
        // derived control may already override.
        private void OnItemSelected (EventArgs<TreeNode> e, TreeViewAction action)
        {
            ItemSelected?.Invoke (this, e);

            // TreeViewEventArgs.Node is TreeNode-typed for WinForms compat; skip for plain items.
            if (e.Value is TreeNode node)
                AfterSelect?.Invoke (this, new TreeViewEventArgs (node, action));
        }

        /// <inheritdoc/>
        protected override void OnKeyDown (KeyEventArgs e)
        {
            CancelPendingLabelEdit ();

            // F2 edits the selected node's label when LabelEdit allows it, as upstream (W6 mechanisms).
            if (e.KeyCode == Keys.F2 && LabelEdit && SelectedNode is { } edit_target) {
                BeginLabelEdit (edit_target);
                e.Handled = true;
                return;
            }

            // PERF: Anything using GetVisibleItems () could probably be written more efficiently
            // Down moves down one visible node
            if (e.KeyCode == Keys.Down) {
                var all = GetVisibleItems ().ToList ();
                var index = all.IndexOf (selected_item);

                if (index + 1 < all.Count)
                    SelectItem (all[index + 1], TreeViewAction.ByKeyboard);

                e.Handled = true;
                return;
            }

            // Up moves up one visible node
            if (e.KeyCode == Keys.Up) {
                var all = GetVisibleItems ().ToList ();
                var index = all.IndexOf (selected_item);

                if (index > 0)
                    SelectItem (all[index - 1], TreeViewAction.ByKeyboard);

                e.Handled = true;
                return;
            }

            // End moves to last expanded node
            if (e.KeyCode == Keys.End) {
                var all = GetVisibleItems ().ToList ();

                if (all.Count == 0)
                    return;

                SelectItem (all.Last (), TreeViewAction.ByKeyboard);

                e.Handled = true;
                return;
            }

            // Home moves to first expanded node
            if (e.KeyCode == Keys.Home) {
                var all = GetVisibleItems ().ToList ();

                if (all.Count == 0)
                    return;

                SelectItem (all.First (), TreeViewAction.ByKeyboard);

                e.Handled = true;
                return;
            }

            // PgDown moves down by amount of visible nodes
            if (e.KeyCode == Keys.PageDown) {
                var all = GetVisibleItems ().ToList ();

                if (all.Count == 0)
                    return;

                var index = all.IndexOf (selected_item);
                var new_index = Math.Min (index + VisibleItemCount - 1, all.Count - 1);

                SelectItem (all[new_index], TreeViewAction.ByKeyboard);

                e.Handled = true;
                return;
            }

            // PgUp moves up by amount of visible nodes
            if (e.KeyCode == Keys.PageUp) {
                var all = GetVisibleItems ().ToList ();

                if (all.Count == 0)
                    return;

                var index = all.IndexOf (selected_item);
                var new_index = Math.Max (index - (VisibleItemCount - 1), 0);

                SelectItem (all[new_index], TreeViewAction.ByKeyboard);

                e.Handled = true;
                return;
            }

            // Right expands a collapsed node and keeps it selected; only on a node already expanded does it
            // move to the first child, as upstream does. Both in one press skipped the expanded parent.
            if (e.KeyCode == Keys.Right) {
                if (!selected_item.Expanded)
                    selected_item.Expand ();
                else if (selected_item.HasChildren)
                    SelectItem (selected_item.Items.First (), TreeViewAction.ByKeyboard);

                e.Handled = true;
                return;
            }

            // Left with expanded children collapses children
            if (e.KeyCode == Keys.Left && selected_item.HasChildren && selected_item.Expanded) {
                selected_item.Collapse ();
                e.Handled = true;
                return;
            }

            // Left with no children or collapsed selects parent
            if (e.KeyCode == Keys.Left && !selected_item.Expanded) {
                if (selected_item.ParentOrRoot is TreeNode parent && parent != root_item)
                    SelectItem (parent, TreeViewAction.ByKeyboard);

                e.Handled = true;
                return;
            }

            // First letter toggles between all expanded nodes
            if (char.IsLetterOrDigit ((char)e.KeyCode)) {
                var item = FindString (((char)e.KeyCode).ToString (), selected_item);

                if (item != null) {
                    SelectItem (item, TreeViewAction.ByKeyboard);
                    e.Handled = true;
                    return;
                }
            }

            // Space toggles the selected node's check box, as upstream does (LST-24).
            if (e.KeyCode == Keys.Space && CheckBoxes && SelectedNode is { } selected) {
                selected.SetChecked (!selected.Checked, TreeViewAction.ByKeyboard);
                e.Handled = true;
                return;
            }

            base.OnKeyDown (e);
        }

        /// <inheritdoc/>
        internal override bool HandlesMouseWheel => true;

        /// <inheritdoc/>
        protected override void OnMouseWheel (MouseEventArgs e)
        {
            base.OnMouseWheel (e);
            CancelPendingLabelEdit ();

            if (vscrollbar.Visible)
                vscrollbar.RaiseMouseWheel (e);
        }

        // Fine-grained scroll: how far item[top_index] is pushed up above the client top, in device
        // pixels (0 .. ScaledItemHeight). top_index is the coarse row index and the vscrollbar tracks
        // it; this is the sub-row remainder that lets a touch drag track the finger by the pixel
        // instead of jumping a whole row at a time. Always 0 for wheel / thumb / keyboard scrolling.
        private double _scrollOffsetPx;
        private bool _settingScrollbarFromGesture;

        // See ListBox's identical pair for the full rationale: Invalidate() is what makes NeedsPaint
        // bubble up through ancestors so the back-buffer we already patched in TryFastScrollBlit
        // actually gets re-blitted into the window, but we don't want the *content* re-rendered on
        // top of what we just shifted. _skipNextRepaint tells OnPaint/OnPaintBackground to no-op for
        // exactly the one repaint that our own fast-blit Invalidate() triggers; _invalidatingForFastScroll
        // is how OnInvalidated tells an unrelated Invalidate() (a real content change) apart from that.
        private TouchPan _panX;
        private bool _skipNextRepaint;
        private bool _invalidatingForFastScroll;

        /// <summary>
        /// Pans the visible range on a touch drag/flick, pixel by pixel. TreeView owns its own
        /// vertical scrollbar rather than deriving from <see cref="ScrollableControl"/>, so the
        /// neutral scroll-gesture event (drag, plus the recognizer's decaying inertia deltas after
        /// lift-off) is bridged here. Content follows the finger: dragging up reveals items below.
        /// </summary>
        protected override void OnScrollGesture (ScrollGestureEventArgs e)
        {
            base.OnScrollGesture (e);

            // This control scrolls itself; don't also pan a scrollable ancestor (RaiseScrollGesture).
            if (!e.Claim (hscrollbar.Visible, vscrollbar.Visible))
                return;

            if (e.Delta.X != 0)
                ScrollHorizontallyTo (h_offset - _panX.Take (e.Delta.X * ScaleFactor.Width));

            if (!vscrollbar.Visible || e.Delta.Y == 0)
                return;

            // e.Delta.Y is logical pixels (converted at the WindowBase boundary); scroll in device
            // pixels to line up with ScaledItemHeight and the device-space client rect.
            ScrollByDevicePixels (e.Delta.Y * ScaleFactor.Height);
        }

        // Scrolls by a device-pixel amount, rolling the sub-row offset over into top_index. Matches
        // the gesture-delta sign: a negative delta (upward drag) increases the scroll position.
        private void ScrollByDevicePixels (double deltaPx)
        {
            var itemH = System.Math.Max (1, ScaledItemHeight);
            var maxPosPx = System.Math.Max (0, vscrollbar.EffectiveMaximum) * (double) itemH;

            // Where item[top_index] currently sits relative to the client top, before this delta --
            // the exact pixel shift a fast-blit needs is the difference between this and the same
            // quantity recomputed after the delta, since both use identical rounding to whatever a
            // full LayoutItems()/repaint would have produced.
            var oldRenderOffsetPx = top_index * itemH + (int) System.Math.Round (_scrollOffsetPx);

            var posPx = MathCompat.Clamp (top_index * (double) itemH + _scrollOffsetPx - deltaPx, 0, maxPosPx);

            var newTop = (int) (posPx / itemH);
            _scrollOffsetPx = posPx - newTop * (double) itemH;

            if (newTop != top_index) {
                // Crossing a row changes which nodes are even in _layoutItems (LayoutItems() only
                // keeps the ones from top_index down), so the fast path -- which only shifts existing
                // pixels -- can't handle this case; fall back to a normal full repaint.
                _settingScrollbarFromGesture = true;
                try { vscrollbar.Value = MathCompat.Clamp (newTop, vscrollbar.Minimum, vscrollbar.EffectiveMaximum); }
                finally { _settingScrollbarFromGesture = false; }
                top_index = newTop;
                Invalidate ();
                return;
            }

            var newRenderOffsetPx = top_index * itemH + (int) System.Math.Round (_scrollOffsetPx);
            if (!TryFastScrollBlit (oldRenderOffsetPx - newRenderOffsetPx))
                Invalidate ();
        }

        /// <summary>
        /// Shifts the existing back-buffer by <paramref name="shiftPx"/> device pixels instead of
        /// re-running LayoutItems()'s full StackLayoutEngine pass plus a text/icon re-render for every
        /// visible node -- the expensive part of a TreeView repaint -- when a sub-row scroll delta
        /// hasn't changed which nodes are visible. Only the freshly-exposed strip is actually rendered.
        /// </summary>
        private bool TryFastScrollBlit (int shiftPx)
        {
            if (shiftPx == 0 || (NeedsPaint && !_skipNextRepaint) || BackgroundImage is not null || CurrentStyle.Border.HasRadius)
                return false;
            if (BackBufferPixels is not { } buffer || buffer.Width != ScaledSize.Width || buffer.Height != ScaledSize.Height)
                return false;

            var client = DeviceClientRectangle;
            var contentWidth = client.Width - (vscrollbar.Visible ? vscrollbar.ScaledWidth : 0);
            // The horizontal bar is a child painted into the same buffer: shifting it with the rows
            // would smear it, so the shifted band stops above it.
            var contentHeight = client.Height - ScaledHorizontalScrollBarHeight;
            if (contentWidth <= 0 || contentHeight <= 0 || System.Math.Abs (shiftPx) >= contentHeight)
                return false;

            // Node rectangles must reflect the new scroll position before we render the exposed strip
            // (and before returning, so a click landing before the next real repaint still hit-tests
            // against the right node) -- this is the one part of LayoutItems() that isn't optional here,
            // unlike ListBox where item rectangles are computed on the fly from top_index/_scrollOffsetPx.
            LayoutItems ();

            var contentRect = new Rectangle (client.Left, client.Top, contentWidth, contentHeight);
            using var snapshot = buffer.Copy ();
            if (snapshot is null)
                return false;

            using (var paint = buffer.Open (subpixelText: false)) {
                var canvas = paint.Render;

                canvas.Save ();
                canvas.ClipRect (contentRect);
                canvas.DrawBuffer (snapshot, 0, shiftPx);
                canvas.Restore ();

                var exposed = shiftPx > 0
                    ? new Rectangle (contentRect.Left, contentRect.Top, contentRect.Width, shiftPx)
                    : new Rectangle (contentRect.Left, contentRect.Bottom + shiftPx, contentRect.Width, -shiftPx);

                canvas.Save ();
                canvas.ClipRect (exposed);
                canvas.Clear (GetEffectiveBackgroundColor ());
                var info = new Majorsilence.Forms.Drawing.Rendering.RenderSurfaceInfo (buffer.Width, buffer.Height);
                RenderManager.Render (this, new PaintEventArgs (info, canvas, Scaling));
                canvas.Restore ();
            }

            _invalidatingForFastScroll = true;
            try { Invalidate (); } finally { _invalidatingForFastScroll = false; }
            return true;
        }

        /// <inheritdoc/>
        protected override void OnInvalidated (InvalidateEventArgs e)
        {
            _skipNextRepaint = _invalidatingForFastScroll;
            base.OnInvalidated (e);
        }

        /// <inheritdoc/>
        protected override void OnPaintBackground (PaintEventArgs e)
        {
            if (_skipNextRepaint)
                return;

            if (PaintsUpstreamField) {
                PaintUpstreamField (e);
                return;
            }

            base.OnPaintBackground (e);
        }

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            // Always keep node rectangles in sync, even when the actual drawing below is skipped --
            // LayoutItems() is cheap bookkeeping (rectangle math over the visible nodes), not the
            // render-with-text-and-icons cost this fast path exists to avoid.
            LayoutItems ();

            if (_skipNextRepaint) {
                _skipNextRepaint = false;
                return;
            }

            base.OnPaint (e);

            RenderManager.Render (this, e);
        }

        // The scaled height of each TreeNode.
        internal int ScaledItemHeight
            // A fixed ItemHeight (set, or upstream's in a ported app) wins over the measured one, which is
            // what the property is for (LST-26).
            // The spacing can be negative (Telerik's default overlaps rows by a pixel), but a row is never empty.
            => FixedItemHeight is { } fixed_height
                ? LogicalToDeviceUnits (System.Math.Max (1, fixed_height + ItemSpacing))
                : (root_item.Items.FirstOrDefault () ?? root_item).GetPreferredSize (Size.Empty).Height;

        /// <summary>Extra logical pixels added to every row's height; a derived tree sets it.</summary>
        internal virtual int ItemSpacing => 0;

        /// <summary>How a derived tree lays out and draws its nodes its own way, or null for this tree's.</summary>
        internal virtual TreeNodeLayout? NodeLayout => null;

        // The width, in logical pixels, of the lines joining nodes (Telerik's RadTreeView.LineWidth).
        internal virtual float LineThickness => 1;

        /// <summary>
        /// Gets or sets the currently selected TreeNode.
        /// </summary>
        public TreeNode SelectedItem {
            get => selected_item;
            set => SelectItem (value, TreeViewAction.Unknown);
        }

        // The one place the selection moves, so BeforeSelect can veto it and both events carry the
        // action that actually caused it. AfterSelect used to report ByMouse for everything, keyboard
        // and programmatic included (LST-23).
        internal void SelectItem (TreeNode? value, TreeViewAction action)
        {
            // Don't allow user to unselect items through here; SelectedNode = null is the documented
            // way to clear a selection and goes through ClearSelectedNode.
            if (value is null)
                return;

            var current_selection = selected_item;

            if (current_selection == value)
                return;

            if (!OnBeforeSelect (new TreeViewCancelEventArgs (value, false, action)))
                return;

            selected_item = value;
            CancelPendingLabelEdit ();

            EnsureItemVisible (value);
            Invalidate ();

            OnItemSelected (new EventArgs<TreeNode> (value), action);
        }

        /// <inheritdoc/>
        protected override void SetBoundsCore (int x, int y, int width, int height, BoundsSpecified specified)
        {
            base.SetBoundsCore (x, y, width, height, specified);

            UpdateVerticalScrollBar ();
        }

        /// <summary>
        /// Gets or sets a value indicating the drop down glyph should be shown.
        /// </summary>
        public bool ShowDropdownGlyph {
            get => show_dropdown_glyph;
            set {
                if (show_dropdown_glyph != value) {
                    show_dropdown_glyph = value;
                    Invalidate ();
                }
            }
        }

        /// <summary>
        /// Gets or sets a value indicating item images should be shown.
        /// </summary>
        public bool ShowItemImages {
            get => show_item_images;
            set {
                if (show_item_images != value) {
                    show_item_images = value;
                    Invalidate ();
                }
            }
        }

        /// <summary>Prevents the control from drawing until EndUpdate is called.</summary>
        public new void BeginUpdate () => SuspendLayout ();

        /// <summary>Resumes drawing the control after BeginUpdate.</summary>
        public new void EndUpdate () { ResumeLayout (false); Invalidate (); }

        /// <inheritdoc/>
#if NETSTANDARD2_0
        // netstandard2.0 (the .NET Framework consumer surface) has no covariant-return support, so the
        // override must keep the base ControlStyle return type; the instance is still a
        // TreeViewControlStyle. Callers that need the derived members cast (see TreeViewRenderer).
        public override ControlStyle Style { get; } = new TreeViewControlStyle (DefaultStyle);
#else
        public override TreeViewControlStyle Style { get; } = new TreeViewControlStyle (DefaultStyle);
#endif

        // Determines scrollbar visibility and values using a pre-computed visible child count.
        // Called from LayoutItems() after the single-pass traversal to avoid a second traversal.
        // Test seam: the bar is private, and whether it is SHOWN is the whole question Scrollable
        // decides.
        internal bool VerticalScrollBarVisible => vscrollbar.Visible;

        private void UpdateVerticalScrollBar (int childCount)
        {
            // Scrollable says whether the tree is ALLOWED a bar; the item count says whether it NEEDS
            // one. See the property's remarks -- it is the fifth of this family found dead.
            if (!NeedsVerticalScrollBar (childCount, ScaledHorizontalScrollBarHeight)) {
                vscrollbar.Visible = false;
                top_index = 0;
                _scrollOffsetPx = 0;
                return;
            }

            if (!vscrollbar.Visible)
                vscrollbar.Value = 0;

            vscrollbar.Visible = true;
            // Maximum is the *conceptual last item index* (see ScrollBar.EffectiveMaximum), not the
            // last valid top_index -- with LargeChange set below to the page size, EffectiveMaximum
            // works out to childCount - VisibleItemCount, which is what top_index/ScrollByDevicePixels
            // actually clamp against. Setting Maximum to that directly left the thumb, which is
            // positioned from EffectiveMaximum, reaching the end of the track a whole page early --
            // frozen there for the rest of a long scroll, which read as "the scrollbar doesn't move".
            vscrollbar.Maximum = Math.Max (0, childCount - 1);
            vscrollbar.LargeChange = Math.Max (0, VisibleItemCount);
        }

        // Determines scrollbar visibility and scrollbar values.
        // Used by SetBoundsCore (resize) — traverses the tree to get the count.
        // The horizontal bar is decided alongside, since each bar narrows the room the other measures.
        private void UpdateVerticalScrollBar ()
            => UpdateScrollBars (root_item.GetVisibleChildrenCount (), ScaledContentExtent ());

        // Handles scrollbar scrolling.
        private void VerticalScrollBar_ValueChanged (object? sender, EventArgs e)
        {
            top_index = vscrollbar.Value;

            // Every way of scrolling ends here -- the bar, a wheel over the bar, a touch drag -- and the
            // wheel over the bar never passes through OnMouseWheel.
            CancelPendingLabelEdit ();

            // A thumb drag, wheel notch or programmatic scroll snaps to a whole row; only a touch
            // drag (which sets the value through ScrollByDevicePixels) keeps a sub-row offset.
            if (!_settingScrollbarFromGesture)
                _scrollOffsetPx = 0;

            Invalidate ();
        }

        /// <summary>
        /// Gets or sets a value indicating if TreeNode nodes will be resolved when expanded.
        /// </summary>
        public bool VirtualMode {
            get => virtual_mode;
            set {
                if (virtual_mode != value) {
                    virtual_mode = value;
                    Invalidate ();
                }
            }
        }

        // The number of items that can be shown with the current height. Must use the client area
        // (border excluded), not ScaledHeight (the full control including its border) -- ListBox uses
        // the equivalent ClientRectangle.Height for the same reason: overcounting here understates
        // vscrollbar.Maximum/LargeChange, shrinking the usable scroll range and the thumb's travel.
        // The horizontal bar, when shown, takes its height off the bottom of that area.
        private int VisibleItemCount => (DeviceClientRectangle.Height - ScaledHorizontalScrollBarHeight) / System.Math.Max (1, ScaledItemHeight);

        /// <inheritdoc/>
        public class TreeViewControlStyle : ControlStyle
        {
            /// <inheritdoc/>
            public TreeViewControlStyle (ControlStyle? parent, Action<ControlStyle> setDefaults) : base (parent, setDefaults)
            {
            }

            /// <inheritdoc/>
            public TreeViewControlStyle (ControlStyle parent) : base (parent)
            {
            }

            private System.Drawing.Color? selected_item_background_color;

            /// <summary>Gets or sets the background colour of the selected node, or null to inherit it.</summary>
            public System.Drawing.Color? SelectedItemBackgroundColor { get => selected_item_background_color; set => selected_item_background_color = value?.ToPaintColor (); }

            /// <summary>Gets the selected node's background colour in effect: this style's, its parent's, or the selection style's.</summary>
            public System.Drawing.Color GetSelectedItemBackgroundColor () => SelectedItemBackgroundColor ?? (_parent as TreeViewControlStyle)?.GetSelectedItemBackgroundColor () ?? TreeView.DefaultSelectionStyle.GetBackgroundColor ();
        }
    }
}
