using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests;

// On a phone a dialog lies on top of the only window there is, and the window can turn under it.
[Collection ("Headless")]
public sealed class PhoneDialogTests : IDisposable
{
    private const int StatusBar = 24;

    public PhoneDialogTests () => HeadlessRenderer.Use ();

    public void Dispose () => Headless.Screens = null;

    private static HeadlessPlatformBackend Headless => (HeadlessPlatformBackend) Platform.Backend;

    // Screens are in device pixels; the sizes here are logical.
    private static void Screen (Form form, int width, int height)
    {
        var scale = form.Scaling;
        int Px (int value) => (int) Math.Round (value * scale);
        Headless.Screens = [new ScreenInfo ("Phone", new Rectangle (0, 0, Px (width), Px (height)),
            new Rectangle (0, Px (StatusBar), Px (width), Px (height - StatusBar)), isPrimary: true)];
    }

    private static Form Phone (int width, int height)
    {
        var form = new Form { Location = Point.Empty, StartPosition = FormStartPosition.Manual };
        ((HeadlessWindowHost) form.Backend).IsSingleView = true;
        Screen (form, width, height);
        form.Size = new Size (width, height);
        form.Show ();
        return form;
    }

    private static T Overlay<T> (T form) where T : Form
    {
        var host = (HeadlessWindowHost) form.Backend;
        host.IsSingleView = host.IsOverlay = true;
        return form;
    }

    private static void Turn (Form form, int width, int height)
    {
        Screen (form, width, height);
        form.Size = new Size (width, height);
        HeadlessRenderer.CapturePng (form);
    }

    private static void AssertOnScreen (Form form)
    {
        var area = Majorsilence.Forms.Screen.FromControl (form)!.WorkingArea;
        Assert.True (area.Contains (form.ScreenBounds), $"{form.ScreenBounds} is not within {area}");
    }

    // ── Rotation ──

    [Fact]
    public void A_centred_dialog_is_centred_again_when_the_phone_turns ()
    {
        using var main = Phone (411, 914);
        using var dialog = Overlay (new Form { Size = new Size (300, 260), StartPosition = FormStartPosition.CenterParent });
        _ = dialog.ShowDialogAsync (main);

        Turn (main, 914, 411);

        AssertOnScreen (dialog);
        var bounds = dialog.ScreenBounds;
        Assert.InRange (bounds.Left + bounds.Right, main.ScreenBounds.Right - 2, main.ScreenBounds.Right + 2);
        dialog.Close ();
    }

    [Fact]
    public void A_dialog_that_was_moved_is_only_brought_back_on_screen ()
    {
        using var main = Phone (411, 914);
        using var dialog = Overlay (new Form { Size = new Size (200, 200), StartPosition = FormStartPosition.CenterParent });
        _ = dialog.ShowDialogAsync (main);
        var left = (int) (10 * main.Scaling);
        dialog.Location = new Point (left, (int) (600 * main.Scaling));

        Turn (main, 914, 411);

        AssertOnScreen (dialog);
        Assert.Equal (left, dialog.Location.X);
        dialog.Close ();
    }

    // ── Back ──

    [Fact]
    public void Back_cancels_the_open_dialog_rather_than_leaving_the_app ()
    {
        using var main = Phone (411, 914);
        using var dialog = Overlay (new Form ());
        var answer = dialog.ShowDialogAsync (main);

        Assert.True (main.RaiseBackRequested ());

        Assert.True (answer.IsCompleted);
        Assert.Equal (DialogResult.Cancel, dialog.DialogResult);
        Assert.False (main.RaiseBackRequested ());   // nothing left to close: the platform leaves the app
    }

    [Fact]
    public void Back_presses_the_cancel_button_of_a_dialog_that_has_one ()
    {
        using var main = Phone (411, 914);
        using var dialog = Overlay (new Form ());
        var cancel = new Button { Size = new Size (80, 24) };
        cancel.Click += (_, _) => dialog.DialogResult = DialogResult.No;
        dialog.Controls.Add (cancel);
        dialog.CancelButton = cancel;
        _ = dialog.ShowDialogAsync (main);

        main.RaiseBackRequested ();

        Assert.Equal (DialogResult.No, dialog.DialogResult);
    }

    [Fact]
    public void A_dialog_can_keep_itself_open_and_the_form_under_it_is_not_asked ()
    {
        using var main = Phone (411, 914);
        var asked = 0;
        main.BackRequested += (_, _) => asked++;
        using var dialog = Overlay (new Form ());
        dialog.BackRequested += (_, e) => e.Cancel = true;
        var answer = dialog.ShowDialogAsync (main);

        Assert.True (main.RaiseBackRequested ());

        Assert.False (answer.IsCompleted);
        Assert.Equal (0, asked);
        dialog.Close ();
    }

    // ── Enter in a number field ──

