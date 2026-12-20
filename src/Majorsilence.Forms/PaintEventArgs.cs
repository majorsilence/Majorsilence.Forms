using System.Drawing;
using Majorsilence.Forms.Drawing.Rendering;

namespace Majorsilence.Forms
{
    /// <summary>
    ///  Provides data for the Paint event.
    /// </summary>
    public partial class PaintEventArgs : EventArgs
    {
        /// <summary>
        ///  Initializes a new instance of the PaintEventArgs class: a paint of <paramref name="surface"/> through
        ///  <paramref name="render"/>, which a RenderBuffer keeps for its lifetime, so no paint makes one.
        /// </summary>
        internal PaintEventArgs (RenderSurfaceInfo surface, RenderCanvas render, double scaling)
        {
            Info = surface;
            Render = render;
            Scaling = scaling;
            device_matrix = render.TotalMatrix;
        }

        /// <summary>
        /// Initializes a new instance from a graphics surface and a clip rectangle, the shape
        /// System.Windows.Forms uses. Ported code builds one of these to raise its own Paint event --
        /// a control forwarding painting to a handler, or a renderer invoked outside a paint cycle.
        /// </summary>
        public PaintEventArgs (Graphics graphics, System.Drawing.Rectangle clipRect)
        {
            Guard.ThrowIfNull (graphics);

            _graphics = graphics;
            _callerGraphics = true;
            Render = graphics.Render!;
            Info = new RenderSurfaceInfo (Math.Max (clipRect.Width, 0), Math.Max (clipRect.Height, 0));
            Scaling = 1.0;
            device_matrix = Render.TotalMatrix;
        }

        private Graphics? _graphics;

        /// <summary>
        /// The canvas the control is painted onto, shared by every Graphics built over it here or by a renderer
        /// (DataGridView's cell events), instead of one per Graphics.
        /// </summary>
        internal RenderCanvas Render { get; }

        // A Graphics the caller handed in is theirs to keep; one built here is rebuilt per scope, so its
        // ResetTransform baseline is the scope's matrix (logical or device) rather than the first one seen.
        private readonly bool _callerGraphics;

        // The canvas matrix this paint started with: the surface's own device-pixel space.
        private readonly System.Numerics.Matrix3x2 device_matrix;

        // Set by the base OnPaint (Control's or the window's). The Paint event is raised only when it
        // was reached, so an override that does not call base suppresses the handlers, as upstream,
        // where the base OnPaint is what invokes them (EVT-20).
        internal bool PaintEventRequested;

        // ── Logical and device painting (EVT-37, CTL-10) ───────────────────────────────────────────
        //
        // Application paint code -- an OnPaint override, a Paint handler, OnPaintBackground -- draws in
        // the same LOGICAL units as Width, Height, ClientRectangle and MouseEventArgs, so a ported
        // `e.Graphics.DrawRectangle (pen, 0, 0, Width - 1, Height - 1)` frames the control at any display
        // scale. The library's own renderers lay out in device pixels and say so with DeviceSpace ().

        /// <summary>Scales the canvas to logical units until the scope is disposed.</summary>
        internal CanvasScope LogicalSpace ()
        {
            var scope = new CanvasScope (this, Render.Save ());
            Render.SetMatrix (device_matrix);

            if (Scaling != 1.0)
                Render.Scale ((float) Scaling);

            DropOwnGraphics ();
            return scope;
        }

        /// <summary>
        /// Puts the canvas back in device pixels until the scope is disposed -- for the library's own
        /// drawing, which is laid out in device pixels, when it runs inside application paint code
        /// (a renderer invoked from base.OnPaint, say).
        /// </summary>
        internal CanvasScope DeviceSpace ()
        {
            var scope = new CanvasScope (this, Render.Save ());
            Render.SetMatrix (device_matrix);
            DropOwnGraphics ();
            return scope;
        }

        private void DropOwnGraphics ()
        {
            if (!_callerGraphics)
                _graphics = null;
        }

        internal readonly struct CanvasScope : IDisposable
        {
            private readonly PaintEventArgs args;
            private readonly int count;

            internal CanvasScope (PaintEventArgs args, int count)
            {
                this.args = args;
                this.count = count;
            }

            public void Dispose ()
            {
                args.Render.RestoreToCount (count);
                args.DropOwnGraphics ();
            }
        }

        /// <summary>
        /// WinForms compatibility: gets a <see cref="Graphics"/> object wrapping the Skia canvas.
        /// Allows WinForms-style drawing code to compile without changes.
        /// </summary>
        public Graphics Graphics => _graphics ??= new Graphics (Render);

        /// <summary>
        /// Gets information about the image canvas.
        /// </summary>
        internal RenderSurfaceInfo Info { get; }

        /// <summary>
        /// WinForms compatibility: gets the rectangle in which to paint, in the canvas's current
        /// (control-local) coordinate space. Derived from the canvas clip bounds.
        /// </summary>
        public Rectangle ClipRectangle {
            get {
                // Logical inside application paint code, device inside the library's own (EVT-37).
                return Render.DeviceClipInLocalUnits ();
            }
        }

        /// <summary>
        /// Gets the current scale factor of the form.
        /// </summary>
        public double Scaling { get; }

        /// <summary>
        /// Transforms a horizontal or vertical integer coordinate from logical to device units
        /// by scaling it up for current DPI and rounding to nearest integer value.
        /// </summary>
        /// <param name="value">Value in logical units</param>
        /// <returns>Value in device units</returns>
        public int LogicalToDeviceUnits (int value) => (int)Math.Round (Scaling * value);

        /// <summary>
        /// Transforms a Size from logical to device units
        /// by scaling it up for current DPI and rounding to nearest integer value.
        /// </summary>
        /// <param name="value">Value in logical units</param>
        /// <returns>Value in device units</returns>
        public Size LogicalToDeviceUnits (Size value) => new Size (LogicalToDeviceUnits (value.Width), LogicalToDeviceUnits (value.Height));

        /// <summary>
        /// Transforms a Padding from logical to device units
        /// by scaling it up for current DPI and rounding to nearest integer value.
        /// </summary>
        /// <param name="value">Value in logical units</param>
        /// <returns>Value in device units</returns>
        public Padding LogicalToDeviceUnits (Padding value)
        {
            return new Padding (LogicalToDeviceUnits (value.Left),
                                LogicalToDeviceUnits (value.Top),
                                LogicalToDeviceUnits (value.Right),
                                LogicalToDeviceUnits (value.Bottom));
        }
    }
}
