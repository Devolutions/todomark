# Todo Text format, draft 0.3

Working name. A plain text format for a personal task list that a person edits in any text editor, an app shows as a list or a board, and an AI agent can read and write without documentation.

Status: draft for discussion, 2026-12-12. Nothing here is implemented in RDM. The web prototype in this folder implements this draft, except the Assigned to me, Inbox and Logbook views, `@remind` while the page is closed, and the archive.

Changes in 0.3: start date `<- date`, estimate `~2h`, dependency `<< ^id`, and property lines `key:: value` under a task.

Changes in 0.2: planning markers (`@day`, `@every`, `@remind`, `@start`), saved views in the header and built-in views, typed dates, and recommended editor behaviour.

## Goals

1. A file written by hand in Notepad++ is a valid file. Nothing is required beyond lines.
2. A tool never loses what it does not understand. Unknown markers stay as text.
3. A tool changes only the lines it edits. Every other byte stays as it was.
4. The file describes its own rules, so a reader that has never seen it can work with it.
5. Richer behaviour comes from markers handled by extensions, never from new required syntax.

## File

- UTF-8, `\n` or `\r\n` line endings. A writer keeps the line ending it found.
- Suggested extension `.todo`. A `.txt` or `.md` file with the same content is valid.
- A line is one of: header, heading, title, task, child, blank, or text.

## Header (optional)

A block at the very top between two lines of exactly `---`. Each line inside is `key value...`. Unknown keys are kept and ignored.

```text
---
status ! blocked active
status > waiting active
status ? review active
lanes section
---
```

