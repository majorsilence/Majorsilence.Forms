#if SINGLEVIEW
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SkiaSharp;
using Majorsilence.Forms.Backends;

using System.Collections.Generic;

using AvInputMethod = Avalonia.Input.InputMethod;
using AvPoint = Avalonia.Point;
using AvVector = Avalonia.Vector;
using AvControl = Avalonia.Controls.Control;
using AvCursor = Avalonia.Input.Cursor;
using AvPointerPressedEventArgs = Avalonia.Input.PointerPressedEventArgs;
using AvPointerReleasedEventArgs = Avalonia.Input.PointerReleasedEventArgs;
using AvPointerEventArgs = Avalonia.Input.PointerEventArgs;
using AvPointerWheelChangedEventArgs = Avalonia.Input.PointerWheelEventArgs;
using AvKeyEventArgs = Avalonia.Input.KeyEventArgs;
using AvTextInputEventArgs = Avalonia.Input.TextInputEventArgs;

namespace Majorsilence.Forms
{
    /// <summary>
    /// The single-view counterpart to <see cref="MajorsilenceFormsWindowHost"/>, shared by every Avalonia
    /// platform with no real OS window manager -- currently browser/WebAssembly and Android. Both only
    /// offer a single embeddable view per app (<c>ISingleViewApplicationLifetime.MainView</c>) — Avalonia's
    /// browser platform's <c>BrowserWindowingPlatform.CreateWindow</c> always throws (see Avalonia's own
    /// WindowingPlatform.cs), and Android has no concept of a second freestanding OS window either — so
    /// instead of an Avalonia <c>Window</c>, every Majorsilence.Forms window (the main form, any further
    /// top-level forms, and popups like ComboBox dropdowns/menus) is a <see cref="Canvas"/>:
    ///   - The first non-popup window becomes <see cref="MainHost"/> and registers itself as MainView,
    ///     filling the viewport via ordinary Avalonia layout (no explicit Width/Height, so the default
    ///     Stretch alignment fills whatever the single-view TopLevel gives it).
    ///   - Everything else (popups, and any additional top-level forms) is added as an absolutely
    ///     positioned child of <see cref="MainHost"/>'s own Canvas, using the same coordinate space as
    ///     "screen" coordinates -- there is only one "screen" (the page/activity), so PointToScreen/
    ///     PointToClient and Location need no special-casing between the root and its overlay children.
    ///
    /// Known gap: outside-click popup dismissal that relies on real OS window deactivation
    /// (Application.ScheduleClosePopupsOnDeactivate) does not fire here, since a Canvas has no such
    /// concept. Dismissal via clicking elsewhere *inside* the app still works (Control.RaiseMouseDown
    /// closes popups whenever a click lands outside the active popup's own control tree, independent of
    /// window activation) -- only losing focus to something outside the app entirely is unhandled.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage ("Design", "CA1001", Justification = "_scene SKPictures are disposed in IWindowBackend.Close/DetachedFromVisualTree; there is no owning Window to dispose through here.")]
    internal sealed class MajorsilenceFormsSingleViewHost : Canvas, IWindowBackend, Backends.IPickedFileBackend, Backends.ISavedFileBackend, INativeControlHostBackend, IAnimationFrameSource, Backends.IOverlayWindowBackend
    {
        internal static MajorsilenceFormsSingleViewHost? MainHost { get; private set; }

        /// <summary>The <see cref="WindowBase"/> this host draws, for <see cref="AvaloniaPlatformBackend.HookApplicationLifecycle"/>
        /// to raise Activated/Deactivate on -- register item F10, single-view hosts (Android, iOS, browser) only.</summary>
        internal WindowBase Owner => _owner;

        private readonly WindowBase _owner;
        private readonly bool _isRoot;
        private System.Drawing.Point _location;
        private System.Drawing.Size _size;

        // The Majorsilence scene is recorded to an immutable SKPicture on the UI thread (RecordFrame)
        // and played back on Avalonia's render thread (SceneView -> SceneDrawOp, GPU-accelerated) --
        // rather than software-rasterised into a WriteableBitmap on the UI thread, which starved
        // Android's input channel and made it cancel touch gestures mid-swipe. A picture is shared by the
        // SceneView that holds the current one and by every draw op built from it, and is disposed when the
        // last of them lets go (SharedPicture), so a render-thread playback of a just-replaced picture is
        // never cut short and nothing waits on the finalizer. Left to it, a control that repainted every
        // frame piled up native memory the .NET GC never saw (#371): each recorded frame holds copies of
        // the controls' back buffers, not just a small op list.
        private readonly SceneView _sceneView;
        private bool _dirty = true;
        private bool _renderPending;
        private bool _painting;
        private bool _invalidatePending;
        private readonly Dictionary<NativeControlHost, AvControl> _overlays = new ();

        // ── Soft keyboard + safe area (root host only) ──
        private readonly MajorsilenceFormsTextInputClient _imClient;
        private bool _textInputActive;
        private bool _textInputActiveAtPress;   // a text box already had the keyboard when this touch began
        private long _textInputRequestedTs;     // Stopwatch ticks of the last request to raise the keyboard
        private IInsetsManager? _insets;
        private IInputPane? _inputPane;

        // ── Touch scroll ──
        // Avalonia's ScrollGestureRecognizer is registered (AvaloniaGestureWiring) but on Android it
        // fires unreliably -- often not at all, and sometimes just a single stray event mid-gesture --
        // so scrolling is also synthesised from the raw touch pointer stream in the OnPointer* overrides
        // below. The synthesis backs off only while the real recognizer is *actively* delivering events
        // (_recognizerLive): a short time window rather than a permanent latch, because latching on the
        // first stray event left scrolling dead for the rest of the session on devices where the
        // recognizer never fires again.
        private long _recognizerScrollTs;   // Stopwatch ticks of the last real recognizer scroll event
        private bool _recognizerLive =>
            _recognizerScrollTs != 0 &&
            System.Diagnostics.Stopwatch.GetTimestamp () - _recognizerScrollTs < System.Diagnostics.Stopwatch.Frequency * 3 / 10;
        private bool _recognizerPanned;    // the real recognizer has scrolled since the last press
        private AvPoint? _touchAnchor;     // press position; null once released / capture lost
        private AvPoint _touchLast;
        private bool _touchOnScrollBar;    // the press landed on a scroll bar: it is a thumb drag, not a swipe
        private bool _touchScrolling;      // past the start-distance slop -> we own this gesture
        private const double TouchScrollStartDistance = 8;   // logical px

        // Digitizer-chop bridging. On Android the touch stream for one continuous swipe arrives as a
        // burst of ~90Hz moves, then PointerCaptureLost, then NOTHING for ~300-1300ms, then a fresh
        // press further along the swipe path -- over and over (the software renderer keeps the UI thread
        // busy enough that Android periodically cancels the gesture; a dedicated render thread would
        // avoid it -- see the paint-throttle and DispatcherPriority notes below). Left alone that is a
        // stutter of tiny disconnected drags with no momentum.
        //
        // Bridging stitches it back together: on a lost capture the scroll is NOT ended -- the content
        // coasts through the blind gap (DeferTouchGestureEnd), and a press that lands within
        // _bridgeTimer's window and roughly on the swipe path is treated as the SAME gesture (coast
        // stopped, drag resumed, its position corrected, its tap swallowed). Only when the window
        // elapses with no such press is the gesture really over (FinaliseTouchGesture).
        private readonly DispatcherTimer _bridgeTimer;
        private bool _touchReleasePending; // contact lost mid-scroll; waiting to see if a press bridges it
        private AvPoint _touchReleasePos;
        private long _touchReleaseTs;      // Stopwatch ticks
        private AvPoint _gestureAnchorPt;  // where THIS swipe first touched down -- stays over the scrollable
                                           // content, so the coast/fling hit-tests there even when the finger
                                           // has since flown to a screen edge
        private const double BridgeWindowSeconds = 1.4;      // after a capture loss -- covers the re-acquisition gap
        private const double RealLiftFinaliseSeconds = 0.12; // after a genuine pointer-up -- momentum starts almost at once
        private const double BridgeAcrossAxis = 110;     // logical px; re-press drift across the swipe axis
        private const double BridgeAlongAxis = 900;      // logical px; the finger travels far along it while blind
        private const double CoastMinSpeed = 40;         // device px/s; below this a lost contact just stops

        // When a bridging press reveals the coast over- or under-shot the finger's real travel, the
        // difference is not applied as one jump -- it is bled into the following few frames (synth
        // moves and, if the segment ends first, the next coast) so the correction reads as a quick
        // ease rather than a stutter.
        private double _catchupX, _catchupY;             // device px still to be eased in
        private const double CatchupBleedPerFrame = 0.45;

