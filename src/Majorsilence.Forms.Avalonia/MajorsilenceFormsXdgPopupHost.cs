#if !SINGLEVIEW
using System.Collections.Generic;

using Avalonia;

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Majorsilence.Forms.Backends;

using AvPanel = Avalonia.Controls.Panel;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Hosts a <see cref="PopupWindow"/> in an Avalonia <see cref="Popup"/> over the window it was opened for,
    /// which is how Wayland places a drop-down, menu or tip: relative to its parent, by the compositor.
    /// </summary>
    /// <remarks>
    /// Such a popup is never given the keyboard or activation; both stay with the top-level window. So keys are
    /// passed on from there (<see cref="KeyboardTarget"/>), and the popup counts as active, as a shown popup
    /// window does, until that window is deactivated.
    /// </remarks>
    internal sealed class MajorsilenceFormsXdgPopupHost : MajorsilenceFormsPresenter, IWindowBackend, ICompositorPlacedPopupBackend
    {
        // The open popups, oldest first.
        private static readonly List<MajorsilenceFormsXdgPopupHost> open = new ();

        private readonly PopupWindow _window;
        private Popup? _popup;
        private AvPanel? _anchor;
        private TopLevel? _top;
        private System.Drawing.Point _location;
        private bool _closed;

        internal MajorsilenceFormsXdgPopupHost (PopupWindow window) : base (window)
        {
            _window = window;
            SyncTheme = false;
            Focusable = false;
            SizeChanged += (_, _) => ((IWindowBackend) this).Invalidate ();

            // Avalonia passes a popup's pointer events on up to the window it hangs from, which would read a
            // press on a drop-down as one outside it and close it. They end here, after the presenter has them.
            AddHandler (PointerPressedEvent, (_, e) => e.Handled = true);
            AddHandler (PointerReleasedEvent, (_, e) => e.Handled = true);
            AddHandler (PointerMovedEvent, (_, e) => e.Handled = true);
            AddHandler (PointerWheelChangedEvent, (_, e) => e.Handled = true);
        }

        private protected override double FrameScaling => _window.Scaling;

        // The popup that should get the keys typed at a top level instead of the window itself: the newest one
        // that takes activation and has a use for them, a menu or a control with the focus. A combo box's list is
        // not one: the keys that drive it are the combo box's, in the window.
        internal static WindowBase? KeyboardTarget (TopLevel? top)
        {
            for (var i = open.Count - 1; i >= 0; i--) {
                var popup = open[i]._window;

                if (open[i]._top == top && popup.ShowsActivated && !popup.OwnerHasKeyboard)
                    return Application.ActiveMenu is not null || popup.adapter.SelectedControl is not null ? popup : null;
            }

            return null;
        }

        System.Drawing.Point IWindowBackend.Location {
            get => _location;
            set {
                _location = value;
                Place ();
            }
        }

        System.Drawing.Size IWindowBackend.Size {
            get => new System.Drawing.Size ((int) Width, (int) Height);
            set {
                Width = value.Width;
                Height = value.Height;
            }
        }

        System.Drawing.Size IWindowBackend.ClientSize => ((IWindowBackend) this).Size;

        // Once open, the answer comes from where the compositor put the popup, which is what a submenu hangs off.
        System.Drawing.Point IWindowBackend.PointToScreen (System.Drawing.Point client)
        {
            if (TopLevel.GetTopLevel (this) is null)
                return new System.Drawing.Point (_location.X + client.X, _location.Y + client.Y);

            var screen = this.PointToScreen (new global::Avalonia.Point (client.X, client.Y));
            return new System.Drawing.Point (screen.X, screen.Y);
        }

        System.Drawing.Point IWindowBackend.PointToClient (System.Drawing.Point screen)
        {
            if (TopLevel.GetTopLevel (this) is null)
                return new System.Drawing.Point (screen.X - _location.X, screen.Y - _location.Y);

            var local = this.PointToClient (new global::Avalonia.PixelPoint (screen.X, screen.Y));
            return new System.Drawing.Point ((int) local.X, (int) local.Y);
        }

        void IWindowBackend.Show ()
        {
            if (_closed || _popup is { IsOpen: true })
                return;

            var parent = _window.ParentWindow.PresentationWindow.Backend;

            _anchor = parent switch {
                Window window => window.Content as AvPanel,
                AvPanel panel => panel,
                _ => null,
            };

            if (_anchor is null)
                return;

            _top = parent is MajorsilenceFormsXdgPopupHost outer ? outer._top : TopLevel.GetTopLevel (_anchor);

            _popup = new Popup {
                Child = this,
                PlacementTarget = _anchor,
                Placement = PlacementMode.AnchorAndGravity,
                PlacementAnchor = PopupAnchor.TopLeft,
                PlacementGravity = PopupGravity.BottomRight,
                ShouldUseOverlayLayer = false,
                IsLightDismissEnabled = false,
            };
            Place ();
            _anchor.Children.Add (_popup);
            _popup.Closed += OnDismissed;

            if (_top is Window top)
                top.Deactivated += OnTopDeactivated;

            open.Add (this);
            IsVisible = true;
            _popup.IsOpen = true;
            ((IWindowBackend) this).Invalidate ();
        }

        // The place is asked for in screen coordinates; the popup wants it relative to its anchor.
        private void Place ()
        {
            if (_popup is null || _anchor is null)
                return;

            var parent = _window.ParentWindow.PresentationWindow;
            var origin = parent.Backend.PointToScreen (System.Drawing.Point.Empty);
            var scale = parent.DesktopScaling > 0 ? parent.DesktopScaling : 1;

            _popup.HorizontalOffset = (_location.X - origin.X) / scale;
            _popup.VerticalOffset = (_location.Y - origin.Y) / scale;
        }

        void IWindowBackend.Hide () => Take ();

        void IWindowBackend.Close ()
        {
            if (_closed || _window.OnBackendClosing ())
                return;

            _closed = true;

            // Take raises the window's Deactivate; it is closing from here on, not from OnBackendClosed.
            _window.BeginBackendClosing ();
            Take ();
            _window.OnBackendClosed ();
        }

        // Takes the popup off screen and out of the parent.
        private void Take ()
        {
            if (_popup is not { } popup)
                return;

            _popup = null;
            open.Remove (this);
            popup.Closed -= OnDismissed;

            if (_top is Window top)
                top.Deactivated -= OnTopDeactivated;

            popup.IsOpen = false;
            popup.Child = null;
            _anchor?.Children.Remove (popup);

            // A popup is never activated by the compositor, so nothing else will report that it no longer is.
            _window.DeactivateHidden ();
        }

        // The compositor closed it.
        private void OnDismissed (object? sender, System.EventArgs e) => _window.Hide ();

        private void OnTopDeactivated (object? sender, System.EventArgs e) => _window.OnBackendDeactivated ();

        void IWindowBackend.Activate () { }
    }
}
#endif
