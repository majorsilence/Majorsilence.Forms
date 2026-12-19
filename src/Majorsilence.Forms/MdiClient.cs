using System.Drawing;

namespace Majorsilence.Forms
{
    /// <summary>
    /// The container that fills an MDI parent form's client area and hosts its child forms. Each child is
    /// wrapped in an <see cref="MdiChildWindow"/> frame. The client owns child z-order/activation, the
    /// cascade/tile/arrange layouts (<see cref="Form.LayoutMdi"/>), and clamps children to its bounds.
    /// </summary>
    public partial class MdiClient : ScrollableControl
    {
        private const int CascadeStep = 26;

        // The next default-placed child's position in the cascade (see AddChild).
        private int default_cascade_index;

        private MdiChildWindow? active;

        // Guards against re-entrancy: clamping a child's bounds in OnLayout re-triggers the client's layout.
        private bool laying_out;

        // WinForms z-order: in the Controls collection INDEX 0 is topmost; activation moves a frame
        // there. This separate list tracks ACTIVATION order (most recent = last) for
        // window-list/Next purposes and is independent of the Controls indices.
        private readonly List<MdiChildWindow> frames = new ();

        /// <summary>Gets the default style for all MDI client areas: the workspace behind the child windows,
        /// <see cref="SystemColors.AppWorkspace"/> as upstream's.</summary>
        /// <remarks>The workspace colour used to be written into each instance in its constructor, so an
        /// <c>MdiClient { ... }</c> theme rule could not reach it (#100).</remarks>
        public new static ControlStyle DefaultStyle = new ControlStyle (Control.DefaultStyle,
            (style) => style.BackgroundPaintColor = SystemColors.AppWorkspace.ToPaintColor ());

        /// <inheritdoc/>
        public override ControlStyle Style { get; } = new ControlStyle (DefaultStyle);

        /// <summary>Initializes a new instance of the <see cref="MdiClient"/> class.</summary>
        public MdiClient ()
        {
            Dock = DockStyle.Fill;
            SetControlBehavior (ControlBehaviors.Selectable, false);
        }

        /// <summary>The MDI parent form this client belongs to.</summary>
        internal Form? Owner {
            get => owner;
            set {
                if (owner == value)
                    return;

                if (owner is not null)
                    owner.BackgroundImageLayoutChanged -= OwnerBackgroundImageLayoutChanged;
                owner = value;
                if (owner is not null)
                    owner.BackgroundImageLayoutChanged += OwnerBackgroundImageLayoutChanged;
            }
        }

        private Form? owner;

        // The form's image changing already repaints the client (OnParentBackgroundImageChanged); its layout does not.
        private void OwnerBackgroundImageLayoutChanged (object? sender, EventArgs e)
        {
            if (UpstreamBackground)
                Invalidate ();
        }

        // Whether the client shows its form's background image, as upstream's does: in ported mode
        // (Application.SetDefaultFont). An app that never chose a font keeps the bare workspace.
        private static bool UpstreamBackground => ControlPaint.UsesUpstreamGlyphs;

        /// <summary>Gets or sets the image drawn on the workspace behind the child windows.</summary>
        /// <remarks>
        /// As upstream's MdiClient: with no image of its own the client reports, and draws, its form's
        /// <see cref="WindowBase.BackgroundImage"/>. The client fills the form, so the form's image was otherwise never
        /// seen -- an MDI shell with a logo behind its windows showed only the bare workspace colour.
        /// </remarks>
        public override Majorsilence.Forms.Drawing.Image? BackgroundImage {
            get => base.BackgroundImage ?? (UpstreamBackground ? owner?.BackgroundImage : null);
            set => base.BackgroundImage = value;
        }

