# Backlog

## Performance (researched 2026-10-11, round 2 done 2026-10-13)

**Status: F1–F11 done, some in part; the status table in `docs/performance-plan.md` records what was
measured and what was left, with reasons.** Majorsilence.Reporting renders reports headlessly through this
library on many threads, and its profile pointed at `Graphics.MeasureCharacterRanges`. Round 2 put the
benchmarks in the solution, added a Dry smoke run and an allocation regression gate to CI, and measured
before changing anything. That turned up causes the plan had not guessed: Skia's process-wide glyph-cache
lock (eight measuring threads ran slower than one; unshaped runs are now summed from a shared advance
table, bit-identical), a `FontSubstitution.Resolve` that asked fontconfig on every call (17 ms per
`FontFamily` metric), an enum validator that reflected on every read (90 % of a docked layout pass), and
hidden scroll bars that were re-laid out on every resize. Left open: cold start (125 ms for the first
headless `MeasureString`, mostly native initialisation), `DrawString`'s allocation inside RichTextKit, and
per-fill gradient shaders.

## Behavioural gaps: the stub audit

**The big one.** Both API-surface gap plans are at zero — every WinForms and GDI+ member that upstream
has, this layer now declares. What a name-level scanner cannot see is whether the member *does* what
WinForms does, and a twelve-area source audit (2026-08-25) found **483 places where it does not**: 41
P0, 223 P1.

**Phases 0-3 have since landed** (2026-08-26 -> 08-28), which changes the headline numbers rather than
retiring them: the keyboard pre-processing chain (`ProcessCmdKey` and friends) is now dispatched, focus
and validation run through one choke point, forms are reusable and their dialogs real, the title bar is
out of the client area, and text is measured at the size it is drawn at. The hollowness baselines moved
with it -- inert events 84 -> 79, unraised events 130 -> 127, stored-only properties 822 -> 812 of 1254.
Phase 3 finished on 2026-08-31 with `W3.6`: `AutoScaleMode.Font` now really scales a container and
its children by the ratio between the designer-recorded font dimensions and the current font's, which
is the correction every migrated designer file was written expecting.
`W5.24` landed the same day: the layout engines were already a faithful port, and the four places that
failed to reach them -- `Panel`'s preferred size, `Control.Scale`, the button family's preferred size and
`GroupBox.AutoSize` -- now do.
Phase 4 (data binding) landed 2026-09-01: the `CurrencyManager` is a live object, `DataRowView`
columns bind, conversion failures stay out of the data, and the `BindingNavigator` is buttons rather
than scenery.
`W5.6` followed on 2026-09-01: `ListView.View` is real, so `Details` -- the most common ListView shape
in a LOB app, and the audit's largest single visual divergence -- renders its header, columns and
subitems instead of a grid of icon tiles.
**What is left is phases 5 and 6:** the rest of the per-control families (`W5.*`, of which `W5.6`,
`W5.17` and `W5.24` are done), and the mechanical sweeps (`W6.1`-`W6.4`; `W6.5` was done 2026-08-31).

Findings, root causes and a phased plan: [`docs/behaviour-gap-plan.md`](docs/behaviour-gap-plan.md).
Per-area detail with both sides cited: [`docs/behaviour-gap/`](docs/behaviour-gap/).


## HiDPI

Covered in CI: the full suite runs under `MF_HEADLESS_SCALE=2` and passes
(`.github/workflows/dotnet.yml`). Nothing outstanding here -- kept as a note on what the failures
turned out to be, because the same mistake is easy to reintroduce.

The suite went from 22 failures at scale 2 to none. Almost all of it was **one confusion: logical versus
device units**. `Bounds`, `MouseEventArgs` and `GetTabRect` are logical; `ClientRectangle`, back buffers
and captured bitmaps are device pixels. The two are identical at scaling 1, so mixing them is invisible
until a scaled display shows up -- and it was mixed in six places:

| Where | What it did |
|---|---|
| Input routing | Child lookup and per-control translation ran in device space, so `MouseEventArgs` reached controls in device pixels and hit tests against logical rectangles missed. |
| `HeadlessRenderer` / `AutomationSession` | Injected logical coordinates straight into handlers that take device pixels, so every synthetic click landed at 1/scale of its target. |
| Renderer preferred sizes | Measured text at the device font size and returned the result as a logical size, so strip items came out scale-times too wide. |
| `TabStrip` / dock layout | Laid children out into the device `ClientRectangle` and stored the result in logical `Bounds` -- compounding once per nesting level (a 400-logical dock produced a 1600-logical tab strip). |
| Dock header hit rects | Stored in device units while mouse coordinates are logical. |
| Several tests | Sampled device-pixel bitmaps using logical control bounds, or asserted scale-1 pixel geometry outright. |
| `Control.RectangleToScreen/ToClient` | Converted the origin through `PointToScreen` (which scales) but passed `Width`/`Height` through unscaled, so every converted rectangle was scale-times too small. Found later than the six above via `RadDocumentTabStrip.ScreenBounds`, where a tab dropped on its own strip's right half tested as "outside" and tore off instead of reordering. |

Two things worth keeping:

- **`Control.ClientRectangle` was device-scaled while `Bounds` was logical** -- the root of most of the
  above. Flipped on 2026-10-01 (EVT-37, CTL-10). `ClientRectangle`, `ClientSize` and the canvas
  application paint code draws on are logical now. The library's own 81 call sites moved to an internal
  `DeviceClientRectangle`, unchanged, and its renderers draw inside a device-pixel scope
  (`PaintEventArgs.DeviceSpace`). Some of those sites convert straight back with `DeviceToLogicalUnits`
  or a local `LogicalClient` helper; they could read `ClientRectangle` now, a cleanup for later.
- **Owner-draw events are still device pixels** (deferred 2026-10-01). `DrawItem` (ListBox, ComboBox,
  menu items, tab strips), `DrawNode`, the three `ListView` draw events, `StatusBar.DrawItem`,
  `ToolTip.Draw` and the grid's `CellPainting`/`RowPrePaint`/`RowPostPaint` are raised from inside the
  renderers, so their `Bounds` and `Graphics` are both device pixels. They agree with each other but not
  with the control's logical `ClientRectangle`, and a font drawn on that canvas comes out at device size,
  so it is small on a scaled display. Making them logical means raising each in a logical scope with
  logical bounds, *and* auditing each args type's default-drawing helpers (`DrawBackground`,
  `DrawFocusRectangle`, `DrawText`, `DrawDefault`), which draw through that `Graphics` too. It is about 17
  sites, a change of its own.
- **The scale-2 suite must run with `xunit.parallelizeTestCollections=false`.** It is not a scaling
  problem: a test that opens a modal dialog picks its owner from the global `Application.OpenForms`, and
  in parallel it can pick another test's window and wait on it forever. Run serially it finishes in
  seconds. Fixing the isolation properly would let the gate drop the flag.
