using System.Drawing;
using Majorsilence.Forms.Renderers;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a popup dialog used to inform the user of a message.
    /// </summary>
    public class MessageBoxForm : Form
    {
        private readonly Label label;
        private readonly Panel button_panel;
        private readonly IconBox icon_box;

        // The glyph band at the message's leading edge (W6 mechanisms): a MessageBoxIcon draws one of
        // the standard message glyphs there; None hides the band.
        private sealed class IconBox : Control
        {
            internal MessageGlyph? Glyph { get; set; }

            protected override void OnPaint (PaintEventArgs e)
            {
                base.OnPaint (e);
                using var device = e.DeviceSpace ();   // laid out in device pixels (EVT-37)

                if (Glyph is { } glyph) {
                    var size = LogicalToDeviceUnits (32);
                    MessageGlyphs.Draw (e.Render, glyph, new Rectangle (LogicalToDeviceUnits (IconLeft), LogicalToDeviceUnits (MessageMargin), size, size));
                }
            }
        }

        /// <summary>The glyph the dialog shows, or null for <see cref="MessageBoxIcon.None"/>.</summary>
        internal MessageGlyph? Glyph => icon_box.Glyph;

        /// <summary>The label that shows the message, which the browser's accessibility DOM points
        /// <c>aria-describedby</c> at.</summary>
        internal Label MessageLabel => label;

        /// <summary>
        /// Initializes a new instance of the MessageBoxForm class.
        /// </summary>
        public MessageBoxForm ()
        {
            StartPosition = FormStartPosition.CenterParent;
            AllowMinimize = false;
            AllowMaximize = false;

            // A Label, not a read-only TextBox: a TextBox has no word wrap, so it laid the message out
            // as one long line and scrolled to the end of it, cutting off the *start* of the sentence
            // ("...t find mplayer" instead of "Cannot find mplayer"). A multiline Label wraps.
            // Laid out as upstream's (the system message box): the message on a window-coloured area,
            // centred against the glyph, above a control-coloured band holding the buttons at its right.
            label = Controls.Add (new Label {
                Dock = DockStyle.Fill,
                Multiline = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding (TextMarginNoIcon, MessageMargin, TextMarginRight, MessageMargin)
            });

            label.Style.BackgroundColor = Theme.ControlLowColor;
            label.Style.Border.Width = 0;

            icon_box = Controls.Add (new IconBox { Dock = DockStyle.Left, Width = IconBandWidth, Visible = false });
            icon_box.Style.BackgroundColor = Theme.ControlLowColor;

            button_panel = Controls.Add (new Panel {
                Dock = DockStyle.Bottom,
                Height = ButtonBandHeight
            });

            AddButtons (MessageBoxButtons.OK);

            // Re-place whenever the panel itself is resized. The form's own resize is too early: the
            // docked panel has not been given its final width by then.
            button_panel.SizeChanged += (_, _) => PlaceButtons ();

            // How much of the width a scroll bar leaves is known only once the label is laid out, and its height follows from that.
            label.SizeChanged += (_, _) => {
                if (scroller is not null && label.Width > label.Padding.Horizontal)
                    label.Height = label.GetPreferredSize (new Size (label.Width - label.Padding.Horizontal, 0)).Height;
            };
        }

        /// <summary>
        /// Initializes a new instance of the MessageBoxForm class with the specified title, message, and buttons.
        /// </summary>
        public MessageBoxForm (string title, string message, MessageBoxButtons buttons = MessageBoxButtons.OK) : this ()
        {
            Text = title;
            label.Text = message;
            AddButtons (buttons);
            CalculateDialogSize ();
        }

        /// <summary>
        /// Initializes a new instance with the icon, default button and options a <see cref="MessageBox"/>
        /// call names (W6 mechanisms): the glyph is drawn beside the message, Enter presses the default
        /// button (which starts focused), <see cref="MessageBoxOptions.RightAlign"/> right-aligns the
        /// message and <see cref="MessageBoxOptions.RtlReading"/> lays the dialog out right to left.
        /// </summary>
        public MessageBoxForm (string title, string message, MessageBoxButtons buttons, MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton, MessageBoxOptions options) : this (title, message, buttons)
        {
            icon_box.Glyph = MessageGlyphs.For (icon);
            icon_box.Visible = icon_box.Glyph is not null;
            label.Padding = new Padding (icon_box.Visible ? 0 : TextMarginNoIcon, MessageMargin, TextMarginRight, MessageMargin);
            CalculateDialogSize ();   // the glyph band widens the dialog

            if ((options & MessageBoxOptions.RightAlign) != 0)
                label.TextAlign = ContentAlignment.MiddleRight;

            if ((options & MessageBoxOptions.RtlReading) != 0)
                RightToLeft = RightToLeft.Yes;

            var buttons_in_order = button_panel.Controls.GetAllControls ().OfType<Button> ().ToList ();
            var index = defaultButton switch {
                MessageBoxDefaultButton.Button2 => 1,
                MessageBoxDefaultButton.Button3 => 2,
                _ => 0,
            };

            // Upstream falls back to the first button when the set has no button at that position.
            var default_button = index < buttons_in_order.Count ? buttons_in_order[index] : buttons_in_order.FirstOrDefault ();

            if (default_button is not null) {
                AcceptButton = default_button;
                Shown += (_, _) => default_button.Select ();
            }
        }

        /// <summary>The buttons each <see cref="MessageBoxButtons"/> set shows, in left-to-right order.</summary>
        /// <remarks>
        /// Four of the seven sets used to fall through to a lone OK button that returned
        /// <see cref="DialogResult.OK"/>: <c>YesNoCancel</c>, <c>AbortRetryIgnore</c>,
        /// <c>RetryCancel</c> and <c>CancelTryContinue</c>. A "Save changes? Yes / No / Cancel" prompt
        /// therefore offered one button and told the caller Yes — silently taking the destructive
        /// branch of a three-way decision. That is why this is a table rather than a switch: a set
        /// nobody wrote a case for is now a compile-time hole, not a wrong answer at runtime.
        /// </remarks>
        private static (string Text, DialogResult Result)[] ButtonsFor (MessageBoxButtons buttons) => buttons switch {
            MessageBoxButtons.OK => [("OK", DialogResult.OK)],
            MessageBoxButtons.OKCancel => [("OK", DialogResult.OK), ("Cancel", DialogResult.Cancel)],
            MessageBoxButtons.AbortRetryIgnore =>
                [("Abort", DialogResult.Abort), ("Retry", DialogResult.Retry), ("Ignore", DialogResult.Ignore)],
            MessageBoxButtons.YesNoCancel =>
                [("Yes", DialogResult.Yes), ("No", DialogResult.No), ("Cancel", DialogResult.Cancel)],
            MessageBoxButtons.YesNo => [("Yes", DialogResult.Yes), ("No", DialogResult.No)],
            MessageBoxButtons.RetryCancel => [("Retry", DialogResult.Retry), ("Cancel", DialogResult.Cancel)],
            MessageBoxButtons.CancelTryContinue =>
                [("Cancel", DialogResult.Cancel), ("Try Again", DialogResult.TryAgain), ("Continue", DialogResult.Continue)],
            _ => [("OK", DialogResult.OK)],
        };

        private void AddButtons (MessageBoxButtons buttons)
        {
            button_panel.Controls.Clear ();

            // Added in reading order; PlaceButtons lays them out left to right in collection order, so
            // the collection order is the visual order. The previous hand-written cases added the
            // secondary button first, which put No before Yes and Cancel before OK.
            var left = ButtonMargin;

            foreach (var (text, result) in ButtonsFor (buttons)) {
                var button = button_panel.Controls.Add (new Button {
                    Text = text, Width = ButtonWidth, Height = ButtonHeight, Top = (ButtonBandHeight - ButtonHeight) / 2, Left = left
                });
                button.Click += (_, _) => DialogResult = result;
                left += ButtonWidth + ButtonGap;
            }
        }

        // The widest the message runs before it wraps, and the tallest the dialog grows.
        private const int MaxTextWidth = 560;

        // MaxTextWidth, or less on a screen narrower than the dialog would be (a phone): see FitWithin.
        private int max_text_width = MaxTextWidth;
        private const int MaxClientHeight = 700;

        // MaxClientHeight, or less on a screen shorter than that.
        private int max_client_height = MaxClientHeight;

        // Holds the label when the message is taller than the dialog may be, so the rest can be scrolled to.
        private Panel? scroller;

        // Upstream's metrics, measured from the system message box at 96 DPI: the 32px glyph sits 21px
        // in and 23px down, the text starts 9px past it and is centred on it, and the 42px band holds
        // 75x23 buttons 15px in from the right edge.
        private const int MessageMargin = 23;
        private const int IconLeft = 21;
        private const int IconBandWidth = IconLeft + 32 + 9;
        private const int TextMarginNoIcon = IconLeft;
        private const int TextMarginRight = 30;
        private const int ButtonBandHeight = 42;
        private const int ButtonWidth = 75;
        private const int ButtonHeight = 23;
        private const int ButtonGap = 6;
        private const int ButtonMargin = 15;

        /// <summary>
        /// Wraps the message narrower when the owner's screen cannot hold the usual width -- a phone, about 400
        /// units across, against the 560 the text otherwise runs to -- so the dialog and its buttons stay on it. A message
        /// too tall for the screen scrolls.
        /// </summary>
        internal void FitWithin (Form? owner)
        {
            // Without an owner the box centres on the screen under the pointer (CenterToScreen), so it fits that one;
            // any open form converts units, as they share the screen's scale.
            var reference = owner ?? Application.OpenForms.OfType<Form> ().FirstOrDefault (f => f is not MessageBoxForm && f.Visible);
            var screen = owner is not null ? Screen.FromControl (owner) : Screen.FromPoint (Cursor.Position) ?? Screen.PrimaryScreen;
            if (reference is null || screen is null)
                return;
            // The working area is in device pixels; the dialog lays out in logical units.
            var room = reference.DeviceToLogicalUnits (screen.WorkingArea.Width) - 2 * ScreenMargin - (icon_box.Visible ? icon_box.Width : 0);
            var fitted = Math.Max (MinTextWidth, Math.Min (MaxTextWidth, room));   // no Math.Clamp on netstandard2.0
            var tall = reference.DeviceToLogicalUnits (screen.WorkingArea.Height) - 2 * ScreenMargin - (Height - ClientSize.Height);
            var fitted_height = Math.Max (MinClientHeight, Math.Min (MaxClientHeight, tall));
            if (fitted == max_text_width && fitted_height == max_client_height)
                return;
            max_text_width = fitted;
            max_client_height = fitted_height;
            CalculateDialogSize ();
        }

        // Here as well as in MessageBox.Show, for a box an application makes and shows itself, and for a phone being turned.
        internal override void SetWindowStartupLocation (WindowBase? owner = null)
        {
            FitWithin (owner as Form);
            base.SetWindowStartupLocation (owner);
        }

        // Room kept between the dialog and the screen's edges, and the narrowest the text is wrapped to.
        private const int ScreenMargin = 12;
        private const int MinTextWidth = 160;
        private const int MinClientHeight = 120;

        // Sizes the dialog to its message, as upstream's message box does: the text's own width up to a
        // wrapping limit, its wrapped height, and never narrower than the button row. A fixed 400x200
        // (stepped up by line count) left a one-line error floating in empty space, and still cut off
        // a long line that had no newlines in it.
        private void CalculateDialogSize ()
        {
            var icon_width = icon_box.Visible ? icon_box.Width : 0;
            var text = label.GetPreferredSize (new Size (max_text_width - label.Padding.Horizontal, 0));

            var buttons = button_panel.Controls.GetAllControls ().OfType<Button> ().ToList ();
            var buttons_width = buttons.Sum (b => b.Width + ButtonGap) - ButtonGap + 2 * ButtonMargin;

            // The glyph is 32px with a margin above and below it, so the area is at least that tall
            // whatever the text's height; the label's padding already holds the text's own margins.
            var width = Math.Max (icon_width + text.Width, buttons_width);
            var body = Math.Max (text.Height, icon_box.Visible ? 32 + 2 * MessageMargin : 0);

            var room = max_client_height - button_panel.Height;
            var scrolls = body > room;
            if (scrolls) {
                // The scroll bar takes its width from the text, which then wraps to more lines.
                var bar = SystemInformation.VerticalScrollBarWidth;
                text = label.GetPreferredSize (new Size (max_text_width - bar - label.Padding.Horizontal, 0));
                width = Math.Max (icon_width + text.Width + bar, buttons_width);
                body = room;
            }
            ScrollMessage (scrolls ? text.Height : null);

            ClientSize = new Size (Math.Max (width, 180), body + button_panel.Height);

            PlaceButtons ();
        }

        // Puts the label in the scroller at its full height, or back in the dialog when null.
        private void ScrollMessage (int? height)
        {
            if (height is { } tall) {
                if (scroller is null) {
                    scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
                    scroller.Style.BackgroundColor = Theme.ControlLowColor;
                    Controls.Remove (label);
                    label.Dock = DockStyle.Top;
                    scroller.Controls.Add (label);
                    Controls.Add (scroller);
                    Controls.SetChildIndex (scroller, 0);   // docked last, so it fills what the others leave
                }
                label.Height = tall;
            } else if (scroller is not null) {
                scroller.Controls.Remove (label);
                Controls.Remove (scroller);
                scroller.Dispose ();
                scroller = null;
                label.Dock = DockStyle.Fill;
                Controls.Add (label);
                Controls.SetChildIndex (label, 0);
            }
        }

        // Lines the buttons up at the right of their band, as upstream's message box does.
        //
        // Called on every resize, not once at construction. The dialog is built before it has a window,
        // so the docked children are laid out against a client area that does not exist yet -- the Fill
        // label comes out 0 x -45 and the Bottom panel sits above the top edge. That is corrected by the
        // layout pass the backend runs when the window appears, and positions computed before it are
        // simply wrong: measured against a zero-width panel the buttons landed at negative X, off the
        // left edge, so the message box showed its text and no buttons at all.
        private void PlaceButtons ()
        {
            // Buttons only: GetAllControls also yields the panel's implicit chrome -- its scrollbars --
            // which were being counted into the total width and, worse, repositioned along with the
            // buttons.
            var buttons = button_panel.Controls.GetAllControls ().OfType<Button> ().ToList ();
            if (buttons.Count == 0 || button_panel.Width <= 0)
                return;

            var totalW = buttons.Sum (c => c.Width + ButtonGap) - ButtonGap;
            var startX = Math.Max (0, button_panel.Width - ButtonMargin - totalW);

            foreach (var btn in buttons) {
                btn.Left = startX;
                startX += btn.Width + ButtonGap;
            }
        }


        /// <inheritdoc/>
        protected override Size DefaultSize => new Size (400, 200);

        /// <summary>
        /// Gets or sets the message of the dialog.
        /// </summary>
        public string Message {
            get => label.Text;
            set {
                if (label.Text != value) {
                    label.Text = value;
                    CalculateDialogSize ();
                }
            }
        }
    }
}
