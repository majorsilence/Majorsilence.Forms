using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests;

// Issue #773: the keyData a ported form sees in ProcessCmdKey must be what WinForms passes, both as a
// number (a modifier key arrives as ShiftKey | Shift, not LShiftKey) and as text (Keys.ToString picks
// the same alias among values that have several names).
[Collection ("Headless")]
public class KeysParityTests
{
    // Upstream's member order, read from the metadata of the shipped System.Windows.Forms.dll
    // (Microsoft.WindowsDesktop.App 10.0.15), which matches dotnet/winforms
    // src/System.Windows.Forms/System/Windows/Forms/Input/Keys.cs.
    private static readonly string[] upstream_order = [
        "KeyCode", "Modifiers", "None", "LButton", "RButton", "Cancel", "MButton", "XButton1", "XButton2",
        "Back", "Tab", "LineFeed", "Clear", "Return", "Enter", "ShiftKey", "ControlKey", "Menu", "Pause",
        "Capital", "CapsLock", "KanaMode", "HanguelMode", "HangulMode", "JunjaMode", "FinalMode", "HanjaMode",
        "KanjiMode", "Escape", "IMEConvert", "IMENonconvert", "IMEAccept", "IMEAceept", "IMEModeChange",
        "Space", "Prior", "PageUp", "Next", "PageDown", "End", "Home", "Left", "Up", "Right", "Down",
        "Select", "Print", "Execute", "Snapshot", "PrintScreen", "Insert", "Delete", "Help",
        "D0", "D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8", "D9",
        "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T",
        "U", "V", "W", "X", "Y", "Z", "LWin", "RWin", "Apps", "Sleep",
        "NumPad0", "NumPad1", "NumPad2", "NumPad3", "NumPad4", "NumPad5", "NumPad6", "NumPad7", "NumPad8",
        "NumPad9", "Multiply", "Add", "Separator", "Subtract", "Decimal", "Divide",
        "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12", "F13", "F14", "F15",
        "F16", "F17", "F18", "F19", "F20", "F21", "F22", "F23", "F24", "NumLock", "Scroll",
        "LShiftKey", "RShiftKey", "LControlKey", "RControlKey", "LMenu", "RMenu",
        "BrowserBack", "BrowserForward", "BrowserRefresh", "BrowserStop", "BrowserSearch", "BrowserFavorites",
        "BrowserHome", "VolumeMute", "VolumeDown", "VolumeUp", "MediaNextTrack", "MediaPreviousTrack",
        "MediaStop", "MediaPlayPause", "LaunchMail", "SelectMedia", "LaunchApplication1", "LaunchApplication2",
        "OemSemicolon", "Oem1", "Oemplus", "Oemcomma", "OemMinus", "OemPeriod", "OemQuestion", "Oem2",
        "Oem3", "Oemtilde", "OemOpenBrackets", "Oem4", "OemPipe", "Oem5", "OemCloseBrackets", "Oem6",
        "Oem7", "OemQuotes", "Oem8", "Oem102", "OemBackslash", "ProcessKey", "Packet", "Attn", "Crsel",
        "Exsel", "EraseEof", "Play", "Zoom", "NoName", "Pa1", "OemClear", "Shift", "Control", "Alt",
    ];

    // Enum.ToString chooses among aliases by where its sort and binary search land, and that depends on
    // the declaration order of the whole enum -- so same order is the only way to the same names on
    // every runtime. Three Oem pairs were declared the other way round, which is what moved 192 and 222.
    [Fact]
    public void Keys_members_are_declared_in_upstream_order ()
    {
        var ours = typeof (Keys).GetFields (BindingFlags.Public | BindingFlags.Static).Select (f => f.Name);

        Assert.Equal (upstream_order, ours);
    }

    // What .NET 10's Enum.ToString yields for the real System.Windows.Forms.Keys (its literals rebuilt
    // in metadata order and formatted on this runtime). The issue's reference column showed Oem5,
    // OemOpenBrackets, Oem1, Return and OemQuestion for some of these: that is not what .NET 10
    // WinForms prints, so it was most likely captured on .NET Framework, whose Enum formatting differs.
    [Theory]
    [InlineData (192, "Oemtilde")]
    [InlineData (220, "OemPipe")]
    [InlineData (219, "Oem4")]
    [InlineData (186, "OemSemicolon")]
    [InlineData (222, "OemQuotes")]
    [InlineData (13, "Enter")]
    [InlineData (191, "Oem2")]
    [InlineData (226, "Oem102")]
    [InlineData (0x10010, "ShiftKey, Shift")]
    [InlineData (0x20011, "ControlKey, Control")]
    [InlineData (0x40012, "Menu, Alt")]
    public void Keys_ToString_matches_WinForms_on_net10 (int value, string expected)
    {
        Assert.Equal (expected, ((Keys) value).ToString ());
    }

    private sealed class RecordingForm : Form
    {
        public List<Keys> CmdKeys { get; } = [];
        public List<Keys> Downs { get; } = [];
        public List<Keys> Ups { get; } = [];

        public RecordingForm ()
        {
            KeyDown += (_, e) => Downs.Add (e.KeyData);
            KeyUp += (_, e) => Ups.Add (e.KeyData);
        }