    [Fact]
    public void Enter_gives_the_default_button_the_number_just_typed ()
    {
        using var form = new Form { Size = new Size (300, 200) };
        var number = new NumericUpDown { Maximum = 1000, Value = 7, Size = new Size (90, 24) };
        var ok = new Button { Location = new Point (0, 60), Size = new Size (80, 24) };
        form.Controls.Add (number);
        form.Controls.Add (ok);
        form.AcceptButton = ok;
        decimal? seen = null;
        ok.Click += (_, _) => seen = number.Value;
        form.Show ();
        number.Select ();

        foreach (var digit in "300")
            form.HandleTextInput (digit.ToString ());
        Assert.Equal (7, number.CommittedValue);   // not on every key: a half-typed number is not one
        form.HandleKeyDown (Keys.Enter);

        Assert.Equal (300, seen);
    }

    // ── Message boxes ──

    private static readonly string Long = string.Join ("\n", Enumerable.Range (1, 80).Select (i => $"Line {i} of a message much taller and wider than any phone's screen is."));

    private static Button Ok (Form box) => All (box.Controls).OfType<Button> ().Single (b => b.Text == "OK");

    private static System.Collections.Generic.IEnumerable<Control> All (System.Collections.IEnumerable controls)
        => controls.Cast<Control> ().SelectMany (c => new[] { c }.Concat (All (c.Controls)));

    private static void AssertOkInside (Form box)
    {
        var ok = Ok (box);
        var corner = box.PointToClient (ok.PointToScreen (new Point (ok.Width, ok.Height)));
        Assert.True (corner.X <= box.Width && corner.Y <= box.Height, $"OK ends at {corner} in a box of {box.Size}");
    }

    [Theory]
    [InlineData (411, 914)]
    [InlineData (914, 411)]
    public void A_message_box_the_application_makes_itself_fits_the_phone (int width, int height)
    {
        using var main = Phone (width, height);
        using var box = Overlay (new MessageBoxForm ("Title", Long));
        _ = box.ShowDialogAsync (main);

        AssertOnScreen (box);
        AssertOkInside (box);
        box.Close ();
    }

    [Fact]
    public void It_fits_again_after_the_phone_turns ()
    {
        using var main = Phone (411, 914);
        using var box = Overlay (new MessageBoxForm ("Title", Long));
        _ = box.ShowDialogAsync (main);

        Turn (main, 914, 411);

        AssertOnScreen (box);
        AssertOkInside (box);
        box.Close ();
    }

    [Fact]
    public void The_end_of_a_message_too_tall_for_the_screen_can_be_scrolled_to ()
    {
        using var main = Phone (914, 411);
        using var box = Overlay (new MessageBoxForm ("Title", Long));
        _ = box.ShowDialogAsync (main);

        var panel = Assert.IsType<Panel> (box.MessageLabel.Parent);
        Assert.True (panel.AutoScroll);
        // No taller than its text, or the text is drawn with a gap above it and below.
        var label = box.MessageLabel;
        Assert.Equal (label.GetPreferredSize (new Size (label.Width - label.Padding.Horizontal, 0)).Height, label.Height);
        Assert.True (box.MessageLabel.Height > panel.Height, "the label should be taller than what shows of it");
        Assert.True (panel.Bottom <= box.ContentRoot.Height - Ok (box).Parent!.Height, "the message should end above the buttons");

        box.Message = "Short";   // and goes back to filling the dialog
        Assert.IsNotType<Panel> (box.MessageLabel.Parent);
        box.Close ();
    }

    [Theory]
    [InlineData (1)]
    [InlineData (3)]
    public void A_label_is_padded_by_as_much_on_a_dense_screen (double scale)
    {
        var original = Application.UiScale;
        try {
            Application.UiScale = scale;
            using var form = new Form { Size = new Size (300, 200) };
            var label = new Label { AutoSize = false, Text = "Text", Padding = new Padding (20, 10, 5, 3), Size = new Size (200, 100) };
            form.Controls.Add (label);
            form.Show ();

            var text = Majorsilence.Forms.Layout.TextImageLayoutEngine.Layout (label).TextBounds;

            Assert.Equal (label.LogicalToDeviceUnits (20), text.Left);
        } finally {
            Application.UiScale = original;
        }
    }

    // ── Height class ──

    [Theory]
    [InlineData (479, WindowSizeClass.Compact)]
    [InlineData (480, WindowSizeClass.Medium)]
    [InlineData (899, WindowSizeClass.Medium)]
    [InlineData (900, WindowSizeClass.Expanded)]
    public void ClassForHeight_uses_the_Material_breakpoints (int height, WindowSizeClass expected)
        => Assert.Equal (expected, Form.ClassForHeight (height));

    [Fact]
    public void Turning_a_phone_changes_the_height_class ()
    {
        using var main = Phone (411, 914);
        HeadlessRenderer.CapturePng (main);
        var changes = 0;
        main.HeightSizeClassChanged += (_, _) => changes++;

        Turn (main, 914, 411);

        Assert.Equal (1, changes);
        Assert.Equal (WindowSizeClass.Expanded, main.SizeClass);
        Assert.Equal (WindowSizeClass.Compact, main.HeightSizeClass);
    }
}
