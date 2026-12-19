using System.Collections.Specialized;
using System.Drawing;
using Majorsilence.Forms.Layout;
using Majorsilence.Forms.Renderers;
using SkiaSharp;

namespace Majorsilence.Forms
{
    // TODO:
    // AutoEllipsis

    /// <summary>
    /// Represents a Label control.
    /// </summary>
    public partial class Label : Control, IHaveTextAndImageAlign
    {
        private static readonly object s_eventTextAlignChanged = new ();

        private static readonly BitVector32.Section s_stateUseMnemonic = BitVector32.CreateSection (1);
        private static readonly BitVector32.Section s_stateAutoSize = BitVector32.CreateSection (1, s_stateUseMnemonic);
        private static readonly BitVector32.Section s_stateAutoEllipsis = BitVector32.CreateSection (1, s_stateAutoSize);
        private static readonly BitVector32.Section s_stateMultiline = BitVector32.CreateSection (1, s_stateAutoEllipsis);

        private static readonly int s_propImage = PropertyStore.CreateKey ();
        private static readonly int s_propImageSK = PropertyStore.CreateKey ();
        private static readonly int s_propImageAlign = PropertyStore.CreateKey ();
        private static readonly int s_propImageList = PropertyStore.CreateKey ();
        private static readonly int s_propImageIndex = PropertyStore.CreateKey ();
        private static readonly int s_propImageKey = PropertyStore.CreateKey ();
        private static readonly int s_propTextAlign = PropertyStore.CreateKey ();
        private static readonly int s_propTextImageRelation = PropertyStore.CreateKey ();

        private BitVector32 _labelState;

        private BorderStyle border_style = BorderStyle.None;

        /// <summary>
        /// Initializes a new instance of the Label class.
        /// </summary>
        public Label ()
        {
            SetControlBehavior (ControlBehaviors.InvalidateOnTextChanged);
            SetControlBehavior (ControlBehaviors.Selectable, false);

            // A label sizes itself (AdjustSize) rather than the anchor layout sizing it, as upstream's does: the anchor
            // layout auto-sized it first, from anchors recorded at its old size, so a label anchored right grew left.
            CommonProperties.SetSelfAutoSizeInDefaultLayout (this, true);

            _labelState[s_stateUseMnemonic] = 1;

            // SMP-14: upstream's Label has no Multiline property -- it ALWAYS word-wraps
            // (Label.CreateTextFormatFlags, Controls/Labels/Label.cs:911-932, starts from
            // ControlPaint.CreateTextFormatFlags which always sets WordBreak). Defaulting ours to false
            // collapsed every description, warning and wrapped caption in a migrated form to one
            // truncated line, and the app had no designer line to fix it with because the property does
            // not exist upstream. It stays as an opt-OUT for code that wants a single line.
            _labelState[s_stateMultiline] = 1;

            TabStop = false;
        }

        /// <summary>
        /// Gets or sets a value indicating if text will be truncated with an ellipsis if it cannot fully fit in the Label.
        /// </summary>
        public bool AutoEllipsis {
            get => _labelState[s_stateAutoEllipsis] != 0;
            set {
                if (AutoEllipsis != value) {

                    _labelState[s_stateAutoEllipsis] = value ? 1 : 0;

                    if (Parent is not null)
                        LayoutTransaction.DoLayoutIf (AutoSize, Parent, this, PropertyNames.AutoEllipsis);

                    Invalidate ();
                }
            }
        }

        // GDI label text carries a ~2px bearing inset on each side, which LabelRenderer reproduces.
        // The preferred width has to leave room for it or an auto-sized label clips its own last glyph.
        private const int TextBearingInset = 2;

