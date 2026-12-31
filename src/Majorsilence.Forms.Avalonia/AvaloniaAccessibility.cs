using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Threading;
using Majorsilence.Forms.Automation;

using AvRect = Avalonia.Rect;
using AvControl = Avalonia.Controls.Control;
using AvPanel = Avalonia.Controls.Panel;

namespace Majorsilence.Forms
{
    // Screen readers. Avalonia bridges its automation peers to each desktop's accessibility API (UI Automation on
    // Windows, NSAccessibility on macOS, AT-SPI on Linux), but a Majorsilence.Forms window is one Avalonia control with
    // the whole interface painted on it. These peers stand for the controls inside it: they are read from the same
    // automation tree that tests and the browser's accessibility DOM use, and are all managed code, so they work under
    // Native AOT. Nothing here runs until an assistive technology asks a window for its peer.

    /// <summary>The peers of one window's controls, kept in step with what is painted.</summary>
    internal sealed class FormsAccessibilityTree : IDisposable
    {
        private readonly Func<AutomationElement> build;
        private readonly WindowBase window;
        private readonly AvControl owner;
        private readonly AvPanel panel;
        private DispatcherTimer? timer;
        private AutomationElement? root;
        private bool disposed;

        // The panel is where the owner keeps real controls hosted in the interface, and now the focus stand-ins.
        internal FormsAccessibilityTree (WindowBase window, AutomationPeer host, AvControl owner, AvPanel panel)
        {
            this.window = window;
            this.owner = owner;
            this.panel = panel;
            Host = host;
            build = () => AutomationProvider.BuildTree (window);
            Announcer = new FormsAnnouncerPeer (host);
            Resume ();
        }

        /// <summary>Follows the window again after <see cref="Dispose"/>, as when a presenter is put back on screen.</summary>
        internal void Resume ()
        {
            Dispose ();
            disposed = false;
            root = null;
            WindowBase.FrameRendered += OnFrameRendered;
            LiveAnnouncer.Announced += OnAnnounced;
        }

        /// <summary>The peer the controls' peers hang from.</summary>
        internal AutomationPeer Host { get; }

        /// <summary>Says what controls ask to have said.</summary>
        internal FormsAnnouncerPeer Announcer { get; }

        /// <summary>The peers of the window's top-level controls.</summary>
        internal List<FormsElementPeer> Children { get; } = [];

        /// <summary>The peer of the control with the keyboard focus, or null.</summary>
        internal FormsElementPeer? Focused { get; private set; }

        /// <summary>Reads the window afresh, unless that has been done and nothing has been painted since.</summary>
        internal IReadOnlyList<FormsElementPeer> Read ()
        {
            if (root is null)
                Sync ();

            return Children;
        }

        /// <summary>Brings the peers up to what the window shows now, raising events for what changed.</summary>
        internal bool Sync ()
        {
            if (disposed)
                return false;

            root = build ();
            var changed = FormsElementPeer.Merge (this, Host, Children, root.Children);

            Focused = FindFocused (Children);
            MoveFocus ();

            return changed;
        }

        /// <summary>Peers of the real controls hosted among the painted ones.</summary>
        internal IEnumerable<AutomationPeer> Hosted ()
            => panel.Children.Where (c => c is not FocusStandIn and not Avalonia.Controls.Image).Select (ControlAutomationPeer.CreatePeerForElement);

        // Avalonia tells a screen reader that the focus moved, and where to, only by way of its own focused control. The
        // painted control with the focus is therefore given an invisible control of its own to hold Avalonia's: keys and
        // composed text bubble up from it to the window as before. A real hosted control's focus is left alone.
        private void MoveFocus (bool asked = false)
        {
            if (Focused is null || Avalonia.Controls.TopLevel.GetTopLevel (owner)?.FocusManager is not { } manager)
                return;

            var now = manager.GetFocusedElement ();

            // Another presenter's stand-in is that presenter's focus, not this one's to take.
            var mine = now is null || ReferenceEquals (now, owner) || now is Avalonia.Controls.TopLevel
                || (now is FocusStandIn other && ReferenceEquals (other.Parent, panel));

            if (!asked && !mine)
                return;

            var standIn = Focused.StandIn ??= new FocusStandIn (Focused);

            if (ReferenceEquals (now, standIn))
                return;

            if (standIn.Parent is null)
                panel.Children.Add (standIn);

            standIn.Focus ();
        }

