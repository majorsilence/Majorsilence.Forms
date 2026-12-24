using System;
using System.Collections.Generic;
using System.Drawing;
using Majorsilence.Forms.Printing;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a control that renders a print-preview of a document.
    /// </summary>
    public partial class PrintPreviewControl : Control
    {
        private PrintDocument? document;
        private PreviewPageInfo[] captured = [];

        /// <summary>Gets or sets the document previewed.</summary>
        /// <remarks>Real as of W6 mechanisms: assigning one runs it through a
        /// <see cref="PreviewPrintController"/> and the captured pages are what this control paints.</remarks>
        public PrintDocument? Document {
            get => document;
            set {
                if (ReferenceEquals (document, value))
                    return;

                document = value;
                RefreshPages ();
            }
        }

        /// <summary>The pages captured from <see cref="Document"/>, in order.</summary>
        internal IReadOnlyList<PreviewPageInfo> Pages => captured;

        /// <summary>Raised when the document has been run again and <see cref="Pages"/> replaced.</summary>
        internal event EventHandler? PagesChanged;

        /// <summary>
        /// Re-runs the document through a preview controller. <see cref="InvalidatePreview"/> is the
        /// public way to ask for this, as upstream.
        /// </summary>
        private void RefreshPages ()
        {
            captured = [];
            scroll = Point.Empty;

            if (document is not null) {
                var previous = document.PrintController;
                var preview = new PreviewPrintController { UseAntiAlias = UseAntiAlias };

                try {
                    document.PrintController = preview;
                    document.RunThroughController (PrintAction.PrintToPreview);
                    captured = preview.GetPreviewPageInfo ();
                } catch {
                    // A preview must never take down the application: a document whose PrintPage handler
                    // throws simply previews nothing.
                    captured = [];
                } finally {
                    document.PrintController = previous;
                }
            }

            // A shorter document than last time must not leave the view past its end.
            if (captured.Length > 0 && start_page >= captured.Length) {
                start_page = captured.Length - 1;
                StartPageChanged?.Invoke (this, EventArgs.Empty);
            }

            PagesChanged?.Invoke (this, EventArgs.Empty);
            Invalidate ();
        }

        /// <summary>The device rectangle page <paramref name="index"/> of the visible grid occupies.</summary>
        /// <remarks>Empty when that cell holds no page. The grid is <see cref="Rows"/> by
        /// <see cref="Columns"/> starting at <see cref="StartPage"/>, each cell holding one page
        /// scaled by <see cref="Zoom"/> -- or fitted to the cell when <see cref="AutoZoom"/> is on
        /// (W6 mechanisms).</remarks>
        internal Rectangle PageBoundsAt (int index)
        {
            var page = StartPage + index;

            if (index < 0 || page >= captured.Length || Rows < 1 || Columns < 1 || index >= Rows * Columns)
                return Rectangle.Empty;

            var gap = LogicalToDeviceUnits (8);
            var client = DeviceClientRectangle;
            var cell = CellSize ();
            var size = PageSizeAt (page, cell);
            var column = index % Columns;
            var row = index / Columns;

            // Centred in its cell, as upstream's preview centres a page that does not fill it; one zoomed
            // past its cell starts at the cell's corner and is moved by the scroll position.
            var offset = Clamp (scroll);

            return new Rectangle (
                client.Left + gap + (column * (cell.Width + gap)) + Math.Max (0, (cell.Width - size.Width) / 2) - offset.X,
                client.Top + gap + (row * (cell.Height + gap)) + Math.Max (0, (cell.Height - size.Height) / 2) - offset.Y,
                size.Width, size.Height);
        }

        private Size CellSize ()
        {
            var gap = LogicalToDeviceUnits (8);
            var client = DeviceClientRectangle;

            return new Size (
                Math.Max (1, (client.Width - (gap * (Math.Max (1, Columns) + 1))) / Math.Max (1, Columns)),
                Math.Max (1, (client.Height - (gap * (Math.Max (1, Rows) + 1))) / Math.Max (1, Rows)));
        }

        private Size PageSizeAt (int page, Size cell)
        {
            var size = captured[page].PhysicalSize;
            var scale = AutoZoom
                ? Math.Min ((double) cell.Width / Math.Max (1, size.Width), (double) cell.Height / Math.Max (1, size.Height))
                // The size is in hundredths of an inch and a logical pixel is a 96th, so 100% is life size.
                : Zoom * 0.96 * ScaleFactor.Width;

            return new Size (
                Math.Max (1, (int) Math.Round (size.Width * scale)),
                Math.Max (1, (int) Math.Round (size.Height * scale)));
        }

        private Point scroll;

        // How far the largest page showing overhangs its cell.
        private Size Overhang ()
        {
            var overhang = Size.Empty;

            if (AutoZoom)
                return overhang;

            var cell = CellSize ();

            for (var page = StartPage; page < Math.Min (captured.Length, StartPage + (Rows * Columns)); page++) {
                var size = PageSizeAt (page, cell);
                overhang.Width = Math.Max (overhang.Width, size.Width - cell.Width);
                overhang.Height = Math.Max (overhang.Height, size.Height - cell.Height);
            }

            return overhang;
        }

        private Point Clamp (Point value)
        {
            var overhang = Overhang ();

            return new Point (
                Math.Min (overhang.Width, Math.Max (0, value.X)),
                Math.Min (overhang.Height, Math.Max (0, value.Y)));
        }

        // Moves the view down by `delta` device pixels, turning the page once it is at the end of this one.
        private void ScrollOrTurn (int delta)
        {
            var current = Clamp (scroll);
            var next = Clamp (new Point (current.X, current.Y + delta));

            if (next != current) {
                scroll = next;
                Invalidate ();
                return;
            }

            TurnPages (Math.Sign (delta));
        }

        private void TurnPages (int direction)
        {
            var target = StartPage + (direction * Math.Max (1, Rows * Columns));

            if (target < 0 || target >= captured.Length)
                return;

            StartPage = target;

            // Going back arrives at the bottom of the page before, so the wheel reads straight through.
            if (direction < 0) {
                scroll = new Point (scroll.X, int.MaxValue);
                scroll = Clamp (scroll);
            }
        }

        // The wheel scrolls the page, so an enclosing scrollable container must not take it as well.
        internal override bool HandlesMouseWheel => true;

        /// <inheritdoc/>
        protected override void OnMouseWheel (MouseEventArgs e)
        {
            base.OnMouseWheel (e);

            if (e.Delta != 0)
                ScrollOrTurn (-Math.Sign (e.Delta) * LogicalToDeviceUnits (60));

            if (e.DeltaPoint.X != 0) {
                scroll = Clamp (new Point (scroll.X - (Math.Sign (e.DeltaPoint.X) * LogicalToDeviceUnits (60)), scroll.Y));
                Invalidate ();
            }
        }

        private TouchPan pan_x, pan_y;

        /// <summary>
        /// Moves a page zoomed past its cell with a touch drag or flick. It stops at the page's edges: a
        /// flick keeps going, so turning the page there as the wheel does would run through several.
        /// </summary>
        protected override void OnScrollGesture (ScrollGestureEventArgs e)
        {
            base.OnScrollGesture (e);

            var overhang = Overhang ();

            if (!e.Claim (overhang.Width > 0, overhang.Height > 0))
                return;

            var current = Clamp (scroll);
            var next = Clamp (new Point (
                current.X - pan_x.Take (e.Delta.X * ScaleFactor.Width),
                current.Y - pan_y.Take (e.Delta.Y * ScaleFactor.Height)));

            if (next == current)
                return;

            scroll = next;
            Invalidate ();
        }

        /// <inheritdoc/>
        protected override void OnMouseDown (MouseEventArgs e)
        {
            Select ();
            base.OnMouseDown (e);
        }

        /// <inheritdoc/>
        protected override void OnKeyDown (KeyEventArgs e)
        {
            base.OnKeyDown (e);

            if (e.Handled)
                return;

            switch (e.KeyCode) {
            case Keys.PageDown:
                TurnPages (1);
                break;
            case Keys.PageUp:
                TurnPages (-1);
                break;
            case Keys.Home:
                StartPage = 0;
                break;
            case Keys.End:
                StartPage = captured.Length - 1;
                break;
            default:
                return;
            }

            e.Handled = true;
        }

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            base.OnPaint (e);
            Renderers.RenderManager.Render (this, e);
        }

        /// <summary>Gets or sets the zoom level (1.0 = life size), used when <see cref="AutoZoom"/> is off.</summary>
        /// <remarks>Read as of W6 mechanisms.</remarks>
        public double Zoom {
            get => zoom;
            set {
                if (zoom == value)
                    return;

                zoom = value;
                Invalidate ();
            }
        }

        private double zoom = 0.3;

        /// <summary>Gets the default style for all print previews: the surround the pages sit on.</summary>
        /// <remarks>Its own as of #100, so a <c>PrintPreviewControl { ... }</c> theme rule has something to
        /// set; the pages themselves are paper and stay white.</remarks>
        public new static ControlStyle DefaultStyle = new ControlStyle (Control.DefaultStyle);

        /// <inheritdoc/>
        public override ControlStyle Style { get; } = new ControlStyle (DefaultStyle);
    }
}
