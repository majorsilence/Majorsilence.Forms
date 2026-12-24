using System.Collections.ObjectModel;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;

// The part of the design-time surface upstream declares in System.Windows.Forms.Design. In a file of its own because
// tools/CompatSync moves a namespace block whole (compat-rules.json, "relocations").
namespace Majorsilence.Forms.Design
{
    /// <summary>
    /// The service a <see cref="UITypeEditor"/> uses to show its editing UI.
    /// </summary>
    /// <remarks>
    /// WinForms puts this in System.Windows.Forms.Design, which does not exist off Windows, so an
    /// editor that drops down a control could not even be compiled. As with the designers below, this
    /// is the shape rather than a working host: nothing here provides the service, so
    /// GetService returns null at runtime and the editor falls back to its plain value.
    /// </remarks>
    public interface IWindowsFormsEditorService
    {
        /// <summary>Closes a previously opened drop-down control.</summary>
        void CloseDropDown ();

        /// <summary>Shows the given control in a drop-down below the property.</summary>
        void DropDownControl (Control? control);

        /// <summary>Shows the given form as a modal dialog.</summary>
        Majorsilence.Forms.DialogResult ShowDialog (Form dialog);
    }

    /// <summary>Which resize handles a designer offers for its control.</summary>
    [Flags]
    public enum SelectionRules
    {
        /// <summary>No handles.</summary>
        None = 0,
        /// <summary>The control may be moved.</summary>
        Moveable = 0x10000000,
        /// <summary>The control may be resized from its left edge.</summary>
        LeftSizeable = 0x1,
        /// <summary>The control may be resized from its right edge.</summary>
        RightSizeable = 0x2,
        /// <summary>The control may be resized from its top edge.</summary>
        TopSizeable = 0x4,
        /// <summary>The control may be resized from its bottom edge.</summary>
        BottomSizeable = 0x8,
        /// <summary>The control may be resized from any edge.</summary>
        AllSizeable = LeftSizeable | RightSizeable | TopSizeable | BottomSizeable,
        /// <summary>The control is locked in place.</summary>
        Locked = 0x20000000,
        /// <summary>The control is visible on the design surface.</summary>
        Visible = 0x40000000,
    }

    /// <summary>The base designer for a control.</summary>
    public class ControlDesigner : ComponentDesigner
    {
        /// <summary>Gets the control being designed.</summary>
        public virtual Control? Control => Component as Control;

        /// <summary>Gets the behavior service for the design surface hosting this designer.</summary>
        /// <remarks>Null: there is no design surface here. A designer that reaches for it to register
        /// adorners should null-check, exactly as it must upstream before the surface is ready.</remarks>
        protected Majorsilence.Forms.Design.Behavior.BehaviorService? BehaviorService => null;

        /// <summary>Gets which resize handles this control offers.</summary>
        public virtual SelectionRules SelectionRules => SelectionRules.Visible | SelectionRules.Moveable | SelectionRules.AllSizeable;

        /// <summary>Gets whether the designer allows child controls to be dropped onto it.</summary>
        public virtual bool AllowDrop { get; set; }

        /// <summary>Paints the designer's own adornments over the control.</summary>
        protected virtual void OnPaintAdornments (PaintEventArgs pe) { }

        /// <summary>Handles a Windows message routed to the designed control.</summary>
        /// <remarks>Never called: there is no Win32 message pump here (see Control.OnNotifyMessage).</remarks>
        protected virtual void WndProc (ref Message m) { }

        /// <summary>Returns whether the point is inside the designed control for hit-testing purposes.</summary>
        protected virtual bool GetHitTest (Point point) => false;

        /// <summary>Enables or disables the designer's drag handling.</summary>
        protected virtual void EnableDragDrop (bool value) { }

        /// <summary>Gets the snap lines this control offers for aligning its neighbours.</summary>
        /// <remarks>Empty by default. A designer overrides this to publish the baselines of the text
        /// inside its control, which is what lets a label line up with the text in a box beside it.</remarks>
        public virtual System.Collections.IList SnapLines => new List<object> ();

