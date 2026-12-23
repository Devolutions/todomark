# Repository guidance

Use cross-platform PowerShell 7 (`pwsh`, `.ps1`) for repository scripts and GitHub Actions run steps. Do not introduce Bash or Python scripts. Call platform-specific tools directly from PowerShell when needed for packaging.

## Product direction

Todomark is a text editor for a plain-text format, on every screen: closer to a notepad than to a to-do app. The phone's List
is the sheet itself, typed on like a page. A feature there must write the same text one could type by hand, keep the file
readable without the app, and never stand between a tap and the caret. Lists of rows, cards and forms belong to the other
screens (Home, Board, Search), which lead back to the line in the text.
