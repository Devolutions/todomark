# Todomark

A plain-text to-do format: one task per line, readable in any text editor, with tools that add views on top.

**Start here: [Todomark format specification (SPEC.md)](spec/SPEC.md)**, currently draft 0.1.

| Folder | What it holds |
|---|---|
| [`spec/`](spec) | The format specification and its [`conformance`](spec/conformance) examples, with expected readings as JSON. |
| [`docs/`](docs) | For people and agents: the illustrated [explainer](docs/explainer/index.html), and the [agent skill](docs/agent-skill/SKILL.md) that teaches an AI agent to read and edit a sheet. |
| [`web/`](web) | The first browser prototype (plain HTML and JavaScript), on an earlier draft of the format. |
| [`editor/`](editor) | The reference implementation in .NET: the format library, the command line, the Avalonia editor and desktop app, and the tests. |

## The editor

`editor/Todomark.slnx` holds every project. They build into `editor/artifacts`.

| Project | Role |
|---|---|
| `src/Devolutions.Todomark` | The format: parser, line edits, planning, views, import, and the command line's commands. No UI. |
| `src/Devolutions.Todomark.Cli` | The console entry for the command line (`list`, `add`, `done`, `list --json`); published on Windows as `Todomark.com`. |
| `src/Devolutions.Todomark.Avalonia` | The editor and views, hostable in any Avalonia app. |
| `src/Devolutions.Todomark.Desktop` | `Todomark.exe`, the desktop app around the editor. Given a command (`Todomark list --file x`) it runs the command line instead of opening a window. |
| `tests/Devolutions.Todomark.Tests` | Unit tests, plus every file in `spec/conformance`. |

```powershell
dotnet test editor\tests\Devolutions.Todomark.Tests\Devolutions.Todomark.Tests.csproj -c Debug
```

The app runs on Windows, macOS and Linux. Build or publish it for any of them from any machine with `-r`: `win-x64`, `osx-arm64`, `osx-x64`, `linux-x64`, `linux-arm64`.

```powershell
dotnet publish editor\src\Devolutions.Todomark.Desktop\Devolutions.Todomark.Desktop.csproj -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true
```

The command line is built into the app. On macOS and Linux the one `Todomark` binary does both: with a command it prints and exits, without one it opens the window. On Windows a window app cannot be a console app, so the release ships a console twin beside it: put `Todomark.com` next to `Todomark.exe`, and `Todomark list` in a terminal runs the `.com` (Windows tries `.com` before `.exe`), which waits for the command and works in pipes. Double-clicking still opens `Todomark.exe`. Without `--file` the commands use `TODOMARK_FILE`, then the sheet last active in the app; `Todomark open <task>` brings the app up on that task, and `Todomark help <command>` shows one command with examples.

```powershell
dotnet publish editor\src\Devolutions.Todomark.Cli\Devolutions.Todomark.Cli.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:PublishTrimmed=true -o publish\cli
Move-Item publish\cli\todomark.exe <app folder>\Todomark.com
```

On macOS shortcuts use ⌘ instead of Ctrl. The Win+Alt+N quick-add shortcut exists on Windows only; the tray icon offers quick add everywhere.

## NativeAOT releases

The **Release** workflow builds these self-contained NativeAOT downloads on .NET 10 for both x64 and ARM64:

| Platform | Packages |
|---|---|
| Windows | Portable ZIP, per-user `.msi`, and `.msix` with an `.appinstaller` feed. All packages include `Todomark.exe` and the `Todomark.com` console twin. |
| macOS | `.app` in a `.tar.gz` archive and a drag-to-Applications `.dmg`. The app is ad-hoc signed, not notarized. |
| Linux | Portable `.tar.gz`, `.deb`, and `.rpm` (glibc 2.35 or newer). Installed packages expose `todomark` on `PATH` and in the app menu. |

Both macOS builds use Apple Silicon runners. The Intel build is cross-compiled and smoke-tested with Rosetta. macOS may show trust warnings when opening downloads.

Download names use `Devolutions.Todomark-<version>-<rid>`, for example `Devolutions.Todomark-2027.1.0-win-x64.msi`.

The MSI installs to `%LOCALAPPDATA%\Devolutions\Todomark` without administrator rights.

To publish, open **Actions → Release → Run workflow**, select the default branch, and enter a three-part version without `v` (for example, `2027.1.0`). Use a year from 2000 through 2255, a second part from 0 through 255, and a third part from 0 through 65534, without leading zeros. The MSI maps the year to `year - 2000` internally to fit Windows Installer's version limits. Assembly, file, and MSIX versions add `.0`. After the tests and all six package builds pass, the workflow tags the commit it built (for example, `v2027.1.0`) and creates a GitHub release with the packages and `SHA256SUMS.txt`. An existing tag is never overwritten.

`editor/Todomark.props` holds the baseline for local builds and CI runs without a version input: `2027.1.0.0` for the `2027.1.x` release line. Leave it unchanged for patch releases; enter the actual patch version when running the release workflow. Update the baseline when starting a new release line (for example, to `2027.2.0.0` for `2027.2.x`).

On Windows, install through the [x64 App Installer feed](https://github.com/Devolutions/todomark/releases/latest/download/Devolutions.Todomark-win-x64.appinstaller) or [ARM64 App Installer feed](https://github.com/Devolutions/todomark/releases/latest/download/Devolutions.Todomark-win-arm64.appinstaller) to get automatic MSIX updates. The feed always points at the latest GitHub release, and Windows checks it at every launch and in the background, then installs newer versions without prompting. The MSIX embeds the same feed, so Windows 11 version 24H2 or later also keeps a directly installed `.msix` up to date.

Manual runs sign the Windows binaries and installers with Azure Trusted Signing. The **GitHub environment** selector defaults to `auto`: it uses `publish-prod` on the default branch and `publish-test` elsewhere. Select `test` to use `publish-test` on the default branch too. `prod` uses `publish-prod` only on the default branch; other branches always use `publish-test`. Test signing requires a dry run and never publishes to GitHub Releases.

Configure `AZURE_CLIENT_ID`, `AZURE_SUBSCRIPTION_ID`, `TRUSTED_SIGNING_ENDPOINT`, `TRUSTED_SIGNING_ACCOUNT_NAME`, and `TRUSTED_SIGNING_PROFILE_NAME` in each signing environment you use. The workflow also reads the organization's `AZURE_TENANT_ID`. Keep the production certificate subject stable so Windows can update installed MSIX packages. Pull request packages are unsigned.

Select **Build packages without creating a tag or release** to run a dry run, or download the artifacts from a relevant pull request run.

To build a NativeAOT app locally, publish on the target OS with its native toolchain (MSVC C++ tools on Windows, Xcode command-line tools on macOS, or Clang and zlib development headers on Linux):

```powershell
dotnet publish editor/src/Devolutions.Todomark.Desktop/Devolutions.Todomark.Desktop.csproj -c Release -r win-x64 -p:PublishAot=true
```

## License

[MIT](LICENSE)
