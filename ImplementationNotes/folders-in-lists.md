# Folders in lists (2026-12-22)

The Sheets and Sprites tabs list their records in
folders the user makes, renames, deletes and drags records between. A folder is a heading over a part of the list that
closes: one level, an item in one folder or none, the items in none last, under a line.

- **UIEngine's, for any list** (`Cadence/UIEngine/UI/Folders`), naming no record and no IDE. `ListFolders<TKey>` is the
  model: folders by Guid, and which one each item's key is in, so an item can't be in two. `FolderedList<TItem, TKey>`
  fills a host's window: headings, the host's own rows, and any rows the host wants above them (`AddLeadingRows`: the
  pinned row). `ListFolderMenu` makes the menu options and `FolderedListDragging` the drags. The Control Gallery's sample
  is a second host, over plain strings with no undo.
- **Every change goes through `IListFolderEdits<TKey>`**, so a drag and its menu option can't differ. A host with undo
  supplies its own; `DirectListFolderEdits` changes the model at once. `MoveRefusal` says why items can't be moved: the
  option is disabled with it, and the drag's ghost shows it while every drop is refused.
- **Matching and shown are two facts.** The title, the filter counts and "No sprites match" count every match. The keys,
  Shift ranges, Ctrl+A, the hidden count and pinning go by the rows shown, so Ctrl+A then Delete never touches a record in
  a closed folder. Closing the selected record's folder pins the record above the list.
- **What is open.** A search or filter shows each folder with a match open, and clearing it restores what was open plus
  the selected record's folder. Going to a record opens its folder (`TrySelectRecord`, `SelectRecords`), which is what
  every link, undo and "Select..." uses. Open folders last while the Workshop runs, a save's rebuild included.
- **Rows are made only in `FolderedList.Update`**, which the host calls outside the window's own update. A heading or row
  may ask for a change from inside its own click.
- **A drag selects as a click would, once it is a drag**: an unselected item is selected alone past the tap threshold,
  which makes its row again under the drag. The payload therefore holds keys, never rows.
- **A tab turns folders on** with `ContentEditingTab.HasFolders`; its sections then lose their headings
  (`RecordBrowserSections.WithoutHeadings`). No other tab changed.
- **Kept beside the content** in `Content/Workshop/RecordFolders.jsonl` (`RecordFolders`), checked in and never read by the
  game: a line per folder and a line per record in one, so a move changes one line. The first file was written once from
  the folders on disk, and no code makes folders from disk, so a deleted one never comes back by itself.
- **One interface for what the editor keeps about records**, `IKeptBesideContent`: the TODO marks and the folders. The
  workspace undoes, saves, forgets records gone for good and lists unreadable lines through it; a third would be one more
  entry in `ContentWorkspace.KeptBesideContent`. Folders count what is unsaved per change, since comparing 3,700 lines
  each time the shell asks would cost more than the change.
- **Undo restores a step's changes last first**, so a delete takes the records out and then the folder, and a new folder
  is made before anything goes in it. What a save drops of a record gone for good (its folder, its TODO mark) is put back
  when an undo makes the record again (`IKeptBesideContent.PutBack`).
- **New records start outside folders**; a duplicate joins its original's in the same step. A record only a mod supplies
  can't be moved: its line would be checked in for everyone, whoever has the mod.
- **Cost** (Debug build, drawing not included; the real tabs, medians of 12, the first time up to about twice as long):

  | | Sprites, 1,810 | Sheets, 1,780 |
  |---|---|---|
  | Open the largest folder (250 and 244) | 10 ms | 16 ms |
  | Open All | 42 ms | 42 ms |
  | Delete the largest folder, all open | 47 ms | 51 ms |
  | Undo that | 58 ms | 55 ms |
  | Go to a record in a closed folder | 15 ms | 18 ms |

  Open All costs what listing everything cost before folders. Undo first took over 100 ms, nearly half of it the command
  bar asking whether each of the 250 records it selects may be deleted, with a pass over every reference per record. What
  names a set of records is now one pass for them all (`ContentWorkspace.HeldRecordsNaming`), so selecting 250 records
  takes 5 ms rather than 55 in any tab.