        /// <summary>Called when the pointer enters the designed control on the design surface.</summary>
        /// <remarks>
        /// These five, and the drag pair below, are how a designer tracks the pointer over its own control
        /// without the control itself seeing the input. Never called here: there is no design surface
        /// forwarding input to designers.
        /// </remarks>
        protected virtual void OnMouseEnter () { }

        /// <inheritdoc cref="OnMouseEnter"/>
        protected virtual void OnMouseLeave () { }

        /// <inheritdoc cref="OnMouseEnter"/>
        protected virtual void OnMouseHover () { }

        /// <inheritdoc cref="OnMouseEnter"/>
        protected virtual void OnDragEnter (DragEventArgs de) { }

        /// <inheritdoc cref="OnMouseEnter"/>
        protected virtual void OnDragOver (DragEventArgs de) { }

        /// <inheritdoc cref="OnMouseEnter"/>
        protected virtual void OnDragLeave (EventArgs e) { }

        /// <inheritdoc cref="OnMouseEnter"/>
        protected virtual void OnDragDrop (DragEventArgs de) { }

        /// <summary>Gets the designer of one of the control's internal child controls.</summary>
        /// <remarks>A composite control exposes the designers of the parts a user may select — the panel
        /// inside a group box, say — through this and <see cref="NumberOfInternalControlDesigners"/>.</remarks>
        public virtual ControlDesigner? InternalControlDesigner (int internalControlIndex) => null;

        /// <inheritdoc cref="InternalControlDesigner"/>
        public virtual int NumberOfInternalControlDesigners () => 0;

        /// <summary>Gets whether this control may be parented to the given designer's control.</summary>
        public virtual bool CanBeParentedTo (IDesigner parentDesigner) => true;

        /// <summary>Gets or sets whether the designer hides resize handles that would not fit.</summary>
        /// <remarks>
        /// Set in <c>Initialize</c> by nearly every control designer, which is why it is the single most
        /// common design-time member a themed control library touches. Stored only: the handles it governs
        /// are drawn by the design surface, and there is none here.
        /// </remarks>
        public bool AutoResizeHandles { get; set; }

        /// <summary>Lets one of the control's internal children be designed in its own right.</summary>
        /// <remarks>
        /// A composite control calls this for each part a user should be able to drop controls into -- the
        /// panel inside a group box, the two halves of a split container. Returns false: enabling design
        /// mode requires a design surface to enable it on, and a caller that checks the result correctly
        /// concludes the child is not designable.
        /// </remarks>
        protected bool EnableDesignMode (Control? child, string name) => false;
    }

    /// <summary>A designer for a control that can contain other controls.</summary>
    public class ParentControlDesigner : ControlDesigner
    {
        /// <summary>Gets or sets whether the designer draws a grid on its surface.</summary>
        public virtual bool DrawGrid { get; set; }

        /// <summary>Gets the grid spacing used when snapping child controls.</summary>
        protected virtual Size GridSize { get; set; } = new Size (8, 8);

        /// <summary>Gets whether the given control may be dropped into this container.</summary>
        /// <remarks>A container that only accepts particular children — a docking area that takes pages,
        /// say — overrides this to refuse the rest.</remarks>
        public virtual bool CanParent (Control control) => true;

        /// <inheritdoc cref="CanParent(Control)"/>
        public virtual bool CanParent (ControlDesigner controlDesigner) => true;

        /// <summary>Adds snap lines for the container's padding edges to the given list.</summary>
        /// <remarks>
        /// A container designer overrides <see cref="ControlDesigner.SnapLines"/>, calls this to get the
        /// four padding edges, then adds its own. The list is created when the caller passes null -- which
        /// is how the overrides upstream are written -- so a derived designer can chain into it safely.
        /// There is no design surface to consume the lines; what matters is that the list comes back usable.
        /// </remarks>
        protected void AddPaddingSnapLines (ref System.Collections.ArrayList? snapLines)
            => snapLines ??= new System.Collections.ArrayList ();
    }

    /// <summary>A designer for a control that scrolls its contents.</summary>
    public class ScrollableControlDesigner : ParentControlDesigner
    {
    }

