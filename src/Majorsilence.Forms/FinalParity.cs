using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;

namespace Majorsilence.Forms
{
    // The last of the member gaps (docs/winforms-gap-plan.md).
    //
    // Mostly the nested collection types the older controls expose -- StatusBar's panels,
    // CheckedListBox's three views, DomainUpDown's items. They are named in designer files and in
    // `foreach (StatusBarPanel p in bar.Panels)`, which is why they have to exist under those names
    // rather than being a plain List.
    //
    // CheckedListBox's checked views are live over the control, like ListView's from item 8, so a
    // caller that holds one and then ticks a box sees the change.

    public partial class DataGridViewBand
    {
        /// <summary>Gets or sets the type of header cell this band creates.</summary>
        public Type? DefaultHeaderCellType { get; set; }

        /// <summary>Gets or sets the context menu shown for this band.</summary>
        public virtual ContextMenuStrip? ContextMenuStrip { get; set; }

        /// <summary>Gets or sets whether the band is currently on screen.</summary>
        public virtual bool Displayed { get; set; }

        /// <summary>Gets whether a style has been set on this band rather than inherited.</summary>
        public bool HasDefaultCellStyle => DefaultCellStyle is not null;

        /// <summary>Gets the style this band paints with, given what it inherits.</summary>
        public virtual DataGridViewCellStyle InheritedStyle => DefaultCellStyle ?? new DataGridViewCellStyle ();

        /// <summary>Returns a copy of this band.</summary>
        public virtual object Clone ()
            => new DataGridViewBand {
                DefaultCellStyle = DefaultCellStyle,
                DefaultHeaderCellType = DefaultHeaderCellType,
                Frozen = Frozen,
                ReadOnly = ReadOnly,
                Resizable = Resizable,
                Visible = Visible,
                Tag = Tag,
            };
    }

    public partial class StatusBar
    {
        /// <summary>Gets or sets whether the sizing grip is drawn in the corner.</summary>
        /// <remarks>Drawn, and its square reserved out of the panel layout, as of W6 mechanisms.</remarks>
        public bool SizingGrip {
            get => sizing_grip;
            set {
                if (sizing_grip == value)
                    return;

                sizing_grip = value;
                Invalidate ();
            }
        }

        private bool sizing_grip = true;

        /// <summary>Raised when an owner-drawn panel must be painted.</summary>
        /// <remarks>Real as of W6 mechanisms: the renderer raises it for every panel whose
        /// <see cref="StatusBarPanel.Style"/> is <see cref="StatusBarPanelStyle.OwnerDraw"/> while
        /// <see cref="ShowPanels"/> is set, with the panel's device rectangle.</remarks>
        public event StatusBarDrawItemEventHandler? DrawItem;

        /// <summary>Raised when a panel is clicked.</summary>
        /// <remarks>Real as of W6 mechanisms: a click inside a laid-out panel names it.</remarks>
        public event StatusBarPanelClickEventHandler? PanelClick;

        /// <summary>The panels of a <see cref="StatusBar"/>.</summary>
        public class StatusBarPanelCollection : System.Collections.ObjectModel.Collection<StatusBarPanel>
        {
            private readonly StatusBar? owner;

            /// <summary>Initializes an unowned collection.</summary>
            public StatusBarPanelCollection () { }

            /// <summary>Initializes the collection for the given status bar, which repaints as panels change.</summary>
            public StatusBarPanelCollection (StatusBar owner) => this.owner = owner;

            /// <inheritdoc/>
            protected override void InsertItem (int index, StatusBarPanel item)
            {
                Guard.ThrowIfNull (item);
                base.InsertItem (index, item);
                item.Parent = owner;
                owner?.Invalidate ();
            }

            /// <inheritdoc/>
            protected override void RemoveItem (int index)
            {
                this[index].Parent = null;
                base.RemoveItem (index);
                owner?.Invalidate ();
            }

            /// <inheritdoc/>
            protected override void SetItem (int index, StatusBarPanel item)
            {
                Guard.ThrowIfNull (item);
                this[index].Parent = null;
                base.SetItem (index, item);
                item.Parent = owner;
                owner?.Invalidate ();
            }

