---
name: todomark
description: Reads or updates a Todomark sheet (.todomark, .todo, .todo.txt or a task list in that format) - list, add, append notes to, complete or reopen tasks, through the todomark CLI or by editing the file directly. Use when asked to check, plan or update a todo sheet or a task assigned to you in one.
---

# Todomark

A plain-text task list. The order of lines is the order of the list. Every byte you do not edit must stay as it was.

## Line grammar

```text
---                                   header (optional, first line of the file)
status ? review active                status <char> <name> open|active|closed
view This week = open due<=+7         saved view
set theme = dark                      editor setting; editors may honour it, keep it as is
---
# Work                                heading (# to ######) opens a section
[ ] Write report @@ops !! ^rep        task: [box] text with markers
    [-] Draft outline -> 2026-12-18   subtask: 4 more spaces
    > 2026-12-14 claude: halfway      note (the log): > yyyy-mm-dd who: text
    ticket:: RDMW-1234                property: key:: value
    any other text                    description
```

Boxes: `[ ]` todo, `[-]` doing, `[?]` review, `[!]` blocked, `[>]` waiting, `[x]`/`[X]` done, `[~]` dropped. The header can add more.

| Marker | Meaning |
|---|---|
| `-> 2026-12-18` | due date |
| `<- 2027-01-05` | start date (hidden from Today before then) |
| `!` `!!` `!!!` | priority |
| `~30m` `~2h` `~1d` | estimate |
| `@tag` `@tag=value` | tag; reserved: `@day=<date>` (planned today), `@every=week` (recurring), `@remind=09:00`, `@start=<date>` |
| `@@name` | category |
| `#name` | person or agent (`#claude`) |
| `^id` | stable id (2-8 letters/digits) |
| `<< ^id` | waits for that task |

A marker needs a space (or the line start) before it. A blank line ends a task's children.

## Prefer the CLI

When `todomark` is available, use it: it writes only the changed lines and, when an editor or sync client changed the file meanwhile, reloads and reapplies the edit. Pass `--file <path>` or set `TODOMARK_FILE`; add `--json` for machine output.

```powershell
todomark list --open --json                         # all open tasks
todomark list --view Today                          # also Planned, Important, a saved view
todomark list --section Work --match report
todomark show ^rep                                  # task, children and notes
todomark add "Call Bob friday"                      # into # Inbox; "friday" becomes -> yyyy-mm-dd
todomark add "Review PR" --section Work --due "in 3 days" --today
todomark add "Draft outline" --under ^rep
todomark note ^rep "halfway there" --who claude     # > yyyy-mm-dd claude: halfway there
todomark status ^rep ?                              # ask for review
todomark done "call bob" --who claude               # recurring tasks reopen with the next date
todomark reopen line:12
todomark edit ^rep "Write the Q4 report @@ops ^rep"
todomark remove ^rep
```

Selectors: `^id`, `line:<n>` (1-based, as `list` prints), or part of the title matching exactly one open task (closed task for `reopen`). Exit codes: 0 ok, 1 not found or ambiguous (candidates listed), 2 usage error, 3 the file kept changing.

## Editing the file directly

1. Change only the lines you mean to change. Never reformat, re-sort, re-indent or re-wrap other lines; keep the file's line endings.
2. Subtasks and notes are indented 4 spaces more than their task.
3. Add a task at the end of the right section, before its trailing blank lines; with no section named, under `# Inbox` (create it at the end of the file if missing).
4. Never rewrite the header unless asked.
5. Dates are ISO: `yyyy-mm-dd`. Convert "friday" to the date yourself.
6. To finish a task, set its box to `[x]` (or `[?]` when the user should check it) and add a note; do not delete it. A task with `@every=` is not closed: set `[ ]`, move `->` to the next occurrence, remove `@day`, add `> date who: done, next <date>`.
7. Append notes after the task's last child line, in date order. Never edit existing notes.
8. Never remove a line you did not create unless asked.