        // A misclassified bridge -- this "continuation" is actually a fresh, unrelated swipe that
        // happened to land within the (generous) reachability window while the previous gesture was
        // still coasting -- must not queue a huge, obviously-wrong correction. A real digitizer chop's
        // drift is small (the coast's own velocity estimate tracks the finger closely); this caps the
        // queued catch-up to what that drift could plausibly be, so even a wrong bridging decision
        // reads as a small nudge instead of the content visibly jerking to some other position.
        private const double MaxCatchupPx = 260;

        // The digitizer only reports the finger during ~10% of a chopped swipe, and the velocity
        // measured over one 20-50ms burst is wildly noisy (peak-of-swing speed, or a decelerating
        // tail). The blind-gap displacement over its duration -- learned when the next press bridges --
        // is a far better estimate of the finger's true speed, so once we have one we coast at it.
        private AvVector _gapVel;                        // device px/s, measured from the last bridged gap
        private bool _gapVelValid;

        // Momentum: the drag tracks the finger 1:1, then keeps gliding after lift-off with a decaying
        // velocity -- the native Android/iOS feel. Avalonia's recognizer would do this itself (its
        // IsScrollInertiaEnabled), but it isn't firing, so the fling is synthesised here too.
        private readonly DispatcherTimer _flingTimer;
        private AvVector _touchVelocity;   // device px/s, smoothed over the last few moves
        private bool _touchVelocityValid;
        private long _touchLastMoveTs;     // Stopwatch ticks
        private AvVector _flingVelocity;   // device px/s, decays each tick
        private AvPoint _flingOrigin;      // the gesture's start anchor -- where the coast/fling hit-tests
        private long _flingLastTs, _flingStartTs;
        private double _flingAccumX, _flingAccumY;   // sub-pixel carry so the glide tail stays smooth
        private int _flingSentX, _flingSentY;        // device px the glide has scrolled since the contact was lost
        private double _flingRetention;              // active decay: gentle while coasting a blind gap, sharp after
        private bool _flingCaughtByPress;  // a press landed on a live fling -> swallow its tap
        private const double FlingStopSpeed = 18;        // device px/s; the glide ends here
        private const double FlingRetentionPerSecond = 0.04;   // post-lift decay -- keeps 4% after 1s (tau ~ 0.31s)
        private const double CoastRetentionTracked = 0.8; // blind-gap decay when coasting at the measured gap
                                                          // velocity -- near constant, the estimate is trustworthy
        private const double CoastRetentionFast = 0.45;  // blind-gap decay off a noisy burst velocity -- conservative
        private const double CoastRetentionSlow = 0.08;  // blind-gap decay for a slow drag -- dies in ~250ms, re-press correction carries it
        private const double CoastFastSpeed = 320;       // device px/s; at/above this the finger is really swiping (fast decay profile)
        private const double CoastToFlingSpeed = 120;    // device px/s; a gap that ends this slow just stops, no post-lift fling
        private const double FlingMaxSeconds = 2.0;

        internal MajorsilenceFormsSingleViewHost (WindowBase owner, bool isPopup)
        {
            _owner = owner;
            _isRoot = !isPopup && MainHost is null;

            Focusable = true;
            Background = Brushes.Transparent;

            _sceneView = new SceneView ();
            Canvas.SetLeft (_sceneView, 0);
            Canvas.SetTop (_sceneView, 0);
            Children.Add (_sceneView);   // bottom child; native-control overlays are added above it

            // LayoutUpdated fires after every completed layout pass, so it catches the (asynchronous,
            // relative to construction) moment the single-view TopLevel actually assigns this control a
            // real size -- unlike a one-shot render scheduled from OnAttachedToVisualTree, which can fire
            // before that first real layout pass has run and then never gets asked again.
            LayoutUpdated += (_, _) => { ScheduleRender (); RefreshSafeArea (); };

            if (_isRoot) {
                MainHost = this;

                // A bare Canvas has no intrinsic size of its own to request; Stretch alignment is what
                // makes the single-view TopLevel's arrange pass give it the full viewport instead of 0x0.
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;

                if (Avalonia.Application.Current?.ApplicationLifetime is ISingleViewApplicationLifetime lifetime)
                    lifetime.MainView = this;
            }

            // The onRecognizerScroll callback timestamps the last real recognizer event; while those keep
            // arriving the raw-pointer synthesis in OnPointerMoved stands down (see _recognizerLive).
            AvaloniaGestureWiring.Attach (this, _owner, () => Scale,
                onRecognizerScroll: () => {
                    _recognizerScrollTs = System.Diagnostics.Stopwatch.GetTimestamp ();
                    // A swipe the recognizer took is no more a tap than a synthesised one.
                    _recognizerPanned = true;
                    _keyboardGate.Drag ();
                }, accepts: AcceptsInput);

            // Background, not Render: Avalonia's Render priority sits ABOVE Input, so a fling/paint tick
            // posted there preempts the touch-event queue -- Android then sees input going un-ACKed and
            // cancels the in-progress gesture. Below Input, the pointer burst drains first.
            _flingTimer = new DispatcherTimer (DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds (16) };
            _flingTimer.Tick += (_, _) => FlingTick ();

            _bridgeTimer = new DispatcherTimer (DispatcherPriority.Input) { Interval = TimeSpan.FromSeconds (BridgeWindowSeconds) };
            _bridgeTimer.Tick += (_, _) => FinaliseTouchGesture ();

            // The on-screen keyboard: Avalonia asks the focused InputElement for a text-input client when
            // it wants an IME. This host routes keys manually and always "has focus", so it answers that
            // request itself -- returning the client only while a Majorsilence.Forms TextBox is focused
            // (SetTextInputActive), which is what makes Android/iOS/browser show and hide the keyboard.
            _imClient = new MajorsilenceFormsTextInputClient (this, _owner);
            TextInputMethodClientRequested += (_, args) => {
                if (_textInputActive)
                    args.Client = _imClient;
            };
        }

        /// <inheritdoc/>
        protected override void OnAttachedToVisualTree (VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree (e);
            ScheduleRender ();

            if (_isRoot)
                WireSingleViewServices ();
        }

        /// <inheritdoc/>
        protected override void OnDetachedFromVisualTree (VisualTreeAttachmentEventArgs e)
        {
            _renderPending = false;
            StopFling ();
            _bridgeTimer.Stop ();
            _touchReleasePending = false;

            if (_insets is not null)
                _insets.SafeAreaChanged -= OnSafeAreaChanged;
            if (_inputPane is not null)
                _inputPane.StateChanged -= OnInputPaneStateChanged;
            _insets = null;
            _inputPane = null;

            base.OnDetachedFromVisualTree (e);
        }

        // Wire the device safe-area insets and the on-screen keyboard occlusion into the core, once the
        // host is in the visual tree and a TopLevel is reachable. Root host only -- there is one page.
        private void WireSingleViewServices ()
        {
            var top = TopLevel.GetTopLevel (this);
            if (top is null)
                return;

            _insets = top.InsetsManager;
            if (_insets is not null) {
                // We draw the whole page and inset the layout ourselves; ask the OS not to letterbox and
                // don't let Avalonia also pad this control (it would double-count).
                try { _insets.DisplayEdgeToEdgePreference = true; } catch { /* not settable on every platform */ }
                TopLevel.SetAutoSafeAreaPadding (this, false);
                _insets.SafeAreaChanged += OnSafeAreaChanged;
                RefreshSafeArea ();   // corrected again from LayoutUpdated once RenderScaling is known
            }

            _inputPane = top.InputPane;
            if (_inputPane is not null)
                _inputPane.StateChanged += OnInputPaneStateChanged;
        }

        private void OnSafeAreaChanged (object? sender, SafeAreaChangedArgs e) => PushSafeArea (e.SafeAreaPadding);

        private Majorsilence.Forms.Padding _lastSafeArea = new (-1, -1, -1, -1);

        // Re-reads and re-pushes the current safe area. Called on every layout pass as well as on the OS
        // event: Avalonia derives SafeAreaPadding by dividing the raw window insets by RenderScaling, and
        // the first event/read can land before RenderScaling is known (it reads 1), yielding a value in
        // physical pixels that is ~scale times too large. PushSafeArea drops those until layout settles.
        private void RefreshSafeArea ()
        {
            if (_isRoot && _insets is not null)
                PushSafeArea (_insets.SafeAreaPadding);

            // The keyboard's "closed" event can be missed (see InputPaneResync): its real state is asked for on every layout.
            if (_isRoot && _inputPane is not null && _inputPaneResync.ShouldClear (_inputPane.State == InputPaneState.Closed)) {
                _owner.HandleInputPaneChanged (System.Drawing.Rectangle.Empty);
                SetKeyboardHeight (0);
            }
        }

        private readonly InputPaneResync _inputPaneResync = new ();