        /// <summary>A screen reader asked for the focus: it is moved even from a hosted control.</summary>
        internal void TakeFocus ()
        {
            Sync ();
            MoveFocus (asked: true);
        }

        /// <summary>The window, or the presenter's surface, whose controls these are.</summary>
        internal WindowBase Window => window;

        // The scene's coordinates are not Avalonia's where the interface is scaled, nor the window's where a presenter
        // is placed inside it.
        internal AvRect InTopLevel (System.Drawing.Rectangle bounds)
        {
            var scale = Application.UiScale;
            var scaled = new AvRect (bounds.X * scale, bounds.Y * scale, bounds.Width * scale, bounds.Height * scale);
            var top = Avalonia.Controls.TopLevel.GetTopLevel (owner);
            var origin = top is null ? null : Avalonia.VisualExtensions.TranslatePoint (owner, default, top);

            return origin is { } at ? scaled.Translate (new Avalonia.Vector (at.X, at.Y)) : scaled;
        }

        /// <summary>Takes away the stand-ins of peers that are gone.</summary>
        internal void Forget (FormsElementPeer peer)
        {
            foreach (var kid in peer.Kids)
                Forget (kid);

            if (peer.StandIn is { } standIn) {
                var held = standIn.IsFocused;
                panel.Children.Remove (standIn);

                if (held)
                    owner.Focus ();
            }
        }

        // The deepest control with the focus: a panel that contains it is not what the user is on.
        private static FormsElementPeer? FindFocused (IEnumerable<FormsElementPeer> peers)
        {
            foreach (var peer in peers) {
                if (FindFocused (peer.Kids) is { } inner)
                    return inner;

                if (peer.Element.Focused)
                    return peer;
            }

            return null;
        }

        private void OnFrameRendered (WindowBase rendered)
        {
            if (ReferenceEquals (rendered, window))
                Request ();
        }

        // A burst of frames, as when typing or scrolling, is one read.
        private void Request ()
        {
            if (disposed)
                return;

            if (timer is null) {
                timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds (100) };
                timer.Tick += (_, _) => {
                    timer.Stop ();

                    if (Sync ())
                        (Host as FormsAutomationHost)?.ChildrenWereChanged ();
                };
            }

            if (!timer.IsEnabled)
                timer.Start ();
        }

        private void OnAnnounced (AriaAnnouncement announcement) => Announcer.Say (announcement.Text, announcement.Assertive);

