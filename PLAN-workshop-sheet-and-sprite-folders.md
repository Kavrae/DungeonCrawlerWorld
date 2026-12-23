# Folders in lists, first used by the Workshop's Sheets and Sprites tabs

Replaces the TODO.md item "Workshop: sheets and sprites in folders, loaded when first opened" (Medium). A list can group
its items into folders the user creates, renames, deletes and drags items between. It is built in UIEngine for any list,
and the Sheets and Sprites tabs use it first.

**Status:** confirmed 2026-12-22 (every decision as written, the three open questions answered as recommended). Phase 1 built and checked 2026-12-22. Phase 2 built and checked 2026-12-22, with two changes asked for then (Decision 5: the selection, and the weaker colour). Phase 3 built and checked 2026-12-22. Phase 4 done 2026-12-22: complete.

## Settled with the user (2026-12-22)

- A folder is a **heading for a collapsible part of the larger list**, not a window or a tree. There is one level.
- The folders on disk are **only the starting point**. After that the user creates, renames and deletes folders.
- An item is in **one folder or none**. Items in none are listed below the folders.
- **Deleting a folder** moves its items out of folders. It never deletes an item.
- **Drag and drop:** drop on a folder's heading, or among its open items, to put items in it. Drop among the items
  outside folders to take them out.
- **Menu:** "Add to folder..." lists the folders with "New..." at the top. It reads "Move to folder..." for an item
  already in one, which also gets "Remove from <folder name>".
- **Generic:** nothing in the feature knows about the Workshop, sheets or sprites.
- **Waiting to load is dropped.** Records load as they do today.
- **Open folders are forgotten** between runs.

## What the code says today

| Found | Consequence |
|---|---|
| `RecordBrowserTab` lists headed sections, a row element per record. "The list holds it" is one fact read by pinning, Ctrl+A, ranges, keys and the hidden count | Closed folders need "matches" and "shown" told apart (Decision 7) |
| `UiInputController` has drag and drop: sources, targets, handlers, ghost timing, refusal cursor | Reuse it; add no second drag |
| It asks only the exact element pressed for a drag, and a row's icon or name is what gets pressed | It must ask the ancestors too, as it does for drop targets (Phase 2) |
| Drop handlers are fixed when the controller is built, and the Workshop passes none | Tabs need to add and remove them, as they do input handlers (Phase 2) |
| The only drag ghost is the game's (`DragGhostContent`), and nothing scrolls a list during a drag | UIEngine needs a plain text ghost and edge scrolling (Phase 2) |
| Menus have submenus that scroll and take typed letters (`DropdownOption.Opening`), but `RecordCommand` can't carry one | The browser adds the folder options to its menu itself (Decision 6) |
| `TextEntryDialog` takes several lines and accepts any text | It needs a one-line mode that can refuse a name (Phase 1) |
| TODO marks are checked-in editor data beside the content, with undo and Save (`TodoMarks`) | Folders are stored the same way (Decision 9) |
| `Folder` is already a UIEngine class: the notification tray | The new types are named `ListFolder...` |

**The starting content:** 1,780 sheets and 1,810 sprites, in the same 71 disk folders. No sprite draws from sheets in
more than one folder. The largest folder holds 250 sprites; most hold under 65.

## Decisions

### 1. The pieces, all in UIEngine (`UI/Folders`)

| Piece | What it does |
|---|---|
| `ListFolders<TKey>` | The model: folders (Guid and name) and which folder each item's key is in. One folder per key at most, by construction. No UI |
| `IListFolderEdits<TKey>` | Create, rename, delete and move, as the list asks for them. A host with undo supplies its own; `DirectListFolderEdits` changes the model at once |
| `FolderedList<TItem, TKey>` | Fills a scrolling window: headings, the host's own rows, the items outside folders. Knows what is open and what is shown |
| `ListFolderHeader` | The heading row: +/- mark, name, count, drop highlight |
| `ListFolderMenu` | The menu options for items, a heading and empty space |
| `ListFolderDropHandler` | What a drop means |

- The host gives a function making a row, a key for each item, and the items in order. Search, filters and selection
  stay the host's.
- **Two users prove it is generic:** `RecordBrowserTab`, and a sample in the Control Gallery over plain strings with no
  records and no undo.
- The game's inventory could use it later. That isn't part of this plan.

### 2. What the list looks like

