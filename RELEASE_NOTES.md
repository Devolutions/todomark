<!--
Highlights of the next release, in users' words. The release workflow puts this text at the top of the GitHub release
and appends GitHub's list of merged pull requests after it. Add a line when a change lands; empty the file (keep this
comment) once the release is out.
-->
## Highlights
- **Subsections and section colours**: Tab on a heading makes it a subsection of the one above (Shift+Tab moves it back), also from its right-click menu. A section with subsections counts their tasks and folds in the side panel, a subsection's lane on the board names its project, and a colour picked on a heading shows on its tasks in Today, Planned and search. The colour is kept on one header line (`section Q1 launch = @color=blue`), so headings keep their exact names. A sheet without subsections or colours looks as before.
- **More app defaults and a Reminders switch**: Settings › Tasks now chooses what Enter, the subtask indent and typed dates do in every sheet that leaves them out, and can turn reminder notifications off. A reminder already due when the app starts now shows instead of being lost, and a task written as `[x]text` edits like one with a space.
- **Todomark for Android**: the editor, Board, Today and Calendar on phones and tablets, with your own sheets on the device or any file opened from Files or another app and saved back in place.
- **Sync across your devices**: keep a folder of sheets, their images and the files they link to in step through a private GitHub repository or any shared folder (OneDrive, Dropbox, a NAS), merged line by line. A sheet can be encrypted end to end with `set sync-encrypt = on` (Argon2id and AES-256-GCM), so a lock shows on its tab, while the others stay readable for people and agents.
- **A smarter right-click menu**: only what fits where you click, with status, due date, priority, colour and the clipboard one click away, and a Section submenu on every line (sort by name first). Alt+Up/Down now also moves a whole section or any line, Ctrl+D duplicates a task with its subtasks, and the panel on the left can shrink to a rail of icons.
- **The board and the list keep their shape when you switch views**: the board no longer opens as one wide column, and the list comes back to the line you left, even after edits on the board.
- **Sync on Android and iOS**: connect the phone to the same private GitHub repository as the desktop app from the sheets menu; edits push a few seconds after a save and come in when the app returns to the screen.
