# Save location and moving files (2026-12-28)

The player's saves, mods and activity log are three folders (`Saves`, `Mods`, `Logs`) under one root, the General tab's
**Save Location**. By default it is `%LocalAppData%\DungeonCrawlerWorld`, where `settings.json` always stays.
Diagnostics reports, icon sizes and the Workshop's game output are a developer's and stay in the repository's `Log/`.

- **`PlayerStartup` finds the folders before anything opens a file.** The game makes a pending move first. The Workshop, and
  a headless run with `--save=`, use the same folders but move and write nothing.
- **A chosen folder is tested by using it** (`FolderAccessCheck`): a small file is created, written, read back, renamed and
  deleted, in the root and in each of the three that exists. Permissions alone don't show a read-only or full drive.
  - The tab makes the folder if it is missing, since later starts treat a missing one as a drive that isn't plugged in.
  - At a start, a folder that is missing or fails is replaced by the default one for that session, and a notification says so.
- **The settings remember three roots besides the chosen one**: the last used, the one before it that still holds files (what
  Move Existing offers later), and a pending move's source and destination. A move is on only while its destination is the
  chosen root, so choosing another calls it off. Only the last earlier root is remembered.
- **Files move at the next start**, since a running game has its mods' DLLs, its save and its log in use.
  - `FilesInUseLock` tells a start whether it is alone: every program shares it until it closes, and a move takes it alone.
    Trying each file wouldn't do, because a save's tables are opened only to be written.
  - While a move waits, both programs keep using the old folders. Otherwise the mods would be missing until it was made. If the
    old folder can't be used, the chosen one is.
- **A move never leaves an item without a whole copy** (`PlayerFolderMove`). An item is a save, a mod or a log file.
  - On one drive it is renamed. To another it is copied as `.being-copied`, compared byte for byte, the original renamed to
    `.moved-away`, the copy given its name, and the original deleted.
  - Stopped before the original is renamed, the copy is thrown away and made again. Stopped after, the copy is known to be
    whole, and the next run finishes. An original with no whole copy gets its name back.
  - An item that a run leaves as `.moved-away` keeps the move pending, so the next start finishes it, but the new folder is
    used meanwhile. Move Existing counts such items too.
  - Whether two folders are on one drive is found by renaming an empty folder between them, for each of the three. The path
    doesn't tell: a folder can be a link to another drive.
  - A name already taken at the new root stays and is listed. Nothing is overwritten.
  - An item holding a link isn't copied to another drive, since the copy would hold what the link points at.
- **ExampleMod's `DeployToGame` build always installs into the default folder.**