        /// <summary>Gets or sets how <see cref="BackgroundImage"/> is laid out.</summary>
        /// <remarks>
        /// As upstream's MdiClient: while there is an image to draw, the form's layout is the one used, even when
        /// the client was given an image and a layout of its own (measured on WinForms: a client set to Tile under a
        /// form set to Center draws centred).
        /// </remarks>
        public override ImageLayout BackgroundImageLayout {
            get => UpstreamBackground && owner is not null && BackgroundImage is not null ? owner.BackgroundImageLayout : base.BackgroundImageLayout;
            set => base.BackgroundImageLayout = value;
        }

        /// <summary>The child forms hosted in this client, in creation order.</summary>
        public IReadOnlyList<Form> ChildForms => frames.Select (f => f.ChildForm).ToList ();

        /// <summary>The currently active (focused) child form, or null.</summary>
        public Form? ActiveChild => active?.ChildForm;

        // ── Child lifecycle ───────────────────────────────────────────────────────

        internal MdiChildWindow AddChild (Form child)
        {
            var frame = new MdiChildWindow (this, child);
            child.MdiHost = frame;

            // Initial size: the child's designer-set client size.
            var content = child.InitialMdiContentSize;
            frame.SetContentSize (content);

            // Placed by StartPosition, as Win32's MDI client places them. Manual keeps its assigned Location.
            // The default (WindowsDefaultLocation/Bounds) cascades from the client's top-left corner, each such
            // child one step further down and right, starting again at the corner when the next would leave it.
            // CenterParent and CenterScreen centre in the client. Every child used to open centred, whatever
            // its StartPosition.
            var area = DisplayRectangle;

            if (UpstreamPlacement) {
                PlaceAsUpstream (frame, child.StartPosition, child.InitialMdiLocation);
            } else switch (child.StartPosition) {
                case FormStartPosition.Manual:
                    frame.Location = child.InitialMdiLocation;
                    break;

                case FormStartPosition.CenterParent:
                case FormStartPosition.CenterScreen:
                    frame.Location = new Point (
                        area.Left + Math.Max (0, (area.Width - frame.Width) / 2),
                        area.Top + Math.Max (0, (area.Height - frame.Height) / 2));
                    break;

                default:
                    var step = LogicalToDeviceUnits (CascadeStep);
                    var offset = default_cascade_index * step;

                    // Win32 restarts the cascade when the next window's corner -- its caption -- would leave the
                    // client, not when the whole window would (a child larger than the client still cascades). A
                    // client not laid out yet has no extent to leave.
                    if (default_cascade_index > 0 && area.Width > 0 && area.Height > 0
                        && (offset + step > area.Width || offset + step > area.Height)) {
                        default_cascade_index = 0;
                        offset = 0;
                    }

                    frame.Location = new Point (area.Left + offset, area.Top + offset);
                    default_cascade_index++;
                    break;
            }

            frame.RestoreBounds = frame.Bounds;

            frames.Add (frame);
            Controls.Add (frame);
            Activate (child);
            if (!UpstreamPlacement)
                FitToClient (frame);
            child.ApplyRequestedMdiState ();
            UpdateScrollExtent ();
            return frame;
        }

        // Whether children are placed as upstream's MDI client places them: in ported mode
        // (Application.SetDefaultFont). An app that never chose a font keeps the clamped placement.
        private static bool UpstreamPlacement => ControlPaint.UsesUpstreamGlyphs;

