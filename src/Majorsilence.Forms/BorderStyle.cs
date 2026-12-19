using SkiaSharp;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Defines the border style of a control or form.
    /// </summary>
    public class ControlBorderStyle
    {
        private readonly ControlBorderStyle? _parent;

        private SKColor? color;
        private int? width;
        private int? radius, top_left_radius, top_right_radius, bottom_right_radius, bottom_left_radius;
        private ControlBorderLineStyle? line_style;
        private readonly BorderSideStyle left, top, right, bottom;

        /// <summary>
        /// Initializes a new instance of the ControlBorderStyle class.
        /// </summary>
        public ControlBorderStyle (ControlBorderStyle? parent)
        {
            _parent = parent;

            // the raw sides: the public getters can answer for a ThemeScope (see Active)
            left = new BorderSideStyle (_parent?.left) { OwnerBorder = this, Side = 0 };
            top = new BorderSideStyle (_parent?.top) { OwnerBorder = this, Side = 1 };
            right = new BorderSideStyle (_parent?.right) { OwnerBorder = this, Side = 2 };
            bottom = new BorderSideStyle (_parent?.bottom) { OwnerBorder = this, Side = 3 };
        }

        // The type-level ControlStyle this border belongs to, or null (see ControlStyle.ScopedTwin).
        internal ControlStyle? Owner { get; set; }

        // This border, or under a ThemeScope the scope's twin of it, whose values reads return.
        private ControlBorderStyle Active => Owner?.ScopedTwin?.Border ?? this;

        internal BorderSideStyle SideAt (int side) => side switch { 0 => left, 1 => top, 2 => right, _ => bottom };

        // For ControlStyle.RebuildAsTwin: this border's own values become `source`'s (or none).
        internal void CopyValuesFrom (ControlBorderStyle? source)
        {
            color = source?.color;
            width = source?.width;
            radius = source?.radius;
            top_left_radius = source?.top_left_radius;
            top_right_radius = source?.top_right_radius;
            bottom_right_radius = source?.bottom_right_radius;
            bottom_left_radius = source?.bottom_left_radius;
            line_style = source?.line_style;
            for (int i = 0; i < 4; i++)
                SideAt (i).CopyValuesFrom (source?.SideAt (i));
        }

        /// <summary>
        /// Gets the styles for the bottom border.
        /// </summary>
        public BorderSideStyle Bottom => Active.bottom;

        /// <summary>
        /// Gets or sets the color of all sides of the border.
        /// </summary>
        public System.Drawing.Color? Color { get => ColorSK?.ToDrawingColor (); set => ColorSK = value?.ToSKColor (); }

        internal SKColor? ColorSK {
            get => Active.color;
            set {
                if (color != value)
                    edit_version++;
                color = value;
                left.ColorSK = value;
                right.ColorSK = value;
                top.ColorSK = value;
                bottom.ColorSK = value;
            }
        }

        // For ControlStyle.EditVersion: how many times a value was assigned on this border or one of its sides.
        private int edit_version;

        internal int EditVersion => edit_version;

        internal void Edited () => edit_version++;

        // For ControlStyle.CopyOwnValuesTo: every value set on this border itself goes onto `target`.
        internal void CopyOwnValuesTo (ControlBorderStyle target)
        {
            if (color is not null)
                target.color = color;
            if (width is not null)
                target.width = width;
            if (radius is not null)
                target.radius = radius;
            if (top_left_radius is not null)
                target.top_left_radius = top_left_radius;
            if (top_right_radius is not null)
                target.top_right_radius = top_right_radius;
            if (bottom_right_radius is not null)
                target.bottom_right_radius = bottom_right_radius;
            if (bottom_left_radius is not null)
                target.bottom_left_radius = bottom_left_radius;
            if (line_style is not null)
                target.line_style = line_style;
            for (int i = 0; i < 4; i++)
                SideAt (i).CopyOwnValuesTo (target.SideAt (i));
        }

        // Drops every value set on this border (all sides and the radius) so the owning style can be
        // rebuilt from its defaults; see ControlStyle.ResetWithStyleSheetRules.
        internal void ClearValues ()
        {
            Color = null;
            Width = null;
            Radius = null;
            TopLeftRadius = null;
            TopRightRadius = null;
            BottomRightRadius = null;
            BottomLeftRadius = null;
            LineStyle = null;
        }

        /// <summary>
        /// Gets the computed color of all sides of the border.
        /// </summary>
        public System.Drawing.Color GetColor () => GetColorSK ().ToDrawingColor ();

        internal SKColor GetColorSK () => ColorSK ?? _parent?.GetColorSK () ?? SKColor.Empty;

        /// <summary>
        /// Gets the computed radius for all border corners.
        /// </summary>
        public int GetRadius () => Radius ?? _parent?.GetRadius () ?? 0;

        /// <summary>
        /// Gets the computed radius of the top-left corner: its own value, else <see cref="Radius"/>,
        /// else the parent border's (#286).
        /// </summary>
        public int GetTopLeftRadius () => TopLeftRadius ?? Radius ?? _parent?.GetTopLeftRadius () ?? 0;

        /// <summary>Gets the computed radius of the top-right corner (see <see cref="GetTopLeftRadius"/>).</summary>
        public int GetTopRightRadius () => TopRightRadius ?? Radius ?? _parent?.GetTopRightRadius () ?? 0;

        /// <summary>Gets the computed radius of the bottom-right corner (see <see cref="GetTopLeftRadius"/>).</summary>
        public int GetBottomRightRadius () => BottomRightRadius ?? Radius ?? _parent?.GetBottomRightRadius () ?? 0;

        /// <summary>Gets the computed radius of the bottom-left corner (see <see cref="GetTopLeftRadius"/>).</summary>
        public int GetBottomLeftRadius () => BottomLeftRadius ?? Radius ?? _parent?.GetBottomLeftRadius () ?? 0;

        /// <summary>Gets whether any corner resolves to a radius greater than zero.</summary>
        public bool HasRadius => GetTopLeftRadius () > 0 || GetTopRightRadius () > 0 || GetBottomRightRadius () > 0 || GetBottomLeftRadius () > 0;

        /// <summary>
        /// Gets the computed line style of the border (#286): solid unless a style set it, or a parent did.
        /// </summary>
        public ControlBorderLineStyle GetLineStyle () => LineStyle ?? _parent?.GetLineStyle () ?? ControlBorderLineStyle.Solid;

        /// <summary>
        /// Gets the computed width for all border.
        /// </summary>
        public int GetWidth () => Width ?? _parent?.GetWidth () ?? 0;

        /// <summary>
        /// Gets the styles for the left border.
        /// </summary>
        public BorderSideStyle Left => Active.left;

        /// <summary>
        /// Gets or sets the radius for all border corners.
        /// </summary>
        public int? Radius { get => Active.radius; set { if (radius != value) { radius = value; edit_version++; } } }

        /// <summary>Gets or sets the radius of the top-left corner only; wins over <see cref="Radius"/> (#286).</summary>
        public int? TopLeftRadius { get => Active.top_left_radius; set { if (top_left_radius != value) { top_left_radius = value; edit_version++; } } }

        /// <summary>Gets or sets the radius of the top-right corner only; wins over <see cref="Radius"/> (#286).</summary>
        public int? TopRightRadius { get => Active.top_right_radius; set { if (top_right_radius != value) { top_right_radius = value; edit_version++; } } }

        /// <summary>Gets or sets the radius of the bottom-right corner only; wins over <see cref="Radius"/> (#286).</summary>
        public int? BottomRightRadius { get => Active.bottom_right_radius; set { if (bottom_right_radius != value) { bottom_right_radius = value; edit_version++; } } }

        /// <summary>Gets or sets the radius of the bottom-left corner only; wins over <see cref="Radius"/> (#286).</summary>
        public int? BottomLeftRadius { get => Active.bottom_left_radius; set { if (bottom_left_radius != value) { bottom_left_radius = value; edit_version++; } } }

        /// <summary>Gets or sets whether the border is drawn solid or dashed; null inherits (#286).</summary>
        public ControlBorderLineStyle? LineStyle { get => Active.line_style; set { if (line_style != value) { line_style = value; edit_version++; } } }

        /// <summary>
        /// Gets the styles for the right border.
        /// </summary>
        public BorderSideStyle Right => Active.right;

        /// <summary>
        /// Gets the styles for the top border.
        /// </summary>
        public BorderSideStyle Top => Active.top;

        /// <summary>
        /// Gets or sets the width of all sides of the border.
        /// </summary>
        public int? Width {
            get => Active.width;
            set {
                if (width != value)
                    edit_version++;
                width = value;
                left.Width = value;
                right.Width = value;
                top.Width = value;
                bottom.Width = value;
            }
        }
    }

    /// <summary>Whether and how a control's outline is drawn (the CSS <c>outline-style</c> subset a theme accepts).</summary>
    public enum ControlOutlineStyle
    {
        /// <summary>No outline (the default).</summary>
        None,

        /// <summary>A continuous line. CSS's <c>auto</c> draws this too.</summary>
        Solid,

        /// <summary>A dashed line, dash and gap each three times the outline width.</summary>
        Dashed
    }

    /// <summary>How a border's line is drawn (the CSS <c>border-style</c> subset a theme accepts, #286).</summary>
    public enum ControlBorderLineStyle
    {
        /// <summary>A continuous line.</summary>
        Solid,

        /// <summary>A dashed line, dash and gap each three times the border width.</summary>
        Dashed
    }

    /// <summary>
    /// Defines the border style for a single side of a control or form.
    /// </summary>
    public class BorderSideStyle
    {
        private readonly BorderSideStyle? _parent;

        /// <summary>
        /// Initializes a new instance of the BorderSideStyle class.
        /// </summary>
        public BorderSideStyle (BorderSideStyle? parent) => _parent = parent;

        private SKColor? color;
        private int? width;

        // The border this side belongs to and which side it is, so a ThemeScope can answer for it.
        internal ControlBorderStyle? OwnerBorder { get; set; }
        internal int Side { get; set; }

        // This side, or under a ThemeScope the same side of the scope's twin border.
        private BorderSideStyle Active => OwnerBorder?.Owner?.ScopedTwin?.Border.SideAt (Side) ?? this;

        internal void CopyValuesFrom (BorderSideStyle? source)
        {
            color = source?.color;
            width = source?.width;
        }

        /// <summary>
        /// Gets or sets the color of this side of the border.
        /// </summary>
        public System.Drawing.Color? Color { get => ColorSK?.ToDrawingColor (); set => ColorSK = value?.ToSKColor (); }

        internal SKColor? ColorSK { get => Active.color; set { if (color != value) { color = value; OwnerBorder?.Edited (); } } }

        internal void CopyOwnValuesTo (BorderSideStyle target)
        {
            if (color is not null)
                target.color = color;
            if (width is not null)
                target.width = width;
        }

        /// <summary>
        /// Gets the computed color of this side of the border.
        /// </summary>
        public System.Drawing.Color GetColor () => GetColorSK ().ToDrawingColor ();

        internal SKColor GetColorSK () => ColorSK ?? _parent?.GetColorSK () ?? Theme.BorderLowColorSK;

        /// <summary>
        /// Gets or sets the width of this side of the border.
        /// </summary>
        public int? Width { get => Active.width; set { if (width != value) { width = value; OwnerBorder?.Edited (); } } }

        /// <summary>
        /// Gets the computed width of this side of the border.
        /// </summary>
        public int GetWidth () => Width ?? _parent?.GetWidth () ?? 0;
    }
}
