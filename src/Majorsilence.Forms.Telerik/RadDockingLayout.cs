using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Drawing.Rendering;

namespace Majorsilence.Forms.Telerik
{
    // Docking-layout rendering for the Telerik-compat dock. Migrated docked forms (frmMaintainCustomer/Property,
    // frmMainBK, ...) parented their content correctly but it sized to nothing and never tabbed. This fills the
    // content chain (RadDock -> DocumentContainer -> Document/ToolTabStrip) and renders the tab strips as real
    // tabs (header row + the selected window filling the rest), so the forms actually show. How the panels of a
    // container share its room is SplitLayout's job (added later, #619); there are still no draggable splitters,
    // and floating and auto-hide are in RadDockFloating.cs and RadDockAutoHide.cs.
    internal static class DockStrip
    {
        internal const int HeaderHeight = 26;

        // The windows that have a tab: a hidden window keeps its place in the strip but shows no tab
        // (W6 mechanisms, #176).
        internal static List<DockWindowBase> Windows (Control strip)
            => strip.Controls.OfType<DockWindowBase> ().Where (w => w.DockState != DockState.Hidden).ToList ();

        internal const int CaptionHeight = 22;
        internal const int CloseBoxWidth = 16;

        // The room the strip close button takes at the right end of the header row.
        internal const int StripCloseBand = CloseBoxWidth + 6;

        // How a strip arranges itself: whether tab headers show, whether they sit below the content,
        // the height of a caption band above everything, and whether the header row ends in a close box.
        internal readonly struct Shape
        {
            internal Shape (bool headers, bool bottom, int caption, bool close)
            {
                Headers = headers;
                Bottom = bottom;
                Caption = caption;
                Close = close;
            }

            internal bool Headers { get; }
            internal bool Bottom { get; }
            internal int Caption { get; }
            internal bool Close { get; }
        }

        internal static Shape ShapeOf (Control strip) => strip switch {
            // An auto-hide popup's strip shows the one window that is out, under its own caption (see CaptionArea).
            AutoHideTabStrip => new Shape (false, false, 0, close: false),
            // Left and Right place the tabs at the bottom: vertical tab headers are not drawn. A strip whose caption
            // sits in its inset (see InsetOf) has no caption band of its own.
            ToolTabStrip tool => new Shape (tool.TabStripVisible, tool.TabStripAlignment != TabStripAlignment.Top,
                tool.CaptionVisible && InsetOf (tool) == Padding.Empty ? CaptionHeight : 0, close: false),
            DocumentTabStrip document => new Shape (true, false, 0, (document.DocumentButtons & DocumentStripButtons.Close) != 0),
            _ => new Shape (true, false, 0, false),
        };

        // How far a tool strip's window sits inside the strip, as Telerik's (measured on 2026.2.520): a floating form's
        // strip 1 at the sides and 2 at the top and bottom; an auto-hide popup's 3, 26 (under the caption), 2 and 2,
        // with its 3 wide splitter more on the side facing the dock; a docked strip with a caption 1, 26, 1 and 2 --
        // in ported mode only, so an app that never chose a font keeps the 22 high caption band it had.
        internal static Padding InsetOf (Control strip)
        {
            if (strip is AutoHideTabStrip popup) {
                var splitter = popup.SplitterWidth;

                return popup.AutoHideDock switch {
                    DockStyle.Right => new Padding (3 + splitter, 26, 2, 2),
                    DockStyle.Top => new Padding (3, 26, 2, 2 + splitter),
                    DockStyle.Bottom => new Padding (3, 26 + splitter, 2, 2),
                    _ => new Padding (3, 26, 2 + splitter, 2),
                };
            }

            if (strip is not ToolTabStrip tool)
                return Padding.Empty;

            if (tool.ContentInset != Padding.Empty)
                return tool.ContentInset;

            return tool.CaptionVisible && ControlPaint.UsesUpstreamGlyphs ? new Padding (1, 26, 1, 2) : Padding.Empty;
        }

        // The caption a strip draws in its inset, if any: an auto-hide popup's from 2,2 (below its splitter at the
        // bottom), a docked strip's from 1,1, both 24 high.
        internal static Rectangle? CaptionArea (Control strip)
        {
            var inset = InsetOf (strip);

            if (inset.Top < 26)
                return null;

            var client = LogicalClient (strip);

            return strip is AutoHideTabStrip
                ? new Rectangle (client.Left + inset.Left - 1, client.Top + inset.Top - 24, Math.Max (0, client.Width - inset.Left - inset.Right + 4), 24)
                : new Rectangle (client.Left + inset.Left, client.Top + inset.Top - 25, Math.Max (0, client.Width - inset.Left - inset.Right), 24);
        }

