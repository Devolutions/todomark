# Todomark

A plain-text to-do format, one task per line and readable in any text editor, with a fast desktop editor and command-line tool for Windows, macOS, and Linux.

[Download latest release](https://github.com/Devolutions/todomark/releases/latest) · [All releases](https://github.com/Devolutions/todomark/releases) · [Format spec (`SPEC.md`)](spec/SPEC.md) · [Illustrated explainer](docs/explainer/index.html) · [AI agent skill](docs/agent-skill/SKILL.md)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/editor-dark.png">
  <img src="docs/images/editor-light.png" alt="The Todomark editor showing a sheet with three sections, tasks with tags and due dates, the views panel and the status bar" width="900">
</picture>

Add a task, tick it done, switch to the board, then filter the sheet from the search box:

![Adding a task, completing one, opening the Board view and filtering with Ctrl+K](docs/images/demo.gif)

The file behind that window is plain text:

```text
# This week
[ ] Call the ISP about the outage -> 2027-01-15 !!
[-] Write the Q1 report @@work ~3h
    [x] Collect the numbers
    [ ] Draft the summary
    > 2027-01-12 ana: waiting for the sales figures
[>] Order the new laptop #marc @hardware

# Later
[ ] Read [[notes#Ideas]] and pick one
```

## Why Todomark

- **Plain text you own** — Standard UTF-8 files (`.todomark`, `.todo`, `.txt`, or `.md`) that work in any editor, diff cleanly in Git, and sync with any cloud drive. Tools only touch the lines you change and leave everything else intact.
- **Views on top of your file** — Switch between **List**, **Board**, **Calendar**, **Today**, **Planned**, **Important**, and custom saved views defined in your sheet header.
- **Quick capture** — Add tasks from the notification area (the menu bar on a Mac), or press `Win+Alt+N` on Windows.
- **Built-in CLI for scripts and AI agents** — Query and edit sheets from the terminal with `--json` output, safe concurrent file reloading, and an [agent skill](docs/agent-skill/SKILL.md).
- **Easy migration** — Import existing lists from `todo.txt`, Markdown, TaskPaper, `[x]it!`, Logseq, Org-mode, Todoist, TickTick, Asana, Google Tasks, Trello, and iCalendar.

## What's in the editor

- **One box to search and go anywhere** — `Ctrl+K` or `Ctrl+F` (`⌘K` on a Mac) filters the sheet, jumps to any open sheet, section or task, and runs commands. Try a suggested filter when the box is empty; on the Board it filters cards in place. Start with `>` for commands only, `#` for sections, `@` for tags.
- **Board view** — One column per status, one lane per section, category or person. Add a card at the bottom of a column, drag cards anywhere, give a card one or more colours (`1`…`6`), and pick which sections the board shows.
- **Calendar view** — A week or a month of your open tasks. Drag a task to a day or an hour, or click it to pick its day, time and duration; tasks with no date wait in a searchable list. Everything lands on the task's line: `-> 2026-12-21 @at=14:30 ~2h`.
- **A side panel for the selected task** — Status, priority, colour, progress, dates, estimate and people as buttons and fields, in the List, the Board and the task views. It writes the same text you would type.
- **A status bar that answers questions** — Saved or not, how many tasks are open, in progress and overdue (a click shows them), today's planned time, and where the caret is. Right-click it to choose which parts show.
- **Subsections and section colours** — `Tab` on a heading makes it a subsection of the one above; `Shift+Tab` moves it back. Subsections are indented, fold in the side panel, show "1 of 3 done" and count toward their parent. Right-click a heading to colour its section: the colour shows in the list, the side panel, Today, Planned and the board. It is saved as one header line, so your headings don't change.
- **Editing help** — Find and replace (`Ctrl+H`), section folding, several tasks selected and set to a status at once, and Undo for the last action right in the status bar.
- **Several sheets at once** — Tabs you can pin and drag, links between sheets, and "Move this section to a new sheet" when a list outgrows its file.
- **Settings you can find** — Six categories (General, Appearance, Tasks, Views, Notification area, Advanced) and a search box (`Ctrl+F`). A sheet's own settings live in its header, so they travel with the file.

| Board | Calendar |
|---|---|
| ![The Board view with one column per status, cards with dates, estimates and tags](docs/images/board.png) | ![The Calendar view showing a week with tasks placed at their hours](docs/images/calendar.png) |

| Search and go (`Ctrl+K`) |
|---|
| ![The search box listing matching tasks](docs/images/search.png) |

## Installation

Pre-built, self-contained packages (no .NET runtime required) are published on [GitHub Releases](https://github.com/Devolutions/todomark/releases/latest) for Windows, macOS, and Linux on both x64 and ARM64. Release asset names follow `Devolutions.Todomark-<version>-<rid>.<ext>`, and every release includes [`SHA256SUMS.txt`](https://github.com/Devolutions/todomark/releases/latest/download/SHA256SUMS.txt) for checksum verification. The Android app ships through Google Play instead (see [Android](#android)).

### Windows (`win-x64`, `win-arm64`)

All Windows releases are signed with Azure Trusted Signing and include both `Todomark.exe` (the desktop app) and `Todomark.com` (the console twin for terminal use).

- **App Installer / MSIX (recommended, automatic updates)** — Install using the [Windows x64 App Installer](https://github.com/Devolutions/todomark/releases/latest/download/Devolutions.Todomark-win-x64.appinstaller) or [Windows ARM64 App Installer](https://github.com/Devolutions/todomark/releases/latest/download/Devolutions.Todomark-win-arm64.appinstaller). The feed tracks the latest GitHub release and updates automatically at launch and in the background without prompting. On Windows 11 24H2 or later, a directly installed `.msix` from [Releases](https://github.com/Devolutions/todomark/releases/latest) also updates automatically.
- **MSI installer (per-user, no admin required)** — Download `Devolutions.Todomark-<version>-win-<arch>.msi` from [Releases](https://github.com/Devolutions/todomark/releases/latest). Installs to `%LOCALAPPDATA%\Devolutions\Todomark` and adds a Start Menu shortcut. When a new version is out, the notice in the app offers **Update and restart**.
- **Portable ZIP** — Download `Devolutions.Todomark-<version>-win-<arch>.zip`, extract anywhere, and run `Todomark.exe`. It updates in place from the same **Update and restart** notice when its folder is writable.

> **Using the CLI on Windows:** `todomark` works in a new terminal after either install: the MSI adds its folder to your user `PATH`, and the MSIX registers a `todomark` command. For the portable ZIP, add the extracted folder to your user `PATH` yourself. In a terminal, `todomark` runs the console twin, so output prints and pipes cleanly, while launching the app opens `Todomark.exe`.

> **On Windows, both installers** open `.todomark` files on a double-click and list Todomark under "Open with" for `.todo`. **Start with Windows** puts Todomark in the tray at sign-in: Settings > General for the MSI and the ZIP, Windows' own Settings > Apps > Startup for the MSIX. A silent MSI install (`/qn`) does not open the app; `LAUNCH=0` does the same for `/passive`.

### macOS (`osx-arm64`, `osx-x64`)

Download the package for Apple Silicon (`osx-arm64`) or Intel (`osx-x64`) from [GitHub Releases](https://github.com/Devolutions/todomark/releases/latest):

- **Disk image (`.dmg`)** — Open `Devolutions.Todomark-<version>-osx-<arch>.dmg` and drag **Todomark.app** into **Applications**.
- **Archive (`.tar.gz`)** — Extract `Devolutions.Todomark-<version>-osx-<arch>.tar.gz` and move `Todomark.app` to `/Applications`.

> **On a Mac**, a double-click on a `.todomark` file in the Finder opens it, About and Settings (`⌘,`) are in the Todomark menu, and **Start at login** is in Settings > General. Closing the window keeps Todomark in the menu bar; click its Dock icon to bring the window back, or press `⌘Q` to quit.

> **Using the CLI on macOS:** The same `Todomark` binary serves as both app and CLI. To use `todomark` from any terminal, symlink it onto your `PATH`:
> ```sh
> ln -sf /Applications/Todomark.app/Contents/MacOS/Todomark /usr/local/bin/todomark
> ```

### Linux (`linux-x64`, `linux-arm64`)

Requires glibc 2.35 or newer (Ubuntu 22.04+, Debian 12+, Fedora 36+, or equivalent). Download the package for your architecture (`x64` or `arm64`) from [GitHub Releases](https://github.com/Devolutions/todomark/releases/latest):

- **Debian / Ubuntu (`.deb`)**:
  ```sh
  sudo apt install ./Devolutions.Todomark-<version>-linux-<arch>.deb
  ```
- **Fedora / RHEL / openSUSE (`.rpm`)**:
  ```sh
  sudo dnf install ./Devolutions.Todomark-<version>-linux-<arch>.rpm
  ```
- **Portable archive (`.tar.gz`)**:
  ```sh
  tar -xzf Devolutions.Todomark-<version>-linux-<arch>.tar.gz
  ./todomark/Todomark
  ```

Installed `.deb` and `.rpm` packages place `todomark` on `PATH` (`/usr/bin/todomark`), add a desktop launcher entry, and open `.todomark` files on a double-click in the file manager. Closing the window quits, since GNOME shows no tray icon; turn on **Keep running in the tray** under Settings > Notification area if your desktop has one. **Start at login** is in Settings > General.

### Android

Todomark for Android ships through Google Play only, as `net.devolutions.todomark`; it is not published there yet. It runs on Android 7.0 or newer (ARM64 phones and tablets, and x64 emulators and Chromebooks), and Google Play installs each new version over the last one: your sheets stay. GitHub releases carry no APK: Google Play signs the app with its own key, so an APK signed with ours could neither update a Play install nor be updated by one. To try the app before then, build it yourself (see [Building from source](#building-from-source)).

The app keeps its own sheets on the device (**My tasks** and any you add from the menu) and edits any `.todomark`, `.todo`, `.txt` or `.md` file in place: open one with **Open a file…**, or with **Open with → Todomark** in Files or another app, and Todomark saves back to it, reloading when another app changes it. The menu also imports from another app's format and saves a copy anywhere. The List, Board, Today, Calendar (three days at a time) and the task panel work by touch: hold a card on the Board, then drag it to move it; Back closes the open panel, then returns to the List.

## Desktop app & command line

Launching `Todomark` with no arguments opens the desktop editor. Passing a command runs the CLI directly against your sheet and exits:

```powershell
todomark list --view Today
todomark list --open --json
todomark add "Call the ISP friday @@ops ~30m"
todomark done "call the isp"
todomark note ^a1 "Waiting on callback" --who ana
todomark update ^a1 --due tomorrow --priority 1
todomark open "call the isp"          # brings the desktop app forward on that task
todomark import --file todo.txt       # converts another format to Todomark
todomark help                         # full command reference
todomark help add                     # examples for one command
```

- **Target file resolution:** Pass `--file <path>`, or set the `TODOMARK_FILE` environment variable. When neither is set, commands operate on the sheet last active in the desktop app.
- **Platform shortcuts:** On macOS, shortcuts use `⌘` instead of `Ctrl`, and the app writes them that way everywhere. The global `Win+Alt+N` quick-add shortcut is Windows-only; the tray icon (the menu bar icon on a Mac) offers quick add on every platform.

## Format specification & docs

- **[Format specification (`spec/SPEC.md`)](spec/SPEC.md)** — Complete Todomark draft 0.1 specification covering statuses, markers, links between sheets, subtasks and notes, recurrence, planning tags, saved views, shared settings, and formal grammar.
- **[Conformance suite (`spec/conformance`)](spec/conformance)** — Reference `.todomark` examples paired with expected JSON parses for validating implementations.
- **[Illustrated explainer (`docs/explainer/index.html`)](docs/explainer/index.html)** — Visual side-by-side walkthrough of the syntax and how the app renders each construct.
- **[AI agent skill (`docs/agent-skill/SKILL.md`)](docs/agent-skill/SKILL.md)** — Instructions for AI coding agents to read and update Todomark sheets safely via the CLI or line-preserving edits.

## Repository layout

| Folder | Contents |
|---|---|
| [`spec/`](spec) | Format specification ([`SPEC.md`](spec/SPEC.md)) and [`conformance`](spec/conformance) test fixtures with expected JSON outputs. |
| [`docs/`](docs) | Illustrated [explainer](docs/explainer/index.html) and [AI agent skill](docs/agent-skill/SKILL.md). |
| [`editor/`](editor) | Reference .NET 10 implementation: format library, CLI, Avalonia UI library, desktop app, and tests. |
| [`packaging/`](packaging) | Windows (MSI / MSIX / App Installer), macOS (DMG / app bundle), Linux (DEB / RPM), and Android (APK, for local builds and pull-request checks) packaging scripts and manifests. |
| [`web/`](web) | Early browser prototype (plain HTML and JavaScript) based on an earlier draft of the format. |

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`global.json` targets `10.0.x`). [`editor/Todomark.slnx`](editor/Todomark.slnx) holds all projects and builds into `editor/artifacts`.

| Project | Role |
|---|---|
| `editor/src/Devolutions.Todomark` | Core format library: parser, line edits, planning, views, importers, and CLI commands (no UI). |
| `editor/src/Devolutions.Todomark.Cli` | Console entry point; packaged on Windows as `Todomark.com`. |
| `editor/src/Devolutions.Todomark.Avalonia` | Reusable Avalonia editor and views. |
| `editor/src/Devolutions.Todomark.Desktop` | Desktop application (`Todomark.exe` / `Todomark`). |
| `editor/src/Devolutions.Todomark.Android` | Android app on the same editor and views. Needs the Android workload, so it is not in `Todomark.slnx`. |
| `editor/src/Devolutions.Todomark.iOS` | iPhone and iPad app: the Android app's screens on the same editor and views. Needs the iOS workload and Xcode, so it is not in `Todomark.slnx`. |
| `editor/tests/Devolutions.Todomark.Tests` | Unit tests and every fixture in `spec/conformance`. |

Run the test suite:

```powershell
dotnet test editor\tests\Devolutions.Todomark.Tests\Devolutions.Todomark.Tests.csproj -c Debug
```

Publish a self-contained single-file build for any supported runtime (`win-x64`, `win-arm64`, `osx-arm64`, `osx-x64`, `linux-x64`, `linux-arm64`):

```powershell
dotnet publish editor\src\Devolutions.Todomark.Desktop\Devolutions.Todomark.Desktop.csproj -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true
```

To build a **NativeAOT** binary locally, publish on the target OS with its native toolchain installed (MSVC C++ tools on Windows, Xcode command-line tools on macOS, or Clang and `zlib` development headers on Linux):

```powershell
dotnet publish editor\src\Devolutions.Todomark.Desktop\Devolutions.Todomark.Desktop.csproj -c Release -r win-x64 -p:PublishAot=true
```

On Windows, build and place the `Todomark.com` console twin beside `Todomark.exe` (Windows checks `.com` before `.exe` in terminals):

```powershell
dotnet publish editor\src\Devolutions.Todomark.Cli\Devolutions.Todomark.Cli.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:PublishTrimmed=true -o publish\cli
Move-Item publish\cli\todomark.exe <app folder>\Todomark.com
```

To build the **Android** app, install the workload, a JDK 17 and the Android SDK (Android Studio installs it; otherwise set `ANDROID_HOME`), then build the APK, which holds both `arm64` and `x64`. Without a keystore it is signed with your machine's debug key, which is fine to try on a phone or an emulator:

```powershell
dotnet workload install android
./packaging/android.ps1 -OutputDirectory dist -Version 2027.1.0
adb install dist\Devolutions.Todomark-2027.1.0-android.apk
```

To build the **iOS** app, on a Mac with Xcode, install the workload and build the project; without a runtime identifier it builds for the simulator on an Apple silicon Mac. Then install and start it on a booted simulator:

```powershell
dotnet workload install ios
dotnet build editor/src/Devolutions.Todomark.iOS/Devolutions.Todomark.iOS.csproj -c Debug
xcrun simctl install booted editor/artifacts/bin/Devolutions.Todomark.iOS/debug_iossimulator-arm64/Todomark.app
xcrun simctl launch booted net.devolutions.todomark
```

The iOS app keeps its own sheets in its Documents folder, which the Files app shows under **On My iPhone > Todomark**, and edits any `.todomark`, `.todo`, `.txt` or `.md` file in place, opened with **Open a file…** or from Files. The **Release iOS** workflow (`.github/workflows/release-ios.yml`, started by hand) builds the signed App Store package for `net.devolutions.todomark` (the identifier of the iOS and Android apps; the Mac app is `com.devolutions.todomark`) and, when asked, uploads it to TestFlight. It takes the version and a build number: `2027.1.0` and `1` give 2027.1.0 (1), and a second upload of that version needs build `2`.

<details>
<summary>Maintainer guide: publishing a GitHub release</summary>

The **Release** workflow (`.github/workflows/release.yml`) builds self-contained NativeAOT packages for all six desktop targets (`win-x64`, `win-arm64`, `osx-x64`, `osx-arm64`, `linux-x64`, `linux-arm64`), runs tests and smoke tests (including Rosetta for `osx-x64` on Apple Silicon runners), tags the commit (`v<version>`), and creates a GitHub Release with all packages and `SHA256SUMS.txt`. Existing tags are never overwritten. On pull requests it also builds and checks the Android app, signed with a debug key and not kept; Android releases go to Google Play through the separate **Release Android** workflow (`.github/workflows/release-android.yml`).

1. Open **Actions → Release → Run workflow** on the default branch.
2. Enter a three-part version without `v` (for example, `2027.1.0`): year `2000`–`2255`, minor `0`–`255`, patch `0`–`65534`, without leading zeros. The MSI maps the year to `year - 2000` internally to fit Windows Installer limits; assembly, file, and MSIX versions append `.0`.
3. Choose **Build packages without creating a tag or release** for a dry run, or download unsigned packages from a pull request run.

**Version baseline:** [`editor/Todomark.props`](editor/Todomark.props) holds the baseline version for local builds and CI runs without a version input (for example, `2027.1.0.0` for the `2027.1.x` line). Leave it unchanged for patch releases and bump it when starting a new release line.

**Windows signing:** Manual runs sign Windows binaries and installers using Azure Trusted Signing. The **GitHub environment** selector defaults to `auto` (`publish-prod` on the default branch, `publish-test` elsewhere). Selecting `test` uses `publish-test` on the default branch too; `prod` is only allowed on the default branch, and test signing requires a dry run. Each signing environment needs `AZURE_CLIENT_ID`, `AZURE_SUBSCRIPTION_ID`, `TRUSTED_SIGNING_ENDPOINT`, `TRUSTED_SIGNING_ACCOUNT_NAME`, and `TRUSTED_SIGNING_PROFILE_NAME`, plus the organization's `AZURE_TENANT_ID`. Keep the production certificate subject stable so Windows can auto-update installed MSIX packages.

**Android signing:** The **Release Android** workflow builds the Android App Bundle (AAB), signs it with the upload key of the `build-android` environment (the base64 of the keystore in the `ANDROID_KEYSTORE` secret, its password in `ANDROID_KEYSTORE_PASSWORD`, the key's in `ANDROID_KEY_PASSWORD`, alias `todomark`) and, with **publish**, uploads it to the Google Play internal track with the service account key in `PLAYSTORE_API_KEY`. Google Play signs what users install with its own app signing key (Play App Signing): the upload key only proves that a build comes from us, and a lost one can be reset in the Play Console. As for RDM Android, an Android build takes a four-part **version**, `year.minor.patch.build` (such as `2027.1.0.1`), whose last part counts the Google Play builds of that release, and its version code is a counter: each run takes a **version code** one above the highest in the earlier runs, failed and cancelled ones included (the second bracket of their names, such as `Release Android [2027.1.0.1][270100001]`), and the workflow refuses any other. It starts after `270100000`, the code 2027.1.0 went to Google Play with. Local and pull-request builds use `1`.

**Mobile releases from Claude Code:** the `todomark-mobile-release` skill (`.claude/skills/todomark-mobile-release`) starts the **Release iOS** and **Release Android** runs with the next build number and version code, read from the names of the earlier runs, and approves the run for the reviewer who started it. Ask for it with "start release for mobile", or "for ios" or "for android" alone. Its script, `scripts/release.ps1`, also runs by hand: without `-Go` it only prints what it would start. It is for the mobile apps only and leaves the desktop **Release** workflow alone.

</details>

## Author

Created by [David Hervieux](https://github.com/dhervieux).

## License

[MIT](LICENSE)
