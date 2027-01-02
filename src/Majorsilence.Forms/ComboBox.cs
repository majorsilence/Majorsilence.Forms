using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using Majorsilence.Forms.Renderers;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a ComboBox control.
    /// </summary>
    public partial class ComboBox : ListControl
    {
        private PopupWindow? popup;
        private readonly PopupList popup_listbox;
        private readonly ComboBoxEdit edit;
        private bool suppress_popup_close;
        // Guards the two-way sync between the edit region's text and this control's Text. Either side
        // assigning the other raises TextChanged, which would come straight back.
        private bool syncing_edit_text;
        private object? _dataSource;
        private string _displayMember = string.Empty;
        private string _valueMember = string.Empty;

        /// <summary>
        /// Initializes a new instance of the ComboBox class.
        /// </summary>
        public ComboBox ()
        {
            popup_listbox = new PopupList (this) { Dock = DockStyle.Fill, SelectItemOnMouseUp = true, ShowHover = true, IsDropDownList = true };
            popup_listbox.SelectedIndexChanged += ListBox_SelectedIndexChanged;

            // Owner draw (W6 mechanisms): the drop-down list is a ListBox, so its DrawItem and
            // MeasureItem ARE the combo's -- re-announced from here, with this control as the sender.
            popup_listbox.DrawItem += (_, e) => OnDrawItem (e);
            popup_listbox.MeasureItem += (_, e) => OnMeasureItem (e);

            // The inner list holds the items but the DATA SOURCE belongs to the combo, so the combo does
            // its own tracking; the inner list's own tracker never sees a source.
            source_tracker = new DataSourceBinding.ListSourceTracker (
                RefreshDataSource,
                // See the matching lambda in ListBox: an early position for items not yet reloaded is
                // dropped here and re-applied by the reload.
                position => { if (position < Items.Count && SelectsBoundPosition) SelectedIndex = position; },
                () => SelectedIndex);

            // The editable region is a real child TextBox, the way WinForms hosts a real edit control
            // inside a combo -- so the caret, selection, undo, clipboard and mouse text selection are
            // the ones TextBox already implements instead of a second, thinner copy of them (LST-07).
            // It is an IMPLICIT child: invisible to the public Controls collection, and skipped by tab
            // order, because the combo itself is the tab stop as upstream. It is built here for every
            // style and merely hidden for DropDownList, rather than created and destroyed as the style
            // changes -- implicit children are meant to be added in constructors (see
            // ControlCollection.AddImplicitControl), and a single instance means MaxLength and the
            // selection survive a style switch.
            edit = Controls.AddImplicitControl (new ComboBoxEdit (this));
            edit.Visible = IsEditable;
            edit.TextChanged += EditTextChanged;

            // The combo looks focused while its edit region or its list has the focus.
            edit.GotFocus += (_, _) => Invalidate ();
            edit.LostFocus += (_, _) => Invalidate ();
            popup_listbox.GotFocus += (_, _) => Invalidate ();
            popup_listbox.LostFocus += (_, _) => Invalidate ();
        }

        // The combo's edit region. A TextBox subclass rather than a plain one because two things have
        // to be intercepted: the keys the LIST owns even while the caret is in here, and the moment a
        // character lands, which is when autocompletion runs.
        private sealed class ComboBoxEdit : TextBox
        {
            private readonly ComboBox owner;

            internal ComboBoxEdit (ComboBox owner)
            {
                this.owner = owner;

                // A combo's limit defaults to 0, no limit, where a text box's is 32767.
                MaxLength = 0;

                // The combo paints the frame; a second border inside it reads as a box in a box.
                Style.Border.Width = 0;
            }

            internal override bool IsEmbeddedEdit => true;

            // The combo is the field: a TextBox:focus ring or a TextBox padding here would be a second one inside it.
            internal override bool UsesFocusStyle => false;
            internal override bool UsesThemedInset => false;

            // The keyboard is on the combo, not on this region, so the region's own focus would never show
            // the selection upstream's focused combo shows in its edit.
            internal override bool ShowsSelection => base.ShowsSelection || owner.HasKeyboardFocus;

            /// <inheritdoc/>
            protected override void OnKeyDown (KeyEventArgs e)
            {
                // In a WinForms DropDown combo, Up/Down move the SELECTION, not the caret, and
                // Enter/Escape belong to the drop-down. TextBox's own key handling would consume all
                // of them for caret movement and report them handled, so they never reach the combo --
                // which acts on them in its OnKeyUp, where its list navigation already lives.
                // The list navigates on key DOWN (LST-35), so with real focus in here the key is
                // handed to the combo rather than dropped.
                if (IsListKey (e)) {
                    owner.NavigateList (e);
                    return;
                }

                base.OnKeyDown (e);
            }

            /// <inheritdoc/>
            protected override void OnKeyUp (KeyEventArgs e)
            {
                base.OnKeyUp (e);

                if (!e.Handled)
                    owner.RaiseKeyUp (e);
            }

            // Set when a press gives this region the focus: that press selects the text instead of placing
            // the caret.
            private bool focused_by_press;

            /// <inheritdoc/>
            /// <remarks>The press that gives the combo the focus leaves its text selected, as upstream's native
            /// combo selects its edit's text on focus whatever brought it; only a press in a combo that already
            /// has the focus places the caret.</remarks>
            protected override void OnGotFocus (EventArgs e)
            {
                base.OnGotFocus (e);

                if ((MouseButtons & MouseButtons.Left) != 0) {
                    focused_by_press = true;

                    if (SelectionLength == 0)
                        SelectAll ();
                }
            }

            internal override bool PlacesCaretOnPress (MouseEventArgs e)
            {
                var focusing = focused_by_press;
                focused_by_press = false;
                return !focusing;
            }

            /// <inheritdoc/>
            internal override bool HandlesMouseWheel => true;

            /// <inheritdoc/>
            /// <remarks>The wheel over the text area belongs to the combo, which turns it into a
            /// selection change; a single-line edit has nothing of its own to scroll.</remarks>
            protected override void OnMouseWheel (MouseEventArgs e)
            {
                base.OnMouseWheel (e);
                owner.WheelSelect (e);
            }

            // Alt+arrow toggles the drop-down; the rest navigate or commit it.
            private static bool IsListKey (KeyEventArgs e)
                => e.Alt ? e.KeyCode.In (Keys.Up, Keys.Down)
                         : e.KeyCode.In (Keys.Up, Keys.Down, Keys.PageUp, Keys.PageDown, Keys.Escape, Keys.Enter);

            /// <inheritdoc/>
            protected override bool InsertTypedCharacter (KeyPressEventArgs e)
            {
                var inserted = base.InsertTypedCharacter (e);

                if (inserted)
                    owner.CompleteTypedText ();

                return inserted;
            }
        }

        /// <inheritdoc/>
        /// <remarks>The edit region takes the combo's own BackColor, as upstream's edit control does (the combo answers
        /// its WM_CTLCOLOREDIT with it), and the default again when the combo's is cleared. It kept a text box's face, white
        /// under the upstream look, so the typed-in part of a coloured combo stood out in a box of its own.</remarks>
        protected override void OnBackColorChanged (EventArgs e)
        {
            edit.Style.BackgroundPaintColor = Style.BackgroundPaintColor;
            edit.Invalidate ();
            base.OnBackColorChanged (e);
        }

        /// <inheritdoc/>
        /// <remarks>The edit region's text takes the combo's own ForeColor, ahead of any colour a theme gives text boxes.</remarks>
        protected override void OnForeColorChanged (EventArgs e)
        {
            edit.Style.ForegroundPaintColor = Style.ForegroundPaintColor;
            edit.Invalidate ();
            base.OnForeColorChanged (e);
        }

        /// <summary>Whether the combo has an editable text region: every style except DropDownList.</summary>
        internal bool IsEditable => drop_down_style != ComboBoxStyle.DropDownList;

        // The renderer needs to know whether the child is painting the text, and the tests need to
        // reach the region the caret lives in.
        internal TextBox EditRegion => edit;

        /// <summary>Text shown, dimmed, while nothing is selected; a derived combo sets it (Telerik's NullText).</summary>
        /// <remarks>The editable region shows it as its placeholder; a drop-down list draws it itself (W6
        /// mechanisms, #176).</remarks>
        internal string EmptyText {
            get => empty_text;
            set {
                empty_text = value ?? string.Empty;
                edit.PlaceholderText = empty_text;
                Invalidate ();
            }
        }

        private string empty_text = string.Empty;

        // The list a combo box drops down is a real ListBox, and the combo's items are that list's items.
        // This subclass exists only so the collection they live in is a ComboBox.ObjectCollection -- the
        // type name WinForms code uses for a combo's items -- rather than the list box's own.
        private sealed class PopupList : ListBox
        {
            private readonly ComboBox owner;

            internal PopupList (ComboBox owner) => this.owner = owner;

            // The drop-down paints, searches and sorts through this; the display member, the Format
            // event and the format settings all belong to the combo, so the combo answers (LST-27).
            public override string GetItemText (object? item) => owner.GetItemText (item);

            // Upstream's drop-down window in a ported app; a Simple combo's list is the list box's field.
            internal override bool PaintsUpstreamDropDown => FieldUpstreamLook.Applies && !owner.IsSimple;

            internal override bool UpstreamDropDownFocusCue => owner.DropDownStyle == ComboBoxStyle.DropDownList;

            // The combo's colours: its own BackColor, white unless set (not the near-white face of a DropDownList's
            // field), and its ForeColor, which the list shows even where a DropDownList's field draws WindowText.
            internal override System.Drawing.Color? UpstreamDefaultBackColor
                => PaintsUpstreamDropDown ? owner.Style.BackgroundPaintColor ?? FieldUpstreamLook.Window : base.UpstreamDefaultBackColor;

            internal override System.Drawing.Color UpstreamDropDownForeColor => owner.GetEffectiveForegroundColor ();

            // Hosted inside a Simple combo, the list is part of the combo rather than a stop of its
            // own: the native simple combo keeps the focus in its edit control while the list is
            // clicked (ComboBox/ComboBox.cs reaches the list only through ChildWndProc). In the popup
            // it is selectable as before.
            internal void SetHostedInline (bool inline)
            {
                SetStyle (ControlStyles.Selectable, !inline);
                TabStop = !inline;
            }

            // The list's own mouse and keys are the user's: a click or an arrow in the visible list of
            // a Simple combo commits (CBN_SELENDOK) exactly as a pick from the drop-down does, and only
            // an open drop-down used to count as the user's (see ListBox_SelectedIndexChanged).
            private void AsUser (Action action)
            {
                var was = owner.user_selecting;
                owner.user_selecting = true;

                try {
                    action ();
                } finally {
                    owner.user_selecting = was;
                }
            }

            /// <inheritdoc/>
            protected override void OnMouseDown (MouseEventArgs e)
            {
                if (owner.IsSimple && e.Button == MouseButtons.Left)
                    owner.FocusEditRegion ();

                AsUser (() => base.OnMouseDown (e));
            }

            /// <inheritdoc/>
            protected override void OnMouseUp (MouseEventArgs e) => AsUser (() => base.OnMouseUp (e));

            /// <inheritdoc/>
            protected override void OnKeyDown (KeyEventArgs e) => AsUser (() => base.OnKeyDown (e));

            // ComboBox.ObjectCollection spelled in full deliberately. Unqualified, `ObjectCollection`
            // binds to the one inherited from ListBox -- a base class is searched before the enclosing
            // class -- so this silently built the wrong type and the cast in ComboBox.Items threw.
            protected override ListBox.ObjectCollection CreateItemCollection () => new ComboBox.ObjectCollection (this);
        }

        /// <inheritdoc/>
        protected override Padding DefaultPadding => new Padding (4, 0, 3, 0);

        /// <inheritdoc/>
        protected override Size DefaultSize => new Size (120, 28);

        /// <summary>
        /// The default ControlStyle for all instances of ComboBox.
        /// </summary>
        public new static readonly ControlStyle DefaultStyle = new ControlStyle (Control.DefaultStyle,
            (style) => {
                style.Border.Width = 1;
                style.BackgroundColor = Theme.ControlMidColor;
            });

        /// <summary>
        /// The default focus (<c>:focus</c>) ControlStyle for all instances of ComboBox. It paints exactly like <see cref="DefaultStyle"/>
        /// until a CSS rule sets a look, so a theme can draw a focus ring.
        /// </summary>
        public new static readonly ControlStyle DefaultStyleFocus = new ControlStyle (DefaultStyle);

        /// <summary>
        /// Gets the default style for all controls of this type while focused with focus cues showing -- the CSS
        /// <c>:focus-visible</c> pseudo-class. It inherits from <see cref="DefaultStyleFocus"/>.
        /// </summary>
        public new static readonly ControlStyle DefaultStyleFocusVisible = new ControlStyle (DefaultStyleFocus);

        /// <inheritdoc/>
        public override ControlStyle StyleFocus { get; } = new ControlStyle (DefaultStyleFocus);

        /// <inheritdoc/>
        public override ControlStyle StyleFocusVisible { get; } = new ControlStyle (DefaultStyleFocusVisible);

        internal override bool UsesFocusStyle => true;

        internal override bool UsesThemedInset => true;

        // The focus is in the edit region of an editable combo, or in the list, while it is the combo that looks focused.
        internal override bool HasFocusForStyle => HasKeyboardFocus;

        // As a browser does: a field that takes typing always shows its focus, a plain list only for the keyboard.
        internal override bool FocusIsAlwaysVisible => IsEditable;

        /// <inheritdoc/>
        public override Rectangle PaddedClientRectangle {
            get {
                var area = base.PaddedClientRectangle;

                // The left side only: the right one is the gap to the drop-down glyph.
                if (ThemedInset is { } inset) {
                    var extra = LogicalToDeviceUnits (inset) - LogicalToDeviceUnits (Padding.Left);
                    area = new Rectangle (area.X + extra, area.Y, Math.Max (0, area.Width - extra), area.Height);
                }

                return area;
            }
        }

        /// <inheritdoc/>
        protected override void Dispose (bool disposing)
        {
            base.Dispose (disposing);

            // Only from Dispose (): a finalizer runs on the GC's thread, and closing the drop-down's window there throws
            // (Avalonia: "The calling thread cannot access this object") and takes the process down. The windows are
            // the finalizer's to leave alone; they are not unmanaged resources of this control.
            if (!disposing)
                return;

            popup?.Close ();
            popup = null;

            suggest_popup?.Close ();
            suggest_popup = null;
            suggest_list?.Dispose ();

            popup_listbox.Dispose ();
        }

        /// <summary>
        /// Raised when the drop down portion of the ComboBox is closed.
        /// </summary>
        public event EventHandler? DropDownClosed;

        /// <summary>
        /// Raised when the drop down portion of the ComboBox is opened.
        /// </summary>
        public event EventHandler? DropDownOpened;

        /// <summary>Raised when the user commits a selection from the drop-down (not on programmatic changes).</summary>
        public event EventHandler? SelectionChangeCommitted;

        /// <summary>
        /// Gets or sets the appearance and behavior of the combo box.
        /// </summary>
        public ComboBoxStyle DropDownStyle {
            get => drop_down_style;
            set {
                if (drop_down_style == value)
                    return;

                var was_simple = IsSimple;

                // A Simple combo has no drop-down, so one that is open closes before its list moves.
                if (value == ComboBoxStyle.Simple)
                    DroppedDown = false;

                drop_down_style = value;

                // DropDownList is the one style with no text region. Showing or hiding the child is
                // the whole difference between a combo you can type into and one you cannot -- which
                // is why the two styles used to look and behave identically (LST-07).
                edit.Visible = IsEditable;

                if (IsSimple != was_simple)
                    MoveListForStyle (was_simple);

                PerformLayout ();

                DropDownStyleChanged?.Invoke (this, EventArgs.Empty);
                Invalidate ();
            }
        }

        private ComboBoxStyle drop_down_style = ComboBoxStyle.DropDown;

        /// <summary>Whether the list is always showing, under the edit region, inside the control.</summary>
        internal bool IsSimple => drop_down_style == ComboBoxStyle.Simple;

        // Upstream's DefaultSimpleStyleHeight, and its _requestedHeight: the height a Simple combo is
        // given when it becomes Simple, updated by every height set while it is Simple
        // (ComboBox/ComboBox.cs, SetBoundsCore and OnHandleCreated). Logical pixels.
        private const int DefaultSimpleStyleHeight = 150;
        private int requested_height = DefaultSimpleStyleHeight;

        // The height the control had before it became Simple, given back when it stops being Simple.
        // Upstream's native combo forces its own one-line height there instead; this control's
        // other styles are freely sized, so the height the application chose is the one to restore.
        private int height_before_simple = -1;

        // Moves the list -- the one holding the items -- between the drop-down popup and this control.
        // The items ARE that list's items, so a Simple combo cannot have a second list of its own; its
        // list is this one, hosted as an implicit child under the edit region, as upstream's simple
        // combo hosts the native list box as a child window (ComboBox/ComboBox.cs, OnHandleCreated:
        // "If it's a simple dropdown list, the first HWND is the list box").
        private void MoveListForStyle (bool wasSimple)
        {
            if (IsSimple) {
                popup_listbox.Parent?.Controls.Remove (popup_listbox);

                popup_listbox.Dock = DockStyle.None;
                popup_listbox.SelectItemOnMouseUp = false;
                popup_listbox.ShowHover = false;
                popup_listbox.SetHostedInline (true);

                Controls.AddImplicitControl (popup_listbox);

                if (Created)
                    popup_listbox.CreateControl ();

                height_before_simple = Height;
                Height = requested_height;
            } else if (wasSimple) {
                Controls.RemoveImplicitControl (popup_listbox);

                // What the drop-down needs: filling the popup, and a pick on release, so the release
                // does not leak to whatever is under a popup that closed on the press.
                popup_listbox.SetHostedInline (false);
                popup_listbox.Dock = DockStyle.Fill;
                popup_listbox.SelectItemOnMouseUp = true;
                popup_listbox.ShowHover = true;

                Height = height_before_simple > 0 ? height_before_simple : DefaultSize.Height;
            }
        }

        /// <inheritdoc/>
        /// <remarks>An editable combo selects its text when it gets the focus, as upstream's does (the native
        /// combo selects its edit's text on focus), unless the program chose a selection. A press is no
        /// exception: measured on WinForms, a press in the text, past it or on the drop-down button selected
        /// it all. A DropDown combo first in tab order opened with its text unselected.</remarks>
        protected override void OnGotFocus (EventArgs e)
        {
            base.OnGotFocus (e);

            if (IsEditable && edit.SelectionLength == 0)
                edit.SelectAll ();

            edit.Invalidate ();
        }

        /// <inheritdoc/>
        protected override void OnLostFocus (EventArgs e)
        {
            base.OnLostFocus (e);

            // The selection stays; it only stops being painted (HideSelection), as for a text box.
            edit.Invalidate ();
        }

        /// <summary>Whether the keyboard is on this combo: on the control itself or in its edit region.</summary>
        /// <remarks><see cref="Control.ContainsFocus"/> does not see the edit region, which is an implicit child.</remarks>
        internal bool HasKeyboardFocus => Focused || edit.Focused || popup_listbox.Focused;

        // A click in a Simple combo's list leaves the caret where it was, in the edit region.
        private void FocusEditRegion ()
        {
            if (!edit.Focused && edit.CanFocus)
                edit.Focus ();
        }

        /// <inheritdoc/>
        /// <remarks>While the style is <see cref="ComboBoxStyle.Simple"/> a height set here is
        /// remembered as the height to use whenever the combo becomes Simple again, as upstream's
        /// <c>SetBoundsCore</c> keeps <c>_requestedHeight</c>; and with <see cref="IntegralHeight"/>
        /// the list is snapped to whole items and the control with it, as the native simple combo
        /// sizes itself unless <c>CBS_NOINTEGRALHEIGHT</c> is set.</remarks>
        protected override void SetBoundsCore (int x, int y, int width, int height, BoundsSpecified specified)
        {
            if (IsSimple) {
                if ((specified & BoundsSpecified.Height) != BoundsSpecified.None)
                    requested_height = height;

                height = SimpleHeightFor (height);
            }

            base.SetBoundsCore (x, y, width, height, specified);
        }

        // The edit band of a Simple combo: one line, as tall as the other styles' preferred height.
        // Logical, measured from the control's top edge.
        private int SimpleEditBandHeight => PreferredSingleLineHeight;

        // The list overlaps the band's bottom pixel so its top border is the line under the edit
        // region rather than a second line beneath the combo's own.
        private int SimpleListTop => SimpleEditBandHeight - 1;

        // A requested Simple height, adjusted so the list shows whole items when IntegralHeight asks.
        private int SimpleHeightFor (int height)
        {
            var list_height = Math.Max (0, height - SimpleListTop);

            if (IntegralHeight)
                list_height = popup_listbox.IntegralHeightFor (list_height);

            return SimpleListTop + list_height;
        }

        /// <summary>The visible list of a Simple combo, in LOGICAL units relative to the control.</summary>
        internal Rectangle SimpleListLogicalBounds
            => new Rectangle (0, SimpleListTop, Width, Math.Max (0, Height - SimpleListTop));

        /// <summary>Raised when the drop-down portion is shown.</summary>
        /// <remarks>The counterpart of <see cref="DropDownClosed"/>. <see cref="DropDownOpened"/> is
        /// raised alongside it; both exist because this control had the latter before the WinForms
        /// name was added, and removing it would break code already using it.</remarks>
        public event EventHandler? DropDown;

        /// <summary>Raised when <see cref="DropDownStyle"/> changes.</summary>
        public event EventHandler? DropDownStyleChanged;

        /// <summary>Raised when the text changes because the user edited it, rather than because the
        /// selection changed.</summary>
        public event EventHandler? TextUpdate;

        /// <summary>Gets or sets the flat-style appearance of the combo box.</summary>
        public FlatStyle FlatStyle { get; set; } = FlatStyle.Standard;

        /// <summary>The logical width the drop-down glyph strip occupies on the right.</summary>
        /// <remarks>Lives on the control, not the renderer, because the edit region's bounds and the
        /// painted text area have to agree exactly -- two definitions of the same 15 pixels is how a
        /// caret ends up drawn under the glyph. <c>ComboBoxRenderer.GLYPH_SIZE</c> is this value.</remarks>
        internal const int DropDownGlyphWidth = 15;

        /// <summary>The text area, in DEVICE pixels: what the renderer paints into.</summary>
        internal Rectangle EditAreaDeviceBounds {
            get {
                var area = PaddedClientRectangle;

                // A Simple combo has no drop-down button, and its text region is the one-line band at
                // the top: the list is under it.
                if (IsSimple) {
                    var inset = DeviceClientRectangle.Top + LogicalToDeviceUnits (Padding.Bottom);
                    var bottom = LogicalToDeviceUnits (SimpleListTop) - inset;
                    area.Height = Math.Max (0, Math.Min (area.Bottom, bottom) - area.Top);

                    return area;
                }

                area.Width -= LogicalToDeviceUnits (DropDownGlyphWidth);

                return area;
            }
        }

        /// <summary>The same area in LOGICAL units: what the child edit control's Bounds need.</summary>
        /// <remarks>Child bounds are logical while <see cref="Control.PaddedClientRectangle"/> is device --
        /// the same conversion <c>DataGridView</c> does when it positions a cell editor.</remarks>
        internal Rectangle EditAreaLogicalBounds {
            get {
                var area = EditAreaDeviceBounds;

                // A rounded border is stroked one border width in from the bottom edge (SkiaExtensions.DrawBorder), which is the
                // row the edit region ends on: it covered the line between the two corners.
                var border = CurrentStyle.Border;
                if (!IsSimple && Math.Max (Math.Max (border.GetTopLeftRadius (), border.GetTopRightRadius ()), Math.Max (border.GetBottomLeftRadius (), border.GetBottomRightRadius ())) > 0)
                    area.Height = Math.Max (0, area.Height - border.GetWidth ());

                var scale = DeviceDpi / (double) DpiHelper.LogicalDpi;

                // Rounded inwards: the border is one device pixel, so on a scaled display the area starts
                // part way into a logical unit, and rounding to the nearest put the edit over the border.
                var left = (int) Math.Ceiling (area.Left / scale);
                var top = (int) Math.Ceiling (area.Top / scale);

                // Never negative: a combo squeezed to a pixel or two has no whole logical unit inside it.
                return new Rectangle (left, top,
                                      Math.Max (0, (int) Math.Floor (area.Right / scale) - left),
                                      Math.Max (0, (int) Math.Floor (area.Bottom / scale) - top));
            }
        }

        /// <summary>Keeps the edit region over the area the renderer treats as the text area.</summary>
        /// <remarks>Derived rather than stored, for the reason <c>NumericUpDown.OnLayout</c> gives: the
        /// area is a function of the control's size, so every resize has to move it and a layout pass
        /// is the one place that reliably runs for all of them.</remarks>
        protected override void OnLayout (LayoutEventArgs e)
        {
            base.OnLayout (e);

            edit.Bounds = EditAreaLogicalBounds;

            if (IsSimple)
                popup_listbox.Bounds = SimpleListLogicalBounds;
        }

        /// <inheritdoc/>
        /// <remarks>A combo built on a page before the page is shown keeps the size it was made with, so
        /// nothing asks for a layout, and the edit region would stay at its own default over the border.</remarks>
        protected override void OnCreateControl ()
        {
            base.OnCreateControl ();
            PerformLayout ();
        }

        /// <summary>Gets the height the combo box needs at the current font.</summary>
        /// <remarks>One line for the drop-down styles. For <see cref="ComboBoxStyle.Simple"/> it is the
        /// edit line plus a row per item, as upstream's <c>PreferredHeight</c> counts
        /// <c>Items.Count + 1</c> lines for a simple combo.</remarks>
        public int PreferredHeight
            => IsSimple
                ? SimpleListTop + (Math.Max (1, Items.Count) * popup_listbox.ItemHeight) + 2
                : PreferredSingleLineHeight;

        private int PreferredSingleLineHeight
            => TextMeasurer.LogicalLineHeight (this) + Padding.Top + Padding.Bottom + 6;

        /// <summary>Gets the height of the item at the specified index.</summary>
        /// <remarks>In <see cref="DrawMode.OwnerDrawVariable"/> this is the height <see cref="MeasureItem"/>
        /// answered for the item (W6 mechanisms); otherwise every item is <see cref="ItemHeight"/>.</remarks>
        public int GetItemHeight (int index)
        {
            Guard.ThrowIfNegative (index);

            if (DrawMode == DrawMode.OwnerDrawVariable && index < Items.Count)
                return popup_listbox.DeviceToLogicalUnits (popup_listbox.ItemHeightDeviceAt (index));

            return ItemHeight;
        }

        /// <summary>Raises the <see cref="TextUpdate"/> event.</summary>
        protected virtual void OnTextUpdate (EventArgs e) => TextUpdate?.Invoke (this, e);

        /// <summary>Raises the <see cref="DropDown"/> event.</summary>
        protected virtual void OnDropDown (EventArgs e) => DropDown?.Invoke (this, e);

        /// <summary>Gets or sets the data source for the ComboBox.</summary>
        /// <remarks>See <see cref="ListBox.DataSource"/>: raises <see cref="ListControl.DataSourceChanged"/>,
        /// and a null source empties the list and clears <see cref="DisplayMember"/>, as upstream's
        /// <c>ComboBox.OnDataSourceChanged</c> does (<c>LST-28</c>).</remarks>
        public override object? DataSource {
            get => _dataSource;
            set {
                if (ReferenceEquals (_dataSource, value))
                    return;

                _dataSource = value;
                source_tracker.Attach (value, value is null ? null : BindingContext);

                if (value is null) {
                    SelectedIndex = -1;
                    Items.Clear ();
                } else {
                    RefreshDataSource ();
                }

                OnDataSourceChanged (EventArgs.Empty);

                if (value is null)
                    DisplayMember = string.Empty;
            }
        }

        // See ListBox: re-reads the source when it changes and keeps the selection and the source's
        // current-item position in step.
        private readonly DataSourceBinding.ListSourceTracker source_tracker;

        // The list's data connection follows the binding context exactly as its DataBindings do:
        // upstream's ListControl.OnBindingContextChanged re-runs SetDataConnection. A list bound in
        // designer order would otherwise keep the provisional context's manager and drift from every
        // other control on the form (BND-26).
        internal override void UpdateBindings ()
        {
            base.UpdateBindings ();

            if (HasInheritedOrOwnBindingContext)
                source_tracker.Rebind (_dataSource, BindingContextForBindings);
        }

        /// <summary>Gets or sets the property to display from the data source.</summary>
        /// <remarks>Raises <see cref="ListControl.DisplayMemberChanged"/> on a real change (<c>LST-28</c>).</remarks>
        public override string DisplayMember {
            get => _displayMember;
            set {
                value ??= string.Empty;

                if (_displayMember == value)
                    return;

                _displayMember = value;
                RefreshDataSource ();
                OnDisplayMemberChanged (EventArgs.Empty);
                Invalidate ();
            }
        }

        /// <summary>Gets or sets the property used as the value from the data source.</summary>
        /// <remarks>Raises <see cref="ListControl.ValueMemberChanged"/> and then
        /// <see cref="ListControl.SelectedValueChanged"/>, as upstream's setter does (<c>LST-28</c>).</remarks>
        public override string ValueMember {
            get => _valueMember;
            set {
                value ??= string.Empty;

                if (_valueMember == value)
                    return;

                _valueMember = value;
                OnValueMemberChanged (EventArgs.Empty);
                OnSelectedValueChanged (EventArgs.Empty);
            }
        }

        [UnconditionalSuppressMessage ("Trimming", "IL2075", Justification = "Data binding requires runtime reflection.")]
        private void RefreshDataSource ()
        {
            var list = DataSourceBinding.AsList (_dataSource);

            if (list is null)
                return;

            Items.Clear ();

            // The BOUND OBJECTS go in, not their display text: WinForms keeps the source items as the
            // control's items (so SelectedItem is e.g. a DataRowView the caller can cast) and uses
            // DisplayMember only when rendering, via GetItemText. Storing strings instead made
            // SelectedItem a String and broke every cast in a SelectedIndexChanged handler.
            foreach (var item in list)
                Items.Add (item);

            // WinForms selects the first row when a non-empty source is bound; without this, code that
            // binds a source and immediately reads/sets the selection sees an unselected control.
            if (Items.Count > 0 && SelectedIndex < 0 && SelectsBoundPosition)
                SelectedIndex = 0;
        }

        /// <summary>Whether binding a source selects its current item, as a WinForms combo does; a derived list
        /// whose selection is not its value (a checked list) leaves it unselected.</summary>
        internal virtual bool SelectsBoundPosition => true;

        /// <summary>
        /// Gets or sets whether the drop down portion of the ComboBox is currently shown.
        /// </summary>
        /// <remarks>Always false for <see cref="ComboBoxStyle.Simple"/>, whose list is never dropped: it
        /// is showing all the time inside the control, and setting this opens nothing.</remarks>
        public bool DroppedDown {
            get => !IsSimple && (popup?.Visible == true || native_picker_open);
            set {
                // The platform's own picker closes itself, by a choice or a dismissal, and says so through
                // its callback. Losing focus to it (OnDeselected) must not report it closed.
                if (native_picker_open && !value)
                    return;

                if (DroppedDown && !value) {
                    popup?.Hide ();
                    OnDropDownClosed (EventArgs.Empty);
                } else if (!DroppedDown && value && !IsSimple) {
                    if (FindWindow () is not WindowBase window)
                        throw new InvalidOperationException ("Cannot drop down a ComboBox that is not parented to a window");

                    if (TryShowNativePicker ())
                        return;

                    // The suggestions and the drop-down are never open together (LST-07).
                    CloseSuggestions ();

                    popup ??= new PopupWindow (window) { AccessibleOwner = this, OwnerHasKeyboard = true };

                    popup.Controls.Add (popup_listbox);
                    popup.Size = ComputePopupSize ();

                    // A highlight left from the last time open goes; upstream's starts on the selected item.
                    popup_listbox.Items.HoveredIndex = -1;

                    // Upstream's list hangs from the combo's left edge; here it sat a pixel to the right.
                    popup.Show (this, popup_listbox.PaintsUpstreamDropDown ? 0 : 1, Height);

                    OnDropDownOpened (EventArgs.Empty);
                }
            }
        }

        private bool native_picker_open;

        // A phone has its own way to pick from a list, and a finger misses the small popup (#438). Only for a
        // DropDownList: an editable combo's text box is part of the control, and the picker would hide it.
        private bool TryShowNativePicker ()
        {
            if (drop_down_style != ComboBoxStyle.DropDownList || Items.Count == 0)
                return false;

            if (Backends.Platform.Backend is not Backends.IItemPickerBackend { PrefersNativeItemPicker: true } picker)
                return false;

            CloseSuggestions ();

            var texts = new string[Items.Count];
            for (var i = 0; i < texts.Length; i++)
                texts[i] = GetItemText (Items[i]);

            // Set before the request: a picker may answer from inside it.
            native_picker_open = true;

            if (!picker.ShowItemPicker (null, texts, SelectedIndex, NativePickerClosed)) {
                native_picker_open = false;
                return false;
            }

            OnDropDownOpened (EventArgs.Empty);
            return true;
        }

        private void NativePickerClosed (int index)
        {
            if (!native_picker_open)
                return;

            // Closed first, so the commit below is the user's (user_selecting) and not an open popup's.
            native_picker_open = false;

            if (index > -1 && index < Items.Count && index != SelectedIndex) {
                user_selecting = true;
                try {
                    SelectedIndex = index;
                } finally {
                    user_selecting = false;
                }
            }

            OnDropDownClosed (EventArgs.Empty);
        }

        // The drop-down list's size. Width: DropDownWidth when set, otherwise the widest item text
        // (never narrower than the control, and capped so a stray long entry can't throw a list off
        // the screen). Height: MaxDropDownItems rows, or fewer when there are fewer items. The old
        // code hard-coded Size(Width, 102), which clipped every item longer than the control -- the
        // font-family pickers in ReportDesigner showed "Times New Ro…".
        internal Size ComputePopupSize ()
        {
            if (popup_listbox.PaintsUpstreamDropDown)
                return UpstreamPopupSize ();

            var itemHeight = popup_listbox.ItemHeight;
            var rows = Math.Max (1, Math.Min (Items.Count, MaxDropDownItems));
            var height = DropDownHeight != DefaultDropDownHeight
                ? DropDownHeight
                : rows * itemHeight + 2;   // + the 1px popup border top and bottom

            int width;
            if (DropDownWidth > 0) {
                width = DropDownWidth;
            } else {
                width = Width;
                foreach (var item in Items) {
                    var text = GetItemText (item);
                    if (string.IsNullOrEmpty (text))
                        continue;
                    var w = (int)Math.Ceiling (TextMeasurer.MeasureText (text, popup_listbox).Width) + 6;
                    if (w > width)
                        width = w;
                }

                if (Items.Count > MaxDropDownItems)
                    width += SystemInformation.VerticalScrollBarWidth;

                width = Math.Min (width, Math.Max (Width * 3, 480));
            }

            return new Size (width, height);
        }

        // Upstream's (visual styles on) drop-down, measured on WinForms (.NET 10): as wide as the combo, or
        // DropDownWidth where that is wider, whatever its items' text; up to 30 rows tall, plus the one-pixel line
        // top and bottom, whatever MaxDropDownItems says (the common controls' own limit); a DropDownHeight other
        // than the default is the height. Here the list widened to its longest item, plus a scroll bar, and stopped
        // at MaxDropDownItems rows.
        internal const int UpstreamDropDownRows = 30;

        private Size UpstreamPopupSize ()
        {
            var rows = Math.Min (Math.Max (Items.Count, 1), UpstreamDropDownRows);
            var height = DropDownHeight != DefaultDropDownHeight ? DropDownHeight : rows * popup_listbox.ItemHeight + 2;

            return new Size (Math.Max (Width, DropDownWidth), height);
        }

        // The nested ObjectCollection needs the list the items actually live on.
        internal ListBox PopupListBox => popup_listbox;

        /// <summary>
        /// Gets the collection of items contained by this ComboBox.
        /// </summary>
        /// <remarks>Typed as the nested <see cref="ObjectCollection"/>, the name WinForms code writes when
        /// it re-exposes a combo's items. The cast always holds: <see cref="PopupList"/> is the only thing
        /// that builds this collection and it builds exactly this type.</remarks>
        public ObjectCollection Items => (ObjectCollection)popup_listbox.Items;

        // When the selected item of the popup ListBox changes, update the ComboBox
        private void ListBox_SelectedIndexChanged (object? sender, EventArgs e)
        {
            // Move the bound source's current item with the selection, so a BindingSource driving a
            // detail view follows what the user picked here.
            source_tracker.OnSelectionChanged (popup_listbox.SelectedIndex);

            // Upstream's drop-down has the one highlight: an arrow key moves it off the row under the mouse.
            if (popup_listbox.PaintsUpstreamDropDown)
                popup_listbox.Items.HoveredIndex = -1;

            var index = popup_listbox.SelectedIndex;

            // Only the popup-closing and commit logic is index-conditional. The raise used to be too
            // (`if (index > -1)`), so clearing the selection announced nothing: a "Clear filter" button
            // setting SelectedIndex = -1 left every dependent control showing the old choice, and the
            // bound source was never moved off it (LST-06).
            // The drop-down is only open when the user is actively picking (mouse/keyboard); a
            // programmatic SelectedIndex/SelectedItem/Text change runs with it closed. Captured before
            // closing so SelectionChangeCommitted fires only for user commits (WinForms). Arrow keys
            // and the wheel on a CLOSED combo commit too -- Windows sends CBN_SELENDOK for them as it
            // does for a pick from the list -- and they used to be missed (LST-32).
            var userDriven = index > -1 && (DroppedDown || user_selecting);

            // Commit FIRST: upstream's notification order is CBN_SELENDOK, then (for a mouse pick)
            // CBN_CLOSEUP, then CBN_SELCHANGE, which is the text update and SelectedIndexChanged
            // (ComboBox/ComboBox.cs, WmReflectCommand and the table above it). It used to come last.
            if (userDriven)
                OnSelectionChangeCommitted (e);

            // The popup goes now, but DropDownClosed waits until Text holds the choice: a handler that
            // reads Text there gets the picked item on WinForms, and got the previous one here (#795).
            var closing = index > -1 && !suppress_popup_close && !IsSimple && popup?.Visible == true;

            if (closing)
                popup!.Hide ();

            Invalidate ();

            // The combo's Text IS its selection, and Control.Text is the only thing that raises
            // TextChanged -- which nothing wrote, so TextChanged never fired for a combo at all. That
            // is what validation, dirty-tracking and a Binding on Text all listen to (LST-09).
            // Assigned through SetTextCore, not base.Text: the edit region has to show the newly
            // selected item too, and not through this class's own Text setter, which would resolve the
            // string back to an index and recurse.
            SetTextCore (index >= 0 ? GetItemText (SelectedItem) : string.Empty);

            if (closing)
                OnDropDownClosed (EventArgs.Empty);

            OnSelectedIndexChanged (e);

            // The user's choice is then selected in the edit, as upstream's native combo selects it: measured
            // on WinForms, a pick from the list and an Up arrow in a focused combo both left the new text
            // selected (it was not yet during SelectedIndexChanged).
            if (userDriven && IsEditable && HasKeyboardFocus)
                edit.SelectAll ();
        }

        // Set while a keystroke or wheel notch on the combo itself is moving the selection, so the
        // change counts as the user's (see ListBox_SelectedIndexChanged).
        private bool user_selecting;

        // Hands a navigation key to the list, which acts on key DOWN (LST-35). Alt+Up/Down is the
        // drop-down toggle, handled on key up, so it is not navigation.
        internal void NavigateList (KeyEventArgs e)
        {
            // An open suggestion list has the arrow keys, Enter and Escape before the drop-down does.
            if (HandleSuggestionKey (e))
                return;

            if (e.Alt || e.Handled)
                return;

            // If you mouse click an item we automatically close the dropdown,
            // we don't want that behavior when using the keyboard.
            suppress_popup_close = true;
            user_selecting = true;

            try {
                popup_listbox.RaiseKeyDown (e);
            } finally {
                suppress_popup_close = false;
                user_selecting = false;
            }
        }

        /// <inheritdoc/>
        internal override bool HandlesMouseWheel => true;

        /// <inheritdoc/>
        /// <remarks>A notch moves the selection one item, clamped at the ends, while the combo has the
        /// focus and its list is closed -- what the native control does with <c>WM_MOUSEWHEEL</c>. It
        /// had no wheel handling at all (<c>LST-40</c>). With the list open the wheel belongs to the list.</remarks>
        protected override void OnMouseWheel (MouseEventArgs e)
        {
            base.OnMouseWheel (e);
            WheelSelect (e);
        }

        internal void WheelSelect (MouseEventArgs e)
        {
            if (!Enabled || DroppedDown || e.Delta == 0 || Items.Count == 0 || !(Focused || edit.Focused))
                return;

            // Wheel up (positive delta) is towards the top of the list.
            var target = SelectedIndex + (e.Delta > 0 ? -1 : 1);
            target = Math.Max (0, Math.Min (Items.Count - 1, target));

            if (target == SelectedIndex)
                return;

            user_selecting = true;

            try {
                SelectedIndex = target;
            } finally {
                user_selecting = false;
            }
        }

        /// <inheritdoc/>
        protected override void OnClick (EventArgs e)
        {
            base.OnClick (e);

            DroppedDown = !DroppedDown;
        }

        /// <inheritdoc/>
        protected override void OnDeselected (EventArgs e)
        {
            base.OnDeselected (e);

            DroppedDown = false;
            CloseSuggestions ();
        }

        /// <summary>
        /// Raises the DropDownClosed event.
        /// </summary>
        protected virtual void OnDropDownClosed (EventArgs e) => DropDownClosed?.Invoke (this, e);

        /// <summary>
        /// Raises the DropDownOpened event.
        /// </summary>
        protected virtual void OnDropDownOpened (EventArgs e)
        {
            DropDownOpened?.Invoke (this, e);
            OnDropDown (e);     // the WinForms-named event; see DropDown
        }

        /// <summary>Puts a typed character into the edit region.</summary>
        /// <remarks>
        /// The combo is the tab stop and the edit region is implicit, so a keyboard-focused combo -- and
        /// any caller raising input at the control, which is how WinForms code and the tests both treat
        /// a combo -- delivers characters here rather than to the child. Real focus inside the child,
        /// after a click in the text area, bypasses this: key input goes straight to the focused
        /// control (see <c>Control.RaiseKeyPress</c>), so there is no double insert.
        /// </remarks>
        protected override void OnKeyPress (KeyPressEventArgs e)
        {
            base.OnKeyPress (e);

            if (IsEditable && !edit.Selected)
                edit.RaiseKeyPress (e);
        }

        /// <inheritdoc cref="OnKeyPress" path="/remarks"/>
        protected override void OnKeyDown (KeyEventArgs e)
        {
            base.OnKeyDown (e);

            if (HandleSuggestionKey (e))
                return;

            // Editing keys only. Up/Down/Enter/Escape stay with the LIST -- they are acted on in
            // OnKeyUp below -- which is why this cannot simply forward everything.
            if (IsEditable && !edit.Selected && !e.Handled
                && e.KeyCode.In (Keys.Back, Keys.Delete, Keys.Left, Keys.Right, Keys.Home, Keys.End)) {
                edit.RaiseKeyDown (e);
                return;
            }

            // An editable combo's letters, Space and caret keys are the edit region's; only the list
            // keys navigate. A drop-down list has no text, so every key -- type-ahead letters
            // included -- is the list's, as in the native control.
            if (!IsEditable || e.KeyCode.In (Keys.Up, Keys.Down, Keys.PageUp, Keys.PageDown))
                NavigateList (e);
        }

        /// <inheritdoc/>
        protected override void OnKeyUp (KeyEventArgs e)
        {
            // Enter commits what was typed: resolving it against the items is the Text setter's job, so
            // a typed "item3" selects item 3 instead of leaving the control text-only (LST-07). Before
            // the branches below, which close the drop-down and return.
            //
            // Unconditional, deliberately. Guarding it with `edit.Text != base.Text` looks like an
            // obvious short-circuit and is dead code: the edit region's TextChanged has already
            // written base.Text, so the two are always equal here and the commit never ran.
            if (e.KeyCode == Keys.Enter && IsEditable)
                Text = edit.Text;

            // Alt+Up/Down toggles the dropdown
            if (e.Alt && e.KeyCode.In (Keys.Up, Keys.Down)) {
                DroppedDown = !DroppedDown;
                e.Handled = true;
                return;
            }

            // If dropdown is shown, Esc/Enter will close it
            if (e.KeyCode.In (Keys.Escape, Keys.Enter) && DroppedDown) {
                DroppedDown = false;
                e.Handled = true;
                return;
            }

            base.OnKeyUp (e);
        }

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            base.OnPaint (e);

            // The edit region sits inside the theme's border and padding-inline, which a theme, a class or a ThemeScope can change
            // with no layout to follow.
            if (edit.Bounds != EditAreaLogicalBounds)
                edit.Bounds = EditAreaLogicalBounds;

            RenderManager.Render (this, e);
        }

        /// <summary>
        /// Raises the SelectedIndexChanged event.
        /// </summary>
        /// <remarks>
        /// SelectedItemChanged, SelectedValueChanged, then SelectedIndexChanged: upstream's
        /// <c>SelectedIndex</c> setter raises the item event before <c>OnSelectedIndexChanged</c>, whose
        /// base call raises the value event before its own handlers run (<c>ComboBox/ComboBox.cs</c>,
        /// <c>ListControl/ListControl.cs</c>). This raised the index event first (<c>LST-31</c>).
        /// </remarks>
        protected virtual void OnSelectedIndexChanged (EventArgs e)
        {
            OnSelectedItemChanged (e);
            OnSelectedValueChanged (e);
            SelectedIndexChanged?.Invoke (this, e);
        }

        /// <summary>Raised when the selected item changes.</summary>
        public event EventHandler? SelectedItemChanged;

        /// <summary>Raises the <see cref="SelectedItemChanged"/> event.</summary>
        protected virtual void OnSelectedItemChanged (EventArgs e) => SelectedItemChanged?.Invoke (this, e);

        /// <summary>Raises the SelectionChangeCommitted event.</summary>
        protected virtual void OnSelectionChangeCommitted (EventArgs e) => SelectionChangeCommitted?.Invoke (this, e);

        /// <summary>
        /// Gets or sets the index of the currently selected item.  Returns -1 if no item is selected.
        /// </summary>
        public override int SelectedIndex {
            get => popup_listbox.SelectedIndex;
            set => popup_listbox.SelectedIndex = value;
        }

        /// <summary>
        /// Gets or sets the currently selected item, if any.
        /// </summary>
        public object? SelectedItem {
            get => popup_listbox.SelectedItem;
            set => popup_listbox.SelectedItem = value;
        }

        /// <summary>
        /// Raised when the value of the SelectedIndex property changes.
        /// </summary>
        public event EventHandler? SelectedIndexChanged;

        /// <summary>Gets or sets the width of the drop-down list. 0 means match control width.</summary>
        public int DropDownWidth { get; set; }

        /// <summary>Gets or sets the maximum number of items shown in the drop-down list.</summary>
        public int MaxDropDownItems { get; set; } = 8;

        private bool _sorted;

        /// <summary>Gets or sets whether the combo box items are sorted alphabetically.</summary>
        public bool Sorted {
            get => _sorted;
            set {
                if (_sorted == value)
                    return;

                _sorted = value;

                if (_sorted)
                    SortItems ();
            }
        }

        // Sorts the current items in ascending order by their display text, matching
        // WinForms' behavior when Sorted is set to true. The selection is preserved.
        private void SortItems ()
        {
            if (Items.Count < 2)
                return;

            var selected = SelectedItem;

            var sorted = Items.Cast<object> ()
                              .OrderBy (i => GetItemText (i), StringComparer.CurrentCulture)
                              .ToList ();

            Items.Clear ();

            foreach (var item in sorted)
                Items.Add (item);

            if (selected is not null) {
                var index = Items.IndexOf (selected);
                if (index >= 0)
                    SelectedIndex = index;
            }
        }

        /// <summary>Gets or sets whether the selection is hidden when the control loses focus. Stub in Majorsilence.Forms.</summary>
        public bool HideSelection { get; set; }

        // Left unread deliberately. HideSelection is not an upstream ComboBox member, and this control
        // has no list of its own to paint a selection in -- the drop-down is a separate control. The
        // default is corrected from true to false so the property at least stops describing behaviour
        // the control does not have; wiring it would mean inventing a paint site. Recorded in
        // docs/behaviour-gap/lists.md rather than faked.

        // The four members below forward to the edit region unconditionally, including for
        // DropDownList where it is hidden. That is deliberate: one store means a style switch carries
        // MaxLength and the selection with it, and it is the edit region's own document that defines
        // what these mean (see TextBox.SelectionStart's remarks on the caret-vs-anchor question).
        // They were stored ints that nothing read, so SelectAll left SelectionLength at 0 (LST-07).

        /// <summary>Gets or sets the starting position of text selected in the editable portion.</summary>
        public int SelectionStart {
            get => edit.SelectionStart;
            set => edit.SelectionStart = value;
        }

        /// <summary>Gets or sets the number of characters selected in the editable portion.</summary>
        public int SelectionLength {
            get => edit.SelectionLength;
            set => edit.SelectionLength = value;
        }

        /// <summary>Gets or sets the text in the editable portion of the ComboBox.</summary>
        /// <remarks>Setting it replaces the selection, or inserts at the caret when nothing is
        /// selected, as <c>TextBoxBase.SelectedText</c> does.</remarks>
        public string SelectedText {
            get => edit.SelectedText;
            set => edit.SelectedText = value ?? string.Empty;
        }

        /// <summary>Gets or sets the maximum number of characters that can be entered in the editable portion.</summary>
        public int MaxLength {
            get => edit.MaxLength;
            set => edit.MaxLength = value;
        }

        /// <summary>Gets or sets whether the height of the ComboBox is limited to prevent partial items.</summary>
        /// <remarks>Applies to the always-visible list of a <see cref="ComboBoxStyle.Simple"/> combo:
        /// the control's height is snapped so the list shows whole items, re-applied to the requested
        /// height whenever this changes, as upstream re-creates the handle and re-applies
        /// <c>_requestedHeight</c>. The drop-down list is always a whole number of rows.</remarks>
        public bool IntegralHeight {
            get => integral_height;
            set {
                if (integral_height == value)
                    return;

                integral_height = value;
                popup_listbox.IntegralHeight = value;

                // Straight to the core: Height = requested_height is skipped when the bounds have not
                // changed, and the point is to re-snap from the height the application asked for.
                if (IsSimple)
                    SetBoundsCore (Left, Top, Width, requested_height, BoundsSpecified.Height);
            }
        }

        private bool integral_height = true;

        /// <summary>Selects a range of text in the editable portion of the ComboBox.</summary>
        public void Select (int start, int length) { SelectionStart = start; SelectionLength = length; }

        // Upstream's DefaultDropDownHeight. While DropDownHeight is at it, MaxDropDownItems sizes the
        // list; any other value is the height (ComboBox/ComboBox.cs, UpdateDropDownHeight).
        private const int DefaultDropDownHeight = 106;
        private int drop_down_height = DefaultDropDownHeight;

        /// <summary>Gets or sets the height in pixels of the drop-down portion.</summary>
        /// <remarks>
        /// Read by the drop-down as of <c>LST-33</c>: at the default of 106 the list is
        /// <see cref="MaxDropDownItems"/> rows tall (fewer when there are fewer items); any other value
        /// is the list's height, as upstream's <c>UpdateDropDownHeight</c> decides. Setting it clears
        /// <see cref="IntegralHeight"/>, and zero or less throws, both as upstream.
        /// </remarks>
        public int DropDownHeight {
            get => drop_down_height;
            set {
                if (value <= 0)
                    throw new ArgumentOutOfRangeException (nameof (value), value, "DropDownHeight must be greater than zero.");

                if (drop_down_height == value)
                    return;

                drop_down_height = value;
                IntegralHeight = false;
            }
        }

        // Only an owner-drawn list has an item height of its own; a normal one is as tall as its font.
        private int item_height;

        /// <summary>Gets or sets the height of an item in the combo box, in logical pixels.</summary>
        /// <remarks>
        /// The height the drop-down list really uses (<c>LST-33</c>). This was a stored 15 that
        /// <see cref="GetItemHeight"/> reported while the list drew its rows at a font-derived height of
        /// its own. As upstream: with <see cref="DrawMode.Normal"/> the answer is the font's row height
        /// and a set value is kept for later; in an owner-draw mode the set value is the row height.
        /// </remarks>
        public int ItemHeight {
            get => DrawMode != DrawMode.Normal && item_height > 0 ? item_height : popup_listbox.ItemHeight;
            set {
                if (value <= 0)
                    throw new ArgumentOutOfRangeException (nameof (value), value, "ItemHeight must be greater than zero.");

                item_height = value;

                if (DrawMode != DrawMode.Normal)
                    popup_listbox.ItemHeight = value;

                Invalidate ();
            }
        }

        /// <summary>Gets or sets the auto-complete mode.</summary>
        /// <remarks><see cref="AutoCompleteMode.Append"/> and the append half of
        /// <see cref="AutoCompleteMode.SuggestAppend"/> complete inline as you type.
        /// <see cref="AutoCompleteMode.Suggest"/> and the suggest half of
        /// <see cref="AutoCompleteMode.SuggestAppend"/> show the matching entries in a suggestion list
        /// under the control, separate from the drop-down and from <see cref="Items"/>, as upstream's
        /// shell auto-complete window is; Up/Down walk it, Enter or a click takes an entry, Escape
        /// closes it.</remarks>
        public AutoCompleteMode AutoCompleteMode { get; set; } = AutoCompleteMode.None;

        /// <summary>Gets or sets the source of auto-complete strings.</summary>
        /// <remarks><see cref="AutoCompleteSource.ListItems"/> and
        /// <see cref="AutoCompleteSource.CustomSource"/> are honoured. The rest name operating-system
        /// stores (the file system, the shell's URL history) that have no portable meaning here, and
        /// complete nothing.</remarks>
        public AutoCompleteSource AutoCompleteSource { get; set; } = AutoCompleteSource.None;

        // Completes the entry inline and selects the part the user did not type, so the next keystroke
        // replaces it -- AutoCompleteMode.Append. Called from the edit region the moment a character
        // lands, not from its TextChanged, so a programmatic assignment never triggers completion.
        //
        // Suggest's filtered list is not the drop-down: this control's items ARE the popup ListBox's
        // items, so it has a popup and presentation list of its own (ComboBox.Suggest.cs).
        private void CompleteTypedText ()
        {
            if (AutoCompleteMode != AutoCompleteMode.Append && AutoCompleteMode != AutoCompleteMode.SuggestAppend)
                return;

            var typed = edit.Text;

            if (typed.Length == 0)
                return;

            var completion = FindCompletion (typed);

            // A completion no longer than what was typed adds nothing -- and selecting a zero-length
            // remainder would silently clear the caret's selection.
            if (completion is null || completion.Length <= typed.Length)
                return;

            syncing_edit_text = true;

            try {
                edit.Text = completion;
            } finally {
                syncing_edit_text = false;
            }

            base.Text = completion;

            // TextBox.Text resets the caret to 0, so the selection is applied after the assignment.
            edit.SelectionStart = typed.Length;
            edit.SelectionLength = completion.Length - typed.Length;
        }

        // The first entry in the configured source that starts with what was typed, or null.
        private string? FindCompletion (string typed)
        {
            if (AutoCompleteSource == AutoCompleteSource.ListItems) {
                var idx = FindString (typed);

                return idx >= 0 ? GetItemText (Items[idx]) : null;
            }

            if (AutoCompleteSource != AutoCompleteSource.CustomSource)
                return null;

            foreach (string? candidate in AutoCompleteCustomSource)
                if (candidate is not null && candidate.StartsWith (typed, StringComparison.CurrentCultureIgnoreCase))
                    return candidate;

            return null;
        }

        /// <summary>Gets or sets the custom source for auto-complete strings. Stub in Majorsilence.Forms.</summary>
        public AutoCompleteStringCollection AutoCompleteCustomSource { get; set; } = new AutoCompleteStringCollection ();

        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage ("Trimming", "IL2075", Justification = "DataSource item types require runtime reflection — same as WinForms.")]
        private static object? GetPropValue (object? item, string prop) => DataSourceBinding.MemberValue (item, prop);

        /// <summary>Gets or sets the selected value (uses ValueMember if set).</summary>
        public override object? SelectedValue {
            get {
                var list = DataSourceBinding.AsList (DataSource);

                if (SelectedIndex < 0 || list is null || SelectedIndex >= list.Count)
                    return SelectedItem;

                var item = list[SelectedIndex];

                return string.IsNullOrEmpty (ValueMember) ? item : GetPropValue (item, ValueMember);
            }
            set {
                var list = DataSourceBinding.AsList (DataSource);

                if (list is null || value == null) {
                    SelectedItem = value;
                    return;
                }

                // Found as WinForms finds it (see DataSourceBinding.FindValue); a miss clears the selection, see
                // ListBox.SelectedValue (LST-29).
                SelectedIndex = DataSourceBinding.FindValue (list, ValueMember, value);
            }
        }

        /// <summary>Prevents the control from drawing until EndUpdate is called.</summary>
        public new void BeginUpdate () => SuspendLayout ();

        /// <summary>Resumes drawing the control after BeginUpdate.</summary>
        public new void EndUpdate () { ResumeLayout (false); Invalidate (); }

        /// <summary>Finds the first item that exactly matches the given string (case-insensitive).</summary>
        public int FindStringExact (string s, int startIndex = -1)
        {
            var items = Items;
            int start = startIndex < 0 ? 0 : startIndex + 1;
            for (int i = 0; i < items.Count; i++) {
                int idx = (start + i) % items.Count;
                if (string.Equals (GetItemText (items[idx]), s, StringComparison.OrdinalIgnoreCase))
                    return idx;
            }
            return -1;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Mirrors WinForms (finding <c>LST-08</c>). The getter used to return the selected item's text
        /// whenever anything was selected, so <c>Text = "custom"</c> on a combo with a selection stored
        /// the string and then read back the item -- restoring a saved free-text value silently showed
        /// the previously selected entry. It reports <c>base.Text</c> now, and every path that changes
        /// the selection writes it (see <see cref="SetTextCore"/>), so the two cannot drift.
        /// A null assignment clears the selection, which is the documented WinForms idiom for it; a
        /// value that matches no item keeps the text and leaves the selection alone.
        /// </remarks>
        public override string Text {
            get => base.Text;
            set {
                SetTextCore (value ?? string.Empty);

                if (value is null) {
                    SelectedIndex = -1;
                    return;
                }

                var idx = FindStringExact (value);

                if (idx >= 0)
                    SelectedIndex = idx;
            }
        }

        // The one place this control's text is written. Keeps the edit region and Control.Text in step
        // -- Control.Text is what raises TextChanged, and the edit region is what the user sees.
        private void SetTextCore (string value)
        {
            if (!syncing_edit_text) {
                syncing_edit_text = true;

                try {
                    edit.Text = value;
                } finally {
                    syncing_edit_text = false;
                }
            }

            base.Text = value;
        }

        // The edit region changed under the user's fingers.
        private void EditTextChanged (object? sender, EventArgs e)
        {
            if (syncing_edit_text || !IsEditable)
                return;

            // TextUpdate FIRST: upstream raises it from CBN_EDITUPDATE, which Windows sends before the
            // CBN_EDITCHANGE that becomes TextChanged. Assigning base.Text below is what raises
            // TextChanged, so doing this first is what puts them in the upstream order.
            OnTextUpdate (EventArgs.Empty);

            syncing_edit_text = true;

            try {
                base.Text = edit.Text;
            } finally {
                syncing_edit_text = false;
            }

            // Typing, deleting and pasting all refilter, as the shell's suggestion window does;
            // assigning Text from code never gets here, so it never pops the list (LST-07).
            UpdateSuggestions ();
        }

        /// <summary>Gets or sets the drawing mode for the elements of the ComboBox.</summary>
        /// <remarks>Read as of W6 mechanisms: forwarded to the drop-down list, whose owner-draw path
        /// raises this control's <see cref="DrawItem"/> and <see cref="MeasureItem"/>; the selected
        /// item in the edit area of a <see cref="ComboBoxStyle.DropDownList"/> is owner-drawn too, with
        /// <see cref="DrawItemState.ComboBoxEdit"/>.</remarks>
        public DrawMode DrawMode {
            get => popup_listbox.DrawMode;
            set {
                if (popup_listbox.DrawMode == value)
                    return;

                popup_listbox.DrawMode = value;

                // The list's row height follows the mode: an owner-drawn list uses the ItemHeight set
                // on the combo, a normal one measures its font again (-1 is the list's "unmeasured").
                popup_listbox.ItemHeight = value != DrawMode.Normal && item_height > 0 ? item_height : -1;
                Invalidate ();
            }
        }

        /// <summary>Raised when an owner-drawn element needs to be drawn.</summary>
        /// <remarks>
        /// Raised as of W6 mechanisms: for each visible drop-down item while <see cref="DrawMode"/> is
        /// an owner-draw mode, and for the selected item in the edit area of a drop-down list.
        /// </remarks>
        public event DrawItemEventHandler? DrawItem;

        /// <summary>Raises the DrawItem event.</summary>
        protected virtual void OnDrawItem (DrawItemEventArgs e) => DrawItem?.Invoke (this, e);

        /// <summary>Raised in <see cref="DrawMode.OwnerDrawVariable"/> to ask the height of an item.</summary>
        /// <remarks>Real as of W6 mechanisms; forwarded from the drop-down list, see <see cref="ListBox.MeasureItem"/>.</remarks>
        public event MeasureItemEventHandler? MeasureItem {
            add {
                measure_item += value;
                // The list measured through this control before the handler existed; ask again.
                popup_listbox.RefreshItems ();
            }
            remove => measure_item -= value;
        }

        private MeasureItemEventHandler? measure_item;

        /// <summary>Raises the <see cref="MeasureItem"/> event.</summary>
        protected virtual void OnMeasureItem (MeasureItemEventArgs e) => measure_item?.Invoke (this, e);

        // The renderer's door to DrawItem for the edit area (W6 mechanisms).
        internal void RaiseEditAreaDrawItem (Rectangle bounds, PaintEventArgs e)
        {
            var state = DrawItemState.ComboBoxEdit;

            if (Selected && ShowFocusCues)
                state |= DrawItemState.Focus;
            if (!Enabled)
                state |= DrawItemState.Disabled;

            OnDrawItem (new DrawItemEventArgs (e.Graphics, Font, bounds, SelectedIndex, state, ForeColor, BackColor));
        }

        /// <summary>Finds the first item starting with the given string (case-insensitive).</summary>
        public int FindString (string s, int startIndex = -1)
        {
            var items = Items;
            int start = startIndex < 0 ? 0 : startIndex + 1;
            for (int i = 0; i < items.Count; i++) {
                int idx = (start + i) % items.Count;
                var text = GetItemText (items[idx]);
                if (text.StartsWith (s, StringComparison.OrdinalIgnoreCase))
                    return idx;
            }
            return -1;
        }

        /// <inheritdoc/>
        public override ControlStyle Style { get; } = new ControlStyle (DefaultStyle);
    }

    /// <summary>
    /// Specifies the appearance and behavior of a ComboBox.
    /// </summary>
    public enum ComboBoxStyle
    {
        /// <summary>Text portion is editable; list opens on arrow click.</summary>
        DropDown = 1,
        /// <summary>Text portion is read-only; list opens on arrow click.</summary>
        DropDownList = 2,
        /// <summary>Text portion is editable; list is always visible.</summary>
        Simple = 0,
    }
}
