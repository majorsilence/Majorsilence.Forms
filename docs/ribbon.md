# Ribbon

`Ribbon` is a strip of tabs, each showing a row of captioned groups of commands. It is a
Majorsilence.Forms control with no `System.Windows.Forms` counterpart, but its commands are the
ordinary `ToolStrip` item types, so a toolbar's buttons move onto a ribbon unchanged.

```csharp
var ribbon = new Ribbon { Height = 124 };          // docks to the top of its parent by default

var home = ribbon.TabPages.Add ("Home");
var clipboard = home.Groups.Add ("Clipboard");      // the text is the caption under the group

// A large item: a 32px picture with its label underneath, as tall as the group.
var paste = new ToolStripSplitButton ("Paste", pasteImage);
paste.ButtonClick += (_, _) => Paste ();
paste.DropDownItems.Add (new ToolStripMenuItem ("Paste Special..."));
clipboard.Items.Add (paste);

// A stack: up to three rows of small items (a 16px picture with the label beside it).
var stack = clipboard.Items.Add (new RibbonItemStack ());
stack.AddRow (new ToolStripButton ("Cut", cutImage));
stack.AddRow (new ToolStripButton ("Copy", copyImage));
stack.AddRow (bold, italic, underline);             // several items share a row
```

## What goes in a group

| Item | On the ribbon |
|---|---|
| `ToolStripButton`, or a plain `MenuItem` | A command. `Checked` draws it latched; `CheckOnClick` toggles it before `Click` is raised. |
| `ToolStripDropDownButton` | Opens its `DropDownItems` under itself and shows an arrow (`ShowDropDownArrow`). It may fill itself in `DropDownOpening`. |
| `ToolStripSplitButton` | Two halves. Large: the picture raises `ButtonClick`, the label and arrow open the menu. Small: the arrow at the right-hand end opens the menu. |
| `ToolStripComboBox`, `ToolStripTextBox`, any `ToolStripControlHost` | The hosted control itself, shown while its tab is selected. Give it a `Size`. |
| `MenuSeparatorItem` | A divider between items. |
| `RibbonItemStack` | Rows of small items, added with `AddRow`. Not a command itself. |

On every item: `Enabled`, `Visible`, `ToolTipText` (with `Ribbon.ShowItemToolTips`), `AutoToolTip`,
and `DisplayStyle` — `Image` for an icon-only button, `Text` for a label with no picture.

Items size themselves to their labels, so there is no need to give one a fixed size. A large item's
label goes under its picture on at most two lines, broken only between words ("Properties" /
"Panel"), and the item is as wide as the longer line, never narrower than the picture; a single word
that is wider widens the item rather than being split. A small item's label stays on one line beside
its picture. A drop-down's arrow gets its own room after the label in both.

## The application button

`ribbon.ApplicationButton` is the button at the left-hand end of the tab row. It is hidden until
`Visible` is set and reads "File" unless `Text` says otherwise. Fill its `DropDownItems` and a click
opens them as a menu; leave it empty and a click only raises `Click`.

```csharp
ribbon.ApplicationButton.Visible = true;
ribbon.ApplicationButton.DropDownItems.Add (new ToolStripMenuItem ("Open...") { ShortcutKeys = Keys.Control | Keys.O });
```

## When the window is too narrow

Groups that do not fit are left out, from the right-hand end, and an arrow appears there. Its menu
lists the commands of the groups that are hidden — each group's caption as a heading, drop-downs as
sub-menus — and choosing an entry runs the command. Hosted controls are not offered there.

## Keyboard

- **Left / Right / Home / End** move along the selected tab's commands; disabled ones are skipped.
- **Enter / Space** run the command; on a split button they are its button half.
- **Down** opens a drop-down; **Escape** closes it. **Up** returns to the tabs, and **Down** from
  the tabs steps into the commands.
- `ShortcutKeys` on the entries of the application menu and of any item's drop-down work whichever
  tab is showing.

Ribbon items appear in the automation tree (`docs/automation.md`) with their `Name` as the
automation id.

## Theming

`Ribbon`, `Ribbon::item` (with `:hover`), `Ribbon::checked`, `Ribbon::group` and
`Ribbon::application-button` (with `:hover`) — see the selector tables in [theming.md](theming.md).

```css
Ribbon                            { background-color: #f6f7f9; }
Ribbon::item:hover                { background-color: #e6ebf5; }
Ribbon::checked                   { background-color: #dbe4fb; border-color: #2f5bd8; }
Ribbon::group                     { color: #5b6472; border-right-color: #dfe3ea; }
Ribbon::application-button        { background-color: #2f5bd8; color: #ffffff; }
```

## Not included

Key tips (the letters Office shows while Alt is held), a quick-access toolbar, galleries,
contextual tabs, and collapsing a group into a single button — a group that does not fit goes to
the overflow menu whole.