        private void PushSafeArea (Thickness t)
        {
            // SafeAreaPadding is already in logical (DIP) units -- Avalonia's Android InsetsManager
            // divides the native WindowInsets by RenderScaling for us. But that division is a no-op
            // (scale == 1) until the single-view TopLevel has completed its first real layout, so an
            // early non-zero reading is really physical pixels and must be ignored; the LayoutUpdated
            // re-read will deliver the correct value once RenderScaling settles.
            if (t != default && Scale <= 1)
                return;

            var p = new Majorsilence.Forms.Padding (
                (int) System.Math.Round (t.Left), (int) System.Math.Round (t.Top),
                (int) System.Math.Round (t.Right), (int) System.Math.Round (t.Bottom));

            if (p == _lastSafeArea)
                return;
            _lastSafeArea = p;
            _owner.HandleSafeAreaChanged (p);
        }

        private void OnInputPaneStateChanged (object? sender, InputPaneStateEventArgs e)
        {
            var r = e.NewState == InputPaneState.Open ? e.EndRect : default;
            var occludedHeight = 0;
            if (r.Height > 0) {
                // The rect is in DIPs relative to the TopLevel (Avalonia hands the keyboard's bounds back in the
                // same space as layout, not in screen pixels). Take its top edge into this control's space; if
                // that cannot be done or looks wrong, the keyboard's own height is the safe answer.
                var top = TopLevel.GetTopLevel (this);
                var local = top?.TranslatePoint (new AvPoint (r.X, r.Y), this);
                occludedHeight = local is { } p && p.Y > 0 && p.Y < Bounds.Height
                    ? (int) System.Math.Round (Bounds.Height - p.Y)
                    : (int) System.Math.Round (r.Height);
            }
            _inputPaneResync.Changed (occludedHeight);
            _owner.HandleInputPaneChanged (occludedHeight > 0
                ? new System.Drawing.Rectangle (0, (int) System.Math.Round (Bounds.Height) - occludedHeight, (int) System.Math.Round (Bounds.Width), occludedHeight)
                : System.Drawing.Rectangle.Empty);
            SetKeyboardHeight (occludedHeight);
        }

        // ── Dialogs and the keyboard ──
        // The root lays its content out above the keyboard, but a dialog lies on top of the root at its own place and size, and
        // the keyboard covered it, the field being typed in included. So a dialog is drawn higher while the keyboard is up. Its
        // Location stays as the application set it, and is where it goes back to.
        private int _keyboardHeight;   // root only; 0 when closed

        private void SetKeyboardHeight (int height)
        {
            _keyboardHeight = height;
            foreach (var child in Children)
                (child as MajorsilenceFormsSingleViewHost)?.PlaceOverlay ();
        }

        private void PlaceOverlay ()
        {
            // Not under a finger: pressing OK closes the keyboard, and the button must not move before the release.
            if (_isRoot || _touchContact)
                return;

            var place = ScreenToRootCanvas (_location);
            var lift = 0;
            if (_owner is Form && MainHost is { _keyboardHeight: > 0 } root) {
                var caret = _owner.TryGetCaretRectangleLogical ();
                lift = KeyboardLift.For ((int) Math.Round (place.Y), _size.Height, caret?.Top, caret?.Bottom,
                    Math.Max (0, root._lastSafeArea.Top), (int) Math.Round (root.Bounds.Height) - root._keyboardHeight);
            }
            Canvas.SetLeft (this, place.X);
            Canvas.SetTop (this, place.Y - lift);
        }

        // A popup or dialog not yet in the visual tree has no TopLevel of its own; it will be shown in the root's,
        // so it measures at the root's scale meanwhile rather than at 1 (which left a dialog's size, and so its
        // centring, a scale factor off).
        private double Scale => (TopLevel.GetTopLevel (this) ?? (MainHost is { } root ? TopLevel.GetTopLevel (root) : null))?.RenderScaling ?? 1;

        /// <summary>
        /// The one "screen" a single view has: the root's area in screen coordinates (device pixels, as
        /// PointToScreen gives them), and as its working area that less the system bars and cut-outs (the safe area).
        /// Null until the root has a TopLevel and a size.
        /// </summary>
        internal Backends.ScreenInfo? AsScreen ()
        {
            if (!_isRoot || TopLevel.GetTopLevel (this) is not { } top || Bounds.Width <= 0 || Bounds.Height <= 0)
                return null;
            var scale = top.RenderScaling;
            var origin = top.PointToScreen (this.TranslatePoint (new AvPoint (0, 0), top) ?? new AvPoint (0, 0));
            var bounds = new System.Drawing.Rectangle (origin.X, origin.Y, (int) Math.Round (Bounds.Width * scale), (int) Math.Round (Bounds.Height * scale));
            var safe = _lastSafeArea.Left < 0 ? new Majorsilence.Forms.Padding (0) : _lastSafeArea;
            int Px (int logical) => (int) Math.Round (logical * scale);
            var working = new System.Drawing.Rectangle (
                bounds.X + Px (safe.Left), bounds.Y + Px (safe.Top),
                Math.Max (0, bounds.Width - Px (safe.Left) - Px (safe.Right)),
                Math.Max (0, bounds.Height - Px (safe.Top) - Px (safe.Bottom)));
            return new Backends.ScreenInfo ("Main", bounds, working, isPrimary: true);
        }

        // ── Rendering ────────────────────────────────────────────────────────────────────────────────
        // RecordFrame() walks the Majorsilence scene on the UI thread and captures it as an immutable
        // SKPicture (cheap -- it emits draw ops, it does not rasterise; the per-control SKBitmap
        // back-buffers in Control.PaintChildren are still filled here, but the full-scene composite and
        // present are only *recorded*). SceneDrawOp then plays that picture back on Avalonia's render
        // thread, GPU-accelerated, via Render(DrawingContext). This replaces a per-frame UI-thread
        // software raster into a WriteableBitmap, which kept the thread busy enough that Android
        // cancelled touch gestures mid-swipe.

        private void ScheduleRender ()
        {
            if (_renderPending)
                return;
            _renderPending = true;
            // Background, below Input: the record walk still costs UI-thread time (per-control raster in
            // Control.PaintChildren), and Avalonia's Render priority is above Input, so scheduling it
            // there preempted the touch queue and Android cancelled the in-progress gesture.
            Dispatcher.UIThread.Post (() => {
                _renderPending = false;
                RecordFrame ();
            }, DispatcherPriority.Background);
        }

        private long _lastPaintTs;                            // Stopwatch ticks of the last completed record
        private PixelSize _lastPhys;                          // physical scene size at the last record
        private const double TouchPaintMinIntervalMs = 32;    // cap the record walk to ~30fps while a finger
                                                              // is down / the fling coasts, so the UI thread
                                                              // keeps slack to service touch

        private void RecordFrame ()
        {
            if (Bounds.Width <= 0 || Bounds.Height <= 0)
                return;

            var scaling = Scale <= 0 ? 1 : Scale;
            var physW = Math.Max (1, (int)Math.Round (Bounds.Width * scaling));
            var physH = Math.Max (1, (int)Math.Round (Bounds.Height * scaling));
            var resized = physW != _lastPhys.Width || physH != _lastPhys.Height;

            if (!resized && !_dirty && !_owner.adapter.NeedsPaint)
                return;

            // Throttle only while a finger is actually down: the record walk rasterises dirty control
            // back-buffers on the UI thread, and a 90Hz move stream needs the slack. A blind-gap coast
            // or a post-lift fling has no input to protect, so it renders at full rate for a smoother
            // glide.
            if (_touchAnchor is not null) {
                var sinceMs = (System.Diagnostics.Stopwatch.GetTimestamp () - _lastPaintTs) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (sinceMs < TouchPaintMinIntervalMs) {
                    if (!_renderPending) {
                        _renderPending = true;
                        DispatcherTimer.RunOnce (() => { _renderPending = false; ScheduleRender (); },
                            TimeSpan.FromMilliseconds (TouchPaintMinIntervalMs - sinceMs), DispatcherPriority.Background);
                    }
                    return;
                }
            }
            _lastPaintTs = System.Diagnostics.Stopwatch.GetTimestamp ();

            _dirty = false;
            _invalidatePending = false;

            SKPicture? picture = null;
            _painting = true;
            try {
                using var recorder = new SKPictureRecorder ();
                var canvas = recorder.BeginRecording (new SKRect (0, 0, physW, physH));
                canvas.Clear (SKColors.Transparent);
                _owner.RenderFrame (new Majorsilence.Forms.Drawing.Rendering.RenderCanvas (canvas), physW, physH, scaling);
                picture = recorder.EndRecording ();
            } catch (Exception ex) {
                Console.Error.WriteLine ($"[CF] SingleViewHost RecordFrame error: {ex.Message}");
            } finally {
                _painting = false;
            }

            if (picture is not null) {
                _lastPhys = new PixelSize (physW, physH);
                _sceneView.Width = Bounds.Width;
                _sceneView.Height = Bounds.Height;
                _sceneView.Present (picture, scaling);   // the previous picture is released once nothing is still drawing it
            }

            if (_invalidatePending)
                ScheduleRender ();
        }

