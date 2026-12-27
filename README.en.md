# SnapTools

[Español](README.md) · **English**

[![CI](https://github.com/PelayoPS/SnapTools/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/PelayoPS/SnapTools/actions/workflows/ci.yml)
[![Latest version](https://img.shields.io/github/v/release/PelayoPS/SnapTools?include_prereleases&label=version)](https://github.com/PelayoPS/SnapTools/releases)

A native Windows app to capture, annotate, redact and save screenshots.
Light, fast, private and always at hand in the notification area. Free, open source, and available in English and Spanish.

![SnapTools editor with an arrow, a rectangle, two numbered steps and a redacted area](docs/img/editor.en.png)

> **Status:** test version (alpha). It has not been tested on other computers yet and it is not signed.
> What is new in each version is in the [changelog](CHANGELOG.md) (in Spanish).

[Features](#features) · [Requirements](#requirements) · [Install](#install) · [Update](#update) · [Getting started](#getting-started) ·
[Privacy](#privacy) · [Help](#help-and-bug-reports) · [Development](#development) · [Legal notice](#legal-notice)

## Features

- **Capture** a region, a window (even if covered or minimized), one monitor or all of them, with a timer if you need
  it. Magnifier with the color of each pixel, snapping to window edges, and repeat last region.
- **Annotate** with arrows, shapes, text, highlighter, numbered steps and spotlight. Everything stays editable.
- **Redact** by covering with a solid box, pixelating or blurring. The original pixels are not in what you copy or save;
  for sensitive data, use the solid box.
- **Save** as PNG, JPEG, WebP or BMP, copy, drag to another app or pin the image to the screen.
- **Copy the text** in a capture (OCR) without sending anything anywhere.
- **History** with search, and recovery of your work after an unexpected exit.
- Fully usable **from the keyboard** ([shortcut guide](docs/shortcuts.en.md)) and with a screen reader.

When idle it uses about 6 MB of memory: the editor is a separate process that only exists while you use it.

## Requirements

- Windows 11, or Windows 10 version 2004 (build 19041) or later. It has not been tested on Windows 10 yet.
- A 64-bit (x64) processor.
- To copy text, a Windows language with optical character recognition support.

It needs no administrator rights and nothing else to install.

## Install

On the [releases](../../releases) page, in the one marked *Latest* (or the first one, if there is none), download
one of these two files from *Assets*:

| | Installer | Portable |
|---|---|---|
| File | `SnapTools-<version>-setup-win-x64.exe` | `SnapTools-<version>-portable-win-x64.zip` |
| To start | Open it. SnapTools goes in the Start menu | Extract it wherever you like and open `SnapTools.exe`, inside the `SnapTools` folder |
| Where it keeps settings and history | In your Windows profile | In its own folder: you can carry it on a USB drive |
| New versions | With the *Update* button | By hand |

Neither needs administrator rights. The installer sets SnapTools up for your user only.

**The program is not signed**, so Windows may say that it "protected your PC" the first time. Before going on, check
that you downloaded it from this page and that its SHA-256 is the one in `SHA256SUMS.txt`:

```powershell
Get-FileHash .\SnapTools-*-win-x64.*
```

If it matches, choose *More info → Run anyway*. If *Smart App Control* is on, Windows may block it without offering
that option.

**Moving from the portable version to the installed one:** turn off *Start with Windows* in the portable one if you had
turned it on, and run the installer, which will close it if it is open. The installed version starts with its own
settings; the portable one stays in its folder, with its history, until you delete it.

**Uninstall:**

- **Installed:** *Windows Settings → Apps → Installed apps*. It asks whether to delete your settings and history too. The
  captures you saved are kept.
- **Portable:** turn off *Start with Windows* if you had turned it on, exit SnapTools and delete its folder. Your history
  and the captures in `Captures` are in there too: keep a copy of the ones you want first.

## Update

SnapTools checks GitHub for a new version when it opens, at most once a day, and tells you, but it **does not download
or install anything unless you ask it to**. In the settings you can check at any time with *Look for updates now*, or
turn off *Look for new versions once a day*. A test version also tells you about other test versions; a final one, only
about final versions.

**Installed:** press *Update* in the notification, in the tray icon or in the settings. SnapTools downloads the
installer, checks that it carries the project's signature, closes, updates and opens again. If you have unsaved work in
the editor, it asks first. It keeps your settings, your history and *Start with Windows*. You can also download the new
installer and open it yourself.

**Portable:** to move to the new version without losing anything:

1. Download its ZIP and extract it to another folder.
2. Exit SnapTools from the tray icon.
3. Copy the `Data` (settings and history) and `Captures` folders from the old version to the new one.
4. Rename the old folder, for example to `SnapTools-old`. That way, if you had *Start with Windows* turned on, it will
   open the new version from then on.
5. Open the new `SnapTools.exe`. Once you see that everything is there, delete the old folder.

## Getting started

When you open it, a small window lets you choose what to capture and how many seconds to wait:

![Main window, with the new capture, type, wait and text buttons](docs/img/principal.en.png)

When a capture starts, the bar at the top chooses the mode:

![Start of a capture, with the mode bar, the hints and the magnifier](docs/img/modos.en.png)

Once something is selected, another bar copies, saves, edits, extracts the text or pins the image:

![A selected window, with the magnifier, the size and the action bar](docs/img/overlay.en.png)

The most useful shortcuts, which you can change in the settings:

| Shortcut | What it does |
|---|---|
| `Print Screen` or `Ctrl+Shift+S` | Capture a region |
| `Alt+Print Screen` | Capture a window |
| `Ctrl+Print Screen` | Capture the monitor the mouse is on |
| `Ctrl+Shift+O` | Copy the text in a region |
| `Ctrl+Shift+H` | Open the history |

The rest are in the [shortcut guide](docs/shortcuts.en.md).

## Privacy

SnapTools collects no data: there are no accounts, telemetry or ads, and your captures stay on your computer unless you
share them. It only goes online to look for new versions on GitHub, at most once a day, and you can turn that off. It also does to download them if you press *Update*. When it does, GitHub
receives your IP address, as when you visit any page.

The **history** keeps your latest captures on your computer exactly as they were taken, before any redaction. You can
limit it, delete it or turn it off in *Settings → History*.

What it stores, where, and how to delete it: [privacy notice](docs/privacy.en.md).

## Help and bug reports

- **Bugs and suggestions:** open an [issue](../../issues/new/choose), in English or Spanish. The form is in Spanish, but
  you can answer in English. Issues are public: cover anything you do not want to show.
- **Security problems:** do not post them in an issue. Use the [private report](../../security/advisories/new).

This is a personal project, with no guaranteed support or response times. Only the latest version gets fixes.

## Development

You need:

- .NET SDK 10.0.405 (pinned in `global.json`);
- Visual Studio 2026 or its Build Tools with the **C++** workload, which Native AOT requires;
- [Inno Setup 6](https://jrsoftware.org/isinfo.php), only to build the installer: `winget install JRSoftware.InnoSetup`.

```powershell
dotnet build src/SnapTools.App/SnapTools.App.csproj
dotnet test --project tests/SnapTools.Core.Tests
dotnet test --project tests/SnapTools.Effects.Tests
```

### Package

```powershell
pwsh packaging/build.ps1
```

This leaves the portable ZIP, the installer, the MSIX and `SHA256SUMS.txt` in `artifacts`. With `-SkipInstaller`, Inno Setup is not needed. With `-Certificate` it signs the executable and
the MSIX; without it, the MSIX is only good for inspection, because Windows will not install it.

The smoke tests use the published program, on a separate Windows desktop that is not shown. No other SnapTools can be
running:

```powershell
$env:SNAPTOOLS_EXE = Resolve-Path artifacts/publish/SnapTools.exe
dotnet test --project tests/SnapTools.Smoke.Tests -c Release
```

The installer is tested by really installing, updating and uninstalling. If you already use SnapTools in that Windows
account, the test does not start, so that it cannot touch your data:

```powershell
pwsh packaging/test-installer.ps1 -Installer (Get-Item artifacts/SnapTools-*-setup-win-x64.exe)
```

### Integration and publishing (CI/CD)

GitHub Actions builds, tests and publishes. No file has to be uploaded by hand.

| When | What it does |
|---|---|
| On a push to `main` or a pull request ([`ci.yml`](.github/workflows/ci.yml)) | Looks for dependencies with known vulnerabilities, runs all the tests, packages the app and tests the installer. Leaves the result as an artifact |
| On pushing a `v*` tag ([`release.yml`](.github/workflows/release.yml)) | Tests, packages, opens the app taken from the ZIP and tests the installer. Then it waits for approval and, on another machine, signs it for *Update*, checks the SHA-256 of the download and **publishes the version** |
| Every week ([Dependabot](.github/dependabot.yml)) | Proposes dependency updates with a pull request |

**To publish a version**, push its tag from `main` and approve the release:

```powershell
git tag v1.2.0
git push origin v1.2.0
```

When testing and packaging finish, GitHub waits. In *Actions*, open that *Release* run, choose *Review deployments*, tick `release` and
approve. Without approval nothing is published, and the wait expires after 30 days.

- **The number comes from the tag**: no file has to change. What you build by hand is called `1.0.0-dev`.
- With a hyphen, such as `v1.2.0-beta.1`, it is marked as a test version.
- **The changes** come from the `## [1.2.0] - date` section of `CHANGELOG.md`, if you wrote it before tagging. If not,
  from the `feat`, `fix` and `perf` commits since the previous tag, and the breaking ones (`feat!`, `refactor!`…). A final
  version counts from the previous final one.
- If something fails, nothing is published. What the tests do not catch can still get out: try the app before tagging.
- To rehearse without publishing: *Actions → Release → Run workflow*. It needs approval too.

Signing needs the secrets `SIGNING_PFX` (in Base64) and `SIGNING_PFX_PASSWORD` in the `build-signing`
environment, and removing the notice that the program is not signed from this README; the notes of each version drop it on their own. Without them
the installer and the ZIP are published unsigned. When signed, final versions also carry the MSIX, and the winget manifests are left as an artifact, to submit by hand.

#### The "Update" key

The *Update* button only opens installers signed with the project's own key, which has nothing to do with the Windows
certificate. It is created once:

```powershell
pwsh packaging/new-update-key.ps1 -PrivateKey "$HOME\snaptools-update-key.pem"
```

- The public one is left in `packaging/update-key.pub`: commit it **before** publishing. Versions built without it do not
  show the button.
- The private one goes in the `UPDATE_SIGNING_KEY` secret of the `release` environment; the script says how. Keep another
  copy off the computer too. If you lose it, people who already have SnapTools installed will have to download the next
  version by hand.
- It protects against someone changing the files of a version, not against someone getting into the GitHub account:
  whoever can publish can sign. Protect the account with two-factor authentication.

### Structure

**Which project uses which.** Each arrow means "uses". To keep it readable, some shortcuts are left out: `App` uses all
the projects, `Overlay` also uses `Interop`, and all of them use `Core`.

```mermaid
flowchart TD
    App["<b>SnapTools.App</b><br/>executable"]
    Overlay["<b>Overlay</b><br/>selection, notifications and pinned images"]
    Editor["<b>Editor</b><br/>window and tools"]
    Services["<b>Services</b><br/>hotkeys, tray, saving, history, OCR"]
    Capture["<b>Capture</b><br/>monitors and windows"]
    Effects["<b>Effects</b><br/>effects and final image"]
    Interop["<b>Interop</b><br/>calls to Windows"]
    Core["<b>Core</b><br/>document, geometry, settings and texts"]

    App --> Overlay & Services & Editor
    Overlay --> Capture
    Capture --> Interop
    Services --> Interop
    Editor --> Effects
    Interop --> Core
    Effects --> Core
```

**Which processes there are.** There is a single `SnapTools.exe` that works in several processes. The resident one is small
and always running; the others only use memory while they are open.

```mermaid
flowchart TD
    Resident["<b>Resident</b> · Win32<br/>ResidentApp, CaptureController<br/>always in the tray"]
    Editor["<b>Editor</b> · WinUI 3<br/>EditorWindow, EditorHost<br/>one process for each editor"]
    Windows["<b>Windows</b> · WinUI 3<br/>MainWindow, SettingsWindow,<br/>HistoryWindow, WelcomeWindow"]
    Update["<b>New versions</b><br/>UpdateCheck, UpdateInstall<br/>ends when it gets the answer"]
    GitHub([GitHub])

    Resident ==>|"image<br/>(ImageChannel)"| Editor
    Resident -->|opens| Windows
    Resident -->|"every day or on<br/>pressing Update"| Update
    Update --> GitHub
    Editor -.->|"commands<br/>(SingleInstance)"| Resident
    Windows -.->|"commands<br/>(SingleInstance)"| Resident
```

The dotted lines are commands that go back to the resident process, such as pinning an image or starting another capture.
They all read the same settings file and notice when it changes.

**What happens in a capture**, when it is set to open the editor at the end. To save you the wait, the editor starts
while you choose the region:

```mermaid
sequenceDiagram
    participant R as ResidentApp
    participant C as CaptureController
    participant S as ScreenCapturer
    participant O as SelectionOverlay
    participant L as EditorLauncher
    participant E as EditorWindow

    R->>C: hotkey, tray or command
    C->>S: freezes the screen
    S-->>C: ScreenSnapshot
    C->>O: shows the selection
    C->>L: prepares the editor
    L->>E: starts the process
    O-->>C: region and action
    alt Edit
        C->>L: opens the capture
        L->>E: image through ImageChannel
        Note over E: DocumentRenderer draws<br/>and flattens the image
    else Copy, save, pin or text
        C->>L: cancels the prepared editor
        Note over C: ClipboardService, QuickSave,<br/>PinWindow or OcrService
    end
    Note over C: HistoryStore keeps it, if it is on<br/>and it was not only text
```

| Project | Responsibility |
|---|---|
| `SnapTools.Core` | Document, objects, undo history, geometry and texts (no Windows dependencies) |
| `SnapTools.Interop` | Win32 declarations and base native window |
| `SnapTools.Capture` | Monitors, screen and window capture |
| `SnapTools.Overlay` | Selection overlay, notifications and pinned images (Win32 + GDI) |
| `SnapTools.Effects` | Effects and final renderer (Win2D) |
| `SnapTools.Editor` | Editor (WinUI 3 + Win2D) |
| `SnapTools.Services` | Hotkeys, tray, export, clipboard, settings, history, OCR |
| `SnapTools.App` | Executable: resident process and UI process |

### Contributing

Changes are welcome. For anything large, open an issue first so we can talk about it. Comments and commit messages are
in Spanish; names in the code are in English. By submitting a change you agree to publish it under the
[MIT license](LICENSE) and confirm that you have the right to do so.

## Legal notice

**License.** The SnapTools code is published under the [MIT](LICENSE) license: you can use, modify and distribute it, also
commercially, as long as you keep the copyright notice. The text of the license is what counts; this is only a summary.

**Third-party components.** The compiled program includes components with their own licenses, and Windows App SDK **is not
open source**. Anyone who uses or distributes the compiled program must also respect those terms:
[third-party notices](THIRD-PARTY-NOTICES.md#third-party-notices). The full texts are in the `licenses` folder of the
download.

**No warranty.** SnapTools is offered free of charge and "as is", without warranty of any kind, and its authors are not
liable for damages caused by its use, to the extent permitted by law. Nothing here limits rights that the law does not
allow to be excluded.

**Responsible use.** You decide what you capture and what you share. Captures may contain personal data, copyrighted
content or other people's confidential information: respect the law and their rights. Always check the result before
sharing a redacted image.

**Trademarks.** Windows, WinUI, .NET, Visual Studio and GitHub are trademarks of Microsoft or its companies; all others
belong to their owners and are mentioned only to identify their products. SnapTools is an independent project: it is not
made, endorsed or sponsored by them, nor related to other products with the same or a similar name.