    /// <summary>Edits a folder-path property by browsing for a folder.</summary>
    public class FolderNameEditor : UITypeEditor
    {
        /// <inheritdoc/>
        public override UITypeEditorEditStyle GetEditStyle () => UITypeEditorEditStyle.Modal;

        /// <summary>Configures the browser before it is shown.</summary>
        /// <remarks>A derived editor overrides this to set the description and starting folder.</remarks>
        protected virtual void InitializeDialog (FolderBrowser folderBrowser) { }

        /// <summary>Where the folder browser starts from.</summary>
        public enum FolderBrowserFolder
        {
            /// <summary>The user's desktop.</summary>
            Desktop = 0,
            /// <summary>The user's favourites.</summary>
            Favorites = 6,
            /// <summary>My Computer.</summary>
            MyComputer = 17,
            /// <summary>My Documents.</summary>
            MyDocuments = 5,
            /// <summary>My Pictures.</summary>
            MyPictures = 39,
            /// <summary>The network neighbourhood.</summary>
            NetAndDialUpConnections = 49,
            /// <summary>The network's root.</summary>
            NetworkNeighborhood = 18,
            /// <summary>The printers folder.</summary>
            Printers = 4,
            /// <summary>The recently-used list.</summary>
            Recent = 8,
            /// <summary>The Send To menu.</summary>
            SendTo = 9,
            /// <summary>The start menu.</summary>
            StartMenu = 11,
            /// <summary>The templates folder.</summary>
            Templates = 21,
        }

        /// <summary>How the folder browser presents itself.</summary>
        [Flags]
        public enum FolderBrowserStyles
        {
            /// <summary>The default browser.</summary>
            BrowseForComputer = 0x1000,
            /// <summary>Browse for everything, not only folders.</summary>
            BrowseForEverything = 0x4000,
            /// <summary>Browse for a printer.</summary>
            BrowseForPrinter = 0x2000,
            /// <summary>Only folders in the file system may be chosen.</summary>
            RestrictToFilesystem = 0x0001,
            /// <summary>Only folders below the starting folder may be chosen.</summary>
            RestrictToSubfolders = 0x0008,
            /// <summary>Show a text box for typing a path.</summary>
            ShowTextBox = 0x0010,
        }

        /// <summary>The folder browser a <see cref="FolderNameEditor"/> shows.</summary>
        /// <remarks>Backed by <see cref="FolderBrowserDialog"/> when shown, so the properties a derived
        /// editor sets in <see cref="InitializeDialog"/> are the ones the user sees.</remarks>
        public class FolderBrowser : Component
        {
            /// <summary>Gets or sets the prompt shown above the folder list.</summary>
            public string Description { get; set; } = string.Empty;

            /// <summary>Gets the folder the user chose.</summary>
            public string DirectoryPath { get; private set; } = string.Empty;

            /// <summary>Gets or sets the folder the browser starts from.</summary>
            public FolderBrowserFolder StartLocation { get; set; } = FolderBrowserFolder.Desktop;

            /// <summary>Gets or sets how the browser presents itself.</summary>
            public FolderBrowserStyles Style { get; set; } = FolderBrowserStyles.RestrictToFilesystem;

            /// <summary>Shows the browser.</summary>
            public Majorsilence.Forms.DialogResult ShowDialog ()
            {
                using var dialog = new FolderBrowserDialog { Description = Description };
                var result = dialog.ShowDialog ();

                if (result == Majorsilence.Forms.DialogResult.OK)
                    DirectoryPath = dialog.SelectedPath;

                return result;
            }

            /// <summary>Shows the browser without blocking the caller.</summary>
            public async System.Threading.Tasks.Task<Majorsilence.Forms.DialogResult> ShowDialogAsync ()
            {
                using var dialog = new FolderBrowserDialog { Description = Description };
                var result = await dialog.ShowDialogAsync ().ConfigureAwait (true);

                if (result == Majorsilence.Forms.DialogResult.OK)
                    DirectoryPath = dialog.SelectedPath;

                return result;
            }
        }
    }
}