        // Places a new child where Win32's MDI client puts it (measured against WinForms; Wine's
        // MDI_CalcDefaultChildPos is the same rule). Nothing is clamped: a child may open past the client's
        // right or bottom edge, larger than the client, or at a negative Location, and the client scrolls to
        // reach it instead.
        //
        // The default position (WindowsDefaultLocation, and CenterParent, which upstream does not centre for an
        // MDI child) is a cascade step of one caption plus frame (26px at 96 DPI) per child already open,
        // restarting at the corner after nstagger + 1 positions, where nstagger is a third of the client's
        // height in steps -- the client's height alone decides it, not the child's size. WindowsDefaultBounds
        // also takes the size the cascade leaves: the client less nstagger steps on each axis. CenterScreen
        // centres in the client, held at the corner when the child is the larger. Manual keeps its Location.
        private void PlaceAsUpstream (MdiChildWindow frame, FormStartPosition position, Point manual)
        {
            AutoScroll = true;

            var width = ViewportWidth;
            var height = ViewportHeight;
            var spacing = LogicalToDeviceUnits (CascadeStep);
            var nstagger = height / (3 * spacing);

            switch (position) {
                case FormStartPosition.Manual:
                    frame.Location = manual;
                    break;

                case FormStartPosition.CenterScreen:
                    frame.Location = new Point (Math.Max (0, (width - frame.Width) / 2), Math.Max (0, (height - frame.Height) / 2));
                    break;

                default:
                    var offset = spacing * (frames.Count % (nstagger + 1));
                    frame.Location = new Point (offset, offset);

                    if (position == FormStartPosition.WindowsDefaultBounds && width > 0 && height > 0)
                        frame.Size = new Size (Math.Max (1, width - nstagger * spacing), Math.Max (1, height - nstagger * spacing));
                        frame.ChildForm.RaiseMdiResize ();
                    break;
            }
        }

        internal void RemoveChild (MdiChildWindow frame)
        {
            var wasActive = active == frame;
            frames.Remove (frame);
            if (Controls.Contains (frame))
                Controls.Remove (frame);
            frame.ChildForm.MdiHost = null;

            if (wasActive) {
                active = null;
                // Activate the most recently activated remaining child.
                var next = frames.LastOrDefault ();
                if (next is not null)
                    Activate (next.ChildForm);
                else
                    Owner?.RaiseMdiChildActivate ();
            }

            SyncMergedChrome ();

            UpdateScrollExtent ();
            Invalidate ();
        }

        // ── Activation / z-order ──────────────────────────────────────────────────

        internal void Activate (Form? child)
        {
            var frame = child is null ? null : frames.FirstOrDefault (f => f.ChildForm == child);
            if (frame is null || active == frame)
                return;

            active = frame;

            // Make it topmost: index 0 in the Controls list is painted last / hit first.
            Controls.SetChildIndex (frame, 0);

            // Track activation order in our list too (front = last).
            frames.Remove (frame);
            frames.Add (frame);

            GiveFocusToActiveChild ();

            Owner?.RaiseMdiChildActivate ();
            SyncMergedChrome ();
            Invalidate ();
        }

        /// <summary>
        /// Brings the parent's menu bar and title in line with the active child: its icon and caption
        /// buttons merged in while it is maximized, taken out again otherwise.
        /// </summary>
        internal void SyncMergedChrome () => Owner?.SyncMdiMergedChrome ();

        /// <summary>
        /// Moves keyboard focus off the container's own controls, so it belongs to the active child.
        /// </summary>
        /// <remarks>
        /// A container normally has selectable chrome of its own — a menu strip is the first selectable
        /// control on most MDI shells, and gets selected as soon as the window is shown. Nothing used to
        /// take that selection away when a child was activated, so the container went on claiming keyboard
        /// focus for a menu the user never opened, and <see cref="WindowBase.HandleTextInput"/> kept the
        /// keystrokes rather than routing them inward: the active child drew a caret and silently dropped
        /// everything typed at it. Clearing the container's selection is what "focus is in the child now"
        /// means here, since the child tracks its own focused control independently.
        ///
        /// Selecting a container control again (clicking its menu or toolbar) puts the selection back and
        /// keyboard returns to the container, which is the WinForms behaviour too.
        /// </remarks>
        internal void GiveFocusToActiveChild ()
        {
            if (active is null)
                return;

            if (FindForm () is { } owner)
                owner.adapter.SelectedControl = null;
        }

        // ── Geometry helpers used by the frame during drag/resize ──────────────────

        internal void MoveChild (MdiChildWindow frame, int x, int y, bool programmatic = false)
        {
            frame.Location = new Point (x, y);

            // Upstream moves a child wherever code puts it, past the client's edges too, and scrolls to it.
            if (!(programmatic && UpstreamPlacement))
                ClampToClient (frame);
            if (frame.WindowState == FormWindowState.Normal)
                frame.RestoreBounds = frame.Bounds;
            UpdateScrollExtent ();
            Invalidate ();
        }

