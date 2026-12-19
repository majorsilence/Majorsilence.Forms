using System.Drawing;
using Majorsilence.Forms.Renderers;
using SkiaSharp;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a TreeNode.
    /// </summary>
    public partial class TreeNode : ILayoutable
    {
        private readonly TreeView? tree_view;

        private bool expanded;
        internal TreeViewItemCollection? items;

        /// <summary>
        /// Initializes a new instance of the TreeNode class.
        /// </summary>
        public TreeNode ()
        {
        }

        /// <summary>
        /// Initializes a new instance of the TreeNode class with the specified text.
        /// </summary>
        public TreeNode (string text) : this () => Text = text;

        /// <summary>
        /// Initializes a new instance of the TreeNode class with the specified text and child nodes.
        /// </summary>
        public TreeNode (string text, params TreeNode[] children) : this (text) => Items.AddRange (children);

        /// <summary>
        /// Initializes a new instance with text and the indices of its normal and selected images.
        /// </summary>
        public TreeNode (string text, int imageIndex, int selectedImageIndex) : this (text)
        {
            ImageIndex = imageIndex;
            SelectedImageIndex = selectedImageIndex;
        }

        /// <summary>
        /// Initializes a new instance with text, image indices and child nodes.
        /// </summary>
        public TreeNode (string text, int imageIndex, int selectedImageIndex, TreeNode[] children)
            : this (text, children)
        {
            ImageIndex = imageIndex;
            SelectedImageIndex = selectedImageIndex;
        }

        // This constructor is used by the TreeView to create the root node
        internal TreeNode (TreeView treeView)
        {
            tree_view = treeView;
            // Set the field, not the property: the invisible root is always expanded (the whole
            // visible-node walk hangs off it), including before any child is added -- and Expand ()
            // now returns early for a node with no children.
            expanded = true;
        }

        /// <summary>
        /// Gets the current bounding box of the item, in logical units -- the space the tree's
        /// <see cref="Control.ClientRectangle"/>, <see cref="TreeView.GetNodeAt(int, int)"/> and mouse
        /// events are in.
        /// </summary>
        public Rectangle Bounds => TreeView is { } tree ? tree.DeviceToLogicalUnits (DeviceBounds) : DeviceBounds;

        // The laid-out row in device pixels, which painting and hit-testing work in. The public Bounds
        // returned this, so at a scale of 2 an app's node.Bounds.Contains (e.Location) missed, and a
        // label editor or tooltip placed from it landed twice as far in.
        internal Rectangle DeviceBounds { get; private set; }

        /// <summary>
        /// Hides this item's children.
        /// </summary>
        public void Collapse ()
        {
            // Don't let the root_item be collapsed
            if (!expanded || tree_view is not null)
                return;

            // BeforeCollapse was never raised from anywhere, and AfterCollapse only from a glyph
            // click -- so a programmatic Collapse ()/CollapseAll () announced nothing, and code that
            // frees child nodes in AfterCollapse never ran (LST-23).
            var tree = TreeView;

            if (tree?.RaiseBeforeCollapse (this) == false)
                return;

            expanded = false;
            Invalidate ();

            tree?.RaiseAfterExpandCollapse (this, expanded: false);
        }

        /// <summary>Toggles the expanded/collapsed state of this item.</summary>
        public void Toggle ()
        {
            if (Expanded)
                Collapse ();
            else
                Expand ();
        }

        /// <summary>Begins editing the label of this tree node.</summary>
        /// <remarks>Real as of W6 mechanisms; see <see cref="TreeView.LabelEdit"/>. Throws when the node
        /// is not in a tree or the tree does not allow label editing, as upstream does.</remarks>
        public void BeginEdit ()
        {
            if (TreeView is not { } tree)
                throw new InvalidOperationException ("The node must belong to a TreeView before its label can be edited.");

            tree.BeginLabelEdit (this);
        }

        /// <summary>Ends the editing of the label of this tree node, keeping or discarding the typed text.</summary>
        public void EndEdit (bool cancel)
        {
            if (TreeView is { } tree && ReferenceEquals (tree.EditingNode, this))
                tree.EndLabelEdit (commit: !cancel);
        }

        /// <summary>
        /// Gets or sets a context menu to display when the item is right-clicked.
        /// </summary>
        public ContextMenu? ContextMenu { get; set; }

        /// <summary>
        /// Ensure this item is visible, expanding items and scrolling the view as needed.
        /// </summary>
        public void EnsureVisible ()
        {
            tree_view?.EnsureItemVisible (this);
        }

        /// <summary>
        /// Shows this item's children.
        /// </summary>
        public void Expand ()
        {
            if (expanded)
                return;

            // WinForms raises BeforeExpand only for a node that actually has children to show --
            // a leaf never fires it. Checking (and returning) before OnBeforeExpand also stops a
            // handler that lazily fills a node from running for a node it was never meant to:
            // DialogDatabase in the migrated ReportDesigner wires BeforeExpand to a column-loader
            // that dereferences node.FirstNode, and double-clicking a leaf column node (OnDoubleClick
            // toggles Expanded on whatever was hit, glyph or not) drove it in with FirstNode null --
            // an unhandled NullReferenceException that took the app down.
            // (Items is also what creates the collection, marking that an expand was attempted so the
            // glyph stops being drawn -- keep touching it here.)
            if (Items.Count == 0) {
                Invalidate ();
                return;
            }

            if (TreeView?.OnBeforeExpand (this) == false)
                return;

            expanded = true;
            Invalidate ();

            TreeView?.ScrollExpandedIntoView (this);

            // AfterExpand used to fire only from a glyph click, so a lazy-loading tree populated in
            // BeforeExpand had no matching completion hook on the programmatic path (LST-23).
            TreeView?.RaiseAfterExpandCollapse (this, expanded: true);
        }

        /// <summary>
        /// Gets or sets a value indicating this node is showing its child nodes.
        /// </summary>
        public bool Expanded {
            get => expanded;
            set {
                if (value)
                    Expand ();
                else
                    Collapse ();
            }
        }

        // Get an IEnumerable of this item and all of its children, recursive.
        internal IEnumerable<TreeNode> GetAllItems ()
        {
            yield return this;

            if (HasChildren)
                foreach (var item in Items)
                    foreach (var child in item.GetAllItems ())
                        yield return child;
        }

        // Gets the element of the item at the specified location.
        internal TreeViewItemElement GetElementAtLocation (Point location)
        {
            var tv = TreeView;

            if (tv is null)
                return TreeViewItemElement.None;

            var renderer = RenderManager.GetRenderer<TreeViewRenderer> ();

            var glyph_bounds = renderer!.GetGlyphBounds (tv, this);

            // Give the user a slightly more generous click target
            if (!glyph_bounds.IsEmpty)
                glyph_bounds.Inflate (4, 4);

            // location arrives logical (MouseEventArgs); glyph_bounds is device-pixel (built from the
            // item's DeviceBounds). Convert before testing, as TreeView.GetItemAtLocation does.
            var device = new Point (tv.LogicalToDeviceUnits (location.X), tv.LogicalToDeviceUnits (location.Y));

            if (glyph_bounds.Contains (device))
                return TreeViewItemElement.Glyph;

            return TreeViewItemElement.None;
        }

        /// <summary>
        /// Gets the preferred size of the item.
        /// </summary>
        public virtual Size GetPreferredSize (Size proposedSize)
        {
            // The tree's ItemHeight wins when it has been set: the row layout asks each NODE for its
            // height, so honouring the property only in TreeView.ScaledItemHeight left the drawn rows
            // at the measured height and the scroll maths disagreeing with them (LST-26). 20 is the
            // default, so a caller has to mean it.
            // A derived tree's extra spacing goes on every row (Telerik's SpacingBetweenNodes).
            var spacing = TreeView is { } owner ? LogicalToDeviceUnits (owner.ItemSpacing) : 0;

            // Spaced in logical pixels, as TreeView.ScaledItemHeight is, so the two agree at every scale; the
            // spacing can be negative (Telerik's default overlaps rows by a pixel), but a row is never empty.
            if (TreeView?.FixedItemHeight is { } fixed_height)
                return new Size (0, LogicalToDeviceUnits (System.Math.Max (1, fixed_height + TreeView.ItemSpacing)));

            // The tree's text size, so a larger font gets taller rows rather than text clipped to the theme's.
            var font_size = LogicalToDeviceUnits (TreeView?.TextFontSize ?? Theme.FontSize);
            var padding = LogicalToDeviceUnits (10);

            return new Size (0, font_size + padding + spacing);
        }

        // Gets the number of currently visible children nodes, recursively.
        // Note this is nodes whose state is visible (parent is expanded).
        // Not necessarily nodes currently scrolled into view.
        internal int GetVisibleChildrenCount () => GetVisibleItems ().Count () - 1;

        // Gets an enumerator of this node and currently visible children nodes, recursively.
        // Note this is nodes whose state is visible (parent is expanded).
        // Not necessarily nodes currently scrolled into view.
        internal IEnumerable<TreeNode> GetVisibleItems ()
        {
            yield return this;

            if (Expanded && HasChildren)
                foreach (var item in Items)
                    if (!item.FilteredOut)
                        foreach (var child in item.GetVisibleItems ())
                            yield return child;
        }

        // Set by a tree that filters its nodes (the Telerik layer's RadTreeView.Filter): the node, and
        // with it its children, is left out of the rows laid out, painted and scrolled through.
        internal bool FilteredOut { get; set; }

        /// <summary>
        /// Gets a value indicating whether this item contains child items.
        /// </summary>
        public bool HasChildren => (items?.Count ?? 0) > 0;

        private Majorsilence.Forms.Drawing.Image? _image;
        private Majorsilence.Forms.Drawing.Bitmap? _imageSK;

        /// <summary>
        /// Gets or sets the image of the item. Accepts <see cref="Majorsilence.Forms.Drawing.Image"/> for WinForms compatibility.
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

        /// <summary>Gets the SKBitmap representation of the image (used by renderers).</summary>
        internal Majorsilence.Forms.Drawing.Bitmap? ImageSK => _imageSK;

        /// <summary>Sets the image directly from an SKBitmap (internal use).</summary>
        internal void SetImageSK (Majorsilence.Forms.Drawing.Bitmap? bmp) { _image = null; _imageSK = bmp; }

        /// <summary>
        /// Gets a value indicating how many levels this item is nested from the root.
        /// </summary>
        public int IndentLevel {
            get {
                // Root node is -1
                if (tree_view != null)
                    return -1;

                // If this is called without a Parent, return 0 ?
                if (ParentOrRoot == null)
                    return 0;

                return ParentOrRoot.IndentLevel + 1;
            }
        }

        // Invalidates the node.
        internal void Invalidate ()
        {
            TreeView?.Invalidate ();
        }

        /// <summary>
        /// Gets the collection of child nodes.
        /// </summary>
        public TreeViewItemCollection Items => items ??= new TreeViewItemCollection (this);

        /// <summary>WinForms compatibility alias for <see cref="Items"/>.</summary>
        public TreeViewItemCollection Nodes => Items;

        /// <summary>
        /// Gets the amount of margin to leave around this item. This is internal API and should not be called.
        /// </summary>
        public Padding Margin => Padding.Empty;

        /// <summary>
        /// Retrives the next sibling of this item.
        /// </summary>
        public TreeNode? NextItem ()
        {
            if (ParentOrRoot is TreeNode parent) {
                var index = ParentOrRoot.Items.IndexOf (this);

                if (parent.Items.Count > index + 1)
                    return parent.Items[index + 1];
            }

            return null;
        }

        /// <summary>
        /// The parent item that contains this item, or null for a node at the root of its tree (or in
        /// no tree at all).
        /// </summary>
        /// <remarks>
        /// Upstream's <c>TreeNode.Parent</c> is null for a root-level node, which is how an
        /// application tells root from child (<c>if (e.Node.Parent == null)</c>), so the hidden
        /// root node the tree hangs its top-level nodes from is not exposed here (#718). Internal code
        /// that needs the real link, root included, uses <see cref="ParentOrRoot"/>.
        /// </remarks>
        public TreeNode? Parent => ParentOrRoot is { } parent && parent.tree_view is null ? parent : null;

        // The node that owns this one in its Nodes collection -- for a top-level node, the tree's
        // hidden root node (the one with tree_view set, at IndentLevel -1). Layout, painting and
        // navigation walk through the root; only the public Parent hides it.
        internal TreeNode? ParentOrRoot { get; set; }

        /// <summary>
        /// Retrives the previous sibling of this item.
        /// </summary>
        public TreeNode? PreviousItem ()
        {
            if (ParentOrRoot is TreeNode parent) {
                var index = ParentOrRoot.Items.IndexOf (this);

                if (index > 0)
                    return parent.Items[index - 1];
            }

            return null;
        }

        /// <summary>
        /// Sets the bounding box of the item. This is internal API and should not be called.
        /// </summary>
        public void SetBounds (int x, int y, int width, int height, BoundsSpecified specified = BoundsSpecified.All)
        {
            DeviceBounds = new Rectangle (x, y, width, height);
        }

        /// <summary>
        /// Gets or sets an object with additional user data about this item.
        /// </summary>
        public object? Tag { get; set; }

        /// <summary>Gets or sets the ToolTip text shown for this item.</summary>
        public string ToolTipText { get; set; } = string.Empty;

        /// <summary>Gets or sets the name of the item.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Gets or sets whether the item is checked (when TreeView.CheckBoxes is true).</summary>
        public bool Checked {
            get => checked_state;
            set => SetChecked (value, TreeViewAction.Unknown);
        }

        private bool checked_state;

        // Ask, set, report -- the shape upstream's TreeNode.Checked has. It was an auto-property, so
        // BeforeCheck could not veto and the cascading-check code every permission tree hangs off
        // AfterCheck never ran (LST-24).
        internal void SetChecked (bool value, TreeViewAction action) => SetCheckState (value, false, action);

        // The third check state, which WinForms' TreeNode does not have and a layer above it can (the
        // Telerik layer's RadTreeNode.CheckState). An indeterminate node is not Checked; it is drawn
        // with the indeterminate glyph, and moving into or out of it is a check change like any other:
        // asked through BeforeCheck, reported through AfterCheck.
        internal bool Indeterminate => indeterminate_state;

        private bool indeterminate_state;

        internal void SetCheckState (bool value, bool indeterminate, TreeViewAction action)
        {
            if (indeterminate)
                value = false;

            if (checked_state == value && indeterminate_state == indeterminate)
                return;

            var tree = TreeView;

            if (tree?.RaiseBeforeCheck (this, action) == false)
                return;

            checked_state = value;
            indeterminate_state = indeterminate;
            Invalidate ();

            tree?.RaiseAfterCheck (this, action);
        }

        /// <summary>Gets or sets the foreground color override for this item. Empty means use default.</summary>
        public System.Drawing.Color ForeColor { get; set; } = System.Drawing.Color.Empty;

        /// <summary>Gets or sets the background color override for this item. Empty means use default.</summary>
        public System.Drawing.Color BackColor { get; set; } = System.Drawing.Color.Empty;

        /// <summary>Gets the depth level (0 = nodes directly in the TreeView, matching WinForms).</summary>
        public int Level {
            get {
                // WinForms: nodes directly in the TreeView (or a detached node) are Level 0,
                // their children are Level 1, etc. The internal root node is not counted.
                var level = 0;
                var parent = ParentOrRoot;

                while (parent != null && parent.tree_view == null) {
                    level++;
                    parent = parent.ParentOrRoot;
                }

                return level;
            }
        }

        /// <summary>Gets whether this item is currently expanded.</summary>
        public bool IsExpanded => Expanded;

        /// <summary>Gets whether this item is currently selected.</summary>
        public bool IsSelected => TreeView?.SelectedItem == this;

        /// <summary>Gets the full path of node names from root to this node.</summary>
        /// <remarks>Throws <see cref="InvalidOperationException"/> for a node that is in no tree, as
        /// upstream does: there is no <see cref="TreeView.PathSeparator"/> to join with, and the bare
        /// text it returned instead looked like a valid one-level path (<c>LST-38</c>).</remarks>
        public string FullPath {
            get {
                if (TreeView is null)
                    throw new InvalidOperationException ("The node is not part of a TreeView, so it has no full path.");

                if (ParentOrRoot is null)
                    return Text;

                // TreeView.PathSeparator, which was stored and read by nothing: a tree told to use "/"
                // still built backslash paths, so FindNodeByFullPath could not match a path the
                // application had constructed itself.
                var separator = TreeView?.PathSeparator ?? "\\";

                return ParentOrRoot.ParentOrRoot is null ? Text : ParentOrRoot.FullPath + separator + Text;
            }
        }

        /// <summary>Gets the first child node of this item, or null if no children.</summary>
        public TreeNode? FirstNode => Items.Count > 0 ? Items[0] : null;

        /// <summary>Gets the last child node of this item, or null if no children.</summary>
        public TreeNode? LastNode => Items.Count > 0 ? Items[Items.Count - 1] : null;

        /// <summary>Gets the next sibling item.</summary>
        public TreeNode? NextNode {
            get {
                if (ParentOrRoot is null)
                    return null;

                var idx = ParentOrRoot.Items.IndexOf (this);
                return idx >= 0 && idx < ParentOrRoot.Items.Count - 1 ? ParentOrRoot.Items[idx + 1] : null;
            }
        }

        /// <summary>Gets the previous sibling item.</summary>
        public TreeNode? PrevNode {
            get {
                if (ParentOrRoot is null)
                    return null;

                var idx = ParentOrRoot.Items.IndexOf (this);
                return idx > 0 ? ParentOrRoot.Items[idx - 1] : null;
            }
        }

        /// <summary>
        /// Gets or sets the text of the item.
        /// </summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>
        /// Gets the TreeView that contains this item.
        /// </summary>
        public TreeView? TreeView {
            get {
                if (tree_view != null)
                    return tree_view;

                return ParentOrRoot?.TreeView;
            }
        }

        /// <summary>Gets the zero-based index of this node in its parent's Nodes collection.</summary>
        public int Index {
            get {
                // WinForms returns 0 for a detached node (one with no parent collection).
                if (ParentOrRoot is null)
                    return TreeView?.Items.IndexOf (this) ?? 0;

                return ParentOrRoot.Items.IndexOf (this);
            }
        }

        /// <summary>Gets or sets the font for this node. Null means use the TreeView font.</summary>
#pragma warning disable CA1416
        public Majorsilence.Forms.Drawing.Font? NodeFont { get; set; }
#pragma warning restore CA1416

        /// <summary>Gets or sets the image list index for this node's image. Stub in Majorsilence.Forms.</summary>
        public int ImageIndex { get; set; } = -1;

        /// <summary>Gets or sets the image list key for this node's image. Stub in Majorsilence.Forms.</summary>
        public string ImageKey { get; set; } = string.Empty;

        /// <summary>Gets or sets the image list index shown when this node is selected. Stub in Majorsilence.Forms.</summary>
        public int SelectedImageIndex { get; set; } = -1;

        /// <summary>Gets or sets the image list key shown when this node is selected. Stub in Majorsilence.Forms.</summary>
        public string SelectedImageKey { get; set; } = string.Empty;

        /// <summary>Gets or sets the state image index for the node. Stub in Majorsilence.Forms.</summary>
        public int StateImageIndex { get; set; } = -1;


        /// <summary>Removes this node from its parent's collection.</summary>
        public void Remove ()
        {
            if (ParentOrRoot != null)
                ParentOrRoot.Items.Remove (this);
            else
                TreeView?.Items.Remove (this);
        }

        /// <summary>Returns the number of child nodes, optionally counting all descendants.</summary>
        public int GetNodeCount (bool includeSubTrees)
        {
            if (!includeSubTrees) return Items.Count;
            int count = 0;
            foreach (var child in Items) count += 1 + child.GetNodeCount (true);
            return count;
        }

        private int LogicalToDeviceUnits (int value) => TreeView?.LogicalToDeviceUnits (value) ?? value;

        /// <summary>
        /// Elements of a TreeNode.
        /// </summary>
        protected internal enum TreeViewItemElement
        {
            /// <summary>
            /// No element.
            /// </summary>
            None,

            /// <summary>
            /// The glyph (dropdown arrow) of the TreeNode.
            /// </summary>
            Glyph,

            /// <summary>
            /// The image of the TreeNode.
            /// </summary>
            Image,

            /// <summary>
            /// The text of the TreeNode.
            /// </summary>
            Text
        }
    }
}