        // Panel.Render is sealed, so the scene can't be drawn by the host Canvas itself. This bottom
        // child -- a plain Control whose Render is not sealed -- plays the recorded picture on the
        // render thread; the native-control overlays are Canvas children above it, unchanged.
        private sealed class SceneView : AvControl
        {
            private SharedPicture? _picture;
            private double _pictureScale = 1;

            public SceneView () => IsHitTestVisible = false;

            public void Present (SKPicture picture, double pictureScale)
            {
                var previous = _picture;
                _picture = new SharedPicture (picture);
                _pictureScale = pictureScale;
                previous?.Release ();   // draw ops still playing it keep it alive until they are done
                InvalidateVisual ();
            }

            public override void Render (DrawingContext context)
            {
                base.Render (context);
                var picture = _picture;
                if (picture is not null && Bounds is { Width: > 0, Height: > 0 })
                    context.Custom (new SceneDrawOp (new Rect (Bounds.Size), picture.Retain (), _pictureScale));
            }
        }

        // Plays a recorded scene picture into Avalonia's render-thread Skia canvas. The picture is in
        // physical pixels; the leased canvas already carries the layout + DPI transform (logical units),
        // so it is scaled down by 1/pictureScale before playback. Holds a reference on the picture for as
        // long as Avalonia keeps the op, and gives it up in Dispose.
        private sealed class SceneDrawOp : ICustomDrawOperation
        {
            private readonly SharedPicture _picture;
            private readonly float _inverseScale;
            private int _disposed;

            public SceneDrawOp (Rect bounds, SharedPicture picture, double pictureScale)
            {
                Bounds = bounds;
                _picture = picture;
                _inverseScale = pictureScale > 0 ? (float)(1.0 / pictureScale) : 1f;
            }

            public Rect Bounds { get; }

            // Input is handled by the host Canvas, not the draw op.
            public bool HitTest (Point p) => false;

            // A fresh op every frame; never equal, so Avalonia always re-renders.
            public bool Equals (ICustomDrawOperation? other) => false;

            public void Dispose ()
            {
                if (Interlocked.Exchange (ref _disposed, 1) == 0)
                    _picture.Release ();
            }

            public void Render (ImmediateDrawingContext context)
            {
                var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature> ()?.Lease ();
                if (lease is null)
                    return;   // non-Skia backend: nothing we can do here

                using (lease) {
                    var canvas = lease.SkCanvas;
                    canvas.Save ();
                    canvas.Scale (_inverseScale, _inverseScale);
                    // A picture's cull rect does not clip its playback, and a window's scene can draw past
                    // its own size (WindowBase lays the client area out from the border inward). A raster
                    // surface of the window's size drops that; here it would land on whatever window is
                    // beside this one, so clip to the window as the raster backends do.
                    canvas.ClipRect (_picture.Picture.CullRect);
                    canvas.DrawPicture (_picture.Picture);
                    canvas.Restore ();
                }
            }
        }

        // ── Input forwarding (Avalonia → Majorsilence.Forms; positions scaled to physical pixels) ───────

        // One finger at a time (TouchPointerFilter): a second finger would take the mouse capture and leave the first control pressed.
        private readonly TouchPointerFilter _touchFilter = new ();

        private static bool IsTouchLike (AvPointerEventArgs e) => e.Pointer.Type is PointerType.Touch or PointerType.Pen;

        protected override void OnPointerPressed (AvPointerPressedEventArgs e)
        {
            if (!AcceptsInput (e) || !_touchFilter.Pressed (e.Pointer.Id, IsTouchLike (e))) {
                base.OnPointerPressed (e);
                return;
            }

            Focus ();

            var pos = e.GetPosition (this);
            var isTouch = e.Pointer.Type is PointerType.Touch or PointerType.Pen;
            var now = System.Diagnostics.Stopwatch.GetTimestamp ();

            // Is this press really the same swipe the digitizer just chopped? Only bridge a contact that
            // was already scrolling -- a plain tap that never crossed the slop finalises as a tap, so
            // tap-to-select is untouched. It must be soon after the release/capture-loss, and roughly on
            // the swipe path (far along the axis is fine -- the finger moved while the digitizer slept).
            //
            // This used to also treat ANY press as a continuation whenever a coast was still running
            // (_coasting), skipping the reachability check entirely -- the idea being that mid-coast is
            // obviously still the same gesture. It isn't, necessarily: a coast/fling can glide for up to
            // FlingMaxSeconds, plenty of time for the user to notice the list still moving and grab it
            // again on purpose to start a genuinely new, unrelated swipe. That bypass treated the new
            // press's position, minus wherever the OLD gesture happened to release, as this gesture's
            // drift correction -- an essentially random vector when the two are unrelated -- and queued
            // the whole thing as a catch-up, which is exactly what made the content visibly jerk to
            // another position on a re-swipe. Requiring the same reachability check whether or not a
            // coast is active still bridges a real digitizer chop (its distance/time are both small)
            // while rejecting a deliberate new swipe that lands outside it.
            var bridging = false;
            if (_touchReleasePending) {
                var gap = (now - _touchReleaseTs) / (double) System.Diagnostics.Stopwatch.Frequency;
                bridging = isTouch && !_recognizerLive && gap < BridgeWindowSeconds && BridgeReachable (pos - _touchReleasePos);
                _touchReleasePending = false;
                _bridgeTimer.Stop ();
            }

            _recognizerPanned = false;
            _textInputActiveAtPress = _textInputActive;
            // Set before the press is forwarded: that is what focuses a text box, and focus asks for the keyboard.
            _touchContact = isTouch;
            _touchOnScrollBar = isTouch && _owner.CapturesTouchDragAt ((int)(pos.X * Scale), (int)(pos.Y * Scale));

            var props = e.GetCurrentPoint (this).Properties;
            _owner.HandlePointerPressed (
                AvaloniaKeyInterop.PressedButton (props.PointerUpdateKind),
                (int)(pos.X * Scale), (int)(pos.Y * Scale),
                AvaloniaKeyInterop.ModifiersOnly (e.KeyModifiers));

            // A press lands: end any glide still running. If one was, this press only stops it -- it
            // must not also tap/select (native behaviour: the first touch catches the fling).
            _flingCaughtByPress = _flingTimer.IsEnabled;
            var coastSent = new System.Drawing.Point (_flingSentX, _flingSentY);
            StopFling ();

            if (!_recognizerLive && isTouch && !_touchOnScrollBar) {
                _touchAnchor = pos;
                _touchLast = pos;
                _touchLastMoveTs = now;   // time from the press, so the segment's first move still yields a velocity

                if (bridging) {
                    _touchScrolling = true;   // stay in the scroll we were already doing
                    // _gestureAnchorPt unchanged -- still the first touch-down of this swipe

                    // Learn the finger's true speed from how far it travelled during the blind gap.
                    var gapSecs = (now - _touchReleaseTs) / (double) System.Diagnostics.Stopwatch.Frequency;
                    if (gapSecs is > 0.12 and < 2.0) {
                        _gapVel = new AvVector ((pos.X - _touchReleasePos.X) * Scale / gapSecs,
                                                (pos.Y - _touchReleasePos.Y) * Scale / gapSecs);
                        _gapVelValid = true;
                    }

                    // Whatever the coast over- or under-shot the finger's real travel, queue it as a
                    // catch-up that eases into the next few frames rather than a single jump. Clamped
                    // (see MaxCatchupPx) so a bridging decision that still turns out wrong caps out as a
                    // small nudge rather than a jump to wherever the unrelated old gesture last was.
                    var rawCatchupX = (int)((pos.X - _touchReleasePos.X) * Scale) - coastSent.X;
                    var rawCatchupY = (int)((pos.Y - _touchReleasePos.Y) * Scale) - coastSent.Y;
                    _catchupX += System.Math.Max (-MaxCatchupPx, System.Math.Min (MaxCatchupPx, rawCatchupX));
                    _catchupY += System.Math.Max (-MaxCatchupPx, System.Math.Min (MaxCatchupPx, rawCatchupY));
                } else {
                    _touchScrolling = _flingCaughtByPress;
                    _touchVelocity = default;
                    _touchVelocityValid = false;
                    _gapVelValid = false;
                    _gestureAnchorPt = pos;   // a brand-new swipe starts here
                    _flingSentX = _flingSentY = 0;
                    _catchupX = _catchupY = 0;
                }

                // A bridging press, or one that just caught a fling, must not also select.
                if (bridging || _flingCaughtByPress)
                    _owner.CancelPress ();
            }

            base.OnPointerPressed (e);
        }