        /// <summary>
        /// Measures the size this label wants to be: its text under the font it will actually be drawn
        /// with, plus padding and the bearing inset, unioned with any image.
        /// </summary>
        internal override Size GetPreferredSizeCore (Size proposedSize)
        {
            // Every measurement below goes through MeasureMemoised, so a layout pass that asks again with
            // nothing changed costs a comparison rather than a text layout (#691).
            var text = Text;
            var image = ImageSK;

            var width = 0;
            var height = 0;

            // An empty label is no wider than its padding and border, and one line of its font tall -- the extent
            // of "0", as upstream's GetPreferredSizeCore measures it. Measured (.NET 10): an AutoSize label emptied
            // before or after its form shows, or set to null, is 0 wide. Keeping the size it had left a label whose
            // text was cleared at run time covering whatever it sat on.
            if (!text.HasValue () && image is null)
                height = (int) Math.Ceiling (MeasureMemoised ("0", GetEffectiveFont (), GetEffectiveFontSize (), TextMeasurer.MaxSize).Height);

            if (text.HasValue ()) {
                // Measured with the ambient font (GetEffectiveFont), which is the font the renderer
                // draws with -- measuring with a different one is how a label ends up sized for text
                // it isn't showing. Logical units throughout, to match Bounds.
                var constraint = proposedSize.Width > 0 && proposedSize.Width < int.MaxValue
                    ? new Size (proposedSize.Width, int.MaxValue)
                    : TextMeasurer.MaxSize;

                // The '&' of a mnemonic is not drawn, so it must not be measured either (upstream
                // measures with the NoPrefix-less flags, which strip it): "&Name" wants the width of
                // "Name", not one glyph more (SMP-17).
                var measured = MeasureMemoised (DrawsMnemonic ? Mnemonics.Strip (text) : text!, GetEffectiveFont (), GetEffectiveFontSize (), constraint);

                width = (int) Math.Ceiling (measured.Width) + TextBearingInset * 2;
                height = (int) Math.Ceiling (measured.Height);
            }

            if (image is not null) {
                width = Math.Max (width, image.Width);
                height = Math.Max (height, image.Height);
            }

            // SMP-15: the border is part of what the label needs to be. Upstream's GetBordersAndPadding
            // (Controls/Labels/Label.cs:285-300) takes it off the text rectangle, so an auto-sized
            // label with a border has to ask for those pixels back or its caption loses them.
            var border = new Padding (
                Style.Border.Left.GetWidth (),
                Style.Border.Top.GetWidth (),
                Style.Border.Right.GetWidth (),
                Style.Border.Bottom.GetWidth ());

            return new Size (
                width + Padding.Horizontal + border.Horizontal,
                height + Padding.Vertical + border.Vertical);
        }

        // The label's last measurement and every input it depended on. Upstream keeps a preferred size until
        // the text, font or constraints change (CommonProperties.xGetPreferredSizeCache), clearing it from
        // each setter; a label here takes its font from a style chain, a theme and its ancestors, with no
        // single event for "the font I resolve to changed", so it is keyed on the resolved inputs instead and
        // cannot go stale. Unlike the shared TextMeasurer cache, which holds a thousand entries a generation,
        // it does not thrash once a panel holds more labels than that.
        private string? memo_text;
        private SKTypeface? memo_font;
        private int memo_font_size;
        private Size memo_constraint;
        private SKSize memo_size;

        private SKSize MeasureMemoised (string text, SKTypeface font, int fontSize, Size constraint)
        {
            if (memo_text is not null
                && ReferenceEquals (memo_font, font)
                && memo_font_size == fontSize
                && memo_constraint == constraint
                && string.Equals (memo_text, text, StringComparison.Ordinal))
                return memo_size;

            var measured = TextMeasurer.MeasureText (text, font, fontSize, constraint);

            memo_text = text;
            memo_font = font;
            memo_font_size = fontSize;
            memo_constraint = constraint;
            memo_size = measured;

            return measured;
        }