- **`Application.ActiveMenu` is the same class of problem, and it bites the keyboard tests** (found
  2026-09-04 during W5.18). It is process-global, two menu test classes set it, and an active menu owns
  the keyboard ahead of the entire pre-processing chain -- so a leaked menu makes an unrelated test's
  Escape close that menu instead of pressing `CancelButton`. It surfaced as
  `KeyboardChainTests.Escape_still_activates_the_CancelButton` failing in about half of full-suite runs
  purely because a new 30-test file changed xunit's schedule. **Fixed in production, not in the test**
  (`W5.16`, on main): `WindowBase.HandleKeyDown` now routes a key to `Application.ActiveMenu` only when
  that menu belongs to the window handling the key, so a menu open on one window can no longer eat
  another window's Escape -- which was a real defect for any app with more than one window, not merely
  a test-isolation problem. The per-class `ActiveMenu = null` this entry originally described was
  removed once that landed, because it would have masked a regression of it.
  The general shape is still worth fixing once rather than per class: **52 test classes call
  `HeadlessRenderer.Use ()` without `[Collection ("Headless")]`**, so any of them can be perturbed into
  failure by adding tests elsewhere. Candidates for a real fix: reset the process-global renderer,
  active-menu, modifier-key and open-form state in a shared fixture, and put every headless class in
  one collection.

## Wanted: `--dual-build` for VB

**Status: wanted, not yet started.** `--dual-build` currently converts a VB project the normal
fully-committed way and emits a warning explaining why (`MIGRATION.md`, "Incremental migration"). That
leaves VB shops without the one workflow C# shops get for de-risking a migration: keep building against
real WinForms while the Majorsilence side is brought up, flipping between them with one MSBuild
property. A cut-over is a much harder sell than a switch, so this gap is a real adoption blocker rather
than a convenience.

**The language is not the obstacle.** The stated reason for not offering it -- that `MyType=Empty`
switches off the whole VB "My" application framework and a preprocessor symbol can't toggle that -- is
about the *My framework*, not about conditional compilation. Verified with the .NET 10 SDK: VB happily
accepts conditional compilation directives around `Imports`, compiling either branch depending on the
symbol:

```vb
#If MAJORSILENCE_FORMS Then
Imports Majorsilence.Forms
#Else
Imports System.Windows.Forms
#End If
```

So the import swap -- the entire C# implementation of `--dual-build` -- transfers directly. What does
not transfer is everything the migrator does for VB *because* the My framework went away.

**What it would take:**

| Piece | What it involves |
| --- | --- |
| Conditional project properties | `MyType`, `UseWindowsForms`, the `-windows` TFM suffix and the WinForms-only package references all have to vary with the switch. These are MSBuild properties, so `Condition="'$(MAJORSILENCE_FORMS)' == 'true'"` is the obvious tool -- but whether `MyType` can be flipped this way in an SDK-style `.vbproj` (rather than being baked in by the VB targets) needs proving out first. This is the one genuine unknown. |
| Conditional constructor injection | The implicit parameterless constructor `MyType=Empty` supplies is re-injected as an explicit `Sub New()` today. Against real WinForms that duplicates the compiler-supplied one, so it has to be wrapped in `#If MAJORSILENCE_FORMS Then` -- which is legal inside a class, so this is mechanical. |
| Conditional `My.Resources` accessor | The generated `My Project\Resources.vb` module collides with the real `My.Resources` when building against WinForms. Either wrap the generated module in the same directive, or exclude the file with an MSBuild condition -- the latter is cleaner, since the file is generated wholesale. |
| Remaining `My.*` usage | Unchanged from today: still warn-and-leave. Dual-build does not make `My.Forms`/`My.Settings` work on the Majorsilence side, and shouldn't pretend to. |
| Docs | `MIGRATION.md` currently states dual-build is C#-only, and the training guide on the site repeats it (telling VB teams to plan a cut-over). Both need updating together with the code. |

**Acceptance test:** a VB WinForms project with a form, a designer partial, a `Resources.resx` and at
least one `My.Resources` use, converted with `--dual-build`, that builds *and runs* both with
`MAJORSILENCE_FORMS=true` and without it, from the same source tree, with no manual edits in between.
Anything less than "runs both ways" is not the feature -- the C# version's value is precisely that the
old build keeps working untouched.

## Wanted soon: visual designer support

**Status: wanted, not yet started.** This is a planned feature, not a deferred one — unlike everything
under "genuinely deferred" below, the intent is to build it.

What exists today is the *shape* and none of the surface. `Majorsilence.Forms.Design`
(`src/Majorsilence.Forms/Design.cs`) declares the design-time types WinForms spreads across three
namespaces -- `ComponentDesigner`, `ControlDesigner`, `ParentControlDesigner`, `UITypeEditor`,
`CollectionEditor`, `IWindowsFormsEditorService`, and the `Behavior`/`Glyph`/`Adorner` shapes -- so a
migrated control library that ships a designer per control, adorner glyphs and collection editors
compiles and keeps that code intact. Nothing instantiates any of it at runtime: there is no design
surface, no selection service, and no adorner window, so the verbs and glyphs a designer registers are
never shown.

Turning that into real designer support means, roughly in dependency order:

| Piece | What it involves |
|---|---|
| Design surface host | Something that creates designers for components, owns the `IDesignerHost` service container, and hosts a live control tree in "design mode" rather than running it. `System.ComponentModel.Design.IDesignerHost` is in-box and usable; the host implementation is not. |
| Selection + adorners | A selection service, sizing/moving grips, and an adorner layer above the control surface for the glyphs `ControlDesigner.Adorners` already lets designers register. |
| Property grid integration | `PropertyGrid` exists as a control; it needs to drive `UITypeEditor`/`CollectionEditor` through a real `IWindowsFormsEditorService` so drop-down and modal editors work. Today that interface resolves but nothing provides it, so `GetService` returns null and editors fall back to the plain value. |
| Code serialization | Round-tripping the designer's changes back into `InitializeComponent` in `*.Designer.cs`/`*.Designer.vb`. The `Reset*`/`ShouldSerialize*` members the matrix already tracks exist for exactly this. |
| Editor/IDE surface | Where the designer actually runs. Worth deciding early, because it constrains everything above: an in-app design mode, a standalone tool, or an extension for an existing editor are materially different projects. |

Design-time attributes (`[Designer]`, `[Editor]`, `[DesignerSerializationVisibility]`, `[Browsable]`,
`[Category]`, `[DefaultValue]`) are already carried through migration, so existing consumer code should
not need editing when a surface arrives -- that was the point of keeping the shapes.

Related: the migrator no longer remaps `System.ComponentModel.Design` (it is partly in-box, and the
blanket remap hid `IDesignerHost`); `System.Windows.Forms.Design` and `System.Drawing.Design` still map
to `Majorsilence.Forms.Design`.

## Compiled `.resources`: the legacy (pre-extensions) layout

`RawResourcesReader` (`src/Majorsilence.Forms/RawResourcesReader.cs`) recovers the raw payload of entries
that `DeserializingResourceReader` refuses to hand back — a designer resource written through
BinaryFormatter throws `PlatformNotSupportedException` outright on .NET 9+, which is what left every
migrated `ImageList.ImageStream` null and every toolbar button image missing.

It parses only the layout the **extensions** writer emits (the header names
`System.Resources.Extensions.DeserializingResourceReader`), where each user payload is tagged with a
`SerializationFormat` and length-prefixed — which is what makes a payload extractable on its own, and what
any modern SDK build produces. A `.resources` written by the plain BCL `ResourceWriter` (a prebuilt
.NET Framework-era assembly) stores BinaryFormatter graphs with neither tag nor length, so an entry's
extent is only implied by where the next one starts. Reading those would mean sorting the data-section
offsets and slicing between them; not done, and untested against a real such file, so those entries are
still skipped rather than guessed at.

Also unresolved from the same area: `RawFormat.TypeConverterString` payloads are not converted (a `Font`
recorded that way still falls to the shim path), and `ToolBarButton.ImageIndex`/`ImageKey` remain stubs —
the legacy `ToolBar.Buttons` collection is not rendered at all, unlike `Items`.