            /// <inheritdoc/>
            protected override void ClearItems ()
            {
                foreach (var panel in this)
                    panel.Parent = null;

                base.ClearItems ();
                owner?.Invalidate ();
            }

            /// <summary>Adds a panel showing the given text.</summary>
            public StatusBarPanel Add (string text)
            {
                var panel = new StatusBarPanel { Text = text };
                Add (panel);
                return panel;
            }

            /// <summary>Adds several panels at once.</summary>
            public void AddRange (params StatusBarPanel[] panels)
            {
                Guard.ThrowIfNull (panels);

                foreach (var panel in panels)
                    Add (panel);
            }

            /// <summary>Returns whether a panel with the given name is present.</summary>
            public bool ContainsKey (string key) => IndexOfKey (key) >= 0;

            /// <summary>Returns the index of the panel with the given name, or -1.</summary>
            public int IndexOfKey (string key)
            {
                if (string.IsNullOrEmpty (key))
                    return -1;

                for (var i = 0; i < Count; i++)
                    if (string.Equals (this[i].Name, key, StringComparison.OrdinalIgnoreCase))
                        return i;

                return -1;
            }

            /// <summary>Removes the panel with the given name, if there is one.</summary>
            public void RemoveByKey (string key)
            {
                var index = IndexOfKey (key);

                if (index >= 0)
                    RemoveAt (index);
            }
        }
    }

    public partial class StatusBarPanel
    {
        /// <summary>Gets the status bar this panel belongs to.</summary>
        public StatusBar? Parent { get; internal set; }

        /// <summary>Starts a batch of designer-set properties on this panel.</summary>
        /// <remarks>Real as of W6 mechanisms: a panel is not a control, so what the pair defers is the
        /// owning bar's re-layout -- a property assigned between the two does not touch the bar, and
        /// <see cref="EndInit"/> lays it out once.</remarks>
        public void BeginInit () => Initialising = true;

        /// <summary>Ends the batch <see cref="BeginInit"/> started and lays the owning bar out once.</summary>
        public void EndInit ()
        {
            Initialising = false;
            Parent?.PerformLayout ();
            Parent?.Invalidate ();
        }

        /// <summary>Whether a designer batch is in progress on this panel.</summary>
        internal bool Initialising { get; private set; }
    }

    /// <summary>Provides the data needed to paint an owner-drawn <see cref="StatusBarPanel"/>.</summary>
    /// <remarks>
    /// This and <see cref="StatusBarPanelClickEventArgs"/> were on item 2's deliberately-absent list,
    /// because generating them mechanically needed base constructors this layer does not have in the
    /// same shape. Written by hand they are straightforward.
    /// </remarks>
    public class StatusBarDrawItemEventArgs : DrawItemEventArgs
    {
        /// <summary>Initializes a new instance of the <see cref="StatusBarDrawItemEventArgs"/> class.</summary>
        public StatusBarDrawItemEventArgs (Graphics g, Majorsilence.Forms.Drawing.Font? font, Rectangle r,
            int itemId, DrawItemState itemState, StatusBarPanel panel)
            : base (g, font, r, itemId, itemState) => Panel = panel;

        /// <inheritdoc cref="StatusBarDrawItemEventArgs(Graphics,Majorsilence.Forms.Drawing.Font,Rectangle,int,DrawItemState,StatusBarPanel)"/>
        public StatusBarDrawItemEventArgs (Graphics g, Majorsilence.Forms.Drawing.Font? font, Rectangle r,
            int itemId, DrawItemState itemState, StatusBarPanel panel, Color foreColor, Color backColor)
            : base (g, font, r, itemId, itemState, foreColor, backColor) => Panel = panel;

        /// <summary>Gets the panel being painted.</summary>
        public StatusBarPanel Panel { get; }
    }

