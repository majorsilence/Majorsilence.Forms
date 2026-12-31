using System.Collections.Specialized;
using System.Drawing;
using Majorsilence.Forms.Layout;
using Majorsilence.Forms.Renderers;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a CheckBox control.
    /// </summary>
    public partial class CheckBox : ButtonBase, IHaveGlyph, IHaveTextAndImageAlign
    {
        private CheckState _state;

        private static readonly BitVector32.Section s_stateAutoEllipsis = BitVector32.CreateSection (1);

        private static readonly int s_propCheckAlign = PropertyStore.CreateKey ();
        private static readonly int s_propImage = PropertyStore.CreateKey ();
        private static readonly int s_propImageSK = PropertyStore.CreateKey ();
        private static readonly int s_propImageAlign = PropertyStore.CreateKey ();
        private static readonly int s_propImageList = PropertyStore.CreateKey ();
        private static readonly int s_propImageIndex = PropertyStore.CreateKey ();
        private static readonly int s_propImageKey = PropertyStore.CreateKey ();
        private static readonly int s_propTextAlign = PropertyStore.CreateKey ();
        private static readonly int s_propTextImageRelation = PropertyStore.CreateKey ();

        private BitVector32 _checkboxState;

        /// <summary>
        /// Initializes a new instance of the CheckBox class.
        /// </summary>
        public CheckBox ()
        {
            SetControlBehavior (ControlBehaviors.InvalidateOnTextChanged);
            // Upstream turns StandardDoubleClick off here (CheckBox.cs:45), so a fast second click is a
            // second Click -- a double-clicked checkbox toggles twice -- and DoubleClick never fires (EVT-01).
            // Upstream turns StandardClick off too, because it raises Click from OnMouseUp itself; this
            // layer raises it through the standard path, so only the double-click half applies.
            SetStyle (ControlStyles.StandardDoubleClick, false);
        }

        /// <summary>
        /// Gets or sets a valud indicating if the CheckBox will respond to mouse clicks.
        /// </summary>
        public bool AutoCheck { get; set; } = true;

        /// <summary>
        /// Gets or sets a value indicating if text will be truncated with an ellipsis if it cannot fully fit in the <see cref='CheckBox'/>.
        /// </summary>
        public override bool AutoEllipsis {
            get => _checkboxState[s_stateAutoEllipsis] != 0;
            set {
                if (AutoEllipsis != value) {

                    _checkboxState[s_stateAutoEllipsis] = value ? 1 : 0;

                    if (Parent is not null)
                        LayoutTransaction.DoLayoutIf (AutoSize, Parent, this, PropertyNames.AutoEllipsis);

                    Invalidate ();
                }
            }
        }

        /// <summary>
        ///  Allows the control to optionally shrink when <see cref="Control.AutoSize"/> is <see langword="true"/>.
        /// </summary>
        public AutoSizeMode AutoSizeMode {
            get => GetAutoSizeMode ();
            set {
                SourceGenerated.EnumValidator.Validate (value);

                if (GetAutoSizeMode () != value) {
                    SetAutoSizeMode (value);
                    if (Parent is not null) {
                        // DefaultLayout does not keep anchor information until it needs to. When
                        // AutoSize became a common property, we could no longer blindly call into
                        // DefaultLayout, so now we do a special InitLayout just for DefaultLayout.
                        if (Parent.LayoutEngine == DefaultLayout.Instance)
                            Parent.LayoutEngine.InitLayout (this, BoundsSpecified.Size);

                        LayoutTransaction.DoLayout (Parent, this, PropertyNames.AutoSize);
                    }
                }
            }
        }

        /// <summary>
        /// Gets or sets the alignment of the checkbox glyph on the <see cref='CheckBox'/>.
        /// </summary>
        public ContentAlignment GlyphAlign {
            get => Properties.GetEnum (s_propCheckAlign, ContentAlignment.MiddleLeft);
            set {
                SourceGenerated.EnumValidator.Validate (value);

                if (value != GlyphAlign) {
                    Properties.SetEnum (s_propCheckAlign, value);
                    LayoutTransaction.DoLayoutIf (AutoSize, Parent, this, PropertyNames.GlyphAlign);
                    Invalidate ();
                }
            }
        }

        /// <summary>Gets or sets the alignment of the checkbox glyph (WinForms compat alias for GlyphAlign).</summary>
        public ContentAlignment CheckAlign {
            get => GlyphAlign;
            set => GlyphAlign = value;
        }

        /// <summary>
        /// Gets or sets a value indicating if the CheckBox is in the checked state.
        /// </summary>
        public bool Checked {
            get => _state != CheckState.Unchecked;
            set => CheckState = value ? CheckState.Checked : CheckState.Unchecked;
        }

        /// <summary>
        /// Raised when the value of the Checked property changes.
        /// </summary>
        public event EventHandler? CheckedChanged;

        /// <summary>
        /// Gets or sets the current state of the CheckBox.
        /// </summary>
        public CheckState CheckState {
            get => _state;
            set {
                if (_state != value) {
                    var old_checked = Checked;

                    _state = value;
                    Invalidate ();

                    // Checked is (_state != Unchecked), so transitions like
                    // Checked -> Indeterminate do not change Checked and must
                    // not raise CheckedChanged (matches WinForms semantics).
                    if (old_checked != Checked)
                        OnCheckedChanged (EventArgs.Empty);

                    OnCheckStateChanged (EventArgs.Empty);
                }
            }
        }

        /// <summary>
        /// Raised when the value of the CheckState property changes.
        /// </summary>
        public event EventHandler? CheckStateChanged;

        /// <inheritdoc/>
        protected override Size DefaultSize => new Size (104, 24);

        /// <summary>
        /// The default ControlStyle for all instances of CheckBox.
        /// </summary>
        public new static readonly ControlStyle DefaultStyle = new ControlStyle (Control.DefaultStyle);

        /// <summary>
        /// The default style of the box: its fill when checked, the tick (foreground), and the outline
        /// colour and corner radius of a clear one. Empty unless a theme sets it, and the box is then drawn as it always
        /// was; any value here draws a filled box with a tick instead. CSS: <c>CheckBox::indicator</c>.
        /// </summary>
        public static readonly ControlStyle DefaultIndicatorStyle = new ControlStyle (null, _ => { });

        /// <summary>
        /// Gets or sets the image displayed on the <see cref='CheckBox'/>.
        /// </summary>
#pragma warning disable CA1416
        public override Majorsilence.Forms.Drawing.Image? Image {
            get => Properties.GetObject<Majorsilence.Forms.Drawing.Image> (s_propImage);
            set {
                if (Image != value) {
                    Properties.SetObject (s_propImage, value);
                    Properties.SetObject (s_propImageSK, value?.ToSKBitmap ());
                    Invalidate ();
                }
            }
        }
#pragma warning restore CA1416

        /// <summary>Gets the SKBitmap representation of the image (used by renderers).</summary>
        internal Majorsilence.Forms.Drawing.Bitmap? ImageSK => Properties.GetObject<Majorsilence.Forms.Drawing.Bitmap> (s_propImageSK);

        Majorsilence.Forms.Drawing.Bitmap? IHaveTextAndImageAlign.ImageSK => ImageSK;

        /// <summary>
        /// Gets or sets the alignment of the image on the <see cref='CheckBox'/>.
        /// </summary>
        public override ContentAlignment ImageAlign {
            get => Properties.GetEnum (s_propImageAlign, ContentAlignment.MiddleLeft);
            set {
                SourceGenerated.EnumValidator.Validate (value);

                if (value != ImageAlign) {
                    Properties.SetEnum (s_propImageAlign, value);
                    LayoutTransaction.DoLayoutIf (AutoSize, Parent, this, PropertyNames.ImageAlign);
                    Invalidate ();
                }
            }
        }

        /// <summary>
        /// Gets or sets the index of the image in the <see cref='ImageList'/> to display on the <see cref='CheckBox'/>.
        /// </summary>
        public override int ImageIndex {
            get => Properties.GetInteger (s_propImageIndex, -1);
            set {
                if (ImageIndex != value) {
                    Properties.SetInteger (s_propImageIndex, value);

                    // Setting this clears any existing ImageKey and Image
                    if (value >= 0) {
                        Properties.RemoveObject (s_propImage);
                        Properties.RemoveObject (s_propImageKey);
                    }

                    Invalidate ();
                }
            }
        }

        /// <summary>
        /// Gets or sets the key of the image in the <see cref='ImageList'/> to display on the <see cref='CheckBox'/>.
        /// </summary>
        public override string ImageKey {
            get => Properties.GetObject<string> (s_propImageKey) ?? string.Empty;
            set {
                if (ImageKey != value) {
                    Properties.SetObject (s_propImageKey, value);

                    // Setting this clears any existing ImageIndex and Image
                    if (value is not null) {
                        Properties.RemoveObject (s_propImage);
                        Properties.RemoveInteger (s_propImageIndex);
                    }

                    Invalidate ();
                }
            }
        }

        /// <summary>
        /// Gets or sets the <see cref='ImageList'/> that contains the image to display on the <see cref='CheckBox'/>.
        /// </summary>
        public override ImageList? ImageList {
            get => Properties.GetObject<ImageList> (s_propImageList);
            set {
                if (ImageList != value) {
                    Properties.SetObject (s_propImageList, value);

                    // If an image list is set, clear any existing image
                    if (value is not null)
                        Properties.RemoveObject (s_propImage);

                    Invalidate ();
                }
            }
        }

        /// <summary>
        /// Raises the CheckedChanged event.
        /// </summary>
        protected virtual void OnCheckedChanged (EventArgs e) => CheckedChanged?.Invoke (this, e);

        /// <summary>
        /// Raises the CheckStateChanged event.
        /// </summary>
        protected virtual void OnCheckStateChanged (EventArgs e) => CheckStateChanged?.Invoke (this, e);

        /// <inheritdoc/>
        protected override void OnClick (EventArgs e)
        {
            if (AutoCheck) {
                if (ThreeState) {
                    // Order: Unchecked -> Checked -> Indeterminate
                    var new_state = ((int)_state + 1);

                    if (new_state == 3)
                        new_state = 0;

                    CheckState = (CheckState)new_state;
                } else {
                    Checked = !Checked;
                }
            }

            base.OnClick (e);
        }

        /// <inheritdoc/>
        protected override void OnKeyUp (KeyEventArgs e)
        {
            if (CompletesKeyPress (e.KeyCode)) {
                OnClick (new MouseEventArgs (MouseButtons.Left, 1, 0, 0, Point.Empty));
                e.Handled = true;
                return;
            }

            base.OnKeyUp (e);
        }

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            base.OnPaint (e);

            RenderManager.Render (this, e);
        }

        /// <inheritdoc/>
        public override ControlStyle Style { get; } = new ControlStyle (DefaultStyle);

        /// <summary>
        /// Gets or sets the alignment of the text on the <see cref='CheckBox'/>.
        /// </summary>
        public override ContentAlignment TextAlign {
            get => Properties.GetEnum (s_propTextAlign, ContentAlignment.MiddleLeft);
            set {
                SourceGenerated.EnumValidator.Validate (value);

                if (value != TextAlign) {
                    Properties.SetEnum (s_propTextAlign, value);
                    LayoutTransaction.DoLayoutIf (AutoSize, Parent, this, PropertyNames.TextAlign);
                    Invalidate ();
                }
            }
        }

        /// <summary>
        /// Gets or sets the alignment of the text relative to the image on the <see cref='CheckBox'/>.
        /// </summary>
        public override TextImageRelation TextImageRelation {
            get => Properties.GetEnum (s_propTextImageRelation, TextImageRelation.Overlay);
            set {
                SourceGenerated.EnumValidator.Validate (value);

                if (value != TextImageRelation) {
                    Properties.SetEnum (s_propTextImageRelation, value);
                    LayoutTransaction.DoLayoutIf (AutoSize, Parent, this, PropertyNames.TextImageRelation);
                    Invalidate ();
                }
            }
        }

        /// <summary>
        /// Gets or sets a value indicating whether the CheckBox will allow three check states rather than two.
        /// </summary>
        public bool ThreeState { get; set; }

        /// <summary>Gets or sets whether the control draws itself as a check box, or as a toggle button.</summary>
        /// <remarks>
        /// SMP-03: this was a stub nothing read, so the segmented-control idiom -- a row of
        /// <see cref="Majorsilence.Forms.Appearance.Button"/> controls acting as a toolbar -- drew as
        /// ordinary check boxs with no pressed state. SMP-04: the setter now raises
        /// <see cref="AppearanceChanged"/>, which an auto-property had nowhere to do from.
        /// </remarks>
        public Appearance Appearance {
            get => appearance;
            set {
                if (appearance == value)
                    return;

                appearance = value;

                // The glyph's column is part of the preferred size, so gaining or losing it re-measures.
                if (Parent is not null)
                    LayoutTransaction.DoLayoutIf (AutoSize, Parent, this, PropertyNames.Appearance);

                Invalidate ();
                OnAppearanceChanged (EventArgs.Empty);
            }
        }

        private Appearance appearance = Appearance.Normal;

        /// <inheritdoc/>
        internal override Appearance AppearanceCore => Appearance;

        /// <inheritdoc/>
        internal override bool IsLatched => CheckState != CheckState.Unchecked;

        /// <inheritdoc/>
        /// <remarks>Folds FlatStyle/FlatAppearance/Appearance in before the renderer sees the style.</remarks>
        public override ControlStyle CurrentStyle {
            get {
                ApplyFlatAppearance ();
                return base.CurrentStyle;
            }
        }

        /// <summary>Gets or sets the flat style appearance of the check box.</summary>
        /// <remarks>
        /// SMP-05: stored only until now -- only <see cref="Button"/> folded FlatStyle and
        /// <see cref="FlatAppearance"/> into its style chain, so a flat check box kept the themed
        /// 3-D frame and the designer's FlatAppearance lines were inert.
        /// </remarks>
        public override FlatStyle FlatStyle { get; set; } = FlatStyle.Standard;

        /// <summary>Gets the appearance settings for a flat-style button.</summary>
        public override FlatButtonAppearance FlatAppearance { get; } = new FlatButtonAppearance ();

        // SMP-13: hands the renderer the full text region rather than a rectangle measured for one
        // line, so a wrapped caption has somewhere to put its second line. Alignment is unaffected --
        // the renderer still aligns the text within the region using TextAlign.
        bool IHaveTextAndImageAlign.Multiline => true;

        /// <inheritdoc/>
        public override string ToString () => $"{base.ToString ()}, CheckState: {(int)CheckState}";
    }
}