        // A docked tool strip's caption is a pale blue, very slightly graded, with a lighter line along its
        // top and bottom. Measured on Telerik UI for WinForms 2026.2.520 (probes/wfdockcaption), down a 24
        // high caption clear of its text:
        //
        //   y0        #DCEAFD
        //   y1..y22   #B7D5FA -> #ABCAF0
        //   y23       #DCEAFD
        //
        // It was filled flat with Theme.ControlMidColor, a grey, so a docked panel's caption had none of
        // Telerik's tint. The #9EB8DE border around it was already measured and is unchanged.
        //
        // Only the docked strip's: what an auto-hide popup's caption is filled with was not measured, so it
        // keeps the colour it had.
        private static readonly Color CaptionEdge = Color.FromArgb (0xDC, 0xEA, 0xFD);
        private static readonly Color CaptionTop = Color.FromArgb (0xB7, 0xD5, 0xFA);
        private static readonly Color CaptionBottom = Color.FromArgb (0xAB, 0xCA, 0xF0);

        private static void FillCaption (Control strip, PaintEventArgs e, Rectangle band)
        {
            if (strip is AutoHideTabStrip || band.Width <= 0 || band.Height <= 0) {
                e.Render.FillRectangle (band, Theme.ControlMidColor);
                return;
            }

            var px = strip.LogicalToDeviceUnits (1);

            e.Render.FillRectangle (band, CaptionEdge);

            var face = new Rectangle (band.Left, band.Top + px, band.Width, band.Height - px * 2);

            if (face.Height <= 0)
                return;

            e.Render.FillLinearGradientLTRB (face.Left, face.Top, face.Right, face.Bottom, new PointF (face.Left, face.Top), new PointF (face.Left, face.Bottom),
                [CaptionTop, CaptionBottom]);
        }

        internal enum CaptionButton { Close, Pin }

        // The caption buttons, right to left as Telerik places them: close 18 wide ending 1 short of the caption's right
        // edge, then the pin 14 wide, 2 before it. (Telerik's menu button, 20 before the pin, is not drawn.) In an
        // auto-hide popup 18 high from 3 down, in a docked strip 20 high from 2 down.
        internal static List<(CaptionButton button, Rectangle rect)> CaptionButtons (Control strip, DockWindowBase window)
        {
            var result = new List<(CaptionButton, Rectangle)> ();

            if (CaptionArea (strip) is not { } caption)
                return result;

            var popup = strip is AutoHideTabStrip;
            var top = caption.Top + (popup ? 3 : 2);
            var height = popup ? 18 : 20;
            var close = new Rectangle (caption.Right - 19, top, 18, height);
            var pin = new Rectangle (close.Left - 16, top, 14, height);

            if ((window.ToolCaptionButtons & ToolStripCaptionButtons.Close) != 0)
                result.Add ((CaptionButton.Close, close));

            if ((window.ToolCaptionButtons & ToolStripCaptionButtons.AutoHide) != 0 && (window.AllowedDockState & AllowedDockState.AutoHide) != 0)
                result.Add ((CaptionButton.Pin, pin));

            return result;
        }

        // A click on a caption button: close closes the window; the pin auto-hides a docked window and docks an
        // auto-hidden one back. Returns whether a button was hit.
        internal static bool ClickCaptionButton (Control strip, DockWindowBase? window, Point p)
        {
            if (window is null)
                return false;

            foreach (var (button, rect) in CaptionButtons (strip, window)) {
                if (!rect.Contains (p))
                    continue;

                if (button == CaptionButton.Close) {
                    window.Close ();
                } else if (strip is AutoHideTabStrip) {
                    window.DockState = DockState.Docked;
                } else {
                    window.DockManager?.AutoHideWindow (window);
                }

                return true;
            }

            return false;
        }

        // Whether a window is the selected tab of the strip it is in.
        internal static bool IsSelected (DockWindowBase window) => window.Parent switch {
            DocumentTabStrip document => ReferenceEquals (document.SelectedTab, window),
            ToolTabStrip tool => ReferenceEquals (tool.ActiveWindow, window),
            _ => false,
        };

        internal static DockWindowBase? Normalize (Control strip, DockWindowBase? selected)
        {
            var ws = Windows (strip);
            if (ws.Count == 0)
                return null;
            return selected is not null && ws.Contains (selected) ? selected : ws[0];
        }

        // Flows the tab headers into rows within the strip's width, in LOGICAL units: a header that
        // would cross the right edge wraps to the next row -- WinForms multiline tab behavior --
        // so every tab stays reachable no matter how many the strip holds. Headers are measured
        // with the strip's effective font (the same resolution painting uses).
        // Control.ClientRectangle is device-scaled while Bounds is logical, so assigning one to the other
        // multiplies a child's size by the display factor -- and it compounds once per nesting level:
        // measured on a 2x display, a 400-logical dock produced a 1600-logical tab strip (dock -> container
        // -> strip), which is why nothing wrapped and hit-testing missed every header.
        internal static Rectangle LogicalClient (Control c)
        {
            var r = c.DeviceClientRectangle;
            return new Rectangle (
                c.DeviceToLogicalUnits (r.X), c.DeviceToLogicalUnits (r.Y),
                c.DeviceToLogicalUnits (r.Width), c.DeviceToLogicalUnits (r.Height));
        }