    /// <summary>Provides the data for a click on a <see cref="StatusBarPanel"/>.</summary>
    public class StatusBarPanelClickEventArgs : MouseEventArgs
    {
        /// <summary>Initializes a new instance of the <see cref="StatusBarPanelClickEventArgs"/> class.</summary>
        public StatusBarPanelClickEventArgs (StatusBarPanel statusBarPanel, MouseButtons button, int clicks, int x, int y)
            : base (button, clicks, x, y, Point.Empty) => StatusBarPanel = statusBarPanel;

        /// <summary>Gets the panel that was clicked.</summary>
        public StatusBarPanel StatusBarPanel { get; }
    }

    /// <summary>Handles painting of an owner-drawn <see cref="StatusBarPanel"/>.</summary>
    public delegate void StatusBarDrawItemEventHandler (object? sender, StatusBarDrawItemEventArgs sbdevent);

    /// <summary>Handles a click on a <see cref="StatusBarPanel"/>.</summary>
    public delegate void StatusBarPanelClickEventHandler (object? sender, StatusBarPanelClickEventArgs e);

    public partial class CheckedListBox
    {
        /// <summary>Gets or sets whether text is drawn through the compatible text renderer.</summary>
        public bool UseCompatibleTextRendering { get; set; }

        /// <summary>A live view of the indices of a <see cref="CheckedListBox"/>'s ticked items.</summary>
        public class CheckedIndexCollection : IReadOnlyList<int>
        {
            private readonly CheckedListBox owner;

            internal CheckedIndexCollection (CheckedListBox owner) => this.owner = owner;

            private IEnumerable<int> Matching => Enumerable.Range (0, owner.Items.Count).Where (owner.GetItemChecked);

            /// <summary>Gets the number of ticked items.</summary>
            public int Count => Matching.Count ();

            /// <summary>Gets the item index at the given position within this view.</summary>
            public int this[int index] => Matching.ElementAt (index);

            /// <summary>Returns whether the item at the given index is ticked.</summary>
            public bool Contains (int index) => Matching.Contains (index);

            /// <summary>Returns the position of the given item index within this view, or -1.</summary>
            public int IndexOf (int index) => Matching.ToList ().IndexOf (index);

            /// <inheritdoc/>
            public IEnumerator<int> GetEnumerator () => Matching.GetEnumerator ();

            IEnumerator IEnumerable.GetEnumerator () => GetEnumerator ();
        }

        /// <summary>A live view of a <see cref="CheckedListBox"/>'s ticked items.</summary>
        public class CheckedItemCollection : IReadOnlyList<object>
        {
            private readonly CheckedListBox owner;

            internal CheckedItemCollection (CheckedListBox owner) => this.owner = owner;

            private IEnumerable<object> Matching => Enumerable.Range (0, owner.Items.Count)
                .Where (owner.GetItemChecked)
                .Select (i => owner.Items[i]!);

            /// <summary>Gets the number of ticked items.</summary>
            public int Count => Matching.Count ();

            /// <summary>Gets the ticked item at the given position within this view.</summary>
            public object this[int index] => Matching.ElementAt (index);

            /// <summary>Returns whether the given item is ticked.</summary>
            public bool Contains (object? item) => item is not null && Matching.Contains (item);

            /// <summary>Returns the position of the given item within this view, or -1.</summary>
            public int IndexOf (object item) => Matching.ToList ().IndexOf (item);

            /// <inheritdoc/>
            public IEnumerator<object> GetEnumerator () => Matching.GetEnumerator ();

            IEnumerator IEnumerable.GetEnumerator () => GetEnumerator ();
        }

        /// <summary>The items of a <see cref="CheckedListBox"/>.</summary>
        /// <remarks>Derives from the list box's own collection, so anything typed
        /// <c>ListBox.ObjectCollection</c> -- including <see cref="ListBox.Items"/> itself -- accepts it.</remarks>
        public new class ObjectCollection : ListBox.ObjectCollection
        {
            /// <summary>Initializes a new instance of the <see cref="ObjectCollection"/> class.</summary>
            internal ObjectCollection (CheckedListBox owner) : base (owner) { }
        }