        protected override void OnPointerReleased (AvPointerReleasedEventArgs e)
        {
            if (!AcceptsInput (e) || !_touchFilter.Released (e.Pointer.Id, IsTouchLike (e))) {
                base.OnPointerReleased (e);
                return;
            }

            var pos = e.GetPosition (this);

            // A synthesised scroll already cancelled the press (SynthesiseTouchScroll), so the real
            // release must not fire a second MouseUp/Click -- that is what would select an item at the
            // end of a swipe.
            if (!_touchScrolling) {
                var props = e.GetCurrentPoint (this).Properties;
                _owner.HandlePointerReleased (
                    AvaloniaKeyInterop.ReleasedButton (props.PointerUpdateKind),
                    (int)(pos.X * Scale), (int)(pos.Y * Scale),
                    AvaloniaKeyInterop.ModifiersOnly (e.KeyModifiers));
            } else {
                // A real pointer-up: the finger genuinely lifted, so only a brief window to absorb a
                // stray re-press -- momentum should start almost immediately.
                DeferTouchGestureEnd (pos, ambiguous: false);
            }

            // A tap on a text box that already has focus raises no focus change, so nothing asks for the
            // keyboard again -- and it is gone if Done or Back dismissed it. Ask once more.
            var wasTap = !_touchScrolling && !_recognizerPanned;
            _touchAnchor = null;
            _touchScrolling = false;   // restored by a bridging press, if one comes
            _touchContact = false;
            if (_keyboardGate.Tap () is { } heldKind)
                ((IWindowBackend) this).SetTextInputActive (true, heldKind);
            base.OnPointerReleased (e);
            if (wasTap)
                ReraiseKeyboardIfDismissed ();
            PlaceOverlay ();
        }

        protected override void OnPointerCaptureLost (PointerCaptureLostEventArgs e)
        {
            if (!AcceptsInput (e) || !_touchFilter.Released (e.Pointer.Id, e.Pointer.Type is PointerType.Touch or PointerType.Pen)) {
                base.OnPointerCaptureLost (e);
                return;
            }

            // Capture loss mid-scroll is ambiguous: on Android it is mostly the digitizer dropping and
            // re-acquiring contact within one swipe, not a real lift -- so keep the gesture alive for
            // the full bridge window to catch the re-press.
            if (_touchScrolling)
                DeferTouchGestureEnd (_touchLast, ambiguous: true);

            _touchAnchor = null;
            _touchScrolling = false;
            _touchContact = false;
            PlaceOverlay ();
            base.OnPointerCaptureLost (e);
        }

        // True if a re-press at this offset from the lost contact is still the same swipe: generous
        // along the swipe axis (the finger travelled while the digitizer was blind), tight across it.
        private bool BridgeReachable (AvVector jump)
        {
            var axis = _gapVelValid ? _gapVel : _touchVelocity;
            var alongY = System.Math.Abs (axis.Y) >= System.Math.Abs (axis.X);
            var along = alongY ? System.Math.Abs (jump.Y) : System.Math.Abs (jump.X);
            var across = alongY ? System.Math.Abs (jump.X) : System.Math.Abs (jump.Y);
            return across < BridgeAcrossAxis && along < BridgeAlongAxis;
        }

        // A touch scroll has (maybe) ended. Don't commit yet: on Android a lost capture is usually the
        // digitizer dropping contact mid-swipe, and a fresh press lands within ~1s further along the
        // path. The content coasts through that blind gap so it keeps moving; a bridging press then
        // resumes the drag (correcting any drift via the catch-up), and if _bridgeTimer fires first
        // FinaliseTouchGesture turns the coast into a normal post-lift fling (or stops it).
        // <paramref name="ambiguous"/> is false for a real pointer-up (short window, momentum starts
        // almost at once) and true for a capture loss.
        //
        // Coast velocity: prefer _gapVel (the previous blind gap's measured average -- accurate, and
        // the finger's speed barely changes across a swipe) with a near-constant decay; fall back to
        // the last burst's noisy instantaneous velocity, decayed harder, when there is no gap history
        // yet (the first chop of a swipe).
        private void DeferTouchGestureEnd (AvPoint pos, bool ambiguous)
        {
            _touchReleasePending = true;
            _touchReleasePos = pos;
            _touchReleaseTs = System.Diagnostics.Stopwatch.GetTimestamp ();
            _bridgeTimer.Stop ();
            _bridgeTimer.Interval = TimeSpan.FromSeconds (ambiguous ? BridgeWindowSeconds : RealLiftFinaliseSeconds);
            _bridgeTimer.Start ();

            AvVector coastVel;
            double retention;
            if (_gapVelValid && _gapVel.Length >= CoastMinSpeed) {
                // Blend toward the fresh sample so a finger that is slowing as it lifts still eases off.
                coastVel = _touchVelocityValid ? _gapVel * 0.7 + _touchVelocity * 0.3 : _gapVel;
                retention = CoastRetentionTracked;
            } else if (_touchVelocityValid && _touchVelocity.Length >= CoastMinSpeed) {
                coastVel = _touchVelocity;
                retention = _touchVelocity.Length >= CoastFastSpeed ? CoastRetentionFast : CoastRetentionSlow;
            } else {
                StopFling ();
                return;
            }

            _flingVelocity = coastVel;
            _flingRetention = retention;
            _flingOrigin = _gestureAnchorPt;
            _flingAccumX = _flingAccumY = 0;
            _flingSentX = _flingSentY = 0;
            _flingLastTs = _flingStartTs = _touchReleaseTs;
            _flingTimer.Start ();
        }

        // The bridge window elapsed with no re-press: the finger really did lift. Hand the coast over
        // to the sharp post-lift decay (or stop it if it has already slowed to a crawl).
        private void FinaliseTouchGesture ()
        {
            _bridgeTimer.Stop ();
            if (!_touchReleasePending)
                return;
            _touchReleasePending = false;
            _touchVelocityValid = false;

            if (_flingTimer.IsEnabled && _flingVelocity.Length >= CoastToFlingSpeed) {
                _flingRetention = FlingRetentionPerSecond;
                _flingStartTs = System.Diagnostics.Stopwatch.GetTimestamp ();
            } else {
                StopFling ();
            }
        }

        protected override void OnPointerMoved (AvPointerEventArgs e)
        {
            if (!AcceptsInput (e) || !_touchFilter.Moved (e.Pointer.Id, IsTouchLike (e))) {
                base.OnPointerMoved (e);
                return;
            }

            var pos = e.GetPosition (this);

            // Forward the move as a mouse move only when it is NOT a touch scroll -- otherwise a swipe
            // also drags a selection / updates hover under the finger.
            if (!SynthesiseTouchScroll (e, pos)) {
                var props = e.GetCurrentPoint (this).Properties;
                _owner.HandlePointerMoved (
                    AvaloniaKeyInterop.ToMouseButtons (props),
                    (int)(pos.X * Scale), (int)(pos.Y * Scale),
                    AvaloniaKeyInterop.ModifiersOnly (e.KeyModifiers));
            }

            base.OnPointerMoved (e);
        }

        // Turns a raw touch/pen drag into the neutral scroll-gesture pipeline (HandleScrollGesture ->
        // RaiseScrollGesture -> the leaf's OnScrollGesture -> its scrollbar). Returns true once the
        // drag has been claimed as a scroll, so the caller stops forwarding the move as a mouse move.
        // Disabled the moment Avalonia's own ScrollGestureRecognizer proves it works (_recognizerLive).
        private bool SynthesiseTouchScroll (AvPointerEventArgs e, AvPoint pos)
        {
            if (_recognizerLive || _touchOnScrollBar || _touchAnchor is null || e.Pointer.Type is not (PointerType.Touch or PointerType.Pen))
                return false;

            if (!_touchScrolling) {
                var moved = pos - _touchAnchor.Value;
                if (System.Math.Abs (moved.X) < TouchScrollStartDistance && System.Math.Abs (moved.Y) < TouchScrollStartDistance)
                    return false;

                _touchScrolling = true;
                _keyboardGate.Drag ();
                // Measure the first delta from the anchor, not from here, so the distance already
                // travelled to cross the slop still scrolls.
                _touchLast = _touchAnchor.Value;

                // Cancel the tap this drag started as: a MouseUp/Click far outside every control (no
                // real screen is a million pixels wide) drops the leaf's mouse capture without
                // hit-testing onto -- and selecting -- anything.
                _owner.CancelPress ();
            }

            // delta measured in device pixels; leave _touchLast where it is until a whole pixel has
            // accumulated, so a slow drag isn't lost to int truncation frame by frame.
            var moveLogX = pos.X - _touchLast.X;
            var moveLogY = pos.Y - _touchLast.Y;
            var dx = (int)(moveLogX * Scale);
            var dy = (int)(moveLogY * Scale);
            if (dx == 0 && dy == 0)
                return true;

            // Smooth the finger speed (device px/s) over the last few moves so a fling launches with
            // the release-moment velocity rather than a single noisy sample.
            var now = System.Diagnostics.Stopwatch.GetTimestamp ();
            if (_touchLastMoveTs != 0) {
                var dt = (now - _touchLastMoveTs) / (double) System.Diagnostics.Stopwatch.Frequency;
                if (dt is > 0.0008 and < 0.2) {
                    var inst = new AvVector (moveLogX * Scale / dt, moveLogY * Scale / dt);
                    _touchVelocity = _touchVelocityValid ? _touchVelocity * 0.55 + inst * 0.45 : inst;
                    _touchVelocityValid = true;
                }
            }
            _touchLastMoveTs = now;
            _touchLast = pos;

            // An upward drag is negative, matching Avalonia's own recognizer -- content follows the finger.
            dx += BleedCatchup (ref _catchupX);
            dy += BleedCatchup (ref _catchupY);
            _owner.HandleScrollGesture ((int)(pos.X * Scale), (int)(pos.Y * Scale), dx, dy);
            return true;
        }