        internal static List<(DockWindowBase win, Rectangle rect)> FlowHeaders (Control strip, List<DockWindowBase> ws, out int rowCount)
        {
            var result = new List<(DockWindowBase, Rectangle)> ();
            var font = strip.GetEffectiveFont ();
            var fontSize = strip.GetEffectiveFontSize ();
            var avail = Math.Max (60, LogicalClient (strip).Width);

            var x = 0;
            var row = 0;
            // DocumentButtons.Close is ONE button at the right end of the header row (Telerik's strip close
            // button, which closes the active document), so the tabs flow short of it rather than each
            // reserving a box of their own.
            if (ShapeOf (strip).Close)
                avail = Math.Max (60, avail - StripCloseBand);

            foreach (var w in ws) {
                var textWidth = (int) Math.Ceiling (TextMeasurer.MeasureText (Caption (w), font, fontSize).Width);
                var width = Math.Min (Math.Max (60, textWidth + 20), avail);

                if (x > 0 && x + width > avail) {
                    x = 0;
                    row++;
                }

                result.Add ((w, new Rectangle (x, row * HeaderHeight, width, HeaderHeight)));
                x += width;
            }

            rowCount = row + 1;
            return result;
        }

        // Header rows on top when >1 window; the selected window fills the remaining client area,
        // the rest hide. The header band grows by whole rows when the tabs wrap.
        internal static void LayoutTabs (Control strip, DockWindowBase? selected)
        {
            // A hidden window is out of view whatever else happens here.
            foreach (var hidden in strip.Controls.OfType<DockWindowBase> ().Where (w => w.DockState == DockState.Hidden))
                hidden.Visible = false;

            var ws = Windows (strip);

            if (ws.Count == 0)
                return;

            if (strip is AutoHideTabStrip popup) {
                selected = popup.Shown;

                if (selected is null) {
                    foreach (var w in ws)
                        w.Visible = false;

                    return;
                }
            }

            selected ??= ws[0];

            var shape = ShapeOf (strip);
            var client = LogicalClient (strip);
            var inset = InsetOf (strip);
            client = Rectangle.FromLTRB (client.Left + inset.Left, client.Top + inset.Top,
                Math.Max (client.Left + inset.Left, client.Right - inset.Right), Math.Max (client.Top + inset.Top, client.Bottom - inset.Bottom));
            var header = HeaderBand (strip, ws, shape);
            var top = client.Top + shape.Caption + (shape.Bottom ? 0 : header);
            var content = new Rectangle (client.Left, top, client.Width, Math.Max (0, client.Height - shape.Caption - header));

            foreach (var w in ws) {
                if (w == selected) {
                    w.Visible = true;
                    w.Bounds = content;
                } else {
                    w.Visible = false;
                }
            }
        }

        // The height of the tab header rows: none for a single tab or when the strip hides its tabs.
        private static int HeaderBand (Control strip, List<DockWindowBase> ws, Shape shape)
        {
            if (ws.Count <= 1 || !shape.Headers)
                return 0;

            FlowHeaders (strip, ws, out var rows);
            return rows * HeaderHeight;
        }

        internal static string Caption (DockWindowBase w)
            => !string.IsNullOrEmpty (w.Text) ? w.Text
             : w is ToolWindow tw && !string.IsNullOrEmpty (tw.Caption) ? tw.Caption
             : w.Name ?? string.Empty;

        // Per-strip header hit state. Rects are stored in LOGICAL units, matching MouseEventArgs.
        internal sealed class HeaderState
        {
            public readonly List<(DockWindowBase win, Rectangle rect)> Rects = new ();
            public readonly List<(DockWindowBase win, Rectangle rect)> CloseRects = new ();
            public int RowCount = 1;
        }

