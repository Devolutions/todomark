<!--
Highlights of the next release, in users' words. The release workflow puts this text at the top of the GitHub release
and appends GitHub's list of merged pull requests after it. Add a line when a change lands; empty the file (keep this
comment) once the release is out.
-->
## Highlights

- **Todomark in French and German:** the whole app follows your system's language, or pick one in Settings > Appearance > Language.
- **Task panel:** every field of the selected task beside the list or the board (status, priority, colour, progress, due date, estimate, category, people, tags), with the exact line it writes. Select several tasks to change them all at once. Off by default: Ctrl+I or the toolbar button shows it; drag its edge to resize it, and it keeps its width.
- **App settings on their own:** Settings… (Ctrl+,) in the Todomark menu, the palette and the tray opens the app's settings, even with no sheet open. The gear now shows only the sheet's settings, and its shortcut is Ctrl+Shift+,.
- Colours and progress show in the list as a coloured dot and a small bar, and can be set from the right-click menu or the selection bar.
- Saving a new sheet suggests its first heading as the file name.
- Settings from a newer version are kept when you go back to an older one, and a settings file that can't be read is kept beside as settings.json.unreadable instead of being overwritten.
- **Board cards, redrawn:** a colour band, the due date in a chip that turns amber today and red when late, subtasks done, estimate, priority, category, people as initials and a progress bar.
- **Colours and progress in the format:** `@color=green` (green, yellow, orange, red, purple, blue) and `@progress=40%` are now part of the spec. A card with subtasks and no `@progress` shows how many are closed.
- A saved view can now filter on the todo box: `view Todo = [ ]`.
- `@every` takes its unit spelled out (`2weeks`, `3days`); the one-letter forms (`2w`) are no longer rules, since `m` meant months there and minutes in `~30m`.
- **One-key shortcuts on the board, as in Trello:** 1…6 colour a card (0 removes it, L lists them), D due date, P progress, < and > move it between columns, C done, N new card below, T or E edit, Space assign to me, J and K next and previous card. They apply to all the selected cards.

- **Update and restart (Windows MSI and portable ZIP):** the update notice now downloads the new version, checks it against the release's checksums and Devolutions' signature, saves your sheets, installs and reopens Todomark with the same tabs. If anything fails the app stays as it is and the button opens the download instead. The App Installer package keeps updating by itself; macOS and Linux still open the download.
- An MSIX install that did not update itself after three days now gets the update notice too, and is offered its own package instead of the MSI, which would have installed a second Todomark beside it.
- Each release page now starts with a table of the downloads by platform.
- Fixed submenus (Appearance, Font, Badge colours) using grey instead of the theme's colours.
- A double-click on the tray icon, or starting Todomark again, now always brings the window back in front, whether it was minimized, closed to the tray or behind other windows. The double-click no longer hides a window that is already in front.
- **Quick add shortcut of your choice (Windows):** Settings > Behaviour > Quick add shortcut, for example Ctrl+Alt+T. Leave it empty for none.
- Quick add from the tray no longer proposes an Inbox the sheet does not have: it starts on the sheet's first section, and offers the Inbox last as a new section.
- About now checks for a new version when it opens, and a new version stands out there with its **Update and restart** or **Download** button.
- **Windows installers (MSI and MSIX):** a double-click on a `.todomark` file opens it in Todomark, and `todomark` works in a terminal without touching `PATH` yourself.
- **Start with Windows:** Todomark can start in the tray when you sign in, so quick add and reminders are ready. Settings > Behaviour for the MSI and the ZIP; Windows' Settings > Apps > Startup for the MSIX.
- The MSI closes a running Todomark before updating or uninstalling it, opens Todomark once installed, and its entry in Installed apps links to the project and to help.
- The MSIX has sharp icons at every size and screen density.
- Removed the "Windows 11 look" option: Todomark has one look, with its light and dark themes.
