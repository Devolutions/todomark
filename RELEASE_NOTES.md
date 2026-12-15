<!--
Highlights of the next release, in users' words. The release workflow puts this text at the top of the GitHub release
and appends GitHub's list of merged pull requests after it. Add a line when a change lands; empty the file (keep this
comment) once the release is out.
-->
## Highlights

### Badges
- `{Forum}` at the start of a task shows as a badge, in the list, in rows and on board cards; several can lead a task. Click one to see every task that has it.
- Right-click a badge, tag or category to turn it into another kind, on that task or on every task that has it. Select several tasks to convert them all at once, from the right-click menu or the **Convert** button of the selection bar. One Ctrl+Z undoes it.
- Pasted Todomark text keeps its `{Group}` badges instead of turning them into categories.

### Safer saves
- Saves are forced to disk before they replace the sheet, so a power cut can no longer leave it empty, and they run in the background, so typing never waits.
- Todomark keeps copies of a sheet from before saves replaced it (**Show backups of this sheet** in the menu).
- A sheet damaged on disk, emptied or filled with NUL characters by a power cut or a sync client, is never taken in on its own: you choose to keep your version, and a sheet that opens damaged offers to restore its last copy.

### Tabs
- Drag a tab to reorder the open sheets; the order is kept for next time.

### Fixes
- Scrolling a very large sheet no longer freezes the window. If drawing ever fails, Todomark saves your sheets and reopens them instead of looking hung.
