using System.ComponentModel;
using System.Drawing;
using Majorsilence.Forms.Drawing;

// The part of the design-time surface upstream declares in System.Drawing.Design; see Design.WindowsForms.cs.
namespace Majorsilence.Forms.Design
{
    /// <summary>How a <see cref="UITypeEditor"/> presents itself in the property grid.</summary>
    public enum UITypeEditorEditStyle
    {
        /// <summary>No editor.</summary>
        None = 1,
        /// <summary>A modal dialog.</summary>
        Modal = 2,
        /// <summary>A drop-down.</summary>
        DropDown = 3,
    }

    /// <summary>Edits a property's value in the property grid.</summary>
    public class UITypeEditor
    {
        /// <summary>Gets how this editor presents itself.</summary>
        public virtual UITypeEditorEditStyle GetEditStyle () => UITypeEditorEditStyle.None;

        /// <inheritdoc cref="GetEditStyle()"/>
        public virtual UITypeEditorEditStyle GetEditStyle (ITypeDescriptorContext? context) => GetEditStyle ();

        /// <summary>Edits the value. Returns it unchanged: there is no property grid host to edit in.</summary>
        public virtual object? EditValue (ITypeDescriptorContext? context, IServiceProvider? provider, object? value) => value;

        /// <summary>Gets whether this editor paints a preview of the value.</summary>
        public virtual bool GetPaintValueSupported (ITypeDescriptorContext? context) => false;

        /// <summary>Paints a preview of the value into the supplied bounds.</summary>
        /// <remarks>Design-time only; nothing calls it here. Editors override it to draw a swatch beside
        /// the value in the property grid, so it has to exist for those overrides to compile.</remarks>
        public virtual void PaintValue (PaintValueEventArgs e) { }

        /// <inheritdoc cref="PaintValue(PaintValueEventArgs)"/>
        public virtual void PaintValue (object? value, Majorsilence.Forms.Drawing.Graphics canvas, System.Drawing.Rectangle rectangle) =>
            PaintValue (new PaintValueEventArgs (null, value, canvas, rectangle));
    }

    /// <summary>
    /// WinForms compatibility: provides data for a UI type editor's <c>PaintValue</c> callback.
    /// </summary>
    /// <remarks>
    /// Design-time only. A property editor overrides PaintValue to draw a swatch beside the value in the
    /// property grid -- an image-index editor draws the image, a colour editor a colour chip. Nothing
    /// invokes it at runtime, but the override has to compile for the control to build.
    /// </remarks>
    public class PaintValueEventArgs : EventArgs
    {
        /// <summary>Initializes a new instance.</summary>
        public PaintValueEventArgs (System.ComponentModel.ITypeDescriptorContext? context, object? value,
            Graphics graphics, Rectangle bounds)
        {
            Guard.ThrowIfNull (graphics);
            Context = context;
            Value = value;
            Graphics = graphics;
            Bounds = bounds;
        }

        /// <summary>Gets the descriptor context the value was reached through.</summary>
        public System.ComponentModel.ITypeDescriptorContext? Context { get; }

        /// <summary>Gets the value being painted.</summary>
        public object? Value { get; }

        /// <summary>Gets the surface to paint on.</summary>
        public Graphics Graphics { get; }

        /// <summary>Gets the rectangle to paint within.</summary>
        public Rectangle Bounds { get; }
    }
}