        public void Dispose ()
        {
            disposed = true;
            timer?.Stop ();
            timer = null;
            WindowBase.FrameRendered -= OnFrameRendered;
            LiveAnnouncer.Announced -= OnAnnounced;
        }
    }

    /// <summary>A host peer that can be told its children are not what they were.</summary>
    internal interface FormsAutomationHost
    {
        void ChildrenWereChanged ();
    }

    /// <summary>The peer of a window that holds a Majorsilence.Forms interface.</summary>
    // The tree is what holds the events: it is disposed when the window closes or the presenter leaves the screen.
    [System.Diagnostics.CodeAnalysis.SuppressMessage ("Design", "CA1001", Justification = "Disposed with the view")]
    internal sealed class FormsWindowAutomationPeer : WindowAutomationPeer, FormsAutomationHost
    {
        private readonly FormsAccessibilityTree tree;

        internal FormsWindowAutomationPeer (Avalonia.Controls.Window host, WindowBase window, AvPanel panel) : base (host)
        {
            tree = new FormsAccessibilityTree (window, this, host, panel);
            host.Closed += (_, _) => tree.Dispose ();
        }

        protected override IReadOnlyList<AutomationPeer> GetChildrenCore () => [.. tree.Read (), tree.Announcer, .. tree.Hosted ()];

        public void ChildrenWereChanged () => InvalidateChildren ();
    }

    /// <summary>The peer of a <see cref="MajorsilenceFormsPresenter"/> placed inside an Avalonia application's own window.</summary>
    // The tree is what holds the events: it is disposed when the window closes or the presenter leaves the screen.
    [System.Diagnostics.CodeAnalysis.SuppressMessage ("Design", "CA1001", Justification = "Disposed with the view")]
    internal sealed class FormsPresenterAutomationPeer : ControlAutomationPeer, FormsAutomationHost
    {
        private readonly FormsAccessibilityTree tree;

        internal FormsPresenterAutomationPeer (AvPanel presenter, WindowBase window) : base (presenter)
        {
            tree = new FormsAccessibilityTree (window, this, presenter, presenter);
            presenter.AttachedToVisualTree += (_, _) => tree.Resume ();
            presenter.DetachedFromVisualTree += (_, _) => tree.Dispose ();
        }

        protected override IReadOnlyList<AutomationPeer> GetChildrenCore () => [.. tree.Read (), tree.Announcer, .. tree.Hosted ()];

        protected override AutomationControlType GetAutomationControlTypeCore () => AutomationControlType.Group;

        public void ChildrenWereChanged () => InvalidateChildren ();
    }

    /// <summary>Holds Avalonia's focus for a painted control: nothing to see, and its peer is that control's.</summary>
    internal sealed class FocusStandIn : AvControl
    {
        private readonly FormsElementPeer peer;

        internal FocusStandIn (FormsElementPeer peer)
        {
            this.peer = peer;
            Focusable = true;
            IsTabStop = false;
            FocusAdorner = null;
            IsHitTestVisible = false;
        }

        protected override AutomationPeer OnCreateAutomationPeer () => peer;
    }

    /// <summary>The peer of one painted control, or of one item a control paints.</summary>
    internal class FormsElementPeer : AutomationPeer
    {
        private readonly AutomationPeer parent;

        protected FormsElementPeer (FormsAccessibilityTree tree, AutomationPeer parent, AutomationElement element)
        {
            Tree = tree;
            this.parent = parent;
            Element = element;
            Merge (tree, this, Kids, element.Children);
        }

        protected FormsAccessibilityTree Tree { get; }

        /// <summary>The control as last read.</summary>
        internal AutomationElement Element { get; private set; }

        internal List<FormsElementPeer> Kids { get; } = [];

        internal FocusStandIn? StandIn { get; set; }

        internal static FormsElementPeer Create (FormsAccessibilityTree tree, AutomationPeer parent, AutomationElement element) => element.Role switch {
            "checkbox" or "radio" => new FormsTogglePeer (tree, parent, element),
            "button" or "menuitem" or "link" or "columnheader" => new FormsInvokePeer (tree, parent, element),
            "listitem" or "row" or "pagetab" or "tabitem" => new FormsSelectablePeer (tree, parent, element),
            _ when element.Value is not null => new FormsValuePeer (tree, parent, element),
            _ => new FormsElementPeer (tree, parent, element),
        };

        // Keeps the peer of a control for as long as the control lives: a screen reader remembers peers, and one made
        // anew would read as another control. Returns whether the children are no longer the same ones.
        internal static bool Merge (FormsAccessibilityTree tree, AutomationPeer parent, List<FormsElementPeer> peers, IReadOnlyList<AutomationElement> elements)
        {
            var old = new Dictionary<(object, string), Queue<FormsElementPeer>> ();

            foreach (var peer in peers) {
                var key = (peer.Element.Source, peer.Element.Role);

                if (!old.TryGetValue (key, out var queue))
                    old[key] = queue = new ();

                queue.Enqueue (peer);
            }

            var now = new List<FormsElementPeer> (elements.Count);

            foreach (var element in elements) {
                if (old.TryGetValue ((element.Source, element.Role), out var queue) && queue.Count > 0) {
                    var peer = queue.Dequeue ();
                    peer.Update (element);
                    now.Add (peer);
                } else {
                    now.Add (Create (tree, parent, element));
                }
            }

            var changed = !peers.SequenceEqual (now);

            foreach (var queue in old.Values)
                foreach (var gone in queue)
                    tree.Forget (gone);

            peers.Clear ();
            peers.AddRange (now);
            return changed;
        }

        private void Update (AutomationElement element)
        {
            var was = Element;
            Element = element;

            if (was.Name != element.Name)
                RaisePropertyChangedEvent (AutomationElementIdentifiers.NameProperty, was.Name, element.Name);

            Changed (was);

            if (Merge (Tree, this, Kids, element.Children))
                RaiseChildrenChangedEvent ();
        }

        // What a kind of peer reports beyond its name.
        protected virtual void Changed (AutomationElement was) { }

        private static AutomationControlType TypeOf (string role) => role switch {
            "button" => AutomationControlType.Button,
            "checkbox" => AutomationControlType.CheckBox,
            "radio" => AutomationControlType.RadioButton,
            "textbox" => AutomationControlType.Edit,
            "combobox" => AutomationControlType.ComboBox,
            "list" => AutomationControlType.List,
            "listitem" => AutomationControlType.ListItem,
            "label" or "statictext" => AutomationControlType.Text,
            "tablist" => AutomationControlType.Tab,
            "pagetab" or "tabitem" or "tabpage" => AutomationControlType.TabItem,
            "progressbar" => AutomationControlType.ProgressBar,
            "scrollbar" => AutomationControlType.ScrollBar,
            "menubar" or "menustrip" => AutomationControlType.Menu,
            "menuitem" => AutomationControlType.MenuItem,
            "toolbar" or "toolstrip" => AutomationControlType.ToolBar,
            "separator" => AutomationControlType.Separator,
            "document" => AutomationControlType.Document,
            "link" or "linklabel" => AutomationControlType.Hyperlink,
            "row" => AutomationControlType.DataItem,
            "cell" => AutomationControlType.Custom,
            "columnheader" => AutomationControlType.HeaderItem,
            "trackbar" or "slider" => AutomationControlType.Slider,
            "datagridview" or "table" => AutomationControlType.DataGrid,
            "treeview" => AutomationControlType.Tree,
            _ => AutomationControlType.Group,
        };

        protected override AutomationControlType GetAutomationControlTypeCore () => TypeOf (Element.Role);

        // A separator has no name to speak; the tree's is its class's.
        protected override string GetNameCore () => Element.Role == "separator" ? string.Empty : Element.Name;

        // Empty for a separator, as its class name is: a bridge reads those where there is no name.
        protected override string GetAutomationIdCore () => Element.Role == "separator" ? string.Empty : Element.AutomationId;

        protected override string GetClassNameCore () => Element.Role == "separator" ? string.Empty : Element.ControlType;

        protected override string? GetHelpTextCore () => Element.HelpText;

        protected override AvRect GetBoundingRectangleCore () => Tree.InTopLevel (Element.Bounds);

        protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore () => Kids;

        protected override AutomationPeer? GetParentCore () => parent;

        protected override AutomationPeer? GetLabeledByCore () => null;

        protected override string? GetAcceleratorKeyCore () => null;

        protected override string? GetAccessKeyCore () => null;

        protected override bool HasKeyboardFocusCore () => ReferenceEquals (Tree.Focused, this);

        protected override bool IsContentElementCore () => true;

        protected override bool IsControlElementCore () => true;

        protected override bool IsEnabledCore () => Element.Enabled;

        protected override bool IsKeyboardFocusableCore () => Element.Source is Control { CanSelect: true };

        protected override bool IsPasswordCore () => Element.Source is TextBox box && (box.PasswordChar != '\0' || box.UseSystemPasswordChar);

        protected override void SetFocusCore ()
        {
            if (Element.Source is Control control && control.Focus ())
                Tree.TakeFocus ();
        }

        protected override void BringIntoViewCore () { }

        protected override bool ShowContextMenuCore () => false;

        protected override bool TrySetParent (AutomationPeer? newParent) => false;

        // What a click on it does. Items a control paints (rows, list entries, headers) have only the click.
        protected void Activate ()
        {
            EnsureEnabled ();

            switch (Element.Source) {
                case Button button:
                    button.PerformClick ();
                    break;
                case ToolStripItem item:
                    item.PerformClick ();
                    break;
                default:
                    new AutomationSession (Tree.Window).Click (Element);
                    break;
            }
        }
    }

    internal sealed class FormsInvokePeer (FormsAccessibilityTree tree, AutomationPeer parent, AutomationElement element)
        : FormsElementPeer (tree, parent, element), IInvokeProvider
    {
        public void Invoke () => Activate ();
    }

    internal sealed class FormsTogglePeer (FormsAccessibilityTree tree, AutomationPeer parent, AutomationElement element)
        : FormsElementPeer (tree, parent, element), IToggleProvider
    {
        // The tree's value is true or false only; a three-state box has to be asked.
        private ToggleState last = StateOf (element);

        public ToggleState ToggleState => StateOf (Element);

        public void Toggle () => Activate ();

        private static ToggleState StateOf (AutomationElement e) => e.Source switch {
            CheckBox { CheckState: CheckState.Indeterminate } => ToggleState.Indeterminate,
            _ => e.Value == "true" ? ToggleState.On : ToggleState.Off,
        };

        protected override void Changed (AutomationElement was)
        {
            var (before, now) = (last, ToggleState);
            last = now;

            if (before != now)
                RaisePropertyChangedEvent (TogglePatternIdentifiers.ToggleStateProperty, before, now);
        }
    }

    internal sealed class FormsValuePeer (FormsAccessibilityTree tree, AutomationPeer parent, AutomationElement element)
        : FormsElementPeer (tree, parent, element), IValueProvider
    {
        public bool IsReadOnly => Element.Source is not (TextBox { ReadOnly: false } or ComboBox);

        // A password is not given away.
        public string? Value => IsPassword () ? new string ('\u2022', Element.Value?.Length ?? 0) : Element.Value;

        public void SetValue (string? value)
        {
            EnsureEnabled ();

            if (IsReadOnly)
                throw new InvalidOperationException ("The value cannot be changed.");

            if (Element.Source is TextBox box)
                box.Text = value ?? string.Empty;
            else if (Element.Source is ComboBox combo)
                combo.Text = value ?? string.Empty;
        }

        protected override void Changed (AutomationElement was)
        {
            if (was.Value != Element.Value && !IsPassword ())
                RaisePropertyChangedEvent (ValuePatternIdentifiers.ValueProperty, was.Value, Element.Value);
        }
    }

    internal sealed class FormsSelectablePeer (FormsAccessibilityTree tree, AutomationPeer parent, AutomationElement element)
        : FormsElementPeer (tree, parent, element), ISelectionItemProvider
    {
        public bool IsSelected => SelectedIn (Element);

        public ISelectionProvider? SelectionContainer => null;

        public void Select () => AddToSelection ();

        // A second click unselects in some lists, so what is selected is left alone.
        public void AddToSelection ()
        {
            if (!IsSelected)
                Activate ();
        }

        public void RemoveFromSelection () { }

        private static bool SelectedIn (AutomationElement e) => e.State.TryGetValue ("selected", out var selected) && selected == "true";

        protected override void Changed (AutomationElement was)
        {
            if (SelectedIn (was) != IsSelected)
                RaisePropertyChangedEvent (SelectionItemPatternIdentifiers.IsSelectedProperty, SelectedIn (was), IsSelected);
        }
    }

    /// <summary>A live region with nothing to show: what a control announces becomes its name, which is then spoken.</summary>
    internal sealed class FormsAnnouncerPeer (AutomationPeer parent) : AutomationPeer
    {
        private string text = string.Empty;
        private bool assertive;

        internal void Say (string words, bool now)
        {
            var was = text;
            (text, assertive) = (words, now);
            RaisePropertyChangedEvent (AutomationElementIdentifiers.NameProperty, was, words);
        }

        protected override AutomationControlType GetAutomationControlTypeCore () => AutomationControlType.Text;

        protected override Avalonia.Automation.AutomationLiveSetting GetLiveSettingCore ()
            => assertive ? Avalonia.Automation.AutomationLiveSetting.Assertive : Avalonia.Automation.AutomationLiveSetting.Polite;

        protected override string GetNameCore () => text;

        protected override string? GetAutomationIdCore () => "announcements";

        protected override string GetClassNameCore () => "Announcer";

        protected override AvRect GetBoundingRectangleCore () => default;

        protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore () => [];

        protected override AutomationPeer? GetParentCore () => parent;

        protected override AutomationPeer? GetLabeledByCore () => null;

        protected override string? GetAcceleratorKeyCore () => null;

        protected override string? GetAccessKeyCore () => null;

        protected override bool HasKeyboardFocusCore () => false;

        protected override bool IsContentElementCore () => true;

        protected override bool IsControlElementCore () => true;

        protected override bool IsEnabledCore () => true;

        protected override bool IsKeyboardFocusableCore () => false;

        protected override void SetFocusCore () { }

        protected override void BringIntoViewCore () { }

        protected override bool ShowContextMenuCore () => false;

        protected override bool TrySetParent (AutomationPeer? newParent) => false;
    }
}