        /// <inheritdoc/>
        /// <remarks>Substitutes this list's own collection type, which is the whole reason
        /// <see cref="ListBox.CreateItemCollection"/> is overridable.</remarks>
        protected override ListBox.ObjectCollection CreateItemCollection () => new ObjectCollection (this);
    }

    public partial class DomainUpDown
    {
        /// <summary>The items of a <see cref="DomainUpDown"/>.</summary>
        /// <remarks>Mirrors upstream <c>DomainUpDown.DomainUpDownItemCollection</c>: adding, inserting or
        /// replacing an item re-sorts the owner's list while <see cref="Sorted"/> is on, and removing
        /// one keeps the owner's selection on the same item (SMP-38).</remarks>
        public class DomainUpDownItemCollection : ArrayList
        {
            private readonly DomainUpDown? owner;

            /// <summary>Initializes a new, unowned instance of the <see cref="DomainUpDownItemCollection"/> class.</summary>
            public DomainUpDownItemCollection ()
            {
            }

            internal DomainUpDownItemCollection (DomainUpDown owner) => this.owner = owner;

            /// <inheritdoc/>
            public override object? this[int index] {
                get => base[index];
                set {
                    base[index] = value;

                    if (owner is null)
                        return;

                    if (owner.SelectedIndex == index)
                        owner.SelectIndex (index);

                    if (owner.Sorted)
                        owner.SortItems ();
                }
            }

            /// <inheritdoc/>
            public override int Add (object? value)
            {
                var index = base.Add (value);

                if (owner is { Sorted: true })
                    owner.SortItems ();

                return index;
            }

            /// <inheritdoc/>
            public override void Insert (int index, object? value)
            {
                base.Insert (index, value);

                if (owner is { Sorted: true })
                    owner.SortItems ();
            }

            /// <inheritdoc/>
            public override void RemoveAt (int index)
            {
                base.RemoveAt (index);

                if (owner is null)
                    return;

                if (index < owner.SelectedIndex)
                    owner.SelectIndexQuietly (owner.SelectedIndex - 1);
                else if (index == owner.SelectedIndex)
                    owner.SelectIndex (-1);
            }

            /// <inheritdoc/>
            public override void Remove (object? obj)
            {
                // ArrayList.Remove does not route through RemoveAt, so the selection bookkeeping above
                // would be skipped.
                var index = IndexOf (obj);

                if (index >= 0)
                    RemoveAt (index);
            }

            // Upstream DomainUpDownItemCompare: by ToString under the current culture, so items of
            // mixed types sort instead of throwing as ArrayList's default comparer does.
            internal void SortCore ()
                => base.Sort (Comparer<object?>.Create ((p, q) => ReferenceEquals (p, q) || p is null || q is null
                    ? 0
                    : string.Compare (p.ToString (), q.ToString (), false, System.Globalization.CultureInfo.CurrentCulture)));
        }

        // The selected item moved index without changing (an earlier item was removed).
        internal void SelectIndexQuietly (int index)
        {
            _selectedIndex = index;
            Invalidate ();
        }

        /// <summary>Exposes a <see cref="DomainUpDown"/> to accessibility clients.</summary>
        public class DomainUpDownAccessibleObject : AccessibleObject
        {
            /// <summary>Initializes a new instance of the <see cref="DomainUpDownAccessibleObject"/> class.</summary>
            public DomainUpDownAccessibleObject (DomainUpDown owner) => Owner = owner;

            /// <summary>Gets the control this object describes.</summary>
            public DomainUpDown Owner { get; }

            /// <summary>Gets the role reported to assistive technology.</summary>
            public override AccessibleRole Role => AccessibleRole.SpinButton;
        }

        /// <summary>Exposes one of a <see cref="DomainUpDown"/>'s items to accessibility clients.</summary>
        public class DomainItemAccessibleObject : AccessibleObject
        {
            /// <summary>Initializes a new instance of the <see cref="DomainItemAccessibleObject"/> class.</summary>
            public DomainItemAccessibleObject (string? name, AccessibleObject parent)
            {
                Name = name;
                Parent = parent;
            }

            /// <summary>Gets the object this item belongs to.</summary>
            public new AccessibleObject Parent { get; }

