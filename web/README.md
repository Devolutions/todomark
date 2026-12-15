# Todomark web prototype

The first, browser version of Todomark, written to try the format before the Avalonia editor. Plain HTML and JavaScript, no build, no dependencies. It follows an earlier draft of the format, kept here as [early-draft-SPEC.md](early-draft-SPEC.md); [../spec/SPEC.md](../spec/SPEC.md) is the current one, and the .NET editor in [../editor](../editor) is the reference.

## Run

```powershell
node web/serve.mjs
```

Then open http://localhost:5178 in Edge or Chrome. Opening `index.html` directly works too, but the browser may refuse to save back to a file.

## Use

- **Your list:** Paste list… takes Notepad++, Markdown, [x]it! or todo.txt lines. The Text tab edits the raw file.
- **A synced file:** Open file… picks a `.todo` or `.txt` file, for example in OneDrive. Every change is saved back to it, and changes made elsewhere are reloaded every 2 seconds. The file is remembered; after a browser restart, click Reconnect.
- **Edit like a text editor:** click any line, or press ↓ or Enter with nothing selected. The line shows its raw text, markers included.

  | Key | Does |
  |---|---|
  | Enter | New task below, wherever the caret is; the line stays whole. On an empty subtask, outdents it. On a heading, starts the section's first task. |
  | Shift+Enter | Splits the line at the caret. |
  | Backspace at the start | Joins the line to the one above, or removes an empty line. On a subtask, outdents first. |
  | Delete at the end | Joins the next line. |
  | ↑ ↓ | Previous or next line, keeping the column. |
  | Tab, Shift+Tab | Indent or outdent the line and its children. |
  | Alt+↑ ↓ | Move the line and its children. |
  | Ctrl+Enter | Next status: todo → doing → done → todo. |
  | Ctrl+1 … 9 | Set a status by its place in the status list. Ctrl+. shows the list. |
  | Ctrl+Z, Ctrl+Y | Undo, redo. |
  | Esc | Leave the line. `/` goes to the filter. |

  Typing `[?] ` at the start of a task changes its status. Typing on an empty line starts a task.
- **Today, Planned, Important:** tabs next to List. Ctrl+T adds the current task to Today (`@day=` today) or takes it out. Today ends with "Plan my day" suggestions: overdue, due soon, important, or planned earlier and not done; click + Today to accept. A task added with Enter in a view gets what keeps it there.
- **Typed dates:** end a task with `today`, `tomorrow`, `friday`, `next week`, `in 3 days` or `dec 20`; leaving the line turns it into `-> yyyy-mm-dd`. Ctrl+Z brings the words back.
- **Recurring:** `@every=monday`, `@every=2weeks`, `@every=month`. Completing it reopens the line with the next due date and a "done" note.
- **Reminders:** `@remind=09:00` (on the due date, or today) or `@remind=2026-12-18T14:30`. Shown while the page is open; the 🔔 button turns on system notifications.
- **Start, estimate, dependency:** `<- 2027-01-05` hides a task until that date. `~30m`, `~2h`, `~1d` are estimates, and Today shows the total planned time. `<< ^backup` blocks a task until the one with `^backup` is done: it shows dimmed and is never suggested.
- **Properties:** a child line `ticket:: RDMW-1234` keeps long metadata off the task line.
- **Saved views:** `view Waiting = [>] | @waiting` in the header adds a tab. See the spec for the query terms.
- **Mouse:** a plain click edits, except on a tag, category or person chip, which filters by it. Ctrl+click a link to open it. Click the box to advance the status; right-click it for every status.
- **Quick add:** the bar above the list adds to the chosen section. Pasting several lines adds them all.
- **Board:** lanes by status, top-level section or `@@category`. Dragging a card changes the status, moves the lines, or rewrites the category.
- **Filter:** click a tag, category or person chip, or type `@tag`, `@@category`, `#person` or text.

Without Open file, the list lives in this browser's storage only.