        internal void SetChildBounds (MdiChildWindow frame, Rectangle bounds)
        {
            frame.Bounds = bounds;
            ClampToClient (frame);
            if (frame.WindowState == FormWindowState.Normal)
                frame.RestoreBounds = frame.Bounds;
            frame.ChildForm.RaiseMdiResize ();
            UpdateScrollExtent ();
            Invalidate ();
        }

        // Re-fits children when the client is laid out — i.e. when the parent is first shown or resized.
        // A normal child is never allowed to be wider/taller than the client (so it stays within the
        // parent's bounds), and maximized children grow/shrink to keep filling the client. Minimized
        // children are left to ArrangeMinimized/LayoutMdi. This runs after the parent gains a real size,
        // which is the common case for children added in the parent's constructor (before Show).
        /// <inheritdoc/>
        protected override void OnLayout (LayoutEventArgs e)
        {
            base.OnLayout (e);

            if (laying_out)
                return;

            var area = DisplayRectangle;
            if (area.Width <= 0 || area.Height <= 0)
                return;

            laying_out = true;
            try {
                foreach (var f in frames) {
                    if (f.WindowState == FormWindowState.Maximized) {
                        if (f.Bounds != new Rectangle (0, 0, area.Width, area.Height)) {
                            f.Bounds = new Rectangle (0, 0, area.Width, area.Height);
                            f.ChildForm.RaiseMdiResize ();
                        }
                    } else if (f.WindowState == FormWindowState.Normal && !UpstreamPlacement) {
                        // Upstream leaves a child where it is when the client shrinks, scroll bars
                        // appearing to reach it, rather than shrinking it or pulling it back in.
                        FitToClient (f);
                    }
                }
            } finally {
                laying_out = false;
            }

            // In ported mode the scrollable extent is measured from the frames themselves by the layout that
            // just ran (ScrollableControl.CalculateCanvasSize), scroll offset included.
            if (!UpstreamPlacement)
                UpdateScrollExtent ();
        }

        // Shrinks a normal child to fit within the client (never larger than the parent) and nudges it
        // back on-screen, leaving it untouched when it already fits. Shrink-only: a child is never grown
        // to fill a larger parent, matching MDI semantics. No-op until the client has a real size.
        private void FitToClient (MdiChildWindow frame)
        {
            if (frame.WindowState != FormWindowState.Normal)
                return;

            var area = DisplayRectangle;
            if (area.Width <= 0 || area.Height <= 0)
                return;

            var w = Math.Min (frame.Width, area.Width);
            var h = Math.Min (frame.Height, area.Height);
            var x = Math.Max (0, Math.Min (frame.Left, area.Width - w));
            var y = Math.Max (0, Math.Min (frame.Top, area.Height - h));

            var bounds = new Rectangle (x, y, w, h);
            if (frame.Bounds != bounds) {
                frame.Bounds = bounds;
                frame.RestoreBounds = frame.Bounds;
                frame.ChildForm.RaiseMdiResize ();
            }
        }

        // Keeps the child's top-left within the client so its caption stays reachable.
        private void ClampToClient (MdiChildWindow frame)
        {
            var area = DisplayRectangle;
            if (area.Width <= 0 || area.Height <= 0)
                return;

            var x = Math.Max (0, Math.Min (frame.Left, Math.Max (0, area.Width - MdiChildWindow.CaptionHeight)));
            var y = Math.Max (0, Math.Min (frame.Top, Math.Max (0, area.Height - MdiChildWindow.CaptionHeight)));
            if (x != frame.Left || y != frame.Top)
                frame.Location = new Point (x, y);
        }

        internal void LayoutMaximizedChild (MdiChildWindow frame)
        {
            var area = DisplayRectangle;
            frame.Bounds = new Rectangle (0, 0, area.Width, area.Height);
            frame.ChildForm.RaiseMdiResize ();
            Invalidate ();
        }