            /// <summary>Gets the role reported to assistive technology.</summary>
            public override AccessibleRole Role => AccessibleRole.ListItem;
        }
    }

    public partial class DataGridViewImageColumn
    {
        /// <summary>Gets or sets the icon shown in the column's cells.</summary>
        public Majorsilence.Forms.Drawing.Icon? Icon { get; set; }

        /// <summary>Gets or sets whether the cells hold icons rather than images.</summary>
        public bool ValuesAreIcons { get; set; }

        /// <summary>Gets or sets how the image is fitted into the cell.</summary>
        public DataGridViewImageCellLayout ImageLayout { get; set; } = DataGridViewImageCellLayout.Normal;
    }

    public partial class DataGridTextBoxColumn
    {
        /// <summary>Gets or sets the format string applied to the column's values.</summary>
        public string Format { get; set; } = string.Empty;

        /// <summary>Gets or sets the culture used when formatting.</summary>
        public IFormatProvider? FormatInfo { get; set; }

        /// <summary>Gets or sets the property this column is bound to.</summary>
        public PropertyDescriptor? PropertyDescriptor { get; set; }
    }

    public partial class CurrencyManager
    {
        // Raised from AfterListChanged in BindingContext.cs, now that the manager subscribes to its
        // list (W4.1) instead of reading a snapshot of it.

        /// <summary>Raised when an item in the bound list changes.</summary>
        public event EventHandler? ItemChanged;

        /// <summary>Raised when the bound list changes.</summary>
        public event ListChangedEventHandler? ListChanged;

        /// <summary>Raised when the list's schema changes.</summary>
        public event EventHandler? MetaDataChanged;
    }

    public partial class DataGridViewTextBoxEditingControl
    {
        /// <summary>Gets the cursor shown over the editing panel behind this control.</summary>
        public Cursor? EditingPanelCursor => Cursors.Default;

        /// <summary>Gets whether the cell should be repainted when the value changes.</summary>
        public bool RepositionEditingControlOnValueChange => false;

        /// <summary>Applies the cell's style to this control.</summary>
        public void ApplyCellStyleToEditingControl (DataGridViewCellStyle dataGridViewCellStyle)
        {
            if (dataGridViewCellStyle is null)
                return;

            // Only a font the style has. `Font = style.Font ?? Font` assigned the control its own inherited font when the
            // style had none, which made the application's default font its explicit one and replaced the cell's font
            // the grid had given it (#847).
            if (dataGridViewCellStyle.Font is { } font)
                Font = font;

            ApplyEditingColors (this, dataGridViewCellStyle);

            if (dataGridViewCellStyle.WrapMode == DataGridViewTriState.True)
                WordWrap = true;

            TextAlign = TranslateAlignment (dataGridViewCellStyle.Alignment);
            cell_alignment = dataGridViewCellStyle.Alignment;
            cell_padding = dataGridViewCellStyle.Padding;
        }

        // The style's colours on an editing control. An editing control cannot draw a translucent background, so
        // WinForms forces the colour opaque rather than letting it composite to something the caller did not
        // choose. An empty colour is not translucent, though: it is unset, left to the grid's default, which here
        // comes from the theme rather than the style. Forcing it opaque made it black, so a column given a fresh
        // style that only set alignment or a format showed a black box while a value was typed into it.
        internal static void ApplyEditingColors (Control editor, DataGridViewCellStyle style)
        {
            if (style.ForeColor.IsEmpty)
                editor.ResetForeColor ();
            else
                editor.ForeColor = style.ForeColor;

            if (style.BackColor.IsEmpty)
                editor.ResetBackColor ();
            else
                editor.BackColor = style.BackColor.A < 255 ? Color.FromArgb (255, style.BackColor) : style.BackColor;
        }