        // Peels a fraction (plus a whole pixel of nudge) off a pending catch-up remainder each frame,
        // so a large correction eases in over ~4-5 frames instead of landing as one jump.
        private static int BleedCatchup (ref double remainder)
        {
            if (System.Math.Abs (remainder) < 1)
                return 0;
            var step = remainder * CatchupBleedPerFrame + System.Math.Sign (remainder);
            if (System.Math.Abs (step) > System.Math.Abs (remainder))
                step = remainder;
            var whole = (int) step;
            remainder -= whole;
            return whole;
        }

        private void StopFling ()
        {
            _flingTimer.Stop ();
            _flingVelocity = default;
            // _flingSentX/Y is NOT cleared here: a coast that self-stops mid-gap has still scrolled the
            // content, and the next bridging press must subtract that from its position correction.
            // It is zeroed when a fresh coast starts (DeferTouchGestureEnd) or a new swipe begins.
        }

        // One frame of inertial scroll: move by velocity*dt (device px, sub-pixel carried), then decay
        // the velocity by _flingRetention and stop once it is slow or the glide has run its limit.
        // _flingRetention is gentle (CoastRetention*) while coasting a digitizer blind gap and sharp
        // (FlingRetentionPerSecond) once the finger has genuinely lifted.
        private void FlingTick ()
        {
            if (_recognizerLive || _touchAnchor is not null) {   // a new touch is down -> the press handler owns it
                StopFling ();
                return;
            }

            var now = System.Diagnostics.Stopwatch.GetTimestamp ();
            var freq = (double) System.Diagnostics.Stopwatch.Frequency;
            var dt = (now - _flingLastTs) / freq;
            _flingLastTs = now;
            if (dt <= 0)
                return;
            if (dt > 0.05)   // a hitch shouldn't fling the content a long way in one step
                dt = 0.05;

            _flingAccumX += _flingVelocity.X * dt;
            _flingAccumY += _flingVelocity.Y * dt;
            _flingVelocity *= System.Math.Pow (_flingRetention, dt);

            var stepX = (int) _flingAccumX;
            var stepY = (int) _flingAccumY;
            _flingAccumX -= stepX;
            _flingAccumY -= stepY;

            // The glide moves the content; the catch-up (if any survived the last contact segment)
            // eases in on top. _flingSent tracks only the glide, so the next bridge correction stays
            // honest.
            _flingSentX += stepX;
            _flingSentY += stepY;
            stepX += BleedCatchup (ref _catchupX);
            stepY += BleedCatchup (ref _catchupY);

            if (stepX != 0 || stepY != 0) {
                _owner.HandleScrollGesture (
                    (int)(_flingOrigin.X * Scale), (int)(_flingOrigin.Y * Scale), stepX, stepY);
            }

            // While coasting a blind gap the glide must not self-terminate on the MaxSeconds limit --
            // the bridge timer owns that decision. Only a truly-lifted (sharp-decay) glide times out.
            var timedOut = _flingRetention <= FlingRetentionPerSecond && (now - _flingStartTs) / freq > FlingMaxSeconds;
            if (_flingVelocity.Length < FlingStopSpeed || timedOut)
                StopFling ();
        }

        // See WheelDeltaAccumulator: Avalonia's wheel deltas are in lines, WinForms' in multiples of 120.
        private readonly Backends.WheelDeltaAccumulator _wheel = new ();

        protected override void OnPointerWheelChanged (AvPointerWheelChangedEventArgs e)
        {
            if (!AcceptsInput (e)) {
                base.OnPointerWheelChanged (e);
                return;
            }

            // Nothing whole accumulated yet: a zero-delta wheel event would be noise, and WinForms raises none.
            var delta = _wheel.Add (e.Delta.X, e.Delta.Y);
            if (delta.X == 0 && delta.Y == 0) {
                base.OnPointerWheelChanged (e);
                return;
            }

            var pos = e.GetPosition (this);
            var props = e.GetCurrentPoint (this).Properties;
            _owner.HandlePointerWheel (
                AvaloniaKeyInterop.ToMouseButtons (props),
                (int)(pos.X * Scale), (int)(pos.Y * Scale),
                delta,
                AvaloniaKeyInterop.ModifiersOnly (e.KeyModifiers));
            base.OnPointerWheelChanged (e);
        }

        protected override void OnPointerExited (AvPointerEventArgs e)
        {
            if (!AcceptsInput (e)) {
                base.OnPointerExited (e);
                return;
            }

            var pos = e.GetPosition (this);
            var props = e.GetCurrentPoint (this).Properties;
            _owner.HandlePointerExited (
                AvaloniaKeyInterop.ToMouseButtons (props),
                (int)(pos.X * Scale), (int)(pos.Y * Scale),
                AvaloniaKeyInterop.ModifiersOnly (e.KeyModifiers));
            base.OnPointerExited (e);
        }

        protected override void OnKeyDown (AvKeyEventArgs e)
        {
            if (!AcceptsInput (e) || AvaloniaKeyInterop.IsAndroidBack (e.Key, e.PhysicalKey, OperatingSystem.IsAndroid ())) {
                base.OnKeyDown (e);
                return;
            }

            if (_owner.HandleKeyDown (AvaloniaKeyInterop.AddModifiers (AvaloniaKeyInterop.ToFormsKey (e.Key), e.KeyModifiers)))
                e.Handled = true;
            base.OnKeyDown (e);
        }

        protected override void OnKeyUp (AvKeyEventArgs e)
        {
            if (!AcceptsInput (e) || AvaloniaKeyInterop.IsAndroidBack (e.Key, e.PhysicalKey, OperatingSystem.IsAndroid ())) {
                base.OnKeyUp (e);
                return;
            }

            if (_owner.HandleKeyUp (AvaloniaKeyInterop.AddModifiers (AvaloniaKeyInterop.ToFormsKey (e.Key), e.KeyModifiers)))
                e.Handled = true;
            base.OnKeyUp (e);
        }

        protected override void OnTextInput (AvTextInputEventArgs e)
        {
            if (!AcceptsInput (e)) {
                base.OnTextInput (e);
                return;
            }

            if (_owner.HandleTextInput (e.Text ?? string.Empty))
                e.Handled = true;
            base.OnTextInput (e);
        }

        // Avalonia's frame request belongs to the TopLevel, which is only reachable once this host is in the visual tree. Before that no
        // frame is being shown, so the shared timer serves the request rather than dropping it.
        void IAnimationFrameSource.RequestAnimationFrame (Action<TimeSpan> callback)
        {
            if (TopLevel.GetTopLevel (this) is { } topLevel)
                topLevel.RequestAnimationFrame (callback);
            else
                Majorsilence.Forms.AnimationFrames.RequestOnTimer (callback);
        }

        // ── IWindowBackend ───────────────────────────────────────────────────────────────────────────

        // Location is in screen coordinates -- device pixels, what PointToScreen answers, so a drop-down
        // placed under its button lands there -- but the root Canvas lays its children out in Avalonia's
        // device-independent units. Setting one as the other put every popup and secondary window at
        // RenderScaling times its place: off the right of a phone screen (2.625 on a Pixel 7), where no
        // menu, drop-down or dialog was ever seen, and unnoticed in a browser at a pixel ratio of 1.
        System.Drawing.Point IWindowBackend.Location {
            get => _location;
            set {
                _location = value;
                PlaceOverlay ();
            }
        }

        // A screen point (device pixels) in the root Canvas's own units, through the TopLevel as PointToClient
        // does. Before the root is in a TopLevel there is no scale to go by: the point is used as it is.
        private static AvPoint ScreenToRootCanvas (System.Drawing.Point screen)
        {
            if (MainHost is not { } root || TopLevel.GetTopLevel (root) is not { } top)
                return new AvPoint (screen.X, screen.Y);
            var inTop = top.PointToClient (new PixelPoint (screen.X, screen.Y));
            return top.TranslatePoint (inTop, root) ?? inTop;
        }

