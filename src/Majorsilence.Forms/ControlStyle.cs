using System.Collections.Generic;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Defines the style of a control.
    /// </summary>
    public class ControlStyle
    {
        internal readonly ControlStyle? _parent;

        // The defaults a type-level style was declared with, kept so they can be re-run after a CSS
        // stylesheet clears the style (see ResetWithStyleSheetRules).
        private readonly Action<ControlStyle>? _setDefaults;

        /// <summary>
        /// Initializes a new instance of the ControlStyle class.  This constructor is
        /// generally used by the static DefaultStyle property.
        /// </summary>
        public ControlStyle (ControlStyle? parent, Action<ControlStyle> setDefaults)
        {
            _parent = parent;
            _setDefaults = setDefaults;

            border = new ControlBorderStyle (parent?.border) { Owner = this };

            // A type's static styles are created lazily, possibly while a ThemeScope is current; their
            // values are the application theme's regardless.
            using (ThemeScope.Push (null))
                setDefaults (this);

            Theme.ThemeChanged += (o, e) => ApplyDefaults ();
        }

        /// <summary>
        /// Initializes a new instance of the ControlStyle class.  This constructor is
        /// generally used by the instance Style property.
        /// </summary>
        public ControlStyle (ControlStyle parent)
        {
            _parent = parent;

            border = new ControlBorderStyle (parent?.border);
        }

        // A style outside any chain and not type-level: Clone and the DataGridViewCellStyle conversion.
        private ControlStyle ()
        {
            border = new ControlBorderStyle (null);
        }

        // A ThemeScope's stand-in for a type-level style; see ScopedTwin.
        private ControlStyle (bool scopedTwin)
        {
            is_twin = scopedTwin;
            border = new ControlBorderStyle (null);
        }

        // --- ThemeScope ----------------------------------------------------------------------------
        //
        // A type-level style (one with declared defaults, e.g. Button.DefaultStyle) holds the application
        // theme's values. While a ThemeScope is current, reading its theme-derived values (colours, font,
        // border, shadow) reads the scope's twin of it instead: a value bag built by running the same
        // defaults with the scope current, then the scope's CSS rules. Every chain still walks the original
        // styles, so renderers that read Button.DefaultStyle directly, and instance styles whose parent is
        // it, follow the scope with no changes. Setting a value always sets this style's own.

        private readonly bool is_twin;

        internal ControlStyle? ScopedTwin
            => _setDefaults is not null && !is_twin && ThemeScope.Current is { } scope ? scope.TwinOf (this) : null;

        internal static ControlStyle CreateScopedTwin (ControlStyle original) => new ControlStyle (scopedTwin: true);

        // Rebuilds this twin of `original` (with its scope current): the original's own values first when
        // `copyOriginal` (values an application set on the type-level style directly carry over), then the
        // declared defaults, which now read the scope's tokens, then `rules`.
        internal void RebuildAsTwin (ControlStyle original, Action<ControlStyle>? rules, bool copyOriginal)
        {
            background_color = copyOriginal ? original.background_color : null;
            foreground_color = copyOriginal ? original.foreground_color : null;
            font = copyOriginal ? original.font : null;
            font_size = copyOriginal ? original.font_size : null;
            box_shadows = copyOriginal ? original.box_shadows : null;
            transition = copyOriginal ? original.transition : null;
            animation = copyOriginal ? original.animation : null;
            opacity = copyOriginal ? original.opacity : null;
            background_gradients = copyOriginal ? original.background_gradients : null;
            outline_width = copyOriginal ? original.outline_width : null;
            outline_style = copyOriginal ? original.outline_style : null;
            outline_color = copyOriginal ? original.outline_color : null;
            outline_offset = copyOriginal ? original.outline_offset : null;
            padding_inline = copyOriginal ? original.padding_inline : null;
            border.CopyValuesFrom (copyOriginal ? original.border : null);

            original._setDefaults?.Invoke (this);
            rules?.Invoke (this);
        }

        // --- class and id rules (Control.StyleCascade) ---------------------------------------------
        //
        // A control that class or id rules match reads its style through one more style, built from those rules and placed in front of
        // the control's state style. Values the application set on the control's own styles must still win, so they are copied on top
        // of the rules' -- and copied again when they change, which is what this counter is for. The plain setters count changes
        // only: ButtonBase re-assigns its border on every read of CurrentStyle, and that must not look like an edit.
        private int edit_version;

        internal int EditVersion => edit_version + border.EditVersion;

        // Copies every value set on this style itself (not inherited) onto `target`, leaving the rest of `target` alone.
        internal void CopyOwnValuesTo (ControlStyle target)
        {
            if (background_color is not null)
                target.background_color = background_color;
            if (foreground_color is not null)
                target.foreground_color = foreground_color;
            if (font is not null)
                target.font = font;
            if (font_size is not null)
                target.font_size = font_size;
            if (box_shadows is not null)
                target.box_shadows = box_shadows;
            if (transition is not null)
                target.transition = transition;
            if (animation is not null)
                target.animation = animation;
            if (opacity is not null)
                target.opacity = opacity;
            if (background_gradients is not null)
                target.background_gradients = background_gradients;
            if (outline_width is not null)
                target.outline_width = outline_width;
            if (outline_style is not null)
                target.outline_style = outline_style;
            if (outline_color is not null)
                target.outline_color = outline_color;
            if (outline_offset is not null)
                target.outline_offset = outline_offset;
            if (padding_inline is not null)
                target.padding_inline = padding_inline;

            border.CopyOwnValuesTo (target.border);
        }

        /// <summary>
        /// The declarations a CSS theme (<see cref="ThemeStyleSheet"/>) assigned to this type-level
        /// style, or null when no stylesheet targets it. Re-run after the declared defaults on every
        /// theme change so a `Button { background-color: ... }` rule keeps winning over the
        /// theme-derived default the type declares -- the defaults callback would otherwise overwrite
        /// it the next time any Theme property changed.
        /// </summary>
        internal Action<ControlStyle>? StyleSheetRules { get; private set; }

        // Runs the declared defaults and then the stylesheet layer on top, which is the order that makes
        // "CSS overrides the type's defaults" hold both at apply time and after later theme changes.
        private void ApplyDefaults ()
        {
            // ThemeChanged can be raised from code running under a scope (an event handler); the type's
            // own values are the application theme's.
            using (ThemeScope.Push (null)) {
                _setDefaults?.Invoke (this);
                StyleSheetRules?.Invoke (this);
            }
        }

        /// <summary>
        /// Replaces the stylesheet layer on a type-level style and rebuilds it from scratch: every
        /// value is cleared, the declared defaults re-run, then <paramref name="rules"/> (if any).
        /// Clearing first is what lets a stylesheet that no longer mentions a property return the
        /// style to its default instead of leaving the previous sheet's value behind.
        /// </summary>
        internal void ResetWithStyleSheetRules (Action<ControlStyle>? rules)
        {
            StyleSheetRules = rules;

            background_color = null;
            foreground_color = null;
            font = null;
            font_size = null;
            box_shadows = null;
            transition = null;
            animation = null;
            opacity = null;
            background_gradients = null;
            Generation++;
            outline_width = null;
            outline_style = null;
            outline_color = null;
            outline_offset = null;
            padding_inline = null;
            border.ClearValues ();

            ApplyDefaults ();
        }

        /// <summary>
        /// Gets or sets how cell content is aligned when this style is used as a grid cell style.
        /// Stored for WinForms DataGridViewCellStyle compatibility; grid renderers currently apply
        /// their own per-column alignment.
        /// </summary>
        /// <remarks>On a grid's <see cref="DataGridView.DefaultCellStyle"/>, <see cref="DataGridViewContentAlignment.MiddleLeft"/>
        /// until one is assigned, as upstream's.</remarks>
        public DataGridViewContentAlignment Alignment {
            get => alignment == DataGridViewContentAlignment.NotSet && CellStyleDefaults is { } defaults ? defaults (false).Alignment : alignment;
            set => alignment = value;
        }

        private DataGridViewContentAlignment alignment = DataGridViewContentAlignment.NotSet;

        // --- a grid's DefaultCellStyle ---------------------------------------------------------------
        //
        // Upstream's DataGridView.DefaultCellStyle never reads as unset: its getter fills in whatever was not assigned
        // (DataGridView.cs, DefaultCellStyle: Window, the control's ForeColor, Highlight, HighlightText, the control's
        // Font, MiddleLeft, no wrapping), so `grid.DefaultCellStyle.BackColor` is a colour an application can paint or
        // compare with. Here an unset value has to stay unset where the grid reads it -- the row background, the hover
        // and alternating fills and a theme's colours all show through an unset cell colour -- so the grid sets this on
        // its DefaultCellStyle and only the WinForms-typed getters answer from it, with what the grid draws just then.
        // The Own* values below are the assigned ones, and are what painting, the style cascade, Clone and the
        // conversion to DataGridViewCellStyle read (#846).
        //
        // The argument asks for the Font as well, which only ToString reads: the style's own font is a typeface.
        //
        // One style can be the default cell style of several grids. It has one answer to give and gives the grid's it
        // was given to first, for as long as that grid keeps it; each grid takes away only its own.
        internal Func<bool, DataGridViewCellStyle>? CellStyleDefaults => cell_style_defaults is { Count: > 0 } all ? all[0] : null;

        private List<Func<bool, DataGridViewCellStyle>>? cell_style_defaults;

        internal void AddCellStyleDefaults (Func<bool, DataGridViewCellStyle> defaults)
        {
            cell_style_defaults ??= new List<Func<bool, DataGridViewCellStyle>> (1);
            if (!cell_style_defaults.Contains (defaults))
                cell_style_defaults.Add (defaults);
        }

        internal void RemoveCellStyleDefaults (Func<bool, DataGridViewCellStyle> defaults) => cell_style_defaults?.Remove (defaults);

        internal System.Drawing.Color OwnBackColor => ToColor (BackgroundPaintColor, assigned_back_color);

        internal System.Drawing.Color OwnForeColor => ToColor (ForegroundPaintColor, assigned_fore_color);

        internal System.Drawing.Color OwnSelectionBackColor => selection_back_color;

        internal System.Drawing.Color OwnSelectionForeColor => selection_fore_color;

        internal DataGridViewContentAlignment OwnAlignment => alignment;

        internal DataGridViewTriState OwnWrapMode => wrap_mode;

        /// <summary>
        /// Describes a grid's <see cref="DataGridView.DefaultCellStyle"/> as upstream's <see cref="DataGridViewCellStyle"/>
        /// describes itself, with the values the grid draws in place of the unset ones; any other style as its type name.
        /// </summary>
        public override string ToString ()
        {
            if (CellStyleDefaults is not { } defaults)
                return base.ToString () ?? nameof (ControlStyle);

            var described = defaults (true);
            described.ApplyStyle (ToDataGridViewCellStyle ());
            return described.ToString ();
        }

        // The colour painting uses: the assigned one with a system colour resolved and no name (ToPaintColor).
        internal System.Drawing.Color? BackgroundPaintColor { get => (ScopedTwin ?? this).background_color; set { if (background_color != value) { background_color = value; edit_version++; } } }

        /// <summary>
        /// Gets or sets the background color, or null to take it from the parent style.
        /// </summary>
        /// <remarks>The <see cref="System.Drawing.Color"/> assigned is handed back while it is still the colour in effect, so a
        /// named colour compares equal to itself, as <see cref="BackColor"/> does.</remarks>
        public System.Drawing.Color? BackgroundColor {
            get => BackgroundPaintColor is null ? null : ToColor (BackgroundPaintColor, assigned_back_color);
            set {
                assigned_back_color = value ?? System.Drawing.Color.Empty;
                BackgroundPaintColor = value?.ToPaintColor ();
            }
        }

        private System.Drawing.Color? background_color;

        /// <summary>
        /// Provides access to border style properties.
        /// </summary>
        public ControlBorderStyle Border => (ScopedTwin ?? this).border;

        private readonly ControlBorderStyle border;

        /// <summary>
        /// Gets or sets the style's one shadow (see <see cref="ControlBoxShadow"/>), or null to inherit: the first of
        /// <see cref="BoxShadows"/>, for a style with a single shadow. Setting it replaces the list with that one shadow. Set by the CSS
        /// <c>box-shadow</c> property (#285); unlike <see cref="BackgroundColor"/> there is no theme default, so a style chain that
        /// never sets one paints no shadow at all.
        /// </summary>
        public ControlBoxShadow? BoxShadow {
            get => BoxShadows is { Count: > 0 } shadows ? shadows[0] : null;
            set { box_shadows = value is { } shadow ? new[] { shadow } : null; edit_version++; }
        }

        /// <summary>
        /// Gets or sets the style's shadows, painted first on top as in CSS, or null to inherit; an empty list is CSS's
        /// <c>box-shadow: none</c>, which overrides an inherited shadow.
        /// </summary>
        public IReadOnlyList<ControlBoxShadow>? BoxShadows { get => (ScopedTwin ?? this).box_shadows; set { if (!ReferenceEquals (box_shadows, value)) { box_shadows = value; edit_version++; } } }

        private IReadOnlyList<ControlBoxShadow>? box_shadows;

        /// <summary>
        /// Gets the first shadow this style chain resolves to (see <see cref="GetBoxShadows"/>), or null when it has none.
        /// </summary>
        public ControlBoxShadow? GetBoxShadow () => GetBoxShadows () is { Count: > 0 } shadows ? shadows[0] : null;

        /// <summary>
        /// Gets the shadows this style chain resolves to: this style's own <see cref="BoxShadows"/> if set, otherwise the nearest
        /// ancestor's, otherwise none.
        /// </summary>
        public IReadOnlyList<ControlBoxShadow> GetBoxShadows () => BoxShadows ?? _parent?.GetBoxShadows () ?? Array.Empty<ControlBoxShadow> ();

        /// <summary>
        /// Gets or sets the outline's width in pixels, or null to inherit -- the CSS <c>outline-width</c>. An outline is a ring drawn
        /// around the control, outside it, by its parent; it takes no room and does not move anything (see <see cref="OutlineStyle"/>).
        /// </summary>
        public int? OutlineWidth { get => (ScopedTwin ?? this).outline_width; set { if (outline_width != value) { outline_width = value; edit_version++; } } }

        private int? outline_width;

        /// <summary>Gets or sets whether and how the outline is drawn, or null to inherit -- the CSS <c>outline-style</c>. None by default.</summary>
        public ControlOutlineStyle? OutlineStyle { get => (ScopedTwin ?? this).outline_style; set { if (outline_style != value) { outline_style = value; edit_version++; } } }

        private ControlOutlineStyle? outline_style;

        /// <summary>Gets or sets the outline's colour, or null to inherit -- the CSS <c>outline-color</c>; the text colour when nothing sets it.</summary>
        public System.Drawing.Color? OutlineColor { get => (ScopedTwin ?? this).outline_color; set { var paint = value?.ToPaintColor (); if (outline_color != paint) { outline_color = paint; edit_version++; } } }

        private System.Drawing.Color? outline_color;

        /// <summary>Gets or sets how far outside the control's edge the outline is drawn (negative draws it inside), or null to inherit -- the CSS <c>outline-offset</c>.</summary>
        public int? OutlineOffset { get => (ScopedTwin ?? this).outline_offset; set { if (outline_offset != value) { outline_offset = value; edit_version++; } } }

        private int? outline_offset;

        /// <summary>Gets the outline width this chain resolves to: 3 pixels (CSS's 'medium') when none sets it.</summary>
        public int GetOutlineWidth () => OutlineWidth ?? _parent?.GetOutlineWidth () ?? 3;

        /// <summary>Gets the outline style this chain resolves to: <see cref="ControlOutlineStyle.None"/> when none sets it.</summary>
        public ControlOutlineStyle GetOutlineStyle () => OutlineStyle ?? _parent?.GetOutlineStyle () ?? ControlOutlineStyle.None;

        /// <summary>Gets the outline colour this chain resolves to: the text colour when none sets it.</summary>
        public System.Drawing.Color GetOutlineColor () => OutlineColor ?? _parent?.TryGetOutlineColor () ?? GetForegroundColor ();

        private System.Drawing.Color? TryGetOutlineColor () => OutlineColor ?? _parent?.TryGetOutlineColor ();

        /// <summary>Gets the outline offset this chain resolves to: 0 when none sets it.</summary>
        public int GetOutlineOffset () => OutlineOffset ?? _parent?.GetOutlineOffset () ?? 0;

        /// <summary>
        /// Gets or sets the space between an input field's left and right edges and its text, in logical pixels, or null to inherit --
        /// the CSS <c>padding-inline</c>. It moves the text only: the control keeps its size. Read by text boxes, combo boxes, spin boxes
        /// and date pickers that have no <see cref="Control.Padding"/> of their own.
        /// </summary>
        public int? PaddingInline { get => (ScopedTwin ?? this).padding_inline; set { if (padding_inline != value) { padding_inline = value; edit_version++; } } }

        private int? padding_inline;

        /// <summary>Gets the text inset this chain resolves to, or null when none sets it and the control's own spacing applies.</summary>
        public int? GetPaddingInline () => PaddingInline ?? _parent?.GetPaddingInline ();

        /// <summary>
        /// Gets or sets gradient layers painted over the background colour, inside the control's rounded face -- the CSS
        /// <c>background-image</c> property's gradients, the first layer on top -- or null to inherit. An empty list is
        /// <c>background-image: none</c>, which overrides an inherited one.
        /// </summary>
        public IReadOnlyList<ControlGradient>? BackgroundGradients { get => (ScopedTwin ?? this).background_gradients; set { if (!ReferenceEquals (background_gradients, value)) { background_gradients = value; edit_version++; } } }

        private IReadOnlyList<ControlGradient>? background_gradients;

        /// <summary>Gets the gradient layers this style chain resolves to: the nearest style's <see cref="BackgroundGradients"/>, otherwise none.</summary>
        public IReadOnlyList<ControlGradient> GetBackgroundGradients () => BackgroundGradients ?? _parent?.GetBackgroundGradients () ?? Array.Empty<ControlGradient> ();

        /// <summary>
        /// Gets or sets how opaque the control is, 0 (invisible) to 1, or null to inherit -- the CSS <c>opacity</c> property. It applies
        /// to the whole control, children included, when its parent composites it; it does not change hit-testing.
        /// </summary>
        public float? Opacity { get => (ScopedTwin ?? this).opacity; set { opacity = value is { } v ? (float) MathCompat.Clamp (v, 0.0, 1.0) : null; edit_version++; } }

        private float? opacity;

        /// <summary>Gets the opacity this style chain resolves to: the nearest style's <see cref="Opacity"/>, otherwise 1.</summary>
        public float GetOpacity () => Opacity ?? _parent?.GetOpacity () ?? 1f;

        /// <summary>
        /// Gets or sets how a control animates into this style when it enters it -- the CSS <c>transition</c> property (see
        /// <see cref="ControlTransition"/>) -- or null to inherit the parent style's. Each of its lists left null is inherited separately,
        /// so a <c>Button:active</c> rule that sets only a duration keeps the properties a <c>Button</c> rule chose.
        /// </summary>
        public ControlTransition? Transition {
            get => (ScopedTwin ?? this).transition;
            set {
                transition = value;
                edit_version++;
                if (value is not null)
                    TransitionsInUse = true;
            }
        }

        // Set once any style anywhere gets a transition or an animation; until then Control.CurrentStyle tracks no state changes at all.
        internal static bool TransitionsInUse { get; private set; }

        /// <summary>
        /// Gets or sets the keyframe animations a control plays while it is in this style -- the CSS <c>animation</c> property (see
        /// <see cref="ControlAnimation"/>) -- or null to inherit. Each of its lists left null is inherited separately.
        /// </summary>
        public ControlAnimation? Animation {
            get => (ScopedTwin ?? this).animation;
            set {
                animation = value;
                edit_version++;
                Generation++;
                if (value is not null)
                    TransitionsInUse = true;
            }
        }

        private ControlAnimation? animation;

        // Bumped whenever a stylesheet is applied or an animation is set, so a running control can tell, with one integer comparison
        // per read of CurrentStyle, that the animation its style resolves to may have changed.
        internal static int Generation { get; private set; }

        /// <summary>Gets the animation this style chain resolves to, each list from the nearest style that sets it, or null.</summary>
        public ControlAnimation? GetAnimation ()
        {
            var parent = _parent?.GetAnimation ();
            return Animation is { } own ? own.Inherit (parent) : parent;
        }

        private ControlTransition? transition;

        /// <summary>
        /// Gets the transition this style chain resolves to, each list from the nearest style that sets it, or null when no style in
        /// the chain sets any.
        /// </summary>
        public ControlTransition? GetTransition ()
        {
            var parent = _parent?.GetTransition ();
            return Transition is { } own ? own.Inherit (parent) : parent;
        }

        /// <summary>
        /// Gets or sets the font.
        /// </summary>
        internal RenderTypeface? Font { get => (ScopedTwin ?? this).font; set { if (!ReferenceEquals (font, value)) { font = value; edit_version++; } } }

        private RenderTypeface? font;

        /// <summary>
        /// Gets or sets the font size.
        /// </summary>
        public int? FontSize { get => (ScopedTwin ?? this).font_size; set { if (font_size != value) { font_size = value; edit_version++; } } }

        private int? font_size;

        /// <summary>
        /// The colour painting uses: the assigned one with a system colour resolved and no name (ToPaintColor).
        /// </summary>
        internal System.Drawing.Color? ForegroundPaintColor { get => (ScopedTwin ?? this).foreground_color; set { if (foreground_color != value) { foreground_color = value; edit_version++; } } }

        /// <summary>
        /// Gets or sets the foreground color, or null to take it from the parent style.
        /// </summary>
        /// <remarks>The <see cref="System.Drawing.Color"/> assigned is handed back while it is still the colour in effect, so a
        /// named colour compares equal to itself, as <see cref="ForeColor"/> does.</remarks>
        public System.Drawing.Color? ForegroundColor {
            get => ForegroundPaintColor is null ? null : ToColor (ForegroundPaintColor, assigned_fore_color);
            set {
                assigned_fore_color = value ?? System.Drawing.Color.Empty;
                ForegroundPaintColor = value?.ToPaintColor ();
            }
        }

        private System.Drawing.Color? foreground_color;

        /// <summary>
        /// Gets the background color in effect: this style's, its parent's, or the theme's.
        /// </summary>
        public System.Drawing.Color GetBackgroundColor () => BackgroundPaintColor ?? _parent?.GetBackgroundColor () ?? Theme.ControlMidColor;

        /// <summary>
        /// Gets the background color defined anywhere in this style chain (instance style up through
        /// the type's default styles), or null when the chain never sets one. The root
        /// <see cref="Control.DefaultStyle"/> is excluded: its theme color is the definition of
        /// "nothing set", so a null result lets the control resolve its WinForms-style ambient
        /// background from its parent control instead.
        /// </summary>
        internal System.Drawing.Color? TryGetBackgroundColor ()
            => ReferenceEquals (this, Control.DefaultStyle)
                ? null
                : BackgroundPaintColor ?? _parent?.TryGetBackgroundColor ();

        /// <summary>
        /// Gets the foreground color defined anywhere in this style chain, or null when the chain
        /// never sets one (the root <see cref="Control.DefaultStyle"/> is excluded, as in
        /// <see cref="TryGetBackgroundColor"/>) so the control can resolve its WinForms-style ambient
        /// foreground from its parent control instead.
        /// </summary>
        internal System.Drawing.Color? TryGetForegroundColor ()
            => ReferenceEquals (this, Control.DefaultStyle)
                ? null
                : ForegroundPaintColor ?? _parent?.TryGetForegroundColor ();

        /// <summary>
        /// Gets the font defined anywhere in this style chain, or null when the chain never sets one
        /// (the root <see cref="Control.DefaultStyle"/> is excluded, as in
        /// <see cref="TryGetBackgroundColor"/>) so the control can resolve its WinForms-style ambient
        /// font from its parent control instead.
        /// </summary>
        internal RenderTypeface? TryGetFont ()
            => ReferenceEquals (this, Control.DefaultStyle) ? null : Font ?? _parent?.TryGetFont ();

        /// <summary>Companion to <see cref="TryGetFont"/> for the font size.</summary>
        internal int? TryGetFontSize ()
            => ReferenceEquals (this, Control.DefaultStyle) ? null : FontSize ?? _parent?.TryGetFontSize ();

        /// <summary>
        /// Gets the computed font.
        /// </summary>
        internal RenderTypeface GetFont () => Font ?? _parent?.GetFont () ?? Theme.UIFont;

        /// <summary>
        /// Gets the computed font size.
        /// </summary>
        public int GetFontSize () => FontSize ?? _parent?.GetFontSize () ?? Theme.FontSize;

        /// <summary>
        /// Gets the foreground color in effect: this style's, its parent's, or the theme's.
        /// </summary>
        public System.Drawing.Color GetForegroundColor () => ForegroundPaintColor ?? _parent?.GetForegroundColor () ?? Theme.ForegroundColor;

        // WinForms compatibility (DataGridViewCellStyle surface): System.Drawing.Color accessors.
        // BackColor/ForeColor bridge to the underlying SkiaSharp colors; the Selection* colors are
        // stored for compatibility (Majorsilence.Forms paints selection via the theme).
        //
        // A stored paint colour (ToPaintColor) has no name, and Color's equality compares names, so the Color that was assigned is kept and
        // handed back for as long as it is still the colour in effect: BackgroundColor may have been set since (#809).
        private System.Drawing.Color assigned_back_color;
        private System.Drawing.Color assigned_fore_color;

        private static System.Drawing.Color ToColor (System.Drawing.Color? color, System.Drawing.Color assigned)
            => color is not { } c ? System.Drawing.Color.Empty
             : !assigned.IsEmpty && assigned.ToPaintColor () == c ? assigned
             : c;

        /// <summary>Gets or sets the background color as a <see cref="System.Drawing.Color"/>. WinForms compatibility.</summary>
        /// <remarks>Empty while unset, except on a grid's <see cref="DataGridView.DefaultCellStyle"/>, which answers with the
        /// colour the grid draws behind its cells. <see cref="BackgroundColor"/> is null while unset on either.</remarks>
        public System.Drawing.Color BackColor {
            get => BackgroundPaintColor is null && CellStyleDefaults is { } defaults ? defaults (false).BackColor : OwnBackColor;
            set {
                assigned_back_color = value;
                BackgroundPaintColor = value.IsEmpty ? null : value.ToPaintColor ();
            }
        }

        /// <summary>Gets or sets the foreground color as a <see cref="System.Drawing.Color"/>. WinForms compatibility.</summary>
        /// <remarks>Empty while unset, except on a grid's <see cref="DataGridView.DefaultCellStyle"/>, which answers with the
        /// colour the grid draws its cells' text in. <see cref="ForegroundColor"/> is null while unset on either.</remarks>
        public System.Drawing.Color ForeColor {
            get => ForegroundPaintColor is null && CellStyleDefaults is { } defaults ? defaults (false).ForeColor : OwnForeColor;
            set {
                assigned_fore_color = value;
                ForegroundPaintColor = value.IsEmpty ? null : value.ToPaintColor ();
            }
        }

        /// <summary>Gets or sets the background color of a selected cell when this style is used as a grid cell style.</summary>
        /// <remarks>Empty while unset, except on a grid's <see cref="DataGridView.DefaultCellStyle"/>, which answers with the
        /// colour the grid fills a selected row with.</remarks>
        public System.Drawing.Color SelectionBackColor {
            get => selection_back_color.IsEmpty && CellStyleDefaults is { } defaults ? defaults (false).SelectionBackColor : selection_back_color;
            set => selection_back_color = value;
        }

        private System.Drawing.Color selection_back_color = System.Drawing.Color.Empty;

        /// <summary>Gets or sets the text color of a selected cell when this style is used as a grid cell style.</summary>
        /// <remarks>Empty while unset, except on a grid's <see cref="DataGridView.DefaultCellStyle"/>, which answers with the
        /// colour the grid draws a selected row's text in.</remarks>
        public System.Drawing.Color SelectionForeColor {
            get => selection_fore_color.IsEmpty && CellStyleDefaults is { } defaults ? defaults (false).SelectionForeColor : selection_fore_color;
            set => selection_fore_color = value;
        }

        private System.Drawing.Color selection_fore_color = System.Drawing.Color.Empty;

        /// <summary>
        /// Projects this style onto a <see cref="DataGridViewCellStyle"/>, used when the grid builds a
        /// cell's inherited style (the WinForms style cascade is expressed in DataGridViewCellStyle
        /// terms, while the grid stores its own default styles as ControlStyle). Only the members the
        /// two types share are copied; the Skia typeface is not converted back to a
        /// <see cref="Majorsilence.Forms.Drawing.Font"/>.
        /// </summary>
        internal DataGridViewCellStyle ToDataGridViewCellStyle () => new DataGridViewCellStyle {
            BackColor = OwnBackColor,
            ForeColor = OwnForeColor,
            SelectionBackColor = OwnSelectionBackColor,
            SelectionForeColor = OwnSelectionForeColor,
            Alignment = OwnAlignment,
            WrapMode = OwnWrapMode,
            Padding = Padding,
        };

        /// <summary>
        /// Gets or sets the padding around content when this style is used as a grid cell style.
        /// </summary>
        /// <remarks>Carried across both conversions alongside <see cref="Alignment"/> and
        /// <see cref="WrapMode"/>. Grid cells read and restore this while they are sited, so it has to
        /// round-trip rather than merely exist.</remarks>
        public Padding Padding { get; set; } = Padding.Empty;

        /// <summary>
        /// Returns a copy of this style.
        /// </summary>
        /// <remarks>
        /// Cells clone a style before mutating it so the change does not leak into the style they inherited
        /// from. The copy is detached from the parent chain deliberately: it carries the values resolved at
        /// the time of the call, which is what a caller mutating a clone expects.
        /// </remarks>
        public ControlStyle Clone () => new ControlStyle () {
            BackColor = OwnBackColor,
            ForeColor = OwnForeColor,
            SelectionBackColor = OwnSelectionBackColor,
            SelectionForeColor = OwnSelectionForeColor,
            Alignment = OwnAlignment,
            WrapMode = OwnWrapMode,
            Padding = Padding,
            Font = Font,
            FontSize = FontSize,
            BackgroundPaintColor = BackgroundPaintColor,
            ForegroundPaintColor = ForegroundPaintColor,
            Transition = Transition,
        };

        /// <summary>
        /// Gets or sets how text wraps when this style is used as a grid cell style.
        /// </summary>
        /// <remarks>Stored for <see cref="DataGridViewCellStyle"/> compatibility and carried across both
        /// conversions, the same as <see cref="Alignment"/>; the grid renderers apply their own wrapping.</remarks>
        public DataGridViewTriState WrapMode {
            get => wrap_mode == DataGridViewTriState.NotSet && CellStyleDefaults is { } defaults ? defaults (false).WrapMode : wrap_mode;
            set => wrap_mode = value;
        }

        private DataGridViewTriState wrap_mode = DataGridViewTriState.NotSet;

        /// <summary>
        /// Converts a ControlStyle to a <see cref="DataGridViewCellStyle"/>, so WinForms code that reads a
        /// grid's cell-style property back into a DataGridViewCellStyle variable compiles.
        /// </summary>
        /// <remarks>
        /// The companion to the conversion below, which has existed for a while: assigning a
        /// DataGridViewCellStyle to one of the grid's ControlStyle-typed properties worked, and reading it
        /// back did not — so a derived grid could not re-expose <c>DefaultCellStyle</c> with the WinForms
        /// type, which is the first thing a themed grid does. Note it produces a copy, as the reverse
        /// direction always has: mutating the result changes the copy, so assign it back to have it stick.
        /// </remarks>
        public static implicit operator DataGridViewCellStyle (ControlStyle style)
            => style is null ? new DataGridViewCellStyle () : style.ToDataGridViewCellStyle ();

        /// <summary>
        /// Converts a DataGridViewCellStyle to a ControlStyle, so WinForms-style designer code
        /// (`grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = ...,
        /// Font = ..., ... };`) can assign directly to a ControlStyle-typed property.
        /// </summary>
        public static implicit operator ControlStyle (DataGridViewCellStyle style)
        {
            var result = new ControlStyle () {
                BackColor = style.BackColor,
                ForeColor = style.ForeColor,
                SelectionBackColor = style.SelectionBackColor,
                SelectionForeColor = style.SelectionForeColor,
                Alignment = style.Alignment,
                WrapMode = style.WrapMode,
                Padding = style.Padding,
            };
            if (style.Font is { } font) {
                result.Font = font.GetTypeface ();

                // Pixels, not points -- see the note on Control.Font's setter.
                result.FontSize = (int)System.Math.Round (font.PixelSize);
            }
            return result;
        }
    }
}