| Key | Meaning |
|---|---|
| `status <char> <name> <kind>` | Defines or redefines one status. `<char>` is one character, `<kind>` is `open`, `active` or `closed`. |
| `lanes state\|section\|category\|tag:<name>` | Suggested board lanes. A view hint only. |
| `archive <file>` | Where closed tasks are moved. Default: same name with `.archive` before the extension. |
| `view <Name> = <query>` | A saved view, shown as a tab. See [Views](#views). |
| `weekstart monday\|sunday` | First day of the week for `@every=week` and typed dates. Default `monday`. |

## Statuses

A task starts with a box: `[`, one character, `]`, a space. The character is the status.

Built-in statuses, valid without a header:

| Box | Name | Kind |
|---|---|---|
| `[ ]` | todo | open |
| `[-]` | doing | active |
| `[@]` | doing | active (read only, for [x]it! files) |
| `[x]` `[X]` | done | closed |
| `[?]` | review | active |
| `[!]` | blocked | active |
| `[>]` | waiting | active |
| `[~]` | dropped | closed |

- A `status` header line adds a character or renames a built-in one. The space can not be redefined.
- Every status belongs to one of three kinds. A tool that does not know a character treats it as `active`, and shows it as written.
- A writer writes the character the user chose. It does not rewrite `[X]` into `[x]`.

## Headings and titles

- **Heading**: a line starting with one to six `#` and a space. `# NEXT`, `## Ideas from the forum`. A heading opens a section that ends at the next heading of the same or a higher level.
- **Title**: a non-blank line at column 0 that is not a task, a heading or the header, and is followed by a task. It names the group of lines under it until the next blank line or heading. `NEXT` in a hand-written file is a title. This keeps [x]it! files valid.

## Tasks

```text
[-] Rack entry type revamp @rack @@product #marc !! <- 2027-01-05 -> 2027-01-15 ~3d << ^ipl ^r4k https://…
```

After the box comes free text. Inside it, these tokens are markers. A token starts at the beginning of the text or after a space.

| Marker | Form | Meaning |
|---|---|---|
| Tag | `@name`, `@name=value` | Free label, several per task. `value` may be quoted with `"`. |
| Category | `@@name` | One per task, the last one wins. Usable as board lanes or colour. |
| Person | `#name` (a letter after `#`) | Assigned to a person or an agent, for example `#marc`, `#claude`. |
| Priority | `!`, `!!`, `!!!` alone | Higher is more important. |
| Due | `-> yyyy-mm-dd` (also `yyyy-mm`, `yyyy-Www`) | One per task. |
| Start | `<- yyyy-mm-dd` | One per task. Not before that date: hidden from Today and Planned until then. Same as `@start=`. |
| Estimate | `~` number and `m`, `h` or `d`: `~30m`, `~1.5h`, `~2d` | Time the task should take. Several add up. A day counts as 8 hours. Views may total the open estimates ("3h planned"). |
| After | `<< ^id` | Blocked until the task with that id is closed. Several allowed. A blocked task stays in the list, shown dimmed, and is never suggested. An id no task has is ignored. |
| Id | `^` and 2 to 8 letters or digits | Stable handle for links, dependencies and agents. Optional, added only when needed. |
| Link | any `scheme://…` up to the next space | Resolved by an extension when one claims it. |

- Markers are found outside links: `@` or `#` inside a URL is part of the URL.
- Names use letters, digits, `_`, `-` and `.`, and compare without case.
- Every marker needs a space (or the start of the text) before it and its exact form after it, so ordinary words stay text: `a << b`, `x~2h` and `~ 3h` are not markers.
- `<` alone and ` | ` are reserved: `<` for future arrow markers, `|` because saved views use it for "or".
- The title of a task is its text with markers removed. Markers stay in the file where the user typed them.

## Children

A line indented by 4 spaces or one tab under a task belongs to it. Deeper indentation belongs to the child above it.

| Child starts with | Meaning |
|---|---|
| a box | Subtask, with the same rules as a task. |
| `> ` | Note. By convention `> yyyy-mm-dd who: text`, appended in date order. This is the log. |
| `name:: value` | Property, for metadata too long for the task line: `ticket:: RDMW-1234`, `estimate-note:: includes testing`. Same form as Obsidian Dataview and Logseq. A name used twice keeps both values. Extensions may claim names. |
| anything else | Continuation of the description. |

Use `@name=value` for a short value worth seeing on the line, and `name:: value` for the rest.

A blank line ends the children of a task.

## Order

The order of lines is the order of the list. There is no sort key in the file. A view may sort for display, and a move on the list or the board moves the lines.

## Planning markers

These are reserved tag names. They use the ordinary tag syntax, so a tool that does not know them keeps them as tags.

| Marker | Example | Meaning |
|---|---|---|
| `@day=<date>` | `@day=2026-12-12` | Planned for that day: the task is in Today on that date only. Nothing has to be removed the next day; an old `@day` is ignored and a tool may clean it up. |
| `@start=<date>` | `@start=2027-01-05` | Same as `<- date`, kept for tools that only know tags. When both are present, `<-` wins. |
| `@every=<rule>` | `@every=monday`, `@every=2weeks` | Recurring task. See below. |
| `@remind=<when>` | `@remind=09:00`, `@remind=2026-12-18T14:30` | Notify at that time. A time alone means on the due date, or today if there is none. |

### Recurrence

`@every=` takes one of: `day`, `weekday`, `week`, `month`, `year`, a number and a unit (`2days`, `3weeks`, `6months`), or day names separated by commas (`monday`, `mon,thu`).

When a recurring task is closed:

1. The task returns to its open status (`[ ]`).
2. Its due date moves to the next occurrence after today, or after the old due date when the task is closed early. A task with no due date gets one.
3. A note records it: `> 2026-12-12 me: done`.

The task keeps its place, its id and its subtasks; closed subtasks reopen. This keeps one line per recurring task instead of a growing list of copies.

## Typed dates

Typed dates are an input convenience, not part of the stored format. When the user confirms a line, an editor may turn a date phrase at the end of the text into a due marker, and must show the result:

| Typed | Stored |
|---|---|
| `today`, `tomorrow` | `-> 2026-12-12`, `-> 2026-12-13` |
| `friday`, `fri` | the next Friday |
| `next week` | the next week start |
| `dec 20`, `20 dec`, `2026-12-20` | that date |
| `in 3 days`, `in 2 weeks` | today plus that |

Only a phrase at the end of the line converts, so a title such as "Prepare the Friday demo" stays as written. Undo restores the typed words. The file always stores ISO dates.

## Views

A view is a filter over tasks, shown as a tab next to the list and the board. Built-in views, available without a header:

| View | Shows |
|---|---|
| Today | `@day` is today, or due today or earlier, and not closed. Sorted: overdue first, then file order. |
| Planned | Every task with a due date, grouped Overdue, Today, Tomorrow, This week, Later. |
| Important | Tasks with `!`, `!!` or `!!!`. |
| Assigned to me | Tasks with the user's own `#name`. |
| Inbox | Tasks under the `# Inbox` heading. |
| Logbook | Closed tasks from the archive file, by the day they were moved. |

A "Plan my day" helper proposes candidates for Today: overdue tasks, tasks due in the next days, important tasks, and tasks that had yesterday's `@day` and are still open. Accepting a candidate writes `@day=<today>` on its line.

### Saved views

`view <Name> = <query>` in the header. A query is terms separated by spaces, all of which must match. `|` between terms means either.

| Term | Matches |
|---|---|
| `[c]` | Status character `c` |
| `open`, `active`, `closed` | Status kind |
| `@tag`, `@tag=value` | Tag |
| `@@category` | Category |
| `#name` | Person |
| `!` | Any priority |
| `due<=today`, `due<date`, `due>=+7` | Due date compared with a date, `today`, or today plus days |
| `in:<section>` | Under that heading, at any depth |
| `-term` | Not that term |
| any other word | Text contains it, ignoring case |

```text
view Waiting = [>] | @waiting
view This week = open due<=+7
view Lab = @@lab -closed
```

## Extensions

The core knows lines, boxes, headings, titles, children and order. Everything else is an extension that claims markers:

- by link shape (`https://forum.devolutions.net/topics/…`, `https://*.atlassian.net/browse/…`, an RDM link),
- by tag name (`@jira=RDMW-1234`, `@every=month`, `@lane=review`),
- by person (`#claude`).

For the markers it claims, an extension may: draw a chip, offer actions, suggest a status for the task, and add a view or a feed. It writes to the file only through ordinary line edits. Metadata it resolves (a ticket title, an entry name) is cached outside the file and is never written into it.

At most one link per task drives the box: the first one whose extension can report done or not done.

## Conventions for agents

- An agent works on tasks assigned to it (`#claude`) or that it is asked about.
- An agent sets `[?]` review when it thinks a task is finished. It does not set a `closed` kind unless the user told it to.
- An agent reports through notes: `> 2026-12-12 claude: text`. It appends, it does not rewrite notes.
- An agent may break a task into subtasks and add an `^id` to lines it needs to refer to again.
- New work from agents, capture tools and other apps is appended under a `# Inbox` heading, created at the end of the file if missing.
- An agent never removes a line it did not create. It may move closed tasks to the archive file when asked.

## Archive

Moving a closed task appends it, with its children, to the archive file under a `# yyyy-mm-dd` heading for the day it was moved. The live file stays short.

## Sync

A file is the unit of sync. Store it in any folder that OneDrive, Dropbox, iCloud or a network share synchronises. A tool:

- saves small and often,
- reloads when the file changes on disk and keeps the user's unsaved line edits,
- merges by line when both sides changed, and shows a conflict copy when it can not.

## Compatibility

| Source | How it reads |
|---|---|
| Hand-written list with `[ ]`, `[-]`, `[X]` | As is. |
| [x]it! | As is. `[@]` is doing; `#tag` in [x]it! means a tag, so an importer converts it to `@tag`. |
| Markdown task list `- [ ] text` | An importer removes the `- `. |
| todo.txt | An importer maps `x ` to `[x]`, `(A)` to `!!!`, `+project` to `@@project`, `@context` stays. |

## Editor behaviour (recommended)

Not part of the format, but what makes it feel like a text file. The list is a column of editable lines; the line under the cursor shows its raw text with markers, the others show chips.

| Key | Does |
|---|---|
| Enter | Adds a new open task after the current one, at the same indent, wherever the caret is. The current line stays whole. After a task with children, the new task goes after its children. On an empty subtask, outdents it instead. On a heading, adds the section's first task. |
| Shift+Enter | Splits the line at the caret into two tasks. |
| Backspace at the start | Outdents a subtask; otherwise joins the line to the one above. On an empty line, removes it. |
| Delete at the end | Joins the next line. |
| ↑ ↓ | Previous or next line, keeping the column. |
| Tab, Shift+Tab | Indents or outdents the line with its children. |
| Alt+↑ ↓ | Moves the line with its children. |
| Ctrl+Enter | Next status by kind: open → active → closed → open. |
| Ctrl+1 … 9 | Sets the status at that place in the status list. Ctrl+. lists them. |
| Ctrl+Z, Ctrl+Y | Undo, redo, across all of the above. |
| Esc | Leaves the line. |

Mouse: a click edits the line where it was clicked, including on a chip. Ctrl+click opens a link or filters by a tag.

Typing a box at the start of a task (`[?] `) changes its status. Typing on an empty line starts an open task.

## Open questions

1. `#name` for people versus `@name`, the common habit elsewhere. Decided here: `@` is the tag, as requested.
2. Whether a title (no `#`) and a heading should be one concept.
3. Whether the header should allow a status per kind colour.
4. Format name and extension.
5. Whether a recurring task should keep a copy of each closed occurrence in the archive, for a full history.
6. Whether `@day` should be cleaned up automatically, or left as a record of when a task was planned.