        // Draws the wrapped tab header rows and records their hit rectangles. No headers for a
        // single-tab strip. Layout flows in logical units; painting and the recorded hit rects are
        // scaled to device units (the paint canvas is the control's device-pixel back buffer, so
        // logical-unit drawing renders undersized text and boxes on scaled displays).
        internal static void PaintHeaders (Control strip, PaintEventArgs e, DockWindowBase? selected, HeaderState state)
        {
            // Called from the strips' OnPaint, where the canvas is logical for application code; the
            // headers are laid out in device pixels (EVT-37).
            using var device = e.DeviceSpace ();

            state.Rects.Clear ();
            state.CloseRects.Clear ();
            state.RowCount = 1;

            var ws = Windows (strip);
            var shape = ShapeOf (strip);
            var client = LogicalClient (strip);
            var font = strip.GetEffectiveFont ();
            var deviceFontSize = strip.LogicalToDeviceUnits (strip.GetEffectiveFontSize ());
            var pad = strip.LogicalToDeviceUnits (8);
            var fore = strip.Enabled ? strip.GetEffectiveForegroundColor () : Theme.ForegroundDisabledColor;

            Rectangle Device (Rectangle r) => new (
                strip.LogicalToDeviceUnits (r.Left), strip.LogicalToDeviceUnits (r.Top),
                strip.LogicalToDeviceUnits (r.Width), strip.LogicalToDeviceUnits (r.Height));

            // The caption in the inset, with its close and pin buttons (an auto-hide popup's, a ported docked strip's).
            var shown = strip is AutoHideTabStrip popup ? popup.Shown : selected ?? (ws.Count > 0 ? ws[0] : null);

            if (CaptionArea (strip) is { } area && shown is not null) {
                var band = Device (area);
                FillCaption (strip, e, band);
                // A hairline (stroke width 0); the edges are x + w, as SKCanvas.DrawRect (x, y, w, h) sums them.
                e.Render.StrokeRectangle (Color.FromArgb (0x9E, 0xB8, 0xDE), 0, band.Left - 0.5f, band.Top - 0.5f,
                    (band.Left - 0.5f) + (band.Width + 1), (band.Top - 0.5f) + (band.Height + 1));

                var buttons = CaptionButtons (strip, shown);
                var text_right = buttons.Count > 0 ? Device (buttons.Last ().rect).Left : band.Right;
                e.Render.DrawText (Caption (shown), font, deviceFontSize,
                    new Rectangle (band.Left + pad, band.Top, Math.Max (0, text_right - band.Left - pad), band.Height),
                    fore, ContentAlignment.MiddleLeft, maxLines: 1);

                var glyph_width = Math.Max (1, strip.LogicalToDeviceUnits (1));
                var glyph = new RenderStroke (glyph_width);

                foreach (var (button, rect) in buttons) {
                    var d = Device (rect);
                    var cx = d.Left + d.Width / 2f;
                    var cy = d.Top + d.Height / 2f;
                    var r = strip.LogicalToDeviceUnits (4);

                    if (button == CaptionButton.Close) {
                        e.Render.StrokeLine (fore, glyph, cx - r, cy - r, cx + r, cy + r, antialias: true);
                        e.Render.StrokeLine (fore, glyph, cx + r, cy - r, cx - r, cy + r, antialias: true);
                    } else if (strip is AutoHideTabStrip) {
                        // The pin lying down: the window is out, a click pins it back.
                        e.Render.StrokeRectangle (fore, glyph_width, cx - r, cy - r / 2f, (cx - r) + r * 1.5f, (cy - r / 2f) + r, antialias: true);
                        e.Render.StrokeLine (fore, glyph, cx - r - r / 2f, cy, cx - r, cy, antialias: true);
                        e.Render.StrokeLine (fore, glyph, cx + r / 2f, cy - r, cx + r / 2f, cy + r, antialias: true);
                    } else {
                        // The pin standing: the window is docked, a click auto-hides it.
                        e.Render.StrokeRectangle (fore, glyph_width, cx - r / 2f, cy - r, (cx - r / 2f) + r, (cy - r) + r * 1.5f, antialias: true);
                        e.Render.StrokeLine (fore, glyph, cx, cy + r / 2f, cx, cy + r + r / 2f, antialias: true);
                        e.Render.StrokeLine (fore, glyph, cx - r, cy + r / 2f, cx + r, cy + r / 2f, antialias: true);
                    }
                }
            }

            // The caption band: the selected window's caption across the top (a tool strip's title).
            if (shape.Caption > 0 && ws.Count > 0) {
                var band = Device (new Rectangle (client.Left, client.Top, client.Width, shape.Caption));
                e.Render.FillRectangle (band, Theme.ControlMidColor);
                e.Render.DrawText (Caption (selected ?? ws[0]), font, deviceFontSize,
                    new Rectangle (band.Left + pad, band.Top, Math.Max (0, band.Width - pad), band.Height),
                    fore, ContentAlignment.MiddleLeft, maxLines: 1);
            }

            if (ws.Count <= 1 || !shape.Headers)
                return;

            var unselFill = Color.FromArgb (0xE1, 0xE1, 0xE1);
            var selFill = Color.FromArgb (0xFF, 0xFF, 0xFF);
            var border = Color.FromArgb (0xB0, 0xB0, 0xB0);

            var flowed = FlowHeaders (strip, ws, out var rows);
            state.RowCount = rows;

            // Where the header rows start: under the caption, or along the bottom edge.
            var origin = shape.Bottom
                ? client.Bottom - (rows * HeaderHeight)
                : client.Top + shape.Caption;

            foreach (var (w, flow) in flowed) {
                // Logical: MouseEventArgs coordinates are logical, so the hit rects have to match. The
                // device rect is only for painting onto the device-pixel canvas.
                var logical = new Rectangle (client.Left + flow.Left, origin + flow.Top, flow.Width, flow.Height);
                var r = Device (logical);

                e.Render.FillRectangle (w == selected ? selFill : unselFill, r.Left, r.Top, r.Width, r.Height);
                // A hairline; edges summed as SKCanvas.DrawRect (x, y, w, h) sums them.
                e.Render.StrokeRectangle (border, 0, r.Left + 0.5f, r.Top + 0.5f, (r.Left + 0.5f) + (r.Width - 1), (r.Top + 0.5f) + (r.Height - 1));

                e.Render.DrawText (Caption (w), font, deviceFontSize,
                    new Rectangle (r.Left + pad, r.Top, Math.Max (0, r.Width - pad - 4), r.Height),
                    fore, ContentAlignment.MiddleLeft, maxLines: 1);

                state.Rects.Add ((w, logical));
            }

            if (shape.Close) {
                // DocumentButtons.Close: Telerik's strip close button -- one cross at the right end of the
                // first header row, closing whichever document is selected. Tabs carry no close box of
                // their own (that is a separate, opt-in per-item button upstream); drawing one on every
                // tab was a visible divergence on every tabbed-document form.
                var target = selected ?? ws[0];
                var box = new Rectangle (client.Right - CloseBoxWidth - 3, origin + ((HeaderHeight - CloseBoxWidth) / 2), CloseBoxWidth, CloseBoxWidth);
                var d = Device (box);
                var inset = strip.LogicalToDeviceUnits (4);
                var cross = new RenderStroke (Math.Max (1, strip.LogicalToDeviceUnits (1)));
                e.Render.StrokeLine (fore, cross, d.Left + inset, d.Top + inset, d.Right - inset, d.Bottom - inset, antialias: true);
                e.Render.StrokeLine (fore, cross, d.Right - inset, d.Top + inset, d.Left + inset, d.Bottom - inset, antialias: true);
                state.CloseRects.Add ((target, box));
            }
        }