        protected override bool ProcessCmdKey (ref Message msg, Keys keyData)
        {
            CmdKeys.Add (keyData);
            return base.ProcessCmdKey (ref msg, keyData);
        }
    }

    private static RecordingForm ShowForm ()
    {
        HeadlessRenderer.Use ();
        var form = new RecordingForm { Size = new System.Drawing.Size (300, 200) };
        form.Show ();
        return form;
    }

    // A backend reports the sided key with the modifier state from before the event -- Avalonia's
    // LeftShift with no Shift flag on the press, and (on some platforms) the flag still set on the
    // release. WinForms reports the generic key, flagged while it is down and unflagged once released.
    [Theory]
    [InlineData (Keys.LShiftKey, Keys.ShiftKey, Keys.Shift)]
    [InlineData (Keys.RShiftKey, Keys.ShiftKey, Keys.Shift)]
    [InlineData (Keys.LControlKey, Keys.ControlKey, Keys.Control)]
    [InlineData (Keys.RControlKey, Keys.ControlKey, Keys.Control)]
    [InlineData (Keys.LMenu, Keys.Menu, Keys.Alt)]
    [InlineData (Keys.RMenu, Keys.Menu, Keys.Alt)]
    [InlineData (Keys.ShiftKey, Keys.ShiftKey, Keys.Shift)]
    public void A_modifier_key_arrives_as_the_generic_key_with_its_flag (Keys sided, Keys generic, Keys flag)
    {
        using var form = ShowForm ();

        HeadlessRenderer.KeyDown (form, sided);
        Assert.Equal (flag, Control.ModifierKeys);
        HeadlessRenderer.KeyUp (form, sided | flag);

        Assert.Equal ([generic | flag], form.CmdKeys);
        Assert.Equal ([generic | flag], form.Downs);
        Assert.Equal ([generic], form.Ups);
        Assert.Equal (Keys.None, Control.ModifierKeys);
    }

    [Fact]
    public void Shift_pressed_while_Control_is_held_keeps_both_flags ()
    {
        using var form = ShowForm ();

        HeadlessRenderer.KeyDown (form, Keys.LShiftKey | Keys.Control);
        HeadlessRenderer.KeyUp (form, Keys.LShiftKey | Keys.Control | Keys.Shift);

        Assert.Equal ([Keys.ShiftKey | Keys.Shift | Keys.Control], form.CmdKeys);
        Assert.Equal ([Keys.ShiftKey | Keys.Control], form.Ups);
    }

    // GetKeyState keeps a modifier down while either side is held, so releasing one side of a pair
    // keeps the flag and releasing the last one clears it (review on #776).
    [Theory]
    [InlineData (Keys.LShiftKey, Keys.RShiftKey, Keys.ShiftKey, Keys.Shift)]
    [InlineData (Keys.RControlKey, Keys.LControlKey, Keys.ControlKey, Keys.Control)]
    [InlineData (Keys.LMenu, Keys.RMenu, Keys.Menu, Keys.Alt)]
    public void Releasing_one_side_while_the_other_is_held_keeps_the_flag (Keys first, Keys second, Keys generic, Keys flag)
    {
        using var form = ShowForm ();

        HeadlessRenderer.KeyDown (form, first);
        HeadlessRenderer.KeyDown (form, second | flag);
        HeadlessRenderer.KeyUp (form, first | flag);
        Assert.Equal (flag, Control.ModifierKeys);
        HeadlessRenderer.KeyUp (form, second | flag);

        Assert.Equal ([generic | flag, generic], form.Ups);
        Assert.Equal (Keys.None, Control.ModifierKeys);
    }

    // A key-up lost while the window was unfocused must not leave the flag stuck on a later release.
    [Fact]
    public void A_lost_key_up_is_forgotten_once_the_backend_reports_the_modifier_up ()
    {
        using var form = ShowForm ();

        HeadlessRenderer.KeyDown (form, Keys.RShiftKey);   // its key-up never arrives
        HeadlessRenderer.KeyDown (form, Keys.A);           // the backend's mask says Shift is up
        HeadlessRenderer.KeyUp (form, Keys.A);
        HeadlessRenderer.KeyDown (form, Keys.LShiftKey);
        HeadlessRenderer.KeyUp (form, Keys.LShiftKey | Keys.Shift);

        Assert.Equal (Keys.ShiftKey, form.Ups[^1]);
        Assert.Equal (Keys.None, Control.ModifierKeys);
    }

    // Upstream reports the Windows keys and ordinary keys as they are; only the three modifiers change.
    [Theory]
    [InlineData (Keys.LWin)]
    [InlineData (Keys.RWin)]
    [InlineData (Keys.A | Keys.Shift)]
    [InlineData (Keys.Oemtilde)]
    public void Other_keys_pass_through_unchanged (Keys keys)
    {
        using var form = ShowForm ();

        HeadlessRenderer.KeyDown (form, keys);
        HeadlessRenderer.KeyUp (form, keys);

        Assert.Equal ([keys], form.CmdKeys);
        Assert.Equal ([keys], form.Downs);
        Assert.Equal ([keys], form.Ups);
    }
}