        internal void ArrangeMinimized ()
        {
            var area = DisplayRectangle;
            var x = 0;
            var y = Math.Max (0, area.Height - (MdiChildWindow.CaptionHeight + 2 * MdiChildWindow.FrameBorder));
            foreach (var f in frames.Where (f => f.WindowState == FormWindowState.Minimized)) {
                f.Location = new Point (x, y);
                x += MdiChildWindow.MinimizedWidth;
                if (x + MdiChildWindow.MinimizedWidth > area.Width && area.Width > MdiChildWindow.MinimizedWidth) {
                    x = 0;
                    y -= MdiChildWindow.CaptionHeight + 2 * MdiChildWindow.FrameBorder;
                }
            }
            Invalidate ();
        }

        // ── LayoutMdi (Cascade / Tile / ArrangeIcons) ──────────────────────────────

        /// <summary>Arranges the child forms in the requested layout.</summary>
        public void LayoutMdi (MdiLayout layout)
        {
            var open = frames.Where (f => f.WindowState != FormWindowState.Minimized).ToList ();
            var area = DisplayRectangle;
            if (area.Width <= 0 || area.Height <= 0)
                return;

            switch (layout) {
                case MdiLayout.Cascade:
                    CascadeLayout (open, area);
                    break;
                case MdiLayout.TileHorizontal:
                    TileLayout (open, area, horizontal: true);
                    break;
                case MdiLayout.TileVertical:
                    TileLayout (open, area, horizontal: false);
                    break;
                case MdiLayout.ArrangeIcons:
                    ArrangeMinimized ();
                    break;
            }

            UpdateScrollExtent ();
            Invalidate ();
        }

        private static void CascadeLayout (List<MdiChildWindow> open, Rectangle area)
        {
            var w = (int) (area.Width * 0.6);
            var h = (int) (area.Height * 0.6);
            var i = 0;
            foreach (var f in open) {
                Restore (f);
                var off = (i % 10) * CascadeStep;
                f.Bounds = new Rectangle (off, off, w, h);
                f.RestoreBounds = f.Bounds;
                f.ChildForm.RaiseMdiResize ();
                i++;
            }
        }

        private static void TileLayout (List<MdiChildWindow> open, Rectangle area, bool horizontal)
        {
            if (open.Count == 0)
                return;

            // Grid that stays close to square; horizontal favours rows, vertical favours columns.
            var count = open.Count;
            var cols = (int) Math.Ceiling (Math.Sqrt (count));
            var rows = (int) Math.Ceiling (count / (double) cols);
            if (horizontal)
                (cols, rows) = (rows, cols);

            var cellW = area.Width / cols;
            var cellH = area.Height / rows;

            for (var i = 0; i < count; i++) {
                var r = i / cols;
                var c = i % cols;
                Restore (open[i]);
                open[i].Bounds = new Rectangle (c * cellW, r * cellH, cellW, cellH);
                open[i].RestoreBounds = open[i].Bounds;
                open[i].ChildForm.RaiseMdiResize ();
            }
        }

        private static void Restore (MdiChildWindow f)
        {
            if (f.WindowState == FormWindowState.Maximized)
                f.SetNormalStateInternal ();
        }

        // ── Scrolling for children that overflow the client ────────────────────────

        private void UpdateScrollExtent ()
        {
            if (!AutoScroll)
                return;

            // The extent is the frames' own, which the client's layout measures (scroll offset included);
            // a minimum size in client coordinates would be stale as soon as the client scrolls.
            if (UpstreamPlacement) {
                if (!laying_out)
                    PerformLayout ();
                return;
            }
            var right = 0;
            var bottom = 0;
            foreach (var f in frames) {
                right = Math.Max (right, f.Right);
                bottom = Math.Max (bottom, f.Bottom);
            }
            AutoScrollMinSize = new Size (right, bottom);
        }
    }
}