        // The window whose close box is under a point, or null.
        internal static DockWindowBase? HitClose (HeaderState state, Point p)
        {
            foreach (var (win, rect) in state.CloseRects)
                if (rect.Contains (p))
                    return win;

            return null;
        }

        // The dock a strip belongs to, or null.
        internal static RadDock? DockOf (Control strip)
        {
            var ancestor = strip.Parent;

            while (ancestor is not null and not RadDock)
                ancestor = ancestor.Parent;

            return ancestor as RadDock;
        }

        // A right-click on a tab: the dock's ContextMenuService hears it first and may change or empty
        // the menu, which then opens (W6 mechanisms, #176).
        internal static void ShowTabMenu (Control strip, DockWindowBase window, Point location)
        {
            var dock = DockOf (strip);
            var args = new ContextMenuDisplayingEventArgs { DockWindow = window };

            void Add (string text, Action action)
            {
                var item = new RadMenuItem (text, text);
                item.Click += (_, _) => action ();
                args.MenuItems.Add (item);
            }

            void CloseOne (DockWindowBase w)
            {
                if (dock is not null)
                    dock.CloseWindow (w);
                else
                    w.Close ();
            }

            if (strip is DocumentTabStrip) {
                Add ("Close", () => CloseOne (window));
                Add ("Close All But This", () => { foreach (var w in Windows (strip).Where (w => w != window)) CloseOne (w); });
                Add ("Close All", () => { foreach (var w in Windows (strip)) CloseOne (w); });
            } else {
                Add ("Hide", () => CloseOne (window));
            }

            dock?.RaiseContextMenuDisplaying (args);
            LastMenu = args;

            var menu = new ContextMenu ();

            foreach (var item in args.MenuItems)
                if (item is MenuItem menu_item)
                    menu.Items.Add (menu_item);

            if (menu.Items.Count > 0)
                menu.Show (strip, location);
        }

        /// <summary>The args of the last tab menu shown. Test seam.</summary>
        internal static ContextMenuDisplayingEventArgs? LastMenu { get; private set; }

        internal static DockWindowBase? HitTest (HeaderState state, Point p)
        {
            foreach (var (win, rect) in state.Rects)
                if (rect.Contains (p))
                    return win;
            return null;
        }

        // Fires the activation notifications for a tab switch: Leave on the window being deselected,
        // Enter on the newly-selected one, and SelectedTabChanged on the owning RadDock. This is how
        // WinForms/Telerik tab selection surfaces to app code -- e.g. a form that loads a tab's grid
        // data in the document window's Enter handler, or in the dock's SelectedTabChanged handler.
        internal static void RaiseTabActivation (Control strip, DockWindowBase? previous, DockWindowBase current, bool raiseSelectedTabChanged = true)
        {
            previous?.RaiseLeave ();
            current.RaiseEnter ();

            var ancestor = strip.Parent;
            while (ancestor is not null and not RadDock)
                ancestor = ancestor.Parent;

            (ancestor as RadDock)?.NotifySelectedTabChanged (previous, current, raiseSelectedTabChanged);
        }

        // The tab that takes over when the selected window is hidden: the one after it, or the one before
        // when it was last, as upstream picks. Null when the window is not selected or has no sibling tab.
        internal static DockWindowBase? Successor (DockWindowBase window)
        {
            if (window.Parent is not { } strip || !IsSelected (window))
                return null;

            var ws = Windows (strip);
            var index = ws.IndexOf (window);

            return index + 1 < ws.Count ? ws[index + 1] : index > 0 ? ws[index - 1] : null;
        }

        // Activates the successor of a window that was just hidden: Leave and Enter, as upstream raises,
        // but no SelectedTabChanged, which upstream does not raise for it.
        internal static void ActivateSuccessor (DockWindowBase successor)
        {
            switch (successor.Parent) {
                case DocumentTabStrip document:
                    document.SelectWindowInternal (successor, raiseSelectedTabChanged: false);
                    break;
                case ToolTabStrip tool:
                    tool.SelectWindowInternal (successor, raiseSelectedTabChanged: false);
                    break;
            }
        }
    }