- Folders are sorted by name, ignoring case. Their items are indented under them, in the list's own order.
- A heading reads `Name (62)`, or `Name (4 of 62)` while narrowed. A name too long is cut with "..." and shown whole in
  the tooltip.
- **Items outside folders** come last, under a thin line and not indented. There is no heading, and they never close.
- When there are none, nothing shows there until a drag starts. Then a row reads "Drop here to remove from its folder".
- An empty folder is listed, since a new one starts empty.

### 3. Folder names

- A name is trimmed, can't be blank, and can't match another in the same list, ignoring case. Menus list folders by
  name, so two alike couldn't be told apart.
- The dialog shows why a name is refused and keeps Save disabled until it is fixed.

### 4. Opening and closing

- Clicking a heading opens or closes it, and the heading stays where it was on screen.
- **On the first open in a run,** the first folder is open with its first record selected, because the command bar and
  a waiting "Select..." need a selected record. The rest are closed.
- While the Workshop runs, open folders are remembered, including through a save's rebuild and a rename.

### 5. Dragging

- Dragging a selected row takes the **whole selection**. Dragging an unselected row selects it alone, in
  place of what was selected, and takes only it.
- The ghost is the item's name, or "4 sprites".
- The folder a drop would land in is highlighted: its heading strongly, its open items faintly.
- Near the list's top or bottom edge, the list scrolls, faster nearer the edge. The mouse wheel works too.
- A drop on the folder the items are already in does nothing and makes no undo step.
- A drop anywhere else, or from another list, is refused with the refusal cursor.
- Order within a folder isn't the user's to set, so there is no insertion mark.

### 6. Menus

**On an item**, or on several selected. These act on all of them as one step:

| Option | When |
|---|---|
| Add to folder... > New..., then each folder | None of them is in a folder |
| Move to folder... > New..., then each folder | Any of them is in a folder. A folder already holding them all is disabled |
| Remove from <folder name> | Any is in a folder. "Remove from folders" when they are in several |

- "New..." asks for a name, then creates the folder and puts the items in it as one step.

**On a heading:** New Folder..., Rename..., Delete, Open All, Close All.

**On empty space in the list:** New Folder..., Open All, Close All.

Open All is left out when every folder shown is already open, and Close All when every one is already closed. Delete's
tooltip is "Items are unassigned".

- Every option calls the same function as its drag, so the two can't disagree.
- Delete doesn't ask first, because Undo brings the folder back with its items. The status line says how many items are
  now outside folders. A host without undo can ask instead.

### 7. A closed folder's items are hidden, not removed

| | Reads |
|---|---|
| Title count, filter counts, "No sprites match" | Every match, open or closed |
| Arrow keys, Shift ranges, Ctrl+A, the hidden count | Only the rows shown |

- Ctrl+A therefore never selects records the user can't see, so a Delete after it can't touch them.
- Closing the selected record's folder keeps it selected and pins it above the list, as a filter does today.
- **Left** closes the focused item's folder, **Right** opens it. Up and Down pass over closed folders.
- **A search or filter shows every folder with a match open** and hides the rest. Clearing it restores what was open,
  and also opens the selected record's folder.

### 8. Going to a record opens its folder

One rule for the Error List, Used By, Uses, "Select...", undo, redo, New, Duplicate, Paste and Restore. When a step
selects several records, the focused one's folder opens and the title counts the rest as hidden.

When the selected record is gone for good, the next row shown is selected, not the table's first record as today.

### 9. Where the Workshop keeps folders

- In `DungeonCrawlerWorld/Content/Workshop/RecordFolders.jsonl`: beside the content, checked in and shared through git,
  never read by the game. A folder is the editor's, so it never goes in a content record.
- One line per folder (table, id, name) and one per record in a folder (table, record, folder), in a fixed order. Moving
  one sprite changes one line.
- **Sheets and Sprites have separate folders.** Renaming one never touches the other.
- **Every change is one undo step.** Deleting a folder of 62 and undoing it restores all 62.
- Saved by Ctrl+S and every Publish, as TODO marks are. Moving a record doesn't mark the record itself unsaved.
- A line that can't be read, or names a folder that isn't there, is an Error List warning. Its record is outside folders.
- `TodoMarks` and the folders share one interface for undo, saving, forgetting deleted records and read problems, so the
  workspace handles both by one path.
- `TodoMarks` compares its whole text to know whether it is unsaved. The folders hold about 3,700 lines and the shell
  asks often, so they track changes instead.

### 10. The starting folders