        /// <summary>
        /// Resizes the label to its preferred size when <see cref="AutoSize"/> is on.
        /// </summary>
        /// <remarks>
        /// WinForms' Label does this itself rather than leaving it to the layout engine, and the
        /// difference matters: the engine's auto-size pass only ever *grows* an element, so a label
        /// carrying a designer size larger than its text would keep it forever. A designer emits
        /// AutoSize = true followed by the size the label happened to have at design time, so that is
        /// the normal case, not an edge one -- and an over-wide label silently swallows the mouse
        /// events of whatever it is sitting on.
        /// </remarks>
        private void AdjustSize ()
        {
            // Only when upstream's ShouldSelfSize says so: in a container laid out by the default (dock and anchor)
            // layout, not while unparented or in a flow or table layout, whose engine sizes it.
            if (!AutoSize || !CommonProperties.ShouldSelfSize (this))
                return;

            // Measured in the form's theme scope, as a layout pass measures: its font may be the scope's.
            using var theme_scope_entered = ThemeScope.EnterFor (this);
            var preferred = GetPreferredSize (Size.Empty);

            // An empty label's preferred width is 0, as upstream's; only a size not yet measurable is skipped.
            if (preferred != Size && preferred.Height > 0)
                Size = preferred;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// A label sizing itself keeps its preferred size whatever bounds it is given, as upstream's
        /// (Label.SetBoundsCore): anchored to opposite edges, it moves with its parent but does not stretch.
        /// Only <see cref="AdjustSize"/> applied the preferred size here, so a layout pass stretched an AutoSize
        /// label anchored all round -- shrinking a 12pt caption to 8px high in a parent placed smaller than it
        /// was designed, its text cut off.
        /// </remarks>
        protected override void SetBoundsCore (int x, int y, int width, int height, BoundsSpecified specified)
        {
            if (AutoSize && CommonProperties.ShouldSelfSize (this)) {
                using var theme_scope_entered = ThemeScope.EnterFor (this);
                var preferred = GetPreferredSize (Size.Empty);

                if (preferred.Height > 0) {
                    width = preferred.Width;
                    height = preferred.Height;
                }
            }

            base.SetBoundsCore (x, y, width, height, specified);
        }

        /// <inheritdoc/>
        public override bool AutoSize {
            get => base.AutoSize;
            set {
                if (base.AutoSize == value)
                    return;

                base.AutoSize = value;
                AdjustSize ();
            }
        }

        /// <inheritdoc/>
        protected override void OnTextChanged (EventArgs e)
        {
            base.OnTextChanged (e);
            AdjustSize ();

            // Upstream Label.OnTextChanged raises the live-region change itself, so a screen reader
            // announces a status label's new text. Upstream skips it until the accessible object exists,
            // which on Windows is as soon as a UI Automation client asks for it; nothing here asks for it,
            // so it is created on demand rather than the announcement being lost. The browser mirror also
            // notices the text change on its own; the two are one announcement (AriaDomMirror.SyncNow).
            if (LiveSetting != AutomationLiveSetting.Off)
                AccessibilityObject.RaiseLiveRegionChanged ();
        }

        /// <inheritdoc/>
        protected override void OnFontChanged (EventArgs e)
        {
            base.OnFontChanged (e);
            AdjustSize ();
        }

        // A theme (or a form's theme scope) can change the font a label measures with without its Font changing; the
        // label sizes itself, so it re-measures here as the layout used to do for it.
        /// <inheritdoc/>
        protected internal override void OnThemeChanged (EventArgs e)
        {
            base.OnThemeChanged (e);
            AdjustSize ();
        }

        /// <inheritdoc/>
        protected override void OnPaddingChanged (EventArgs e)
        {
            base.OnPaddingChanged (e);
            AdjustSize ();
        }

        // Until the label has a parent it has no ambient font to measure against, so a designer that
        // configures the label before adding it would measure with the wrong one. Re-measure on attach.
        /// <inheritdoc/>
        protected override void OnParentChanged (EventArgs e)
        {
            base.OnParentChanged (e);
            AdjustSize ();
        }

        /// <inheritdoc/>
        protected override Padding DefaultMargin => new Padding (3, 0, 3, 0);

        /// <inheritdoc/>
        protected override Size DefaultSize => new Size (100, 23);

        /// <inheritdoc/>
        public new static readonly ControlStyle DefaultStyle = new ControlStyle (Control.DefaultStyle);

        /// <summary>
        /// Gets or sets the image that is displayed on a <see cref='Label'/>.
        /// </summary>
#pragma warning disable CA1416
        public Majorsilence.Forms.Drawing.Image? Image {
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
        internal SKBitmap? ImageSK => Properties.GetObject<SKBitmap> (s_propImageSK);

        SKBitmap? IHaveTextAndImageAlign.ImageSK => ImageSK;

        /// <summary>
        /// Gets or sets the alignment of the image on the <see cref='Label'/>.
        /// </summary>
        public ContentAlignment ImageAlign {
            get => Properties.GetEnum (s_propImageAlign, ContentAlignment.MiddleCenter);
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
        public int ImageIndex {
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
        public string ImageKey {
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
        public ImageList? ImageList {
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
        /// Gets or sets a value indicating if text should wrap.
        /// </summary>
        public bool Multiline {
            get => _labelState[s_stateMultiline] != 0;
            set {
                if (Multiline != value) {
                    _labelState[s_stateMultiline] = value ? 1 : 0;

                    if (Parent is not null)
                        LayoutTransaction.DoLayoutIf (AutoSize, Parent, this, PropertyNames.Multiline);

                    Invalidate ();
                }
            }
        }

        /// <inheritdoc/>
        /// <remarks>Under the upstream look (an app that chose its font) a <see cref="BorderStyle.Fixed3D"/> label draws
        /// upstream's sunken edge -- the native static control's: ControlDark along the top and left, white along the bottom
        /// and right, and the label's own background in the second pixel the border takes. It was a two-pixel ring of the
        /// theme's grey.</remarks>
        protected override void OnPaintBackground (PaintEventArgs e)
        {
            base.OnPaintBackground (e);

            if (!ControlPaint.UsesUpstreamGlyphs || border_style != BorderStyle.Fixed3D || flat_style is FlatStyle.Flat or FlatStyle.Popup
                || Style.Border.Color is not null)
                return;

            using var device = e.DeviceSpace ();

            var px = e.LogicalToDeviceUnits (1);
            var w = ScaledWidth;
            var h = ScaledHeight;

            // The whole ring in the background first, written through (a transparent label shows its parent there).
            using var paint = new SKPaint { Color = GetEffectiveBackgroundColor ().ToSKColor (), BlendMode = SKBlendMode.Src };
            e.Canvas.DrawRect (SKRect.Create (0, 0, w, 2 * px), paint);
            e.Canvas.DrawRect (SKRect.Create (0, h - 2 * px, w, 2 * px), paint);
            e.Canvas.DrawRect (SKRect.Create (0, 0, 2 * px, h), paint);
            e.Canvas.DrawRect (SKRect.Create (w - 2 * px, 0, 2 * px, h), paint);

            paint.BlendMode = SKBlendMode.SrcOver;
            paint.Color = SystemColors.ControlDark.ToSKColor ();
            e.Canvas.DrawRect (SKRect.Create (0, 0, w - px, px), paint);
            e.Canvas.DrawRect (SKRect.Create (0, 0, px, h - px), paint);

            paint.Color = SystemColors.ControlLightLight.ToSKColor ();
            e.Canvas.DrawRect (SKRect.Create (0, h - px, w, px), paint);
            e.Canvas.DrawRect (SKRect.Create (w - px, 0, px, h), paint);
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
        /// Gets or sets a value indicating how text will be aligned within the Label.
        /// </summary>
        public virtual ContentAlignment TextAlign {
            get => Properties.GetEnum (s_propTextAlign, ContentAlignment.TopLeft);
            set {
                SourceGenerated.EnumValidator.Validate (value);

                if (TextAlign != value) {
                    Properties.SetEnum (s_propTextAlign, value);
                    Invalidate ();

                    OnTextAlignChanged (EventArgs.Empty);
                }
            }
        }

        /// <summary>
        /// Raised when the TextAlign property is changed.
        /// </summary>
        public event EventHandler? TextAlignChanged {
            add => Events.AddHandler (s_eventTextAlignChanged, value);
            remove => Events.RemoveHandler (s_eventTextAlignChanged, value);
        }

        /// <summary>
        /// Gets or sets a value indicating how the Label's Image and Text are layed out relative to each other.
        /// </summary>
        public TextImageRelation TextImageRelation {
            get => Properties.GetEnum (s_propTextImageRelation, TextImageRelation.Overlay);
            set {
                SourceGenerated.EnumValidator.Validate (value);

                if (TextImageRelation != value) {
                    Properties.SetEnum (s_propTextImageRelation, value);
                    LayoutTransaction.DoLayoutIf (AutoSize, Parent, this, PropertyNames.TextImageRelation);
                    Invalidate ();
                }
            }
        }

        /// <summary>
        ///  Gets or sets a value indicating whether an ampersand (&amp;) included in the text of the control.
        /// </summary>
        public bool UseMnemonic {
            get => _labelState[s_stateUseMnemonic] != 0;
            set {
                if (UseMnemonic == value)
                    return;

                _labelState[s_stateUseMnemonic] = value ? 1 : 0;

                // The size of the label need to be adjusted when the Mnemonic is set irrespective of auto-sizing.
                using (LayoutTransaction.CreateTransactionIf (AutoSize, Parent, this, PropertyNames.Text)) {
                    //AdjustSize ();
                    Invalidate ();
                }
            }
        }

        /// <inheritdoc/>
        protected override void Dispose (bool disposing)
        {
            if (disposing && Image is not null)
                Properties.SetObject (s_propImage, null);

            base.Dispose (disposing);
        }

        /// <summary>
        /// Called when the TextAlign property is changed.
        /// </summary>
        protected virtual void OnTextAlignChanged (EventArgs e) => (Events[s_eventTextAlignChanged] as EventHandler)?.Invoke (this, e);

        /// <summary>Gets or sets the border style for the label.</summary>
        /// <remarks>
        /// SMP-15: this was a bare auto-property that nothing read, so labels used as separators or as
        /// the poor man's group box lost their frame entirely. Mapping it onto the instance style's
        /// border both draws the frame and shrinks the text region by the same pixels -- the layout
        /// engine deflates by <c>Style.Border</c> (<see cref="Layout.TextImageLayoutEngine"/>) -- which
        /// is upstream's <c>GetBordersAndPadding</c> (Controls/Labels/Label.cs:285-300), 1px for
        /// <see cref="BorderStyle.FixedSingle"/> and 2px for <see cref="BorderStyle.Fixed3D"/>.
        /// <see cref="BorderStyle.None"/> clears the override rather than forcing zero, so a CSS theme
        /// rule for <c>Label</c> still decides.
        /// </remarks>
        public virtual BorderStyle BorderStyle {
            get => border_style;
            set {
                if (border_style == value)
                    return;

                border_style = value;
                ApplyBorder ();

                // The border changes the preferred size, so an auto-sized label has to re-measure.
                if (Parent is not null)
                    LayoutTransaction.DoLayoutIf (AutoSize, Parent, this, PropertyNames.BorderStyle);

                Invalidate ();
            }
        }

        /// <summary>Gets or sets how the label's border is drawn.</summary>
        /// <remarks>
        /// <see cref="FlatStyle.Flat"/> draws a single-line border even where
        /// <see cref="BorderStyle.Fixed3D"/> would otherwise ask for a two-pixel one -- upstream's
        /// flat labels have no sunken edge. It was stored and read by nothing, so a flat label was
        /// drawn exactly like a standard one (<c>SMP-09</c>). <see cref="FlatStyle.Popup"/> is flat
        /// until hovered upstream; a Label is not an interactive control here and tracks no hover for
        /// this purpose, so it is treated as flat and that is recorded rather than approximated.
        /// </remarks>
        public FlatStyle FlatStyle {
            get => flat_style;
            set {
                if (flat_style == value)
                    return;

                flat_style = value;
                ApplyBorder ();
                Invalidate ();
            }
        }

        private FlatStyle flat_style = FlatStyle.Standard;

        // BorderStyle says whether there is a border and how heavy; FlatStyle says whether the heavy
        // one is allowed. Both setters route here so neither can be applied without the other being
        // consulted -- the shape that made BorderStyle's old inline switch silently ignore FlatStyle.
        private void ApplyBorder ()
            => Style.Border.Width = border_style switch {
                BorderStyle.FixedSingle => 1,
                BorderStyle.Fixed3D => flat_style is FlatStyle.Flat or FlatStyle.Popup ? 1 : 2,
                _ => null,
            };
    }
}