    public partial class RadDock
    {
        /// <summary>
        /// Sets <see cref="ActiveWindow"/> to the newly-selected dock window and raises
        /// <see cref="SelectedTabChanged"/>. Called by the tab strips when the user switches tabs, so
        /// Telerik code that reacts to a document/tool tab becoming active runs (the compat dock
        /// otherwise never raised this event).
        /// </summary>
        internal void RaiseContextMenuDisplaying (ContextMenuDisplayingEventArgs e)
            => (_contextMenuService ??= new ContextMenuService ()).RaiseContextMenuDisplaying (e);

        internal void NotifySelectedTabChanged (DockWindowBase? previous, DockWindowBase current, bool raise = true)
        {
            // ActiveWindowChanging and ActiveWindowChanged come before SelectedTabChanged, as Telerik raises them for a
            // tab switch (measured).
            var was_active = active_window;

            if (!ReferenceEquals (was_active, current))
                RaiseActiveWindowChanging (was_active, current);

            active_window = current;

            if (!ReferenceEquals (was_active, current))
                RaiseActiveWindowChanged (current);

            if (raise)
                SelectedTabChanged?.Invoke (this, new SelectedTabChangedEventArgs { OldWindow = previous, NewWindow = current });
        }

        /// <summary>
        /// Activates the given dock window: selects its tab in the owning strip -- raising the
        /// standard Leave/Enter/SelectedTabChanged activation events, exactly as a user click on
        /// the tab header does -- and makes it the dock's <see cref="ActiveWindow"/>. Matches the
        /// real docking API surface, where programmatic activation is the documented way to bring
        /// a document or tool window to the front.
        /// </summary>
        public void ActivateWindow (DockWindowBase window)
        {
            switch (window?.Parent) {
                case DocumentTabStrip dts:
                    dts.SelectWindowInternal (window);
                    break;
                case ToolTabStrip tts:
                    tts.SelectWindowInternal (window);
                    break;
            }
        }

        /// <summary>
        /// Enumerates every <see cref="DocumentWindow"/> hosted anywhere in this dock's control tree.
        /// Document windows are parented into the document tab strips declaratively (not tracked in the
        /// tool-window list), so anything reporting the open documents -- e.g. DocumentManager
        /// .DocumentArray, which Telerik code queries to tell whether the dock has content -- must walk
        /// the tree rather than the tool-window list.
        /// </summary>
        internal IEnumerable<DocumentWindow> AllDocumentWindows ()
        {
            var stack = new Stack<Control> ();
            foreach (Control c in Controls)
                stack.Push (c);

            while (stack.Count > 0) {
                var c = stack.Pop ();
                if (c is DocumentWindow dw)
                    yield return dw;
                foreach (Control child in c.Controls)
                    stack.Push (child);
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The dock shares its room between the split panels it holds -- its tool strips, its main document container and
        /// any nested split containers -- as Telerik's does (see <see cref="SplitLayout"/>), inside its padding of 5. The
        /// main document container is a Fill panel; hidden (<see cref="MainDocumentContainerVisible"/> false) or
        /// collapsed, it takes no room and the others share the dock.
        /// </remarks>
        protected override void OnLayout (LayoutEventArgs e)
        {
            base.OnLayout (e);

            var main = (Control?) MainDocumentContainer ?? Controls.OfType<DocumentContainer> ().FirstOrDefault ();
            var hidden = main is not null && !MainDocumentContainerVisible ? main : null;

            if (main is not null)
                main.Visible = MainDocumentContainerVisible && !SplitLayout.IsCollapsed (main);

            if (main is DocumentContainer container)
                container.SizeInfo.SizeMode = SplitPanelSizeMode.Fill;

            // The room inside the padding, less the bands auto-hidden windows' tabs sit in (RadDockAutoHide.cs).
            var (_, client) = AutoHideLayout ();

            SplitLayout.Arrange (Orientation, SplitterWidth, client, SplitLayout.PanelsOf (this, hidden));
        }

        private bool _initialFillDone;

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            // The designer builds the dock inside SuspendLayout()/ResumeLayout(false) -- which never
            // performs the deferred layout -- and the dock keeps its designer size once shown, so its
            // size never changes and OnLayout (which fills the main document container, and from there
            // cascades the whole content chain) would otherwise never run. The form-show path does not
            // drive OnCreateControl/OnVisibleChanged for these hosted controls either, but paint is a
            // guaranteed callback on a realised, correctly-sized dock -- so force the fill once here.
            // Subsequent resizes go through OnLayout as usual.
            if (!_initialFillDone) {
                _initialFillDone = true;
                PerformLayout ();

                // The fill must CASCADE explicitly: assigning a child container the same bounds it
                // already has (the common case when the form shows at its designer size) raises no
                // resize, so the child's own OnLayout -- where tab strips normalize their selected
                // window and hide the rest -- would never run and every document window would stay
                // visible, stacked at its serialized designer position with no header row painted.
                foreach (var child in DockDescendants (this))
                    child.PerformLayout ();
            }

            base.OnPaint (e);
            PaintAutoHideTabs (e);
        }

        private static IEnumerable<Control> DockDescendants (Control root)
        {
            foreach (Control c in root.Controls) {
                if (c is DocumentContainer or DocumentTabStrip or ToolTabStrip or SplitPanel)
                    yield return c;
                foreach (var nested in DockDescendants (c))
                    yield return nested;
            }
        }
    }

