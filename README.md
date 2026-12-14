# Todomark

A plain-text to-do format: one task per line, readable in any text editor, with tools that add views on top.

| Folder | What it holds |
|---|---|
| [`spec/`](spec) | The format: [`SPEC.md`](spec/SPEC.md) (draft 0.1) and the [`conformance`](spec/conformance) files, the expected reading of each example as JSON. Both are part of the spec. |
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

## License

[MIT](LICENSE)