## Telerik compat layer: genuinely deferred items

- **Advanced grid filtering (the composite filter model).** The per-column popup already does two
  conditions with And/Or, an Excel-style checklist and 11 operators, and the inline filter row and
  quick search are real. What does not exist is the composite/nested descriptor tree, cross-column OR
  (descriptors are combined with AND only), and Telerik's Filter Editor dialog. The data model and
  evaluator are perhaps 230 lines; the dialog is 400-600 lines of bespoke absolute-positioned UI in a
  layer that has no dialog-builder infrastructure. Deferred on the same reasoning as the scheduler
  calendar grid below: too large and too behaviourally rich to fake, and the marginal gain over
  two-condition filtering is small.
- **`RadGridView.UseScrollbarsInHierarchy`.** Stored, with nothing to gate: a child view is a painted
  read-only table, not a hosted grid, so there is no scroll region. Honouring it means building the
  hosted child grid. The 320px height cap that silently drops rows past roughly the thirteenth is part
  of the same gap.
- **`RadGridView.AutoSizeRows` (deferred 2026-09-30, #176).** It would forward to the core grid's
  `AutoSizeRowsMode`, which sizes rows as upstream's does since 2026-10-26. The Telerik flag is still
  stored only: Telerik sizes its rows by its own rules, which were not measured, so it does not take
  the WinForms ones.
- **Dock tool-window caption menu button (deferred 2026-11-04).** The close and pin caption buttons are
  drawn and honour `ToolCaptionButtons` (a docked strip's in ported mode, an auto-hide popup's always);
  Telerik's menu button, 20 before the pin, is not, and its place is left empty.
- **`RadCheckedDropDownList`'s check boxes (deferred 2026-09-30, #176).** The model is real (`CheckedItems`
  follows each item's `Checked`) but the drop-down is the plain `ComboBox` list, so a user cannot check
  anything: it needs a checked list as the drop-down, and a display of the checked items in the box.

`Majorsilence.Forms.Telerik` (`src/Majorsilence.Forms/Telerik/*.cs`) now covers every heavyweight Telerik
UI for WinForms surface previously tracked here (PDF viewer, rich text editor, spell checker, scheduler
data-binding + printing, desktop alerts, grid export suite, ribbon). `NamespaceMap.UnmappedTelerikTypes`
(`tools/Majorsilence.Forms.Migrator/NamespaceMap.cs`) is now empty — every type that was listed there has
a compat implementation and a migrator rewrite test. What remains below is deliberately out of scope, not
merely unimplemented yet.

| Item | Area | Why deferred |
|---|---|---|
| Month/week calendar grid UI | Scheduler | `RadScheduler` (`src/Majorsilence.Forms/Telerik/RadScheduler.cs`) implements a real data-binding layer, navigation, and a scrollable **agenda/list view** (appointments grouped by day) — this covers the audited Financial usage (`Reminders.vb`, print/export). The full Telerik month/week/day calendar *grid* rendering (drag-resize appointments, timeline swimlanes, etc.) was judged too large/behaviorally rich to fake and is not implemented; `GetMonthView()`/`GetWeekView()`/`GetDayView()`/`GetTimelineView()` return settable-but-not-rendered compat carriers so migrated code still compiles and runs against the agenda view. |
| Dragging windows to dock or float them; auto-hide slide animation and hover | Docking | Floating windows (`FloatWindow`, `DockState.Floating`) and auto-hide (tabs along the dock's sides, the slide-out popup, its pin and close buttons) are real as of 2026-11-04, as measured on Telerik, and are saved and loaded with the layout; what is not is dragging a window to dock or float it, the popup's slide animation (it shows at once) and opening it when the pointer rests on a tab. The split layout is real (the dock, split and document containers share their room by `Orientation`, `SplitterWidth`, `Collapsed` and `SizeInfo`, as measured on Telerik), as are tabs, captions, close boxes, hidden windows, the docking events and state save/load; dragging a splitter is not, and `SplitterCorrection`, which Telerik's layout does not read either, is stored. |
| `Telerik.WinControls.Themes` (e.g. `Office2007BlackTheme`) | Visual themes | Still unused by Financial (excluding `.bak` files) as of this audit. The migrator continues to warn-and-leave references under this namespace (`NamespaceMap.UnsupportedNamespaces`) rather than rewrite them into something that doesn't exist. |
| `Telerik.WinControls.Design`, `Telerik.WinControls.Primitives`, `Telerik.WinControls.Layouts` | Designer/primitive/layout infrastructure | Also warn-and-leave. Mapping `.Layouts` flat would require a type named `Dock` in `Majorsilence.Forms.Telerik`, colliding with `Control.Dock` resolution in VB consumers that import both namespaces. |

Consumers whose code uses the calendar grid UI need to either rewrite that feature against the agenda
view/`RadScheduler` data layer, or wait for month/week grid rendering to be picked up here.

## Packaging: what ships, and the two remaining decisions

**Mostly resolved (2026-08-27).** The gap this section used to describe -- `Majorsilence.Forms.WebDriver`
carrying a `PackageId`, a description and a `PackageOutputPath` while appearing in no publish list -- is
closed: `e65d30c` added it to both workflows, and the Windows-only trio (`WinForms`,
`WindowsFormsInterop`, `WindowsUIAutomation`) went with it via the windows-latest pack job.

**Superseded (2026-11-14): the lists are no longer in the workflows.** The pack lists moved into one place,
`build/build.cs` (`crossPlatformProjects` / `windowsProjects` / `mobileProjects`), which `dotnet.yml`,
`release.yml` and `publish-nuget.yml` all run through the `Pack` target -- so the "in one workflow's list but
not another's" gaps below (including `Mcp` missing from `release.yml`) cannot recur. The history that follows
refers to the old per-workflow `PACKABLE_PROJECTS*` env blocks.

Read the two workflows knowing which does what, or the lists look contradictory: **`release.yml` packs,
uploads artifacts and creates a *draft* GitHub release; it never holds nuget.org credentials. `publish-nuget.yml` is what actually pushes, and only when a human clicks Publish
on that draft.** So `publish-nuget.yml`'s `PACKABLE_PROJECTS` / `PACKABLE_PROJECTS_WINDOWS` is the
authoritative answer to "what goes to nuget.org": core, Avalonia, Headless, Uno, Telerik, Drawing.Common,
WebDriver, Wpf, Templates, Migrator and Mcp, plus the three Windows-only packages.

**Decision 1 -- the two shim facades stay unpublished, deliberately.** `Majorsilence.Forms.DrawingShims`
and `Majorsilence.Forms.WinFormsEnumShims` set `AssemblyName` to `System.Drawing.Common` and
`System.Windows.Forms` respectively. Both have a `PackageId`, so packing them is a one-line change; what
makes it a decision rather than an oversight is that they ship assemblies under **in-box identities**. A
consumer who installs one gets a `System.Windows.Forms.dll` out of a third-party package, colliding with
or outranking the real one in ways that are very hard to diagnose from the outside. Keep them
`ProjectReference`-only unless a concrete consumer turns up that cannot work any other way.

**Decision 2 -- resolved 2026-09-03: `Majorsilence.Forms.WinFormsShims.Compat` ships.** It
source-generates a `System.Windows.Forms`-namespace surface backed by this layer, for control libraries
that cannot rewrite their own public API namespace, and it packs itself as an analyzer
(`analyzers/dotnet/cs`). It is now in both publish lists. The reservation recorded here -- a package id
is permanent once pushed, so is the PoC the shape this feature keeps? -- was answered by deciding to
publish it for evaluation against real code, with the scope limits stated in the package's own README
(`Majorsilence.Forms.Drawing`'s sealed leaf types and Majorsilence-specific `EventArgs` are out of
scope; the README's own history is worth reading -- it started limited to public non-sealed
`Component`/`Control`/`WindowBase` types and was widened, 2026-09-05, to any public non-sealed class,
plus interfaces as parameter-only marker sub-interfaces, once static-utility-class forwarding needed
them).

Two things had to change before a publish list could have any effect:

- **It could not be packed at all.** An analyzer package carries no `lib`/`ref` assets, so NU5128 fires,
  and Release turns warnings into errors -- `dotnet pack` failed outright. It now carries the same
  `NoWarn` the Migrator does, for the same reason.
- **It declared no dependency on `Majorsilence.Forms`.** The generated types derive from that
  assembly's `Control`/`Component` hierarchy, so installing only the analyzer produces thousands of
  compile errors. A `ProjectReference` (packaging, not compilation -- the generator's own code does not
  use the assembly) makes `dotnet pack` emit the dependency at the matching version. `DevelopmentDependency`
  was removed with it: that flag makes the consuming reference private, which would have suppressed the
  very dependency being added, and a consumer puts the generated types in its own public API, so the
  runtime reference has to flow onward.

`samples/WinFormsCompatDemo` (renamed and moved from `src/Majorsilence.Forms.WinFormsShims.Compat.PoCTest`,
2026-09-05) -- the unmodified `using System.Windows.Forms;` sample the generator is validated
against -- was added to the solution so CI builds it. It compiles clean today, which makes it a
genuine end-to-end check on a package that is now published rather than a throwaway. It also
references the Avalonia backend and runs (`dotnet run --project samples/WinFormsCompatDemo`), so it
exercises the generator's static-utility-class forwarding (`Application`, `MessageBox`, ...) at
runtime, not just at compile time -- see its `RESULTS.md`.

**Half of one gap left, and it is in the smoke test rather than the publish.** `Migrator` and `Mcp` were
both in `publish-nuget.yml`'s list but **not** in `release.yml`'s -- and `release.yml` is the workflow
that runs on pull requests and main pushes. Their `dotnet pack` therefore ran for the first time
*during* the nuget.org publish, after a human had clicked Publish, with no draft artifact to inspect and
no earlier run to have caught a packaging error.

`Migrator` is now in `release.yml`'s `PACKABLE_PROJECTS` (2026-09-03), because the standalone
single-file binaries it used to publish there were dropped in favour of the tool package being the only
shipped form -- and that removed release.yml's only reference to the project, so the package had to take
its place. Note that the old `dotnet publish --self-contained` was a different operation that would
never have caught a bad `.nupkg` anyway. `WinFormsShims.Compat` went into both lists the same day (see
Decision 2). **`Mcp` is still missing from `release.yml`**; adding that one line is the rest of the fix.

**Not answerable from this repo:** whether each of these is actually *on* nuget.org today. The workflows
describe what the next published release would push, not what previous releases did.

## WinFormsShims.Compat: redesigned as generated copies (2026-10-24)

Everything under the `WinFormsShims.Compat` headings below describes the Roslyn source generator, which is
**gone**. It emitted thin subclasses and wrappers of the real types into `System.Windows.Forms`, and its
limits were structural: a sealed leaf needed a wrapper, `Control` could not be one (so `Dim c As Control =
someTextBox` needed an alias), events and enum properties needed shadowing, members with awkward
signatures were dropped, and a Roslyn generator cannot serve Visual Basic at all.

The replacement is `tools/CompatSync`: a single-file `dotnet` tool that copies `Majorsilence.Forms`,
`Majorsilence.Forms.Drawing.Common` and `Majorsilence.Forms.Avalonia` into git-ignored `generated/` folders
at build time and rewrites their namespaces to the real ones. The result is three ordinary assemblies
(`Compat`, `Compat.Drawing`, `Compat.Avalonia`) where `Control` is the real base class, nothing is dropped,
and VB compiles. The design notes live in `tools/CompatSync/README.md`; what the prototype turned up (string
literals, lost namespace nesting, merged-namespace collisions, types the BCL already ships) is why it is
rule-driven rather than a find-and-replace.

**Not carried over, and still open:**

- **Telerik.** The generator also mapped `Majorsilence.Forms.Telerik` onto `Telerik.WinControls.*`. A
  `telerik` entry in `compat-rules.json` (the namespace partition is in git history, in
  `WinFormsCompatGenerator.cs` before this commit) is the way back.
- **Other backends and targets.** Only the Avalonia desktop rows are generated. Uno, GTK, WPF, Headless and
  the browser/Android/iOS rows each need a `projects` entry and a csproj.
- **A behavioural test over a rendered form.** `Majorsilence.Forms.Headless` is not generated, so the
  Compat tests check structure (namespaces, resource names, backend discovery, construction), not pixels.
- **netstandard2.0 and net11.0.** The Compat projects target `net8.0;net10.0` only; the source projects'
  `netstandard2.0` row and the `net11.0` row an 11 SDK adds are not generated.
- **Running on Windows.** CI builds and tests the Compat projects on Windows, Linux and macOS (they pack on Linux), and the
  samples were run by hand on Linux and macOS; no compat app has been run interactively on Windows.
- **Compat csprojs are hand-mirrored.** Sources follow the real projects automatically; package references
  are checked by `ProjectDriftTests`, but embedded resources and `InternalsVisibleTo` friends are not.
- **`SystemColors` extras.** `AlternateRow`/`ButtonText` (and the matching pen/brush) exist only in
  Majorsilence.Forms; the generated build uses the framework's `SystemColors`, per the "use the in-box type"
  finding below, so they are removed there.

## WinFormsShims.Compat: event shadowing -- done for Control's own family (2026-09-05)

The generator's last named gap -- Majorsilence-specific `EventArgs` events (`Paint`, `MouseDown`,
`KeyDown`, ...) -- is closed for exactly the family `Control` itself declares. Scoped on 2026-09-05
(see the investigation this heading used to describe, and the commit that added `CompatSets`) and
implemented the same day once the shape of the work was clear enough to trust.

**The finding that set the shape held:** compat subclasses are flat -- `System.Windows.Forms.Panel :
Majorsilence.Forms.Panel` directly, never `System.Windows.Forms.Panel : System.Windows.Forms.Control`
-- so there is no compat-side inheritance chain to hang a single shadow on. The fix re-emits the
override/shadow triple on every one of the 252 compat subclasses that reaches an accessible,
overridable `On*` method and a matching event for a given family, walking each subclass's own
Majorsilence base chain individually (`FindReachableOverridableMethod`/`FindReachableEvent` in
`WinFormsCompatGenerator.cs`) rather than assuming ancestry from a shared compat `Control`. **104** of
the 252 reach at least one family.

Discovery turned out driven-by-data rather than a curated list: walking `Control`'s own declared
events (whose delegate's second parameter is a Majorsilence `EventArgs` subclass) found **26** event
families across **17** distinct `EventArgs` types -- more than the Paint/mouse/keyboard/drag set
originally scoped, including a `LongPress`/`Pinch`/`ScrollGesture`/`Swipe` gesture family that uses
the generic `EventHandler<T>` (needing no delegate copy, just reuse with the compat args type) rather
than a named delegate, and surfacing a real bug along the way: naming a generated file after
`delegateType.Name` collides for constructed generics, since every `EventHandler<T>` instantiation
shares that literal short name regardless of type argument. Fixed by detecting the generic case.
`Scroll` and `QueryAccessibilityHelp` are `add {} remove {}` no-op stubs with no `On*` method at all,
so they correctly fall out of the discovery rather than get a broken shadow.

Verified in `samples/WinFormsCompatDemo`: `Form1.cs` subscribes to `Paint`/`MouseDown`/`KeyDown` with
`+=`, including writing to `KeyEventArgs.Handled` (a settable property that round-trips to the real
underlying instance), and `BinaryRainPanel.cs` (added in the next entry below) overrides the
compat-typed `OnPaint(PaintEventArgs e)` and calls `base.OnPaint(e)` on every frame of a real
animation loop. Builds clean and *runs* -- `dotnet run --project samples/WinFormsCompatDemo` drives
real paint cycles through the override chain without crashing, not just a one-time compile check. See
`RESULTS.md` for the full writeup.

## WinFormsShims.Compat: a second namespace mapping for Drawing, and two bugs it surfaced (2026-09-05)

The generator was generalized from one hardcoded namespace to a list of mappings -- `Majorsilence.Forms
-> System.Windows.Forms` plus `Majorsilence.Forms.Drawing -> System.Drawing` -- running the same five
passes independently for each (`samples/WinFormsCompatDemo/BinaryRainPanel.cs`, a reimplementation of
`ControlGallery`'s Binary Rain example, is what motivated and validates it). Two bugs surfaced in the
process and are now fixed; both generalize beyond Drawing specifically, so worth knowing about for any
future mapping:

1. A safety check that seeded "already exists, don't redeclare" from every type Roslyn's merged
   namespace view reports blocked the generator's own `Font`/`SolidBrush` -- because a reference
   assembly forwarder stub for the full GDI+ surface (which many SDKs ship on non-Windows TFMs, and
   which resolves as a normal-looking symbol without being usable) looked identical to a real,
   already-declared type. Removed entirely: a type actually declared in source always wins name
   lookup over a mere forward, so no seeding was needed for that case either.
2. Widening the mapping made `TryTranslateType` recognize `Majorsilence.Forms.Drawing.Graphics`
   (sealed, no compat subclass) as a *mapped* type and reject the whole `PaintEventArgs.Graphics`
   property rather than pass it through -- a real regression, since that property worked fine as a
   plain passthrough before Drawing was a mapping at all. Fixing the passthrough case surfaced the
   more serious bug underneath: once a mapped-but-uncounterparted type became "pass through, don't
   reject" instead, `Brushes.Black` (declared `Brush`, but always a cached `SolidBrush` singleton the
   framework built once, never through the compat subclass) hit the *existing*, previously-untested
   downcast-to-compat-subclass logic and would have thrown `InvalidCastException` on every access.
   Fixed generator-wide: a class-type downcast on a returned value now casts with `as`
   (`TypeTranslation.IsReferenceDowncast`) instead of a hard cast, turning a guaranteed crash into
   `null` while leaving genuinely-safe cases (`Application.MainForm`, where the instance really is
   what the caller constructed) working as before.

See `RESULTS.md`'s matching entry for the concrete counts and code. At the time, Drawing's **sealed**
leaf types (`Font`, `SolidBrush`, `Graphics` itself) were still out of scope, confirmed empirically
rather than theoretical -- pass 1 excludes sealed types by the same rule it always has, but it cost far
more here, since real drawing code needs exactly these constantly. **Resolved the same day**, see the
next entry below.

## WinFormsShims.Compat: pass 1b wraps sealed leaf types (2026-09-05)

The gap immediately above is closed with a wrapper mechanism, generalizing the event-shadowing pass's
`EventArgs` wrappers with one addition: implicit conversion operators in both directions. A new pass
1b targets exactly pass 1's complement -- public, non-generic, *sealed* classes with an accessible
constructor -- and wraps 14 Drawing types (`Font`, `SolidBrush`, `Pen`, `Bitmap`, `FontFamily`, ...)
and, as a bonus nobody specifically asked for, 9 WinForms-mapping ones the generator had no previous
way to reach either (`ComputerInfo`, `GridItemCollection`, `ImageListStreamer`, ...). Each wrapper
forwards constructors, methods, AND properties (instance and static both) to the real instance it
holds, then declares `public static implicit operator` both ways -- which is what lets
`TryTranslateType` treat a wrapped type exactly like passthrough (no cast text emitted anywhere): a
compat instance passed to a still-Majorsilence-typed API, or an original instance hand back out as
the compat type, both just compile, the same as any user-defined implicit conversion.

`Graphics` itself still gets neither a subclass nor a wrapper, correctly: every one of its
constructors is `internal`/`private`, matching real `System.Drawing.Graphics` (nobody constructs one
directly there either). Pass 1b's own eligibility check treats "no accessible constructor" as
disqualifying, the same as pass 1's, rather than guessing at a public shape that isn't there.

**A real ordering bug surfaced and got fixed before this was trustworthy:** the first version placed
pass 1b immediately after pass 1 (per mapping), so a wrapped type's own constructor could only see
pass 1's subclass set -- not pass 2's enums or pass 3's interfaces, which hadn't run yet for that
mapping. `Font`'s constructor takes `FontStyle`/`GraphicsUnit` (both pass-2 enums); with the bug, it
silently fell back to the untranslated Majorsilence type instead of failing loudly, which would have
shipped with the wrapper's own public constructor signature leaking internal types. Fixed by moving
pass 1b to run only after passes 1-3 have completed for *every* mapping (matching how pass 4 already
works), with eligibility collected for all mappings before any wrapper body is generated.

See `RESULTS.md`'s matching entry for the full writeup. Still out of scope: a wrapper's
`Equals`/`GetHashCode`/`ToString`, if the original overrides them, forward as ordinary (non-`override`)
methods that hide `object`'s -- correct for direct calls, not through a boxed/`object`-typed
reference.

**Deliberately still out of scope:** any event family not declared directly on `Control` --
`TreeView.AfterSelect`, `DataGridView`'s editing events, `ListView`'s selection events, and similar
control-specific families further out. Widening pass 5 to walk those control-by-control, the same way
pass 1-4 already cover their non-event members, is the natural next increment here.

## WinFormsShims.Compat: what a real internal-code migration surfaces (scoped 2026-09-13)

**Status: scoping only, nothing implemented here.** Found by actually pointing a large, real WinForms
codebase (Majorsilence Reporting's `RdlViewer`, 9 files/~94 references, and `RdlDesign`, 119
files/~2,997 references — both already migrated once from real WinForms to `Majorsilence.Forms`
directly, then rewritten a second time to import the compat shim's namespaces instead) at the
generator as it exists after the entries above. `RdlViewer` was completed and shipped this way
(all fixes were consumer-side namespace qualification, no generator changes); the categories below are
what a from-scratch consumer would hit, roughly in order of how much they'd cost to close.

**1. Generated subclasses don't form their own hierarchy — this is the big one.** Confirmed with an
isolated 3-line repro against just the shim packages (no other project involved):
```csharp
using System.Windows.Forms;
Control v;
TextBox tb = new TextBox();
v = tb;   // CS0029: cannot implicitly convert 'System.Windows.Forms.TextBox' to 'System.Windows.Forms.Control'
```
Every pass-1 subclass derives from its *same-named real type* (`compat.TextBox : real.TextBox`), never
from another *generated* compat type — so `compat.Control` and `compat.TextBox` are unrelated siblings
in the compat namespace, even though `real.TextBox : real.TextBoxBase : real.Control` holds in the real
hierarchy. Any consumer code that stores a concrete control polymorphically (`Control v = someTextBox;`,
`Controls.Add(control)` where `Controls` is itself compat-typed, `is Control`/pattern-matching, a
`List<Control>`) breaks. This is exactly what the event-shadowing entry above found and worked around
for one specific case ("compat subclasses are flat... no compat-side inheritance chain to hang a single
shadow on") — but it generalizes far beyond events, to *any* polymorphic use of `Control`, `Brush`, or
any other type with subtypes, which is most of idiomatic WinForms code.

Why it's hard, not just unfinished: `compat.TextBox` has to literally derive from `real.TextBox` for
Majorsilence.Forms' own internals to treat an instance correctly (layout, rendering, event dispatch all
key off the real type). Making `compat.TextBox : compat.Control` instead would sever that — C# has no
multiple inheritance, so it can't be both. Three directions, roughly cheapest to most complete:
  - **(a) Do nothing further, document it** (what Reporting did for D12 in its own MIGRATION-NOTES.md —
    every affected variable/field is retyped to the real `Majorsilence.Forms.X`, which still works since
    every compat leaf transitively *is* the real base). Zero generator cost, but every consumer repeats
    the same investigation.
  - **(b) Add implicit conversion operators from each generated type to each of its real ancestors'
    compat counterparts** (`public static implicit operator System.Windows.Forms.Control(TextBox t) => t;`,
    one per ancestor, generated alongside the existing subclass). Fixes plain assignment and
    method-argument passing — the majority of real call sites — cheaply, reusing the exact mechanism
    pass 1b already uses for Drawing wrappers. Does **not** fix `is`/pattern-matching or anything that
    inspects the actual runtime type (`if (sender is Control c)` still fails, since the object's real
    runtime type is still `compat.TextBox`, unrelated to `compat.Control` at the CLR level) — and this
    pattern is extremely common in WinForms event handlers. Worth doing regardless, since it costs little
    and closes most of the gap, but should ship with the same honest caveat about `is`-checks that (a)
    already needs.
  - **(c) Full wrapper-based parallel hierarchy** — every generated type (not just sealed leaves)
    becomes a wrapper holding a real instance, with the *wrapper* classes deriving from each other,
    mirroring the real hierarchy. Fixes polymorphism and `is`-checks genuinely. Cost: loses "compat
    instance literally is the real type" for free — anywhere Majorsilence.Forms' own internals need a
    real instance (adding to a real `Controls` collection, virtual dispatch for overrides like `OnPaint`
    reaching the real rendering pipeline), the wrapper needs either a bridging adapter that's a real
    subclass forwarding virtual calls back into the wrapper (comparable in complexity to the runtime-host
    bridge `Majorsilence.Forms.WinForms`/`ToWinFormsControl()` already builds, not a small addition), or
    acceptance that overriding a virtual method on a compat type no longer participates in real
    rendering. This is a genuine redesign, not a patch — likely its own multi-session project, and it
    should start from a clear answer to "does anything in Majorsilence.Forms' internals branch on
    concrete WinForms type identity for its own controls (TextBox, Button, ...), or only on virtual
    `Control`-level members?" — if the latter, (c) is more tractable than it looks.

**2. Pass-1b wrappers don't implement `IDisposable`.** `SolidBrush`, `Bitmap`, `Font`, `Pen` (any
disposable sealed leaf) can't be used in a `using (...)` statement or have `.Dispose()` called directly
— `'SolidBrush': type used in a using statement must implement 'System.IDisposable'`. Straightforward:
when the wrapped real type implements `IDisposable`, have the wrapper implement it too and forward
`Dispose()` to the held instance (same forwarding-member mechanism the wrapper already uses for every
other method).

**3. Pass-1b wrappers only forward members *declared on the wrapped type itself*, not inherited ones.**
`Bitmap.Width`/`.Height` (declared on `Image`, `Bitmap`'s base) aren't forwarded, so `new
Majorsilence.Forms.Drawing.Bitmap(...)`'s compat wrapper is missing them entirely — `'Bitmap' does not
contain a definition for 'Width'`. Fix: when collecting a wrapper candidate's members to forward, walk
the real type's full base-class chain (up to `object`), not just its own declared members — same
principle as #1's polymorphism gap, but scoped to member *lookup* rather than type *identity*, so it's
a much smaller, self-contained fix (no hierarchy redesign needed, since wrappers hold-and-forward rather
than subclass).

**4. No namespace mapping below the two top-level ones.** `Majorsilence.Forms.Printing`,
`.Design`/`.Design.Behavior`, `.Drawing.Common`, `.Drawing.Drawing2D`, `.Drawing.Imaging`/`.Imaging.Metafiles`,
`.Drawing.Text` all stay real, unconditionally, because `NamespaceMapping` only lists
`Majorsilence.Forms`/`Majorsilence.Forms.Drawing` today. The "second namespace mapping" entry above
already generalized the pipeline to run per-mapping, so adding these should mostly be a matter of
listing them (each real WinForms namespace has a real counterpart: `System.Drawing.Printing`,
`System.ComponentModel.Design`, `System.Drawing.Drawing2D`, `System.Drawing.Imaging`,
`System.Drawing.Text`) — worth doing since real WinForms `PrintDocument`/`UITypeEditor`/`GraphicsPath`
usage is common and currently gets a hard "type not found," not even a degraded passthrough.

**5. No compat surface for the static side of no-constructor types.** `Graphics` (and anything else
excluded from both pass 1 and 1b for having no accessible constructor at all) gets *nothing* — not even
`Graphics.FromImage`/`.FromHwnd`, which are ordinary static factory methods unrelated to the
missing-instance-constructor problem. Pass 4 already forwards static members for genuinely-static
utility classes (`Application`, `MessageBox`); extending the same mechanism to the *static* members of
an otherwise-excluded instance class would close this without touching the instance-side exclusion
logic at all.

**6. Consequence worth documenting even if not fixable in the generator itself:** because generated
subclasses inherit real base members unchanged (#1's flip side, for *properties* not types), any
`Control`/`Form` member whose name collides with an enum type it uses (`BorderStyle`, `Cursor`,
`DialogResult`, `FormBorderStyle`, `SizeGripStyle`, `Control.MouseButtons`) makes the bare enum-type
reference in that scope resolve to the *member* instead, one incorrectly-inherited step before the type
system even gets involved (`CS0176`, not a shim-specific diagnostic). Consumers have to know to
namespace-qualify (`Majorsilence.Forms.BorderStyle.None`) rather than add a `using`. Not something the
generator can fix — but worth a call-out in the README's known-gaps list next to the existing ones,
since it's surprising and easy to burn time on without knowing it's a named, expected class of error.

See Majorsilence Reporting's `MIGRATION-NOTES.md` (`D12`, dated 2026-09-13) for the consumer-side
write-up of all six as lived experience, including the exact fix applied at each call site — useful as
worked examples if any of the above gets picked up here.

## WinFormsShims.Compat: items 2-5 implemented, item 1 partially (2026-09-13)

Implemented from the scoping above, same day:

- **#2 (wrapper `IDisposable`)**: a pass-1b wrapper now implements `System.IDisposable` and forwards
  `Dispose()` whenever the real type does, so `using (var b = new SolidBrush(...))` compiles.
- **#3 (wrapper inherited members)**: wrapper member collection now walks the real type's full base
  chain, not just its own declared members, so `Bitmap.Width`/`.Height` (declared on `Image`) forward
  correctly, with the most-derived declaration winning on a hide/override.
- **#4 (missing namespace mappings)**: added six more mappings --
  `Majorsilence.Forms.Printing`/`.Design`/`.Design.Behavior`/`.Drawing.Drawing2D`/`.Drawing.Imaging`/
  `.Drawing.Imaging.Metafiles`/`.Drawing.Text` -- to their real `System.*` counterparts. Verified via
  `samples/WinFormsCompatDemo/CompatSurfaceCoverage.cs`, which now compiles `PrintDocument`,
  `ComponentDesigner`, `Behavior`, `GraphicsPath`, `PixelFormat`, and `TextRenderingHint` from nothing
  but real namespace names.
- **#5 (no static surface for no-ctor types)**: a new pass 4b gives a type with no accessible
  constructor at all (`Graphics`) a static-only facade forwarding its public static members --
  `Graphics.FromHwnd`/`.FromImage` now resolve under `System.Drawing`, returning the real
  Majorsilence.Forms type (there is still no compat instance type to return instead, honestly).

**#1 (flat hierarchy / polymorphism), partially -- `Brush` only, not `Control`.** The scoping doc's
tier (b) ("add implicit conversion operators... reusing the exact mechanism pass 1b already uses for
Drawing wrappers") undersold the actual cost, found by trying it: C# allows at most one user-defined
conversion per implicit conversion. A pass-1 *subclass* reaches a wrapped root for free (one built-in
upcast, since it already inherits the real base, plus the root's own real-to-compat operator -- that's
the promised "cheap" case, and it's real). But every concrete GDI+ brush (`SolidBrush`,
`LinearGradientBrush`, ...) is itself a pass-1b *wrapper*, not a pass-1 subclass, since they're all
sealed -- and two sibling wrappers can't chain their own conversions into each other; that needs two
user-defined operators, which C# refuses. Fixed by emitting one extra, directly-computed bridging
operator on every wrapper that has a forced root as a real ancestor
(`SolidBrush -> Brush`, computed by walking `SolidBrush`'s real base chain during its own wrapper
generation). Verified two ways: `samples/WinFormsCompatDemo/CompatSurfaceCoverage.cs` now does
`Brush polymorphicBrush = brush;` (a `SolidBrush`) from nothing but real GDI+ names, and a standalone
runtime check (`Brush b = solid; g.FillRectangle(b, ...)` through real `Graphics`, not just a compile
check) actually painted the right pixel color, confirming the bridge produces a working instance, not
just a type that happens to satisfy the compiler.

**`Control` was tried the same way and reverted -- a real, demonstrated conflict, not a smaller
version of the same fix.** Making `Control` a wrapper (sealed, so nothing can derive from it) broke
`samples/WinFormsCompatDemo/BinaryRainPanel.cs`'s `RainCanvas : Control` outright (`CS0509: cannot
derive from sealed type 'Control'`) -- the exact sample pass 5's event shadowing exists to validate,
overriding `OnPaint` on a *directly*-subclassed `Control`. Unlike `Brush` (abstract in real GDI+, never
meaningfully subclassed directly), `Control` is genuinely used both ways -- as a polymorphic storage
type AND as something real code subclasses directly -- and those two goals are irreconcilable for the
same type under C#'s single inheritance: it cannot simultaneously be subclassable by consumer code and
be a wrapper with no subclassing of its own. `IsForcedPolymorphicRootNames` in
`WinFormsCompatGenerator.cs` now lists only `Brush`, with the full reasoning (including the exact
error hit) in a doc comment next to it, so this isn't rediscovered blind next time. `Control`'s gap is
still exactly what the scoping entry above describes: qualify the variable as the real
`Majorsilence.Forms.Control` instead. Tier (c) (full parallel wrapper hierarchy, deep enough to cover
`Control` too) remains unattempted and is still the honest answer for that specific case -- see the
scoping entry's own remarks on its cost.

## Done: screenshots from a desktop-hosted window

**Status: closed.** The WebDriver endpoint's `GET /session/{id}/screenshot` rendered only through
`HeadlessRenderer`, which refuses a window it does not host, so a desktop app on Avalonia answered `Window
is not hosted on the Headless backend`. It now falls back to `WindowBase.CapturePng ()`, which renders the
window's scene offscreen through `RenderFrame` -- the same pipeline every host's frame loop runs -- so it
needs nothing from the host toolkit. Headless windows keep `HeadlessRenderer.CapturePng`, so golden images
do not move. What it cannot show is what the host draws itself: the native title bar and natively hosted
controls (a web view). If those are ever wanted, the backend seam would need a host capture
(Avalonia's `RenderTargetBitmap`) that the endpoint prefers when present. The MCP client still translates
the old message, for apps built against an earlier release.

## Reimplemented where the BCL is already cross-platform (found 2026-09-17)

**Status: two concrete violations of "use the in-box type", found while pointing the compat shim at a
large VB codebase.** The rule this layer otherwise follows well: a type that ships in-box and works on
every platform should be used, not reimplemented. The whole cross-platform `System.Drawing` surface on
net10.0 is ten types, read straight out of the targeting pack
(`packs/Microsoft.NETCore.App.Ref/10.0.12/ref/net10.0/System.Drawing.Primitives.dll`): `Color`,
`ColorTranslator`, `KnownColor`, `Point`, `PointF`, `Rectangle`, `RectangleF`, `Size`, `SizeF`,
`SystemColors`. Eight of those ten this layer already uses as-is, and the `System.ComponentModel`
primitives (`Component`, `IComponent`, `IContainer`, `ISite`, `EventHandlerList`, `CancelEventArgs`,
...) are likewise used, not copied. `ComponentResourceManager` is reimplemented for a documented reason
that still holds (the BCL one needs `BinaryFormatter` and GDI+), and everything in
`System.Drawing.Common` -- `Font`, `Brush`, `Pen`, `Bitmap`, `Graphics`, `Icon` -- is genuinely
Windows-only since .NET 7, so those stay. The two below are the exceptions.

**1. `SystemColors` (`src/Majorsilence.Forms/SystemColors.cs`) duplicates the in-box
`System.Drawing.SystemColors`.** It already returns BCL `System.Drawing.Color`, and its doc comment
says the values are "mapped to Majorsilence.Forms theme colors" -- but the implementation is hard-coded
constants (`ButtonFace => Color.FromArgb (240, 240, 240)`), so as written it delivers nothing the in-box
type doesn't. It also costs something concrete now: because the BCL genuinely owns that name,
`WinFormsShims.Compat` has to SKIP relocating it (a second declaration is `CS0104`/`BC30560` at every
use site), so unmodified WinForms source binds to the BCL type regardless -- this copy is bypassed on
that path. Either delete it in favour of the in-box type, or make it actually theme-derived, which is
what the doc comment already promises and would be a real reason to keep it.

**2. `ColorTranslator` is reimplemented twice, on a premise that is factually wrong.**
`src/Majorsilence.Forms.Drawing.Common/ColorTranslator.cs` states it is a "Cross-platform replacement
for `System.Drawing.ColorTranslator` (which is Windows-only in System.Drawing.Common)" -- it is not in
System.Drawing.Common; it is in System.Drawing.Primitives, in-box and cross-platform, as the type list
above shows. `src/Majorsilence.Forms/WinFormsCompat.cs` has a second copy whose own comment says it
"wraps System.Drawing.ColorTranslator where available", which it does not -- it hand-rolls `FromHtml`.
The two copies have already drifted: on empty input the Forms one returns `Color.Empty`, the Drawing one
throws `ArgumentException`. Both already return BCL `Color`, so replacing them with the in-box type is
close to a drop-in, and collapses three implementations of one function to one.

## Browser blocking calls: re-evaluate when the platform moves

Issue #406. On the browser target the blocking modal APIs (`Form.ShowDialog`, `MessageBox.Show`, the
pickers' `ShowDialog`, `TaskDialog.ShowDialog`) throw `PlatformNotSupportedException` naming their
async form, because Avalonia.Browser's dispatcher has no nested frame and .NET has the page's only
thread. Measured with `samples/Gallery.Wasm`'s check (`tools/modal-check.mjs`), which CI's `wasm` job runs
with `--expect` on every PR; the reasoning is in
[`docs/backends.md`](docs/backends.md#browser-threading). Re-run the check, and turn the Avalonia
backend's `CanRunModalLoop` back on for the browser if a nested loop then works (and update the script's
`expected` table, which is what CI holds the browser to), when any of these lands:

- the CoreCLR browser runtime (expected around .NET 12);
- .NET using JSPI (JavaScript Promise Integration), which would allow synchronous waits on async browser work;
- WASM multithreading becoming supported rather than experimental (it does not let the main thread
  block today), or the deputy-thread proposal (dotnet/aspnetcore#54365) shipping.

Left over from the same work:

- **Android and iOS: measured, refused like the browser.** The Gallery.Wasm check, linked into
  `samples/Gallery.Android` and `samples/Gallery.iOS` (`tools/modal-check.sh` in each), found Avalonia's
  `Dispatcher.PushFrame` throwing a message-less `PlatformNotSupportedException` at once on an Android 15
  (API 35) emulator and an iOS 26.5 simulator (Avalonia 12.1.1, .NET 10, Debug builds) -- after the
  message box or native file picker was already on screen, never a hang. Their `CanRunModalLoop` is now
  false, so the blocking calls refuse up front; the async forms work on both. Results and versions are in
  [`docs/backends.md`](docs/backends.md#blocking-modal-calls-on-android-and-ios). Still open: re-run on
  a physical device and in a Release/AOT build (iOS device builds are always AOT), and on Android's CoreCLR
  runtime; re-check if Avalonia's Android or iOS dispatcher gains nested-frame support. The MFB analyzer
  is browser-only, so blocking calls in mobile code are not flagged at build time.
- **Accessibility DOM (browser):** popups (combo box lists, menu and context-menu drop-downs, tool tips)
  are mirrored and linked to their owners, and a polite/assertive live region announces live labels,
  status bars, dialogs and message boxes opening, focused value changes and
  `RaiseAutomationNotification`/`RaiseLiveRegionChanged` (docs/backends.md, "Accessibility DOM
  (browser)"). **Nothing has been tried with a real screen reader** -- it was verified by reading the DOM
  and recording the live regions' output in headless Chrome; VoiceOver/NVDA/JAWS behaviour inside
  `role="application"` with `aria-activedescendant` is the open question. Still not covered: grid and list
  view rows, arrow keys in an editable combo box, a form hidden with `Hide` (leaves the mirror only at
  the next repaint). Seen while building the check, not investigated here: a submenu opened from code
  (`ShowDropDown` on the parent's item, then on the submenu's) is drawn at the parent menu's top rather
  than beside its item, and the mirror reproduces the drawn position. (A menu drop-down opened from code
  also painted its background but not its items; that was the missing repaint on add, fixed below.)
- **Fixed: rendering of late controls and of dialogs (`?check=timeradd`, `dialogvisual`,
  `messageboxvisual`, `owneddialogvisual`).** A control added to a shown form never told its window to
  repaint -- not specific to `Timer.Tick`; the desktop Avalonia window polls for dirty controls every
  frame and hid it, the single view and the embedded presenter do not. On the single view a secondary
  window's size was read back from Avalonia layout that had not run yet, so a form sized one dimension
  at a time came out 0 wide (an owner that was not drawn) or laid out at another size than its view;
  the owner's `IsEnabled` disabled the dialog inside it, so no dialog could be clicked; and on every
  backend a client area filled to its edges painted over the right and bottom frame.
- **Single-view secondary windows have no caption and open at the top-left.** `Form` hides its title
  bar on every single-view window, which is right for the root but leaves a dialog with no title and no
  way to tell it from content; and `AvaloniaPlatformBackend.GetScreens` returns nothing there, so
  `CenterParent`/`CenterScreen` do not move it. Giving the single view one screen (the root view) needs
  `Location`, `PointToScreen` and `DesktopScaling` to agree on one unit first: today `Location` is the
  view's logical pixels, `PointToScreen` is whatever the Avalonia platform's `TopLevel.PointToScreen`
  returns, and `ScreenBounds` scales the size by the render scaling -- equal only at a device pixel
  ratio of 1, which is all the headless-Chrome check covers. Measure on a HiDPI browser and on Android.

## SkiaSharp 4: what the upgrade left (2026-12-24)

The move from SkiaSharp 3.119.4 to 4.159.0 fixed #813 (a native font freed while its own native call ran)
and changed nothing else on purpose. Two things are left.

- **The obsolete calls.** SkiaSharp 4 marks obsolete the methods that build an `SKPath` in place
  (`MoveTo`, `LineTo`, `AddRect`, `Close`, ...: `SKPathBuilder` replaces them), the `SKCanvas`
  `DrawBitmap`/`DrawImage` overloads without `SKSamplingOptions`, `DrawText (string, float, float, SKFont,
  SKPaint)` and `SKTypeface.ContainsGlyph`. About 110 calls, 89 of them in `Majorsilence.Forms.Drawing.Common`
  (`GraphicsPath` and `Region` keep a path they add to). They still work, at a price: Skia's path is no longer
  changed in place, so SkiaSharp 4 gives a path that is added to an `SKPathBuilder` of its own, 88 B a path
  (`FillPolygon`, `SetClipRegion` and `PathAddString` in `AllocationBaseline.txt` rose by it). Building through
  one reused builder gets that back. `Directory.Build.props` keeps CS0618
  a warning in the seven projects that call SkiaSharp; moving the calls is done when that exemption is gone.
  The image overloads need care: the replacement names the sampling, where the old one took it from the paint.
- **Uno 7.** Uno stays on 6.5.237 and `SkiaSharp.Views.Uno.WinUI` on 3.119.4, which run on SkiaSharp 4.159.0
  (every member they reference is still there, and `Gallery.Uno` draws). Uno 7.0 renames the desktop runtime
  packages (`Uno.WinUI.Runtime.Skia.X11` is `Uno.WinUI.Runtime.X11`, and so on), no longer brings SkiaSharp
  with them (`Uno.WinUI.Composition.Skia` does), and builds an application only from an `Uno.Sdk` project
  (UNOB0029), so `Gallery.Uno`, `EmbeddingUno` and every application on `Majorsilence.Forms.Uno` have to be
  converted. The backend itself has one compile error against it (`WindowActivationState` in
  `UnoWindowHost`). `SkiaSharp.Views.Uno.WinUI` 4.x needs Uno 7, so it moves then.