        /// <summary>Returns whether this control wants the given key rather than the grid.</summary>
        /// <remarks>
        /// Follows WinForms exactly, and it is caret-aware rather than a flat list of keys: Left is
        /// wanted only while there is still text to move left through, so the key falls through to the
        /// grid at the edge of the value and moves to the next cell. A flat "the text box always wants
        /// Left" makes the caret stick at the start of a cell instead of leaving it.
        /// </remarks>
        public bool EditingControlWantsInputKey (Keys keyData, bool dataGridViewWantsInputKey)
        {
            var end = SelectionStart + SelectionLength;
            var text = Text;
            var rightToLeft = RightToLeft == RightToLeft.Yes;

            switch (keyData & Keys.KeyCode) {
                case Keys.Right:
                    if (rightToLeft ? !(SelectionLength == 0 && SelectionStart == 0)
                                    : !(SelectionLength == 0 && SelectionStart == text.Length))
                        return true;
                    break;

                case Keys.Left:
                    if (rightToLeft ? !(SelectionLength == 0 && SelectionStart == text.Length)
                                    : !(SelectionLength == 0 && SelectionStart == 0))
                        return true;
                    break;

                case Keys.Down:
                    // Wanted while there is a line below the selection to move down into.
                    if (end <= text.Length && text.IndexOf ('\n', Math.Min (end, text.Length)) != -1)
                        return true;
                    break;

                case Keys.Up:
                    // Wanted while the selection is not on the first line.
                    var firstBreak = text.IndexOf ('\n');
                    if (firstBreak >= 0 && end > firstBreak)
                        return true;
                    break;

                case Keys.Home:
                case Keys.End:
                    if (SelectionLength != text.Length)
                        return true;
                    break;

                case Keys.PageUp:
                case Keys.PageDown:
                    if (EditingControlValueChanged)
                        return true;
                    break;

                case Keys.Delete:
                    if (SelectionLength > 0 || SelectionStart < text.Length)
                        return true;
                    break;

                case Keys.Enter:
                    if ((keyData & (Keys.Control | Keys.Shift | Keys.Alt)) == Keys.Shift && Multiline && AcceptsReturn)
                        return true;
                    break;
            }

            return !dataGridViewWantsInputKey;
        }

        // WinForms' own mapping: the three columns of DataGridViewContentAlignment collapse onto the
        // text box's single horizontal alignment.
        private static HorizontalAlignment TranslateAlignment (DataGridViewContentAlignment align) => align switch {
            DataGridViewContentAlignment.TopRight or DataGridViewContentAlignment.MiddleRight
                or DataGridViewContentAlignment.BottomRight => HorizontalAlignment.Right,
            DataGridViewContentAlignment.TopCenter or DataGridViewContentAlignment.MiddleCenter
                or DataGridViewContentAlignment.BottomCenter => HorizontalAlignment.Center,
            _ => HorizontalAlignment.Left,
        };
    }

    public partial class DataGridViewComboBoxEditingControl
    {
        /// <summary>Gets the cursor shown over the editing panel behind this control.</summary>
        public Cursor? EditingPanelCursor => Cursors.Default;

        /// <summary>Gets whether the cell should be repainted when the value changes.</summary>
        public bool RepositionEditingControlOnValueChange => false;

        /// <summary>Applies the cell's style to this control.</summary>
        public void ApplyCellStyleToEditingControl (DataGridViewCellStyle dataGridViewCellStyle)
        {
            if (dataGridViewCellStyle is null)
                return;

            // As the text box editing control: only a font the style has.
            if (dataGridViewCellStyle.Font is { } font)
                Font = font;

            DataGridViewTextBoxEditingControl.ApplyEditingColors (this, dataGridViewCellStyle);
        }

        /// <summary>Returns whether this control wants the given key rather than the grid.</summary>
        /// <remarks>
        /// The vertical keys move through the list, so the combo takes them. Enter is taken
        /// unconditionally and Escape only while the list is dropped down -- which is what WinForms
        /// does, precedence quirk in its own condition included.
        /// </remarks>
        public bool EditingControlWantsInputKey (Keys keyData, bool dataGridViewWantsInputKey)
        {
            var key = keyData & Keys.KeyCode;

            if (key is Keys.Down or Keys.Up or Keys.Enter)
                return true;

            if (DroppedDown && key == Keys.Escape)
                return true;

            return !dataGridViewWantsInputKey;
        }
    }
}