- The file is written **once**, by a throwaway program, and checked in. The Workshop has no code that makes folders from
  disk, so a deleted folder never comes back by itself.
- A sheet starts in a folder named for its disk folder. A sprite starts in the one for the sheet its first cell uses.
- Names drop the `iso-dungeon-collection-full` and `@128` parts, giving `smugglers-cove-dungeon/tiles`. The `/` is only
  text. That merges StoneCrypt's `@128` and `@256` props, leaving 70 folders in Sheets.
- After that, moving a PNG on disk or changing a sprite's sheet doesn't change its folder.

### 11. What new records do

| Made by | Starts |
|---|---|
| New, New from the file picker, Paste, "New..." on a field | Outside folders |
| Duplicate | In the original's folder |

- Every sheet one file picker adds is selected afterwards, so they can be dragged into a folder together. Today only the
  first is.
- A deleted record keeps its folder until its deletion is published, so Restore puts it back.
- **A record only a mod supplies stays outside folders** and can't be dragged. Its assignment would be checked in for
  everyone, and lost whenever the mod wasn't installed.

### 12. What the two tabs lose

- Sprites loses its Options, Linked sets and Walls headings. The Kind filter offers the same three.
- Sheets loses its path headings. The path is still in the inspector.
- The other tabs keep their headings and don't change. Any of them can turn folders on later.

## Phases

Each phase ends with its tests passing and a stop for your check.

### Phase 1: folders in UIEngine, by menu

- The model, the edits interface, `FolderedList`, the heading, the menus and one-line name dialog.
- The Control Gallery sample.

**Tests:** one folder per key; deleting a folder leaves its items outside folders; name rules; order; empty folders;
shown against matching while closed and while narrowed; each menu's options for no folder, one, several and mixed.

**Check in the Control Gallery:** create, rename, delete, add, move and remove, for one item and for several. Try a
blank name and a name already used.

### Phase 2: dragging

- `UiInputController`: ask ancestors for a drag source, and add and remove drop handlers while running.
- The text ghost, edge scrolling, the drop handler and highlight.

**Tests, through the real input controller:** a press on a row's icon or name starts the drag; drop on a heading, among
open items, outside folders and elsewhere; the whole selection moves; a drag never also clicks; no change on the same
folder; edge scrolling. The game's existing drag tests must still pass.

**Check in the Control Gallery:** drag one and several items to each place, and to a folder that is off screen.
**Check in the game:** drag items between the inventory, a container, the hotbar and the map as before.

### Phase 3: the Sheets and Sprites tabs

- `RecordBrowserTab` on `FolderedList` for a tab that turns folders on; Decisions 4, 7 and 8.
- The folders file, its undo and save, and the interface shared with `TodoMarks`.
- The starting file, then turning folders on for both tabs.

**Tests:**
- The file reads back as written; an unreadable line and a missing folder are reported.
- Each change is one step, and undo and redo restore it, including deleting a full folder.
- Every shipped sheet and sprite is in a folder that exists.
- Going to a record opens its folder. Ctrl+A leaves closed folders out.
- New, Duplicate, Restore and mod records follow Decision 11.
- Tabs without folders list what they did before; TODO marks work as before.

**Check in the Workshop:**
1. Rename a folder, delete one, and undo both.
2. Drag several sprites into another folder, then out of folders. Use the menu for the same.
3. Search for a sprite in a closed folder, select it and clear the search. Its folder is open.
4. From an item, use Select... on its sprite. Its folder opens, and Select and Cancel work.
5. Save, restart, and see the folders kept and all but the first closed.
6. Quit with an unsaved folder change. It asks.
7. Items and Actions look and work as before.

### Phase 4: measure and write up

- Time opening the largest folder, Open All, and deleting and undoing a full folder. Listing 1,810 rows takes 36-98 ms
  today (IMPLEMENTATION-NOTES "Workshop browser filters"), so Open All should be close to that.
- IMPLEMENTATION-NOTES: "Folders in lists", plus the Sheets, Sprites and browser sections it changes. CLAUDE.md. Remove
  the TODO.md item.

## Not in this plan

- Folders inside folders, and setting the order of folders or items by hand.
- Dragging between two lists.
- Folders in the game's inventory.

## Answered 2026-12-22

1. **Decision 9:** folders are checked in and shared through git.
2. **Decision 9:** Sheets and Sprites have separate folders.
3. **Decision 11:** new records start outside folders; a duplicate joins the original's.
