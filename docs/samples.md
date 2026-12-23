## Majorsilence.Forms Samples

Every sample lives under `samples/`. Unless noted otherwise, each one runs with:

```bash
dotnet run --project samples/<Name>
```

You need the .NET 10 SDK (<https://dotnet.microsoft.com/download>); the repo targets `net10.0` via
`_TargetFramework` in `Directory.Build.props`. In an IDE, open `Majorsilence.Forms.slnx`, set the
sample as the startup project, and launch it.

`Gallery.Android` and `Gallery.iOS` are in `Majorsilence.Forms.slnx`, but compile as empty stub
libraries unless the matching workload is installed: `Directory.Build.props` sets
`EnableMobileHeads=true` when it detects the `android` workload on disk (Visual Studio's ".NET
Multi-platform App UI development" install does this), and only then do they build as real
`net10.0-android` / `net10.0-ios` apps. So a plain `dotnet build` / `dotnet test` at the repo root
still works without any platform workload. Force it with `-p:EnableMobileHeads=true`.

`EnableMobileHeads` is an umbrella, not a switch: it resolves into `EnableAndroidHead` (which also
requires the android workload to be present) and `EnableIOSHead` (which also requires macOS), and the
projects key on those. To ask for exactly one platform — which is what you want on a machine or CI
runner that has only one of the two workloads — pass `-p:EnableAndroidTarget=true` or
`-p:EnableIOSTarget=true` instead.

| Sample | What it shows | Platforms |
|---|---|---|
| [`ControlGallery`](#controlgallery) | Every built-in control (a library — see the heads below) | — |
| [`Gallery.Avalonia`](#galleryavalonia) | The gallery on the default backend, incl. headless rendering | Windows, macOS, Linux |
| [`Gallery.Uno`](#galleryuno) | The same gallery on the Uno backend | Desktop (verified on macOS) |
| [`Gallery.Gtk4`](#gallerygtk4) | The same gallery on the GTK 4 backend (gir.core) | Desktop with GTK 4 (verified on Wayland) |
| [`Gallery.Wasm`](#gallerywasm) | The same gallery in the browser | WebAssembly |
| [`Gallery.Android`](#galleryandroid-android-only-work-in-progress) | The same gallery on Android | Android |
| [`Gallery.iOS`](#galleryios-ios-only-unverified) | The same gallery on iOS | iOS |
| [`Explorer`](#explore) | A Windows Explorer clone | Windows, macOS, Linux |
| [`Outlaw`](#outlaw) | An Outlook clone | Windows, macOS, Linux |
| [`PointOfSale`](#pointofsale) | A full client/server LOB app | Windows, macOS, Linux |
| [`ThemeStudio`](#themestudio) | Live CSS theme editor and preview | Windows, macOS, Linux |
| [`MediaPlayer`](#mediaplayer) | A video player: `MediaPlayerControl`, through the system's own player or LibVLC | Windows, macOS, Linux (needs GStreamer or libvlc) |
| [`Charts`](#charts) | Column, line, area, bubble, doughnut, stacked bar, range, waterfall, dumbbell, bullet, funnel and treemap charts, histograms, box plots, heatmaps, candlesticks, radar and polar charts, gauges and number tiles, with a drill-down, live data, 100,000 points, two value axes, reference lines, notes, printing, zooming and selection | Windows, macOS, Linux |
| [`CssShowcase`](#cssshowcase) | One small window styled by the newer theme CSS: transitions, gradients, shadows, focus rings, `@media`, `@keyframes` | Windows, macOS, Linux |
| [`EmbeddingAvalonia` / `EmbeddingUno` / `EmbeddingWinForms` / `EmbeddingGtk4`](#embeddingavalonia--embeddinguno--embeddingwinforms--embeddinggtk4) | Majorsilence.Forms hosted *inside* a native app | Desktop (WinForms: Windows only; Gtk4: needs GTK 4) |
| [`WinFormsInterop`](#winformsinterop-windows-only) | Bi-directional `System.Windows.Forms` interop | Windows |
| [`WinFormsCompatDemo`](#winformscompatdemo) | Source-generated `System.Windows.Forms` namespace, no real WinForms assembly | Windows, macOS, Linux |
| [`AutomationTarget`](#automationtarget) | An app that exposes its own automation endpoint | Windows, macOS, Linux |

### ControlGallery

`ControlGallery` shows off the various controls and features currently available in
`Majorsilence.Forms` — one demo panel per control.

It is a **backend-agnostic library**, not a runnable app: it holds the shared `MainForm` and demo
panels and references no backend, so it can be hosted by each backend's own app head without
dragging the other backends' dependencies into the process. Run one of the `Gallery.*` heads below.

![Windows ControlGallery Screenshot](controlgallery-windows.png "Windows ControlGallery Screenshot")

### Gallery.Avalonia

The desktop head for `ControlGallery`, on the default (Avalonia) backend:

```bash
dotnet run --project samples/Gallery.Avalonia
```

It can also render the gallery offscreen through the Headless backend, which is what CI and
pixel-diff checks use:

```bash
dotnet run --project samples/Gallery.Avalonia -- --render-headless out.png 1100 750 --select-row 0
```

### Gallery.Uno

The same `MainForm`, hosted by an Uno app head on the Uno backend — see
[`backends.md`](backends.md) for how the backend implements the seam.

```bash
dotnet run --project samples/Gallery.Uno
```

Needs a windowing session, so it is not part of the headless CI build. Its Uno packages restore from
nuget.org via the sample's own `nuget.config`, and it manages its own package versions independently
of the repo's central package management. Verified launching and rendering the full gallery on macOS.

### Gallery.Gtk4

The same `MainForm`, hosted on the GTK 4 backend (gir.core) — see [`backends.md`](backends.md) for
how the backend implements the seam.

```bash
dotnet run --project samples/Gallery.Gtk4                    # full ControlGallery
MF_GTK4_DEMO=1 dotnet run --project samples/Gallery.Gtk4     # tiny render + input smoke form
MF_GTK4_WEBVIEW=1 dotnet run --project samples/Gallery.Gtk4  # a WebBrowser on WebKitGTK 6.0
```

Needs a display session (X11/Wayland) and the GTK 4 native libraries, so it is not part of the
headless CI build (the webview form additionally needs `libwebkitgtk-6.0`). Its `GirCore.*` packages
restore from nuget.org via the sample's own `nuget.config`, and it manages its own package versions
independently of the repo's central package management. `MF_GTK4_SELFTEST=1` runs a non-interactive
check and exits — a render/loop/timer check with `MF_GTK4_DEMO=1`, or a navigate + script round-trip
with `MF_GTK4_WEBVIEW=1`. Verified launching and rendering the full gallery on Wayland.

### Gallery.Wasm

The same `MainForm` again, running in the browser on the Avalonia backend's `net10.0-browser` target.
Needs the wasm-tools workload once, then a publish:

```bash
dotnet workload install wasm-tools
dotnet publish samples/Gallery.Wasm -c Release -o out
```

Serve `out/wwwroot` with any static file server and open `index.html` — `dotnet run` does not serve a
WebAssembly SDK project.

CI publishes this bundle on every PR (the `wasm` job in `.github/workflows/dotnet.yml`, artifact
`gallery-wasm`) and attaches it to each GitHub Release, so you can download and serve it without a
toolchain. The live copy at [forms.majorsilence.com/gallery](https://forms.majorsilence.com/gallery/)
is built from a separate repo.

> **Known gap: the gallery's icons don't render in the browser.** There is no real filesystem in the
> browser, and the `WasmFilesToIncludeInFileSystem` item in `Gallery.Wasm.csproj` that is meant to
> preload the images into the in-memory one has no effect here: it is only consumed by the
> `_WasmGenerateAppBundle` target, which is gated on `$(WasmGenerateAppBundle) == 'true'` and so never
> runs under `Microsoft.NET.Sdk.WebAssembly` (this project evaluates that property to `false`). The
> item is populated and then silently ignored — no warning. `ImageLoader.Get` therefore misses every
> file, and `Bitmap(string)` degrades to a 1×1 placeholder rather than throwing, so the app boots
> cleanly with invisible icons. The same applies to `Gallery.Android` and `Gallery.iOS`. Making the
> images `EmbeddedResource`s of `ControlGallery` would fix all three at once.

**The browser-head checks** (`ModalCheckForm.cs`, issue #406). Open the published bundle with
`?check=<name>` and the page runs one check instead of the gallery, writing `MFCHECK` lines to the
browser console: the blocking modal calls (`showdialog`, `messagebox`, `commondialog`, `taskdialog`),
their awaitable forms (`showdialogasync`, `messageboxasync`, `taskdialogasync`), `a11y`, a form for
reading the [accessibility DOM](backends.md#accessibility-dom-browser), and four rendering checks:
`timeradd` (controls added from a `Timer.Tick` after the form is up reach the canvas and the
accessibility DOM) and `dialogvisual`, `messageboxvisual`, `owneddialogvisual` (while an awaited dialog is
open its owner -- the root form, or a second top-level form -- is still drawn behind it, its frame is
drawn whole, and a click on its OK button answers it). `clipboard` pastes with Ctrl+V; it
replaces what is on the clipboard, so it runs only when `tools/modal-check.mjs` opens the page. `launcher` asks for a
link to be opened: the script puts a stand-in for `window.open` in the page, so no tab opens, and checks the address asked
for and the answers when a tab opens and when the popup blocker refuses one. `tools/modal-check.mjs` runs them all in headless
Chrome -- Node 22+ and a local Chrome/Chromium, nothing installed, nothing fetched -- and reports each as
RETURNED, THREW or HUNG (one page load per check, since a hang would stop the rest). A rendering check
logs a `SNAP` line saying what the screen should show; the script screenshots the page then, reads the
pixels, clicks the dialog's OK button, and prints what matched (`snap ok`) and what did not
(`snap FAIL`):

```bash
dotnet publish samples/Gallery.Wasm -c Release -o out
node samples/Gallery.Wasm/tools/modal-check.mjs out/wwwroot            # all checks
node samples/Gallery.Wasm/tools/modal-check.mjs out/wwwroot a11y       # just one
node samples/Gallery.Wasm/tools/modal-check.mjs out/wwwroot --expect   # pass/fail, as CI runs it
```

Without `--expect` it only reports (exit 0 whatever happened), which is what you want when measuring a
platform change. `--expect` compares each check with the `expected` table at the top of the script --
the blocking calls THROW `PlatformNotSupportedException` naming their async form, the awaited calls
RETURN (`OK`, `Cancel`, `OK`), neither leaves a dialog open or the owner disabled, the accessibility DOM
mirrors the check form's controls with the expected roles and ARIA attributes -- and, after each of the
`a11y` check's steps (a combo box list, a menu and submenu, a tool tip, a status bar and live label, a
notification, a message box, each opened and closed), the popups' roles and links, the focus, exactly
the expected live-region announcements and no ARIA reference to a missing element -- every rendering check's
`SNAP` matches the screenshot and its click answers the dialog, nothing HANGs and the page throws
nothing -- prints a `MISMATCH` line for each difference and exits 1 if there is any (2 if
it could not run at all). `--report=<file>` writes every result as JSON. When the platform moves and a
blocking call starts to work, that table is what changes.

CI runs `--expect` in the `wasm` job of `.github/workflows/dotnet.yml`, after the boot smoke test and
the bundle upload, against the Chrome preinstalled on the ubuntu runner; on a failure it uploads the
log, the report and a screenshot per check as the `gallery-wasm-modal-check` artifact.

`CHROME` points it at a browser elsewhere, `MF_CHECK_CHROME_ARGS` adds Chrome flags (CI passes
`--no-sandbox`), `MF_CHECK_TIMEOUT_MS` is how long a check may take before it counts as HUNG (default
20000), `MF_CHECK_SCREENSHOTS=<dir>` saves what each page showed, and `MF_CHECK_VERBOSE=1` echoes the
whole console. What the checks found is in
[Browser threading](backends.md#browser-threading). The head also references the browser-blocking-call
analyzer, so a blocking call added to it fails the Release build (`MFB001`-`MFB003`).

The same form is linked into the Android and iOS heads, which run one check instead of the gallery when
launched with a `check` intent extra (Android) or `MF_CHECK` in the environment (iOS). There, a
watchdog thread logs `HUNG` if a call has not come back after 10 s, and a `PUMPED` line says how often
the UI thread's timers ran during the call. Each head's `tools/modal-check.sh` runs the modal checks
against an emulator or simulator that is already running and summarises them (`a11y` and the rendering
checks read the browser's DOM and screenshots, so only the browser harness runs them):

```bash
# Android: a running emulator, adb on PATH
dotnet build samples/Gallery.Android -t:Install -p:EnableAndroidTarget=true
samples/Gallery.Android/tools/modal-check.sh                     # MFCHECK lines are in logcat, tag MFCHECK

# iOS: a booted simulator
dotnet build samples/Gallery.iOS -p:EnableIOSTarget=true -p:RuntimeIdentifier=iossimulator-arm64
xcrun simctl install booted samples/Gallery.iOS/bin/Debug/net10.0-ios/iossimulator-arm64/Gallery.iOS.app
samples/Gallery.iOS/tools/modal-check.sh showdialog messagebox   # MFCHECK lines are on the app's stdout
```

Results: [Blocking modal calls on Android and iOS](backends.md#blocking-modal-calls-on-android-and-ios).

There's no separate WASM package: `Majorsilence.Forms.Avalonia` multi-targets `net10.0-browser`
alongside its desktop TFMs, and startup is async and host-driven rather than a blocking
`Application.Run` (`samples/Gallery.Wasm/Program.cs` is a one-liner over
`Application.RunBrowserAsync`). This is a young path, not part of the headless CI build — see
[Single-view platforms](backends.md#single-view-platforms-browser-android-ios) for how it works and
what doesn't work there (no WebView, no window chrome, popup-dismissal gap).

### Gallery.Android (Android-only, work in progress)

> ⚠️ Android/mobile support is early. It has had an initial real-device pass — the gallery boots (an
> AppCompat-theme startup crash was found and fixed there), and tap hit-testing, render scaling and
> touch scroll/flick are confirmed working — but the on-screen keyboard, safe-area insets, rotation
> and full control coverage have not had the same testing as the desktop/browser backends. Expect
> rough edges.

Runs the same `ControlGallery` `MainForm` on the Avalonia backend's Android target, hosted by a single
Activity. Requires the `android` workload:

```bash
dotnet workload install android
dotnet build samples/Gallery.Android -t:Run
```

Once the `android` workload is installed, `Directory.Build.props` detects it and switches this
project from its stub build to the real `net10.0-android` head automatically (so Visual Studio just
works — set it as the startup project and press F5 against an emulator). Pass
`-p:EnableAndroidTarget=true` to force it, e.g. on a machine where the auto-detection misfires; that
one is ungated, so a missing workload fails the build rather than silently reverting to the stub.

CI publishes a sideloadable APK + AAB on every PR (the `android` job in
`.github/workflows/dotnet.yml`, artifact `gallery-android`) and attaches them to each GitHub Release.
They are signed with the .NET Android debug key — fine for sideloading, not for the Play Store.

In the solution but stubbed out without the workload — see the comment at the top of
`samples/Gallery.Android/Gallery.Android.csproj` for how. Android shares the browser's
[single-view host](backends.md#single-view-platforms-browser-android-ios), so the same window-chrome
and WebView limitations apply.

### Gallery.iOS (iOS-only, unverified)

> ⚠️ iOS is the least-proven backend: it was written from Avalonia.iOS's decompiled API and standard
> .NET-for-iOS conventions. CI's `ios` job compiles the real head, on Linux; launching it in a simulator
> is a separate job (`ios-smoke`) that runs only when the CI workflow is started by hand. The `ios` job
> is still `continue-on-error`, and nobody has run the app interactively on a device. Treat rough edges
> as expected, not as a regression.

Runs the same `ControlGallery` `MainForm` on the Avalonia backend's iOS target, hosted by a single
`UIViewController`. To build and run it, on a Mac with the `ios` workload:

```bash
dotnet workload install ios
dotnet build samples/Gallery.iOS -t:Run
```

To build the simulator `.app` on Linux, without Xcode (compiled with Native AOT rather than Mono; needs
the .NET 10 SDK in a folder you can write to, and a Mac to run the result):

```bash
dotnet build/build.cs -- --target=SampleIos --workloads=ios   # sample-out/gallery-ios-simulator.zip
```

As with `Gallery.Android`, `Directory.Build.props` switches this from a stub to the real
`net10.0-ios` head automatically once a mobile workload is present — but only on macOS, since the
`ios` workload exists nowhere else. Force it with `-p:EnableIOSTarget=true`; prefer that over the
`EnableMobileHeads` umbrella, which on a Mac without the `android` workload would also ask for the
`net10.0-android` row and fail.

CI publishes a zipped iOS-simulator `.app` on every PR when the build succeeds (the `ios` job,
artifact `gallery-ios`) and attaches it to each GitHub Release. There is no signed device `.ipa` —
that needs an Apple distribution certificate.

In the solution but stubbed out except on macOS with the workload, for the same reason as
`Gallery.Android` — see the comment at the top of `samples/Gallery.iOS/Gallery.iOS.csproj`. iOS shares the same
[single-view host](backends.md#single-view-platforms-browser-android-ios) as browser and Android.

### Explore

`Explore` is a clone of Windows' Explorer application, exercising file browsing, tree navigation, and
list views end to end. The project lives in `samples/Explorer` and is named `Explore.csproj`.

```bash
dotnet run --project samples/Explorer
```

Verified running on Windows, Ubuntu, and macOS.

#### Windows

![Windows Explore Screenshot](explorer-windows.png "Windows Explore Screenshot")

#### Ubuntu AMD64

![Ubuntu Explore Screenshot](explorer-ubuntu.png "Ubuntu Explore Screenshot")

#### macOS

![Mac Explore Screenshot](explorer-osx.png "Mac Explore Screenshot")

### AutomationTarget

A deliberately small app that starts a `WebDriverServer` on itself, so there is something real to drive
while learning the automation tooling — from the [MCP server](../tools/Majorsilence.Forms.Mcp), a Selenium
client, or plain `curl`.

```bash
dotnet run --project samples/AutomationTarget -- --webdriver 4444
```

It prints the endpoint and the commands to drive it. `--webdriver <port>` picks the port (default 4444);
`--no-webdriver` runs it as an ordinary app. Each control demonstrates one thing a client has to cope
with — a control that refuses to be clicked, one that only becomes enabled once a checkbox is ticked, and
one deliberately left unnamed — and every action is logged on screen and to stdout, so you can check a
client's claims against what the app actually saw.

See [`samples/AutomationTarget/README.md`](../samples/AutomationTarget/README.md) for the control-by-control
breakdown, and [Automation & UI testing](automation.md) for the tooling itself.

### Outlaw

`Outlaw` is a clone of Microsoft's Outlook, showing off how `Majorsilence.Forms` can be used to create a complex modern application.

```bash
dotnet run --project samples/Outlaw
```

![Windows Outlaw Screenshot](outlaw-windows.png "Windows Outlaw Screenshot")

### PointOfSale

A complete line-of-business application split across four projects, rather than a single-window demo
— the shape a real Majorsilence.Forms app takes:

| Project | Role |
|---|---|
| `PointOfSale.Client` | The Majorsilence.Forms desktop app (forms, panels, custom controls, services) |
| `PointOfSale.Api` | An ASP.NET Core minimal API with JWT auth and role-based policies |
| `PointOfSale.Contracts` | DTOs shared by both sides |
| `PointOfSale.Data` | EF Core + SQLite persistence and seeding (covered by `tests/PointOfSale.Data.Tests`) |

Start the API first, then the client — the client reads `ApiBaseUrl` (and its kiosk-mode settings)
from its own `appsettings.json`, defaulting to `http://127.0.0.1:5000`:

```bash
dotnet run --project samples/PointOfSale/PointOfSale.Api
dotnet run --project samples/PointOfSale/PointOfSale.Client
```

The API creates and seeds a local `pos.db` on first run. The default JWT signing key in
`appsettings.json` is a placeholder, not a secret — override it in `appsettings.Development.json` or
the environment.

### ThemeStudio

A desktop app for writing [CSS themes](theming.md): a CSS editor on the left, one of every themable
control on the right, and the parser's diagnostics underneath. Every edit re-applies the sheet (to the
Studio's own window too), an opened file is watched on disk so an external editor or a coding
assistant can drive it, and **Copy reference for AI** puts the complete theming reference on the
clipboard for prompting an assistant.

```bash
dotnet run --project samples/ThemeStudio                                       # start from the Light theme as CSS
dotnet run --project samples/ThemeStudio -- samples/ThemeStudio/Themes/ocean.css   # open and watch a theme
dotnet run --project samples/ThemeStudio -- --render-headless out.png samples/ThemeStudio/Themes/paper.css --tab 1
```

The last form renders the preview to a PNG with no display (tabs: 0 inputs, 1 lists and grids,
2 menus and chrome, 3 token swatches, 4 native Avalonia) and exits non-zero if the theme has errors.
`--tab` also opens the window on that tab. Tab 4 hosts real Avalonia controls, themed by the same sheet
through `Majorsilence.Forms.Theming.Avalonia` (see [theming-avalonia.md](theming-avalonia.md)). They
exist only on the Avalonia backend, so a headless render shows a note there instead.

`samples/ThemeStudio/Themes/` ships example themes to start from: `light.css` and `dark.css` (a
matched light/dark pair sharing one accent and identical control rules, so an app can switch modes
without anything moving), `ocean.css` (deep blue), `graphite.css` (neutral dark, amber accent, flat
controls), `paper.css` and `parchment.css` (warm light themes with serif body text).

### CssShowcase

A small sign-in-and-settings window whose whole look comes from one stylesheet,
[`samples/CssShowcase/showcase.css`](../samples/CssShowcase/showcase.css), written with the newer parts of
the [theme CSS](theming.md): an `oklch()` brand colour with shades derived by relative colours and
`color-mix()`, `rem` sizes, gradient and inset-highlight buttons whose `:hover` / `:active` rules only
change a rule variable and fade between states with `transition`, a keyboard-only `:focus-visible`
outline that springs in with `@keyframes`, text boxes with an outline focus ring, cards with layered
blurred shadows, a progress bar that breathes with an infinite animation, and a dark palette under
`@media (prefers-color-scheme: dark)` that follows the operating system while the app runs.

```bash
dotnet run --project samples/CssShowcase                                       # the copy beside the app
dotnet run --project samples/CssShowcase -- samples/CssShowcase/showcase.css   # edit the file; each save re-applies
dotnet run --project samples/CssShowcase -- --render-headless out.png [--dark] [--hover] [--focus]
```

The last form renders the window to a PNG with no display -- dark mode, the first button hovered, or
keyboard focus moved with Tab -- and exits non-zero if the sheet has errors.

### ThemeStudio.WinForms

The Windows-only head of the Theme Studio for **real `System.Windows.Forms`** apps
([theming-winforms.md](theming-winforms.md)): the same editor and diagnostics, with a preview of one
of each WinForms control the applier maps, themed through `Majorsilence.Forms.Theming.WinForms`. The
diagnostics list adds what WinForms could not express (info / warning) to the parser's own.

```bash
dotnet run --project samples/ThemeStudio.WinForms                                       # start from the Light theme as CSS
dotnet run --project samples/ThemeStudio.WinForms -- samples/ThemeStudio/Themes/graphite.css   # open and watch a theme
dotnet run --project samples/ThemeStudio.WinForms -- --screenshot out.png samples/ThemeStudio/Themes/graphite.css
```

`--screenshot` renders the preview with `Control.DrawToBitmap` — the window is shown off-screen at zero
opacity for the capture (WinForms has no headless backend, so a desktop session is still required) —
and exits non-zero on parse errors.

### EmbeddingAvalonia / EmbeddingUno / EmbeddingWinForms / EmbeddingGtk4

The reverse hosting direction: an ordinary Avalonia, Uno, classic WinForms, or GTK 4 application that
uses Majorsilence.Forms objects as if they were its own native ones.

```bash
dotnet run --project samples/EmbeddingAvalonia
dotnet run --project samples/EmbeddingUno
dotnet run --project samples/EmbeddingWinForms   # Windows only
dotnet run --project samples/EmbeddingGtk4       # needs a display + GTK 4
```

Each window puts native host controls and an embedded Majorsilence.Forms scene side by side, and
demonstrates the embedding seams. `EmbeddingWinForms` also themes both halves from one stylesheet,
`Themes/graphite.css`, through `WinFormsCssTheme` (see [theming-winforms.md](theming-winforms.md));
pass `--no-theme` for the untreated look. `EmbeddingAvalonia` does the same through `AvaloniaCssTheme`:
its **Apply ocean.css** button, or `--theme file.css`, applies one stylesheet to both halves, and
`--render-headless out.png` draws the window offscreen and exits (see
[theming-avalonia.md](theming-avalonia.md)):

- `ToAvaloniaControl()` / `ToUnoControl()` / `ToWinFormsControl()` / `ToGtkWidget()` — a Majorsilence
  control hosted as a native one via `MajorsilenceFormsPresenter`.
- `ToAvaloniaWindow()` / `ToUnoWindow()` / `ToWinFormsForm()` / `ToGtkWindow()` — a Majorsilence
  `Form`'s backend window handed back to the host. Avalonia, WinForms and GTK 4 get a genuine
  OS-level modal dialog; Uno has no owner concept in this backend, so it gets an independent
  top-level window ("Open as Uno window") and `Form.ShowDialog(parent)` is the way to get modal
  behaviour there.
- `NativeControlHost` — a native button hosted *inside* the Majorsilence scene, the other direction
  again (all four backends; on GTK 4 it composites cleanly with no airspace problem). See
  [`native-interop.md`](native-interop.md).

The Avalonia and Uno ones also toggle the host theme, so you can watch Majorsilence.Forms controls
follow it. The WinForms one is Windows-only and exists as the port-one-control-at-a-time migration
path — see [The WinForms backend](backends.md#the-winforms-backend). The GTK 4 one runs its host
`Gtk.Application`'s loop, with the Gtk4 backend running inside it (`EMBED_SELFTEST=1` for a
non-interactive check).

See [Embedding in a host app](backends.md#embedding-in-a-host-app) for the API details.

### WinFormsInterop (Windows-only)

Demonstrates bi-directional interop between `System.Windows.Forms` and Majorsilence.Forms in a
single process. The sample starts as a real WinForms host (Direction B: WF → MF) and each
opened Majorsilence window can in turn open legacy WinForms forms (Direction A: MF → WF).

See [WinForms Interop](winforms-interop.md) for full API documentation.

```bash
dotnet run --project samples/WinFormsInterop
```

### WinFormsCompatDemo

Not to be confused with `WinFormsInterop` above: there is no real `System.Windows.Forms` assembly
anywhere in this process. `Form1.cs`/`Form1.Designer.cs` here are ordinary, unmodified WinForms
designer-generated source — a `Button`, `Label`, `TextBox`, a `MessageBox.Show(...)` call — that
compile against Majorsilence.Forms because the
[`Majorsilence.Forms.WinFormsShims.Compat`](../src/Majorsilence.Forms.WinFormsShims.Compat) projects are
a copy of it generated at build time with the real `System.Windows.Forms` namespaces
([`tools/CompatSync`](../tools/CompatSync)). This sample references the Avalonia backend's generated
counterpart so `Application.Run` opens a real window, not just a compile check. The Visual Basic twin,
`samples/WinFormsCompatDemoVb`, is the same idea with `Imports System.Windows.Forms` and `Handles`. See
the C# sample's own [`RESULTS.md`](../samples/WinFormsCompatDemo/RESULTS.md) for what was learned under the
earlier, generator-based design — its gaps no longer apply.


```bash
dotnet run --project samples/WinFormsCompatDemo      # C#
dotnet run --project samples/WinFormsCompatDemoVb    # Visual Basic
```

### Charts

Twenty-six [`Chart`](charting.md) controls on seven pages, the fourth with a row of `KpiTile`s, the fifth with a histogram, a box plot, a heatmap and prices with their average, the sixth with notes, printing and a pie of many small slices, and the last with a radar, a clock, a line of 100,000 points and a chart that gets a new point every second. On the first, click a season, or move to it with the arrow keys and press
Enter, to see its months. The second has stacked areas, two value axes, bubbles, and a logarithmic axis over dates. Between them they
also show a crosshair, selection, animation, zooming and a legend that hides series.

```bash
dotnet run --project samples/Charts
dotnet run --project samples/Charts -- --dark
dotnet run --project samples/Charts -- --render-headless out.png --page 2
```

### MediaPlayer

A `MediaPlayerControl` and an Open button. It plays through `Majorsilence.Forms.Media.Native`, or through LibVLC
when asked or when the system has no player. For LibVLC the sample references
`LibVLCSharp` itself and no native libraries, as an application has to choose them: add a
`VideoLAN.LibVLC.*` package, install VLC from your Linux distribution, or pass an installed one's folder.

```bash
dotnet run --project samples/MediaPlayer -- movie.mp4
dotnet run --project samples/MediaPlayer -- movie.mp4 --libvlc
dotnet run --project samples/MediaPlayer -- movie.mp4 --libvlc-dir "C:\Program Files\VideoLAN\VLC"
```
