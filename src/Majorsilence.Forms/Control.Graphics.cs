using System.Drawing;
using Majorsilence.Forms.Drawing;

namespace Majorsilence.Forms
{
    public partial class Control : IGraphicsHost
    {
        /// <summary>
        /// Creates a <see cref="Graphics"/> object for the control's drawing surface.
        /// Use for text measurement only; for actual drawing, use <see cref="PaintEventArgs.Graphics"/>.
        /// </summary>
        public Graphics CreateGraphics () => new Graphics (this);

        int IGraphicsHost.Width => Width;

        int IGraphicsHost.Height => Height;
    }

    // In this namespace, not Graphics' own, so that code which only says "using Majorsilence.Forms" still finds it.
    /// <summary>The members of <see cref="Graphics"/> that need a control, which its own assembly does not have.</summary>
    public static class GraphicsControlExtensions
    {
        /// <summary>Measures the string using the control's own font.</summary>
        public static SizeF MeasureString (this Graphics graphics, string text, Control control)
        {
            Guard.ThrowIfNull (graphics);

            if (string.IsNullOrEmpty (text))
                return SizeF.Empty;

            var size = TextMeasurer.MeasureText (text, control);
            return new SizeF (size.Width, size.Height);
        }
    }
}