    public partial class DocumentContainer
    {
        /// <inheritdoc/>
        /// <remarks>Its document tab strips share it as a split container's panels do (see <see cref="SplitLayout"/>).</remarks>
        protected override void OnLayout (LayoutEventArgs e)
        {
            base.OnLayout (e);
            SplitLayout.Arrange (Orientation, SplitterWidth, DockStrip.LogicalClient (this), SplitLayout.PanelsOf (this));
        }
    }

    public partial class DocumentTabStrip
    {
        private DockWindowBase? _selectedWindow;
        private int pending_index = -1;
        private readonly DockStrip.HeaderState _headers = new ();

        /// <summary>The painted header and close-box rectangles, in logical units. Test seam.</summary>
        internal DockStrip.HeaderState Headers => _headers;

        /// <summary>Gets or sets the index of the selected tab.</summary>
        /// <remarks>Real as of W6 mechanisms (#176): setting it selects that tab, raising the same
        /// activation events a click does. An index set before the windows are added -- the designer's
        /// order -- is applied once they are.</remarks>
        public int SelectedIndex {
            get => _selectedWindow is { } w ? DockStrip.Windows (this).IndexOf (w) : -1;
            set {
                var ws = DockStrip.Windows (this);

                if (value >= 0 && value < ws.Count)
                    SelectWindowInternal (ws[value]);
                else
                    pending_index = value;
            }
        }

        /// <summary>Raised when the selected tab changes, by a click or through <see cref="SelectedIndex"/>/<see cref="SelectedTab"/>.</summary>
        public event EventHandler? SelectedIndexChanged;

        /// <summary>Gets or sets the selected tab's window.</summary>
        public object? SelectedTab {
            get => _selectedWindow;
            set {
                if (value is DockWindowBase window)
                    SelectWindowInternal (window);
            }
        }

        /// <summary>Gets or sets the dock window whose tab is active. Alias of SelectedTab for Telerik-shape compat.</summary>
        public DockWindowBase? ActiveWindow {
            get => _selectedWindow;
            set => SelectedTab = value;
        }

        /// <summary>Gets or sets which document buttons show. Defaults to all.</summary>
        /// <remarks>Read as of W6 mechanisms (#176): with <see cref="DocumentStripButtons.Close"/> every
        /// tab carries a close box, and a click on it closes that window. The scroll and item-list
        /// buttons are not drawn; the headers wrap onto more rows instead.</remarks>
        public DocumentStripButtons DocumentButtons {
            get => document_buttons;
            set {
                if (document_buttons == value)
                    return;

                document_buttons = value;
                PerformLayout ();
                Invalidate ();
            }
        }

        private DocumentStripButtons document_buttons = DocumentStripButtons.All;

        /// <inheritdoc/>
        protected override void OnLayout (LayoutEventArgs e)
        {
            base.OnLayout (e);
            ApplyPendingIndex ();
            _selectedWindow = DockStrip.Normalize (this, _selectedWindow);
            DockStrip.LayoutTabs (this, _selectedWindow);
        }

        private void ApplyPendingIndex ()
        {
            if (pending_index < 0)
                return;

            var ws = DockStrip.Windows (this);

            if (pending_index < ws.Count) {
                _selectedWindow = ws[pending_index];
                pending_index = -1;
            }
        }

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            base.OnPaint (e);
            DockStrip.PaintHeaders (this, e, _selectedWindow, _headers);
        }

        // Selects the given window's tab, raising the standard activation events -- the shared
        // implementation behind a header click, SelectedIndex/SelectedTab and RadDock.ActivateWindow.
        internal void SelectWindowInternal (DockWindowBase win, bool raiseSelectedTabChanged = true)
        {
            if (win == _selectedWindow || !Controls.Contains (win) || win.DockState == DockState.Hidden)
                return;

            var previous = _selectedWindow;
            _selectedWindow = win;
            pending_index = -1;
            DockStrip.LayoutTabs (this, _selectedWindow);
            DockStrip.RaiseTabActivation (this, previous, win, raiseSelectedTabChanged);
            SelectedIndexChanged?.Invoke (this, EventArgs.Empty);
            Invalidate ();
        }

        /// <inheritdoc/>
        protected override void OnMouseDown (MouseEventArgs e)
        {
            base.OnMouseDown (e);

            // The strip close button sits past the last tab, outside every header, so it is tested first.
            if (e.Button == MouseButtons.Left && DockStrip.HitClose (_headers, e.Location) is { } closing) {
                if (DockStrip.DockOf (this) is { } dock)
                    dock.CloseWindow (closing);
                else
                    closing.Close ();

                PerformLayout ();
                Invalidate ();
                return;
            }

            if (DockStrip.HitTest (_headers, e.Location) is not { } hit)
                return;

            if (e.Button == MouseButtons.Right) {
                DockStrip.ShowTabMenu (this, hit, e.Location);
                return;
            }

            SelectWindowInternal (hit);
        }
    }