        System.Drawing.Size IWindowBackend.Size {
            get => _isRoot ? new System.Drawing.Size ((int)Bounds.Width, (int)Bounds.Height) : _size;
            set {
                _size = value;
                // The root fills the browser viewport via ordinary layout (Stretch); it doesn't own an
                // explicit size to set. Popups/secondary windows size themselves explicitly.
                if (!_isRoot) {
                    Width = value.Width;
                    Height = value.Height;
                    if (MainHost is { _keyboardHeight: > 0 })
                        PlaceOverlay ();
                }
            }
        }

        // The root's size is whatever the view gives it. Any other window's is the size it was given:
        // Bounds only catches up at Avalonia's next layout pass, so reading it back answered 0x0 for a
        // window just created. Form.Width = w is Size = (w, Size.Height), so `Width = 300; Height = 160`
        // came out as 0x160 -- an invisible form -- and a dialog laid out at one size was drawn into a
        // canvas of another, losing its right and bottom frame.
        System.Drawing.Size IWindowBackend.ClientSize
            => _isRoot ? new System.Drawing.Size ((int)Bounds.Width, (int)Bounds.Height) : _size;

        double IWindowBackend.Scaling => Scale <= 0 ? 1 : Scale;

        bool IWindowBackend.IsSingleView => true;

        bool Backends.IOverlayWindowBackend.IsOverlay => !_isRoot;

        void IWindowBackend.Show ()
        {
            if (!_isRoot && MainHost is not null && !MainHost.Children.Contains (this))
                MainHost.Children.Add (this);
            IsVisible = true;
        }

        void IWindowBackend.ShowDialog (IWindowBackend? owner)
            // No true modal window concept in the browser; the parent-disable + blocking-wait behaviour
            // that makes this act modal is handled above this seam (WindowBase.ShowDialog + RunModalLoop).
            => ((IWindowBackend)this).Show ();

        void IWindowBackend.Hide () => IsVisible = false;

        void IWindowBackend.Close ()
        {
            if (!_isRoot)
                MainHost?.Children.Remove (this);
        }

        void IWindowBackend.Activate () => Focus ();

        // An overlay on the root's Canvas: taken out of hit testing, the pointer reaches what is under it.
        bool IWindowBackend.TrySetPointerTransparent ()
        {
            if (_isRoot)
                return false;

            IsHitTestVisible = false;
            return true;
        }

        // Single-view (browser/mobile): one surface, nothing to activate. Stored only.
        bool IWindowBackend.ShowActivated { get; set; } = true;

        // Not Avalonia's IsEnabled on the root: every other window is a child of the root's Canvas, and
        // IsEnabled is inherited, so disabling the owner for a modal dialog disabled the dialog with it
        // and nothing in it could be clicked. The root keeps its own flag instead (AcceptsInput).
        bool IWindowBackend.Enabled {
            get => _isRoot ? _rootEnabled : IsEnabled;
            set {
                if (_isRoot)
                    _rootEnabled = value;
                else
                    IsEnabled = value;
            }
        }

        private bool _rootEnabled = true;

        // Whether this host should act on an input event. The other windows' hosts sit inside the root's
        // Canvas, so their pointer and key events bubble up through it; the root acted on those too,
        // handing a click on a dialog or a second form to whatever root control lay underneath (and
        // taking focus away from the window that was clicked). The root answers only events that started
        // in its own scene, and none while it is disabled.
        private bool AcceptsInput (Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (!_isRoot)
                return true;
            if (!_rootEnabled)
                return false;

            for (var v = e.Source as Visual; v is not null; v = v.GetVisualParent ())
                if (v is MajorsilenceFormsSingleViewHost host)
                    return ReferenceEquals (host, this);

            return true;
        }

        string IWindowBackend.Title { set { /* no browser tab/window title support yet */ } }

        bool IWindowBackend.Topmost { get => false; set { } }

        void IWindowBackend.SetSystemDecorations (bool useSystemDecorations) { /* no chrome in the browser */ }

        void IWindowBackend.SetCursor (CursorType cursor) => Cursor = MapCursor (cursor);

        // The browser, Android and iOS heads: a touch screen has no pointer image to replace, and the browser
        // canvas takes only CSS cursor names, so a cursor loaded from .cur/.ico data shows the arrow (SVC-38).
        void IWindowBackend.SetCustomCursor (Majorsilence.Forms.Drawing.Bitmap image, System.Drawing.Point hotSpot) => Cursor = MapCursor (CursorType.Arrow);

        // Avalonia's handler casts the args to this exact type; a bare RoutedEventArgs throws InvalidCastException out
        // of the event route (it was swallowed in SetTextInputActive, which is why the keyboard came up only
        // when Avalonia's own focus change happened to ask for it).
        private void RaiseClientRequery () =>
            RaiseEvent (new global::Avalonia.Input.TextInput.TextInputMethodClientRequeryRequestedEventArgs {
                RoutedEvent = AvInputMethod.TextInputMethodClientRequeryRequestedEvent
            });

        // The platform keeps the client it was given, so asking again with the same one does nothing.
        // Drop it and hand it back so Android runs its show-keyboard path afresh.
        private void ReraiseKeyboardIfDismissed ()
        {
            if (!_textInputActive || !_textInputActiveAtPress || _inputPane?.State == InputPaneState.Open)
                return;

            // A request made a moment ago is still animating up; do not fight it.
            var sinceRequest = (System.Diagnostics.Stopwatch.GetTimestamp () - _textInputRequestedTs) / (double) System.Diagnostics.Stopwatch.Frequency;
            if (sinceRequest < 0.6)
                return;

            _textInputRequestedTs = System.Diagnostics.Stopwatch.GetTimestamp ();
            _textInputActive = false;
            RaiseClientRequery ();
            _textInputActive = true;
            RaiseClientRequery ();
        }

        private readonly TouchKeyboardGate _keyboardGate = new ();
        private bool _touchContact;   // a touch or pen is down; cleared on release or capture loss

        void IWindowBackend.SetTextInputActive (bool active, TextInputKind kind)
        {
            _textInputActive = active;

            // A touch that has not yet moved may be the start of a swipe: wait for the release before raising the keyboard.
            if (!_keyboardGate.Request (active, kind, _touchContact && !_touchScrolling))
                return;

            if (active)
                _textInputRequestedTs = System.Diagnostics.Stopwatch.GetTimestamp ();

            // Describe the wanted keyboard to the platform.
            TextInputOptions.SetMultiline (this, kind == TextInputKind.Multiline);
            TextInputOptions.SetIsSensitive (this, kind is TextInputKind.Password or TextInputKind.Pin);
            TextInputOptions.SetContentType (this, kind switch {
                TextInputKind.Password => TextInputContentType.Password,
                TextInputKind.Email    => TextInputContentType.Email,
                TextInputKind.Number   => TextInputContentType.Number,
                TextInputKind.Url      => TextInputContentType.Url,
                TextInputKind.Phone    => TextInputContentType.Number,
                // Digits, not TextInputContentType.Pin: on Android 16 the Pin content type left the letter keyboard up for a masked box, and
                // Digits (marked sensitive above) gives the number pad.
                TextInputKind.Pin      => TextInputContentType.Digits,
                _                      => TextInputContentType.Normal,
            });

            AvInputMethod.SetIsInputMethodEnabled (this, active);

            if (active) {
                if (!IsFocused)
                    Focus ();
                _imClient.NotifyCursorMoved ();
            }

            // Ask Avalonia's text-input manager to re-query TextInputMethodClientRequested so it picks up
            // (active) or drops (inactive) our client -- which is what raises/dismisses the keyboard.
            RaiseClientRequery ();

            // The keyboard may already be up for another field, which was lifted clear and this one not.
            PlaceOverlay ();
        }

        void IWindowBackend.SetIcon (byte[]? iconPng) { /* no window icon in the browser */ }

        System.Drawing.Size IWindowBackend.MinimumSize { set { } }

        System.Drawing.Size IWindowBackend.MaximumSize { set { } }

        bool IWindowBackend.CanResize { get => false; set { } }

        bool IWindowBackend.ShowInTaskbar { get => false; set { } }

        double IWindowBackend.Opacity { get => Opacity; set => Opacity = value; }

        FormWindowState IWindowBackend.WindowState { get => FormWindowState.Normal; set { } }

        System.Drawing.Point IWindowBackend.PointToClient (System.Drawing.Point screen)
        {
            var top = TopLevel.GetTopLevel (this);
            if (top is null) return screen;
            var inTop = top.PointToClient (new PixelPoint (screen.X, screen.Y));
            var local = top.TranslatePoint (inTop, this) ?? inTop;
            return new System.Drawing.Point ((int)local.X, (int)local.Y);
        }

        System.Drawing.Point IWindowBackend.PointToScreen (System.Drawing.Point client)
        {
            var top = TopLevel.GetTopLevel (this);
            if (top is null) return client;
            var inTop = this.TranslatePoint (new AvPoint (client.X, client.Y), top) ?? new AvPoint (client.X, client.Y);
            var screen = top.PointToScreen (inTop);
            return new System.Drawing.Point (screen.X, screen.Y);
        }

