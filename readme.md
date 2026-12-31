# Majorsilence.Forms — cross-platform WinForms for .NET

**WinForms for Linux, macOS and Windows — plus Android, iOS and the browser. Keep your code; skip the rewrite.**

[![NuGet](https://img.shields.io/nuget/v/Majorsilence.Forms.svg?logo=nuget&label=Majorsilence.Forms)](https://www.nuget.org/packages/Majorsilence.Forms)
[![Downloads](https://img.shields.io/nuget/dt/Majorsilence.Forms.svg?logo=nuget&label=downloads)](https://www.nuget.org/packages/Majorsilence.Forms)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](license.md)
[![.NET](https://img.shields.io/badge/.NET-8.0%20%7C%2010.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![Platforms](https://img.shields.io/badge/platforms-Windows%20%7C%20macOS%20%7C%20Linux%20%7C%20Android%20%7C%20iOS%20%7C%20Wasm-informational)](https://forms.majorsilence.com/backends/)

📖 **[Documentation](https://forms.majorsilence.com)** ·
🚀 **[Getting started](https://forms.majorsilence.com/getting-started/)** ·
🔀 **[Migrate an existing app](https://forms.majorsilence.com/migration/)** ·
🌐 **[Live browser demo](https://forms.majorsilence.com/gallery/)** ·
❓ **[FAQ](https://forms.majorsilence.com/faq/)**

Majorsilence.Forms is a **ready-to-use, open-source (MIT) cross-platform WinForms framework for .NET**.
You write the `System.Windows.Forms` programming model you already know — `Form`s, controls, event
handlers, even `*.Designer.cs` files — and it runs natively on **Windows, macOS and Linux** from one
build. **Android and WebAssembly** work too, and **iOS** is at an early stage. It works for new
cross-platform apps and for moving existing WinForms apps off the Windows-only desktop.

> **Status: beta, and shipping.** Releases are frequent and versioned, the desktop backends are what
> the project's own samples and CI exercise every day, and the full control gallery runs
> [live in your browser](https://forms.majorsilence.com/gallery/). Pin your version.

## Platform support at a glance

| Platform | Status | Notes |
|---|---|---|
| **Linux** | ✅ Supported | Avalonia (X11/Wayland) or a real GTK 4 window, WebKitGTK `WebBrowser`, tested in CI |
| **macOS** | ✅ Supported | Native `NSWindow` on Apple Silicon and Intel, Retina, trackpad gestures, `WKWebView`, Keychain |
| **Windows** | ✅ Supported | Avalonia or Uno; also WinForms/WPF backends to adopt it one control at a time, incl. .NET Framework 4.8 |
| **WebAssembly** | 🟢 Working | Whole control gallery runs in the browser; async dialogs, ARIA mirror for screen readers |
| **Android** | 🟢 Working | Boots, taps, scaling, touch scrolling and soft keyboard confirmed on device; rotation and full control coverage still being exercised |
| **iOS** | 🟠 Early | Compiles in CI and ships in the NuGet package; only blocking-dialog checks have been run, on a simulator, and nothing yet on a device |
| **Terminal** | 🟡 Experimental | Kitty graphics / Sixel / Unicode blocks; verified in xterm and WezTerm on Linux |

Where each control stands is tracked, member by member, in [`COMPATIBILITY_MATRIX.md`](COMPATIBILITY_MATRIX.md) —
it is deliberately conservative, so nothing is claimed that is not tested.

<details>
<summary><b>Looking for one specific thing?</b></summary>

| If you searched for… | Read this |
|---|---|
| cross-platform WinForms, WinForms compatibility library | [Cross-platform WinForms, explained](https://forms.majorsilence.com/cross-platform-winforms/) |
| run WinForms on Linux / Ubuntu, WinForms Mono replacement | [WinForms on Linux](https://forms.majorsilence.com/winforms-on-linux/) |
| run WinForms on macOS / Mac, WinForms Apple Silicon | [WinForms on macOS](https://forms.majorsilence.com/winforms-on-macos/) |
| WinForms alternative, MAUI vs Avalonia vs Uno | [WinForms alternatives compared](https://forms.majorsilence.com/winforms-alternatives/) |
| migrate/convert/modernize a WinForms app | [`MIGRATION.md`](MIGRATION.md) · [migration guide](https://forms.majorsilence.com/migration/) |
| is control *X* supported? | [`COMPATIBILITY_MATRIX.md`](COMPATIBILITY_MATRIX.md) |
| WinForms UI testing, Selenium, headless CI | [Automation & UI testing](https://forms.majorsilence.com/automation/) |
| theme / dark mode / restyle a Majorsilence.Forms app, CSS themes | [Theming with CSS](docs/theming.md) |
| apply the same CSS theme to real WinForms or native Avalonia controls | [WinForms](docs/theming-winforms.md), [Avalonia](docs/theming-avalonia.md) |
| how does this compare to MAUI / Avalonia / Uno? | [Alternatives compared](https://forms.majorsilence.com/winforms-alternatives/) |
| LibreWinForms, WinForms-NT, other cross-platform WinForms projects | [Similar projects](#similar-projects) |
| charts for WinForms on Linux/macOS, column, line and pie charts | [Charting](docs/charting.md) |
| `System.Drawing.Common` / GDI+ replacement | [`Majorsilence.Forms.Drawing.Common`](https://www.nuget.org/packages/Majorsilence.Forms.Drawing.Common) |

</details>

## Why Majorsilence.Forms?

Migrating a WinForms app usually means a ground-up rewrite in a new UI paradigm (XAML, MVVM, the
web). That's expensive, risky, and throws away years of working business logic and UX.

Majorsilence.Forms is built to **collapse that migration**. It mirrors the WinForms API surface and
ships a compatibility layer so your existing forms, controls, and code move over with far less
churn — then runs everywhere on top of best-in-class hosts:

- **Reuse, don't rewrite.** The same control model and event-driven code you wrote in WinForms.
  No XAML, no forced MVVM rewrite, no relearning the framework.
- **Desktop is first-class.** Everything is drawn with [SkiaSharp](https://github.com/mono/SkiaSharp)
  and runs on a swappable host backend — [Avalonia](https://avaloniaui.net) by default, a real GTK 4
  window on Linux, or [Uno Platform](https://platform.uno). Linux and Windows run the full test suite in CI on every code change.
- **Mobile and web are growing fast.** Android, iOS and WebAssembly ride on Avalonia's and Uno's
  targets, with soft-keyboard, safe-area and touch work landing in each release, and async dialogs
  (`ShowDialogAsync`, `MessageBox.ShowAsync`) so the same code runs where a blocking loop can't.
- **Bring your skills, your team, your code.** WinForms muscle memory transfers directly, so the
  ramp-up cost for an existing .NET shop is close to zero.
- **Modern under the hood.** GPU-accelerated Skia rendering, HiDPI, current .NET — a clean
  foundation, not a museum piece.

If you're moving a WinForms codebase off the Windows-only desktop and want to keep momentum
instead of starting over, this framework is for you.

### Similar projects

Two other open source (MIT) projects also bring the WinForms API to more platforms. Unlike
Majorsilence.Forms, which descends from Modern.Forms, both are forks of
[dotnet/winforms](https://github.com/dotnet/winforms). Both were in preview as of December 2026.

- [LibreWinForms](https://github.com/wieslawsoltes/LibreWinForms) reuses as much of the managed WinForms
  code as possible and replaces the User32/GDI+ dependencies with ProGPU and Silk.NET. Apps keep
  `System.Windows.Forms` and switch their project SDK.
- [WinForms-NT](https://github.com/iceteagroup/WinForms-NT) rewrites the controls without native calls and
  draws with its own managed `System.Drawing`. It has backends for Windows, macOS, Linux, Android, iOS and
  the browser, and also keeps `System.Windows.Forms`.

## How it works

```
        Your app  (Forms, controls, Designer files — the WinForms model you know)
            │
       Majorsilence.Forms  (controls + WinForms-compatible API, drawn with SkiaSharp)
            │
   Swappable host backend
   ├─ Avalonia   → Windows · macOS · Linux  (default)  · also Android · iOS · Browser
   ├─ Uno         → desktop · iOS · Android · WebAssembly
   ├─ GTK 4       → Linux-first real GTK window (gir.core), also Windows/macOS with the GTK runtime
   ├─ WinForms    → Windows-only migration bridge: embed in an existing WinForms app, port in steps
   ├─ WPF         → Windows-only: the same bridge for an existing WPF app
   ├─ Terminal    → Kitty graphics, Sixel or Unicode blocks (experimental)
   └─ Headless    → offscreen rendering for tests / CI
```

Majorsilence.Forms owns the controls and rendering; the backend only puts pixels on screen and
delivers input. That seam is what lets the same app target Avalonia today and Uno tomorrow.
See [Platform backends](docs/backends.md) for the details and how to add your own.

`Majorsilence.Forms.Drawing` provides a Skia-backed, cross-platform replacement for the Windows-only
`System.Drawing.Common` (GDI+) APIs, so drawing code migrates too.
It is the only assembly that draws with SkiaSharp: the core and the backends expose no SkiaSharp types.
An app that draws with SkiaSharp itself (`SKControl`, `Graphics.FromCanvas`, a print page's Skia canvas)
references `Majorsilence.Forms.Skia`; see [the Skia isolation migration notes](docs/skia-isolation-migration.md).

## Migrating an existing app

- [`MIGRATION.md`](MIGRATION.md) — how the `majorsilence-migrate` CLI tool rewrites a WinForms
  solution onto Majorsilence.Forms, and how to read its output. Install it with
  `dotnet tool install -g Majorsilence.Forms.Migrator`.
- [`COMPATIBILITY_MATRIX.md`](COMPATIBILITY_MATRIX.md) — what's fully implemented, what's
  approximated, and what's deliberately out of scope, once your code compiles.
- [`Majorsilence.Forms.WinFormsShims.Compat`](src/Majorsilence.Forms.WinFormsShims.Compat) — for
  the case where rewriting `using System.Windows.Forms;` isn't an option (a distributed control
  library whose own public API is typed to it, or a codebase you want running before touching it):
  Majorsilence.Forms generated at build time with the real `System.Windows.Forms`/`System.Drawing`
  namespaces, so unmodified C# **and Visual Basic** source, Designer files included, compiles against it.
  Used instead of Majorsilence.Forms, with `Majorsilence.Forms.WinFormsShims.Compat.Avalonia` as the
  backend. Desktop only so far; see its README.

## Getting started

The full documentation site is at **[forms.majorsilence.com](https://forms.majorsilence.com)** —
including a [training guide](https://forms.majorsilence.com/training/) for teams (every example in
both C# and VB.NET) and the [control gallery running live in your browser](https://forms.majorsilence.com/gallery/).

```
dotnet new install Majorsilence.Forms.Templates
dotnet new majorsilenceforms
dotnet run --project MajorsilenceFormsApp
```

Once installed, the template also shows up in the New Project dialogs of JetBrains Rider, Visual
Studio and VS Code's C# Dev Kit ([how](docs/getting-started.md#using-the-template-from-an-ide)).

See [Getting Started](docs/getting-started.md) to scaffold your first Majorsilence.Forms app, and
[Automation & UI testing](docs/automation.md) to drive it from tests — headlessly in CI, from Selenium
or FlaUI, through Windows UI Automation and a screen reader, or from an AI assistant via the
[MCP server](tools/Majorsilence.Forms.Mcp) in `tools/`.

A form looks exactly like you'd expect:

- [`samples/Explorer/MainForm.cs`](samples/Explorer/MainForm.cs)
- [`samples/Explorer/MainForm.Designer.cs`](samples/Explorer/MainForm.Designer.cs)

## Samples

Explore real apps built with Majorsilence.Forms in the [`samples/`](samples) folder:

- [`ControlGallery`](samples/ControlGallery) — every built-in control, live. A backend-agnostic library (shared `MainForm`/panels) run by the `Gallery.Avalonia`, `Gallery.Uno`, `Gallery.Gtk4`, `Gallery.Wpf`, `Gallery.Terminal`, `Gallery.Wasm`, `Gallery.Android` and `Gallery.iOS` heads below.
- [`Gallery.Avalonia`](samples/Gallery.Avalonia) — the control gallery running on the **Avalonia** backend.
- [`Gallery.Uno`](samples/Gallery.Uno) — the control gallery running on the **Uno** backend.
- [`Gallery.Gtk4`](samples/Gallery.Gtk4) — the control gallery running on the **GTK 4** backend (gir.core). Needs a desktop session and the GTK 4 native libraries; `MF_GTK4_DEMO=1` shows a small smoke form, `MF_GTK4_WEBVIEW=1` a `WebBrowser` on WebKitGTK 6.0.
- [`Gallery.Wpf`](samples/Gallery.Wpf) — the control gallery running on the **WPF** backend (Windows-only).
- [`Gallery.Terminal`](samples/Gallery.Terminal) — the control gallery running in a **terminal**. See [its backend's README](src/Majorsilence.Forms.Terminal/README.md) for the terminals tested.
- [`Gallery.Wasm`](samples/Gallery.Wasm) — the control gallery running on **Avalonia in the browser** (WebAssembly).
- [`Gallery.Android`](samples/Gallery.Android) — the control gallery running on **Avalonia on Android**. Requires the `android` workload (`dotnet workload install android`); in the solution, but compiles as an empty stub until the workload is present (see that project's own comment). ⚠️ Work in progress: it has had an initial real-device pass (boots, taps, render scaling and touch scroll all confirmed), but keyboard, safe-area, rotation and full control coverage are not yet as exercised as the desktop/browser backends.
- [`Gallery.iOS`](samples/Gallery.iOS) — the control gallery running on **Avalonia on iOS**. Build and run it on a Mac with the `ios` workload (`dotnet workload install ios`); without the workload it is an empty stub. ⚠️ Unverified: written from Avalonia.iOS's decompiled API and standard .NET-for-iOS conventions. CI compiles the real head on Linux, and a simulator launch check runs only when the workflow is started by hand. Nobody has run it interactively on a device — expect a shakeout.
- [`Explorer`](samples/Explorer) — a Windows Explorer clone.
- [`Outlaw`](samples/Outlaw) — a Microsoft Outlook clone.
- [`ThemeStudio`](samples/ThemeStudio) — write a CSS theme and watch it apply live to every control, with the parser's diagnostics beside the editor. See [Theming with CSS](docs/theming.md).
- [`ThemeStudio.WinForms`](samples/ThemeStudio.WinForms) — the same Studio against **real `System.Windows.Forms` controls**, themed from the same stylesheet through `Majorsilence.Forms.Theming.WinForms`, with WinForms' gaps listed as diagnostics (Windows-only). See [CSS theming for WinForms apps](docs/theming-winforms.md).
- [`PointOfSale`](samples/PointOfSale) — a full client/server line-of-business app.
- [`Charts`](samples/Charts) — the chart types in `Majorsilence.Forms.Charting`, with live data, zooming and printing. See [Charting](docs/charting.md).
- [`MediaPlayer`](samples/MediaPlayer) — a video player built on `MediaPlayerControl`, through the system's own player or LibVLC.
- [`CssShowcase`](samples/CssShowcase) — one small window styled by the newer theme CSS: transitions, gradients, shadows, `@media` and `@keyframes`.
- [`WinFormsInterop`](samples/WinFormsInterop) — bi-directional WinForms ↔ Majorsilence.Forms interop (Windows-only). See [WinForms Interop](docs/winforms-interop.md).
- [`WinFormsCompatDemo`](samples/WinFormsCompatDemo) — unmodified `System.Windows.Forms` designer-generated source compiling and running against a generated `System.Windows.Forms` build of Majorsilence.Forms, no real WinForms assembly involved. A Visual Basic twin is [`WinFormsCompatDemoVb`](samples/WinFormsCompatDemoVb). See [`Majorsilence.Forms.WinFormsShims.Compat`](src/Majorsilence.Forms.WinFormsShims.Compat).
- [`EmbeddingWinForms`](samples/EmbeddingWinForms) — Majorsilence.Forms controls embedded inside a classic WinForms app via the **WinForms backend** (`MajorsilenceFormsPresenter`/`ToWinFormsControl()`), the port-one-control-at-a-time migration path (Windows-only). See [Platform backends](docs/backends.md).
- [`EmbeddingAvalonia`](samples/EmbeddingAvalonia) and [`EmbeddingUno`](samples/EmbeddingUno) — Majorsilence.Forms controls embedded inside a native Avalonia or Uno app. See [Platform backends](docs/backends.md).
- [`EmbeddingGtk4`](samples/EmbeddingGtk4) — Majorsilence.Forms controls embedded inside a host **GTK 4** app via `MajorsilenceFormsPresenter` / `ToGtkWidget()`, with `ToGtkWindow()` handing an MF `Form` back as a `Gtk.Window`. Needs a display session and GTK 4. See [Platform backends](docs/backends.md).
- [`AutomationTarget`](samples/AutomationTarget) — a small app that exposes its own automation endpoint, so you have something real to drive from the [MCP server](tools/Majorsilence.Forms.Mcp), Selenium, or `curl`. See [Automation & UI testing](docs/automation.md).

Run the gallery on the Avalonia backend:

```bash
dotnet run --project samples/Gallery.Avalonia
```

Or on the Uno backend:

```bash
dotnet run --project samples/Gallery.Uno
```

For build and run details, see [Samples](docs/samples.md).

## Apps built with Majorsilence.Forms

Open-source projects outside this repository that use it:

- [Majorsilence Reporting](https://github.com/majorsilence/Reporting) — an RDL reporting framework; its report designer and viewer run on Linux, macOS and Windows ([website](https://reporting.majorsilence.com/)).
- [Majorsilence.WP](https://github.com/majorsilence/wp) — a word processor in the style of WordPerfect, with Reveal Codes, that opens `.wpd`, `.docx` and `.odt` files.
- [Recital](https://github.com/majorsilence/Recital) — an EPUB reader with text-to-speech that syncs through your own cloud storage.
- [P2PShare](https://github.com/majorsilence/p2pshare) — a file-sharing client that searches the BitTorrent DHT, on the desktop or in a browser ([website](https://majorsilence.github.io/p2pshare/)).
- [Alert Buddy](https://github.com/majorsilence/alert-buddy) — a family-friendly alert receiver for [ntfy](https://ntfy.sh), for desktop and Android.
- [Majorsilence.Wayland](https://github.com/majorsilence/Majorsilence.Wayland) — a Wayland desktop for Linux and the libraries under it, including a Majorsilence.Forms backend ([website](https://majorsilence.github.io/Majorsilence.Wayland/)).
- [Paint](https://github.com/majorsilence/paint) — a picture editor in the style of the mid-1990s Paint program, for desktop, the browser and phones ([website](https://majorsilence.github.io/paint/)).

For existing WinForms apps being ported, see [Migrated Project Examples](#migrated-project-examples).

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for the full guide — the four test configurations CI runs, the
baseline gates, the trimming/NativeAOT conventions, and how to tell a test that passes from a test that
proves something. Participation is governed by the [Code of Conduct](CODE_OF_CONDUCT.md).

Contributions are welcome — fork the repo, push to a branch, and open a pull request against
`main`. AI-assisted changes are welcome too: whether you wrote the code by hand or with an AI
coding assistant, the bar is the same — it builds, the test suite passes, and it fits the existing
style and conventions. Note the diff was AI-assisted if a reviewer asking would be useful context,
but it isn't a separate approval track.

Before opening a PR:

- `dotnet build --configuration Release` and `dotnet test` should both be clean — this is what CI
  checks (see [`.github/workflows/dotnet.yml`](.github/workflows/dotnet.yml)).
- New behavior should come with tests that prove it actually works, not just that a member exists
  or compiles.
- If you're closing a compatibility gap, check [`COMPATIBILITY_MATRIX.md`](COMPATIBILITY_MATRIX.md)
  first — it documents the stub policy (unimplemented members should no-op with a sensible default,
  never throw) and tracks what's real vs. approximated vs. deliberately out of scope, and should be
  updated alongside the code it describes.

For bugs and feature requests, open an issue on GitHub.

## License

See [license.md](license.md).

## 🏗 Project Origin & Evolution
This project is an AI-enhanced fork of Modern Forms (Original Repository: [https://github.com/modern-forms/Modern.Forms](https://github.com/modern-forms/Modern.Forms)) re-architected to bridge the gap between legacy WinForms and modern cross-platform frameworks. 

1. Base Foundation: Built upon the core architecture of Modern Forms, inheriting its initial cross-platform intent.  Full file-level attribution and original licensing terms are preserved within the source code and the LICENSE file.
2. AI-Driven Transformation: The codebase has been extensively refactored and expanded using Artificial Intelligence to achieve the following:
  - WinForms Compatibility: Filled critical API gaps to ensure near-parity with the standard Windows Forms ecosystem, allowing easier migration of legacy applications.
  - Multi-Platform Expansion: Implemented native support for WebAssembly (WASM), Android, and iOS, extending reach beyond desktop environments.
  - Host Rebasement: Successfully rebased the underlying OS hosts on Avalonia and Uno Platform, leveraging their robust rendering engines and platform interop layers for superior performance and stability.
3. Human Verification: All AI-generated adaptations, particularly the complex host rebasing and platform-specific implementations, have been manually reviewed, tested, and integrated to ensure architectural integrity.

## Migrated Project Examples

Majorsilence projects that are migrating to majorsilence.forms.

- https://github.com/majorsilence/MPlayercontrol


A list of projects that have been forked to exercise majorsilence.forms winforms compatibility and migrator.

- https://github.com/majorsilence/AT-NetCore-NotepadPlusPlus 
- https://github.com/majorsilence/DarkUI
- https://github.com/majorsilence/PKHeX
- https://github.com/majorsilence/Calculator
- https://github.com/majorsilence/metroframework-modern-ui
- https://github.com/majorsilence/GymcimDesktopFormApp
- https://github.com/majorsilence/HealthCare-Plus
- https://github.com/majorsilence/WindowsUI
- https://github.com/majorsilence/ArdeshirV.Forms
- https://github.com/majorsilence/KaomojiKeyboard
- https://github.com/majorsilence/C-Flappy-Bird-Game-Windows-Form
- https://github.com/majorsilence/RibbonWinForms
- https://github.com/majorsilence/SuperMarioBros-CSharp-Remake
- https://github.com/majorsilence/advanceddatagridview