    public partial class ToolTabStrip
    {
        private DockWindowBase? _selectedWindow;
        private int pending_index = -1;
        private readonly DockStrip.HeaderState _headers = new ();

        /// <summary>The painted header and close-box rectangles, in logical units. Test seam.</summary>
        internal DockStrip.HeaderState Headers => _headers;

        /// <summary>Gets or sets the index of the selected tab.</summary>
        /// <remarks>Real as of W6 mechanisms (#176); see <see cref="DocumentTabStrip.SelectedIndex"/>.</remarks>
        public int SelectedIndex {
            get => _selectedWindow is { } w ? DockStrip.Windows (this).IndexOf (w) : -1;
            set {
                var ws = DockStrip.Windows (this);

                if (value >= 0 && value < ws.Count)
                    SelectWindowInternal (ws[value]);
                else
                    pending_index = value;
            }
        }

        /// <summary>Gets or sets the dock window whose tab is active.</summary>
        public DockWindowBase? ActiveWindow {
            get => _selectedWindow;
            set {
                if (value is not null)
                    SelectWindowInternal (value);
            }
        }

        /// <summary>Gets or sets whether a caption band naming the active window runs across the top.</summary>
        /// <remarks>Real as of W6 mechanisms (#176): the band is drawn and the content sits below it.</remarks>
        public bool CaptionVisible {
            get => caption_visible;
            set => SetShape (ref caption_visible, value);
        }

        /// <summary>Gets or sets whether the tab headers are shown when the strip holds more than one window.</summary>
        /// <remarks>Real as of W6 mechanisms (#176): without them the active window takes the space.</remarks>
        public bool TabStripVisible {
            get => tab_strip_visible;
            set => SetShape (ref tab_strip_visible, value);
        }

        /// <summary>Gets or sets which edge the tab headers sit on.</summary>
        /// <remarks>Real as of W6 mechanisms (#176) for <see cref="TabStripAlignment.Top"/> and
        /// <see cref="TabStripAlignment.Bottom"/>. Left and Right place the headers at the bottom:
        /// vertical tab headers are not drawn.</remarks>
        public TabStripAlignment TabStripAlignment {
            get => tab_strip_alignment;
            set {
                if (tab_strip_alignment == value)
                    return;

                tab_strip_alignment = value;
                PerformLayout ();
                Invalidate ();
            }
        }

        // How far the window sits inside the strip when set: a floating form's strip sets it (see DockStrip.InsetOf).
        internal Padding ContentInset { get; set; } = Padding.Empty;

        private bool caption_visible = true;
        private bool tab_strip_visible = true;
        private TabStripAlignment tab_strip_alignment = TabStripAlignment.Top;

        private void SetShape (ref bool field, bool value)
        {
            if (field == value)
                return;

            field = value;
            PerformLayout ();
            Invalidate ();
        }

        /// <inheritdoc/>
        protected override void OnLayout (LayoutEventArgs e)
        {
            base.OnLayout (e);

            if (pending_index >= 0 && pending_index < DockStrip.Windows (this).Count) {
                _selectedWindow = DockStrip.Windows (this)[pending_index];
                pending_index = -1;
            }

            _selectedWindow = this is AutoHideTabStrip popup ? popup.Shown : DockStrip.Normalize (this, _selectedWindow);
            DockStrip.LayoutTabs (this, _selectedWindow);
        }

        /// <inheritdoc/>
        protected override void OnPaint (PaintEventArgs e)
        {
            base.OnPaint (e);
            PaintChromeFill (e);
            DockStrip.PaintHeaders (this, e, _selectedWindow, _headers);
        }

        // Selects the given window's tab, raising the standard activation events -- the shared
        // implementation behind a header click, SelectedIndex/ActiveWindow and RadDock.ActivateWindow.
        internal void SelectWindowInternal (DockWindowBase win, bool raiseSelectedTabChanged = true)
        {
            if (win == _selectedWindow || !Controls.Contains (win) || win.DockState == DockState.Hidden)
                return;

            var previous = _selectedWindow;
            _selectedWindow = win;
            pending_index = -1;
            DockStrip.LayoutTabs (this, _selectedWindow);
            DockStrip.RaiseTabActivation (this, previous, win, raiseSelectedTabChanged);
            Invalidate ();
        }

        /// <inheritdoc/>
        protected override void OnMouseDown (MouseEventArgs e)
        {
            base.OnMouseDown (e);

            var shown = this is AutoHideTabStrip popup ? popup.Shown : _selectedWindow ?? DockStrip.Windows (this).FirstOrDefault ();

            if (e.Button == MouseButtons.Left && DockStrip.ClickCaptionButton (this, shown, e.Location))
                return;

            if (DockStrip.HitTest (_headers, e.Location) is not { } hit)
                return;

            if (e.Button == MouseButtons.Right) {
                DockStrip.ShowTabMenu (this, hit, e.Location);
                return;
            }

            SelectWindowInternal (hit);
        }
    }
}