        void IWindowBackend.BeginMoveDrag () { /* no window manager to drag against */ }

        void IWindowBackend.BeginResizeDrag (Backends.WindowEdge edge) { /* not resizable */ }

        void IWindowBackend.Invalidate ()
        {
            if (_painting) {
                _invalidatePending = true;
                return;
            }
            _dirty = true;
            ScheduleRender ();
        }

        // ── INativeControlHostBackend ────────────────────────────────────────────────────────────────

        void INativeControlHostBackend.AttachNativeControl (NativeControlHost host, object nativeControl)
        {
            if (nativeControl is not AvControl control)
                return;

            if (_overlays.TryGetValue (host, out var existing) && !ReferenceEquals (existing, control))
                Children.Remove (existing);

            _overlays[host] = control;
            if (!Children.Contains (control))
                Children.Add (control);
        }

        void INativeControlHostBackend.UpdateNativeControl (NativeControlHost host, System.Drawing.Rectangle logicalBounds, System.Drawing.Rectangle clipBounds, bool visible)
        {
            if (!_overlays.TryGetValue (host, out var control))
                return;

            Canvas.SetLeft (control, logicalBounds.X);
            Canvas.SetTop (control, logicalBounds.Y);
            control.Width = Math.Max (0, logicalBounds.Width);
            control.Height = Math.Max (0, logicalBounds.Height);
            control.IsVisible = visible;

            control.Clip = clipBounds == logicalBounds
                ? null
                : new RectangleGeometry (new Rect (
                    clipBounds.X - logicalBounds.X, clipBounds.Y - logicalBounds.Y,
                    Math.Max (0, clipBounds.Width), Math.Max (0, clipBounds.Height)));
        }

        void INativeControlHostBackend.DetachNativeControl (NativeControlHost host)
        {
            if (_overlays.Remove (host, out var control))
                Children.Remove (control);
        }

        // ── File/folder pickers (delegated to the host TopLevel's storage provider) ──────────────────

        private static Avalonia.Platform.Storage.FilePickerFileType[] MapFilters (System.Collections.Generic.IReadOnlyList<Backends.FileDialogFilter> filters)
            => filters.Select (f => new Avalonia.Platform.Storage.FilePickerFileType (f.Name) {
                Patterns = f.Patterns.ToList ()
            }).ToArray ();

        private async System.Threading.Tasks.Task<Avalonia.Platform.Storage.IStorageFolder?> ResolveStartFolder (string? initialDirectory)
        {
            var top = TopLevel.GetTopLevel (this);
            return top is null || initialDirectory is null
                ? null
                : await top.StorageProvider.TryGetFolderFromPathAsync (new System.Uri (initialDirectory));
        }

        // One picker for both forms: paths for IWindowBackend, readable handles for IPickedFileBackend.
        private async System.Threading.Tasks.Task<IReadOnlyList<Avalonia.Platform.Storage.IStorageFile>> PickFilesAsync (Backends.OpenFileRequest request)
        {
            var top = TopLevel.GetTopLevel (this);
            if (top is null) return Array.Empty<Avalonia.Platform.Storage.IStorageFile> ();

            var types = MapFilters (request.Filters);
            return await top.StorageProvider.OpenFilePickerAsync (new Avalonia.Platform.Storage.FilePickerOpenOptions {
                AllowMultiple = request.AllowMultiple,
                SuggestedStartLocation = await ResolveStartFolder (request.InitialDirectory),
                Title = request.Title,
                FileTypeFilter = types,
                // The filter FilterIndex names is the one the picker opens on (SVC-24).
                SuggestedFileType = request.FilterIndex >= 1 && request.FilterIndex <= types.Length ? types[request.FilterIndex - 1] : null
            });
        }

        async System.Threading.Tasks.Task<string[]> IWindowBackend.ShowOpenFileDialog (Backends.OpenFileRequest request)
            => (await PickFilesAsync (request)).Select (f => f.GetFullPath ()).WhereNotNull ().ToArray ();

        async System.Threading.Tasks.Task<Backends.PickedFile[]> Backends.IPickedFileBackend.ShowOpenFilePicker (Backends.OpenFileRequest request)
            => (await PickFilesAsync (request)).Select (f => f.ToPickedFile ()).ToArray ();

        async System.Threading.Tasks.Task<string?> IWindowBackend.ShowSaveFileDialog (Backends.SaveFileRequest request)
            => (await PickSaveFileAsync (request))?.GetFullPath ();

        // The chosen file as something to write: on Android, iOS and in the browser it has no
        // path, and only the storage file can open it.
        async System.Threading.Tasks.Task<Backends.SavedFile?> Backends.ISavedFileBackend.ShowSaveFilePicker (Backends.SaveFileRequest request)
            => await PickSaveFileAsync (request) is { } file
                ? new Backends.SavedFile (file.Name, file.GetFullPath (), async _ => await file.OpenWriteAsync ())
                : null;

        private async System.Threading.Tasks.Task<Avalonia.Platform.Storage.IStorageFile?> PickSaveFileAsync (Backends.SaveFileRequest request)
        {
            var top = TopLevel.GetTopLevel (this);
            if (top is null) return null;

            var types = MapFilters (request.Filters);
            var result = await top.StorageProvider.SaveFilePickerAsync (new Avalonia.Platform.Storage.FilePickerSaveOptions {
                DefaultExtension = request.DefaultExtension,
                SuggestedStartLocation = await ResolveStartFolder (request.InitialDirectory),
                // Android's picker adds DefaultExtension to the name even when the name already ends with it.
                SuggestedFileName = OperatingSystem.IsAndroid ()
                    ? SavePickerName.WithoutAppendedExtension (request.SuggestedFileName, request.DefaultExtension)
                    : request.SuggestedFileName,
                Title = request.Title,
                FileTypeChoices = types,
                // The filter FilterIndex names is the one the picker opens on (SVC-24).
                SuggestedFileType = request.FilterIndex >= 1 && request.FilterIndex <= types.Length ? types[request.FilterIndex - 1] : null
            });
            return result;
        }

        async System.Threading.Tasks.Task<string?> IWindowBackend.ShowOpenFolderDialog (Backends.FolderDialogRequest request)
        {
            var top = TopLevel.GetTopLevel (this);
            if (top is null) return null;

            var result = await top.StorageProvider.OpenFolderPickerAsync (new Avalonia.Platform.Storage.FolderPickerOpenOptions {
                AllowMultiple = false,
                SuggestedStartLocation = await ResolveStartFolder (request.InitialDirectory),
                Title = request.Title
            });
            return result.Select (f => f.GetFullPath ()).WhereNotNull ().FirstOrDefault ();
        }

        private static readonly System.Collections.Generic.Dictionary<CursorType, AvCursor> _cursorCache = new ();

        private static AvCursor MapCursor (CursorType cursor)
        {
            if (_cursorCache.TryGetValue (cursor, out var cached))
                return cached;

            var type = cursor switch {
                CursorType.Arrow => StandardCursorType.Arrow,
                CursorType.AppStarting => StandardCursorType.AppStarting,
                CursorType.Cross => StandardCursorType.Cross,
                CursorType.Hand => StandardCursorType.Hand,
                CursorType.Help => StandardCursorType.Help,
                CursorType.Ibeam => StandardCursorType.Ibeam,
                CursorType.No => StandardCursorType.No,
                CursorType.UpArrow => StandardCursorType.UpArrow,
                CursorType.Wait => StandardCursorType.Wait,
                CursorType.SizeAll => StandardCursorType.SizeAll,
                CursorType.SizeNorthSouth => StandardCursorType.SizeNorthSouth,
                CursorType.SizeWestEast => StandardCursorType.SizeWestEast,
                CursorType.TopSide => StandardCursorType.TopSide,
                CursorType.BottomSide => StandardCursorType.BottomSide,
                CursorType.LeftSide => StandardCursorType.LeftSide,
                CursorType.RightSide => StandardCursorType.RightSide,
                CursorType.TopLeftCorner => StandardCursorType.TopLeftCorner,
                CursorType.TopRightCorner => StandardCursorType.TopRightCorner,
                CursorType.BottomLeftCorner => StandardCursorType.BottomLeftCorner,
                CursorType.BottomRightCorner => StandardCursorType.BottomRightCorner,
                CursorType.DragCopy => StandardCursorType.DragCopy,
                CursorType.DragLink => StandardCursorType.DragLink,
                CursorType.DragMove => StandardCursorType.DragMove,
                CursorType.None => StandardCursorType.None,
                _ => StandardCursorType.Arrow
            };

            var avCursor = new AvCursor (type);
            _cursorCache[cursor] = avCursor;
            return avCursor;
        }
    }
}
#endif
