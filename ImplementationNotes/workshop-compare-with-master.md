# Workshop compare with master (2026-11-15)

Every editing tab compares its records with master's line, at the field, in a list and as previews.

- **One diff, over JSON, naming no layer.** `ContentRecordDiff` (`Cadence/Workshop/Editing`) compares two versions of a
  record as its codecs read them: an omitted field equals its default, key order and number spelling never matter, a
  tag set is a set, an unknown key or wrong-kind value compares as raw JSON. A list matches equal entries in order
  first, then equal ones moved, then pairs what is left in order as one entry changed -- in a polymorphic list only two
  of the same `$`, since an entry of another type is another entry (found in testing: a DirectHeal replaced by a
  DirectDamage read as one changed entry whose revert turned it back). A changed `$` on a single field is one change.
  The baseline is the caller's, so the mods plan's layer-against-layer view uses it unchanged.
- **Master is the only baseline.** `ContentRecordDocument.DifferencesFromMaster`, worked out once per change of the
  record or its master line; "since my last save" is undo's job. Values read through `ContentDifferenceText` (defaults,
  references by name, a member by its `$`), shared by the inspector's tooltips and Changes.
- **One revert path.** `ContentRecordRevert` puts one difference back; the inspector's `<` button, Changes' right-click
  and Revert All (`record.Restore(masterLine)`) are each one undo step through the tab's `Table.Apply`. A row's revert
  button's place is kept whether shown or not, so a control never moves; rows have no Unset button (dropped in
  testing as noise: revert, Delete and editing cover it).
- **Where it shows.** The inspector marks a changed row and every heading above it (a bar, never red/green), counts
  what a closed heading hides, and gives a removed list entry or unknown key a dimmed label-only row in its place;
  "Changes only" (a `RecordViewOption`, a checkbox right of the command bar) hides the rest, decided when rows are
  built. The bottom panel's Changes lists the selected record's differences; To Publish (a tab of its own, since an
  editing tab always has a selection) lists every record a publish would write, refreshed on `ProblemsVersion`. Its
  tiles are grouped: Error List and To Publish (the whole Workshop), a gap, then the selected record's.
- **Master moved on disk.** A publish compares each record's line on disk with the one it was opened with
  (`ContentSaveEntry.OpenedMasterLine`); a difference keeps the record in Drafts, writes nothing over it, and offers
  Reload Master, which takes the line found as the baseline and keeps the edits -- so Changes shows what publishing
  would undo. Reload stays manual until a three-way merge exists (TODO.md).
- **Compare Previews** is a DynamicHud window (not modal, fits its contents, so not resizable) with the tab's own
  preview three times: Master, Draft, Unsaved. A version that is missing, doesn't decode or equals one to its left reads
  as a line instead; Draft and Unsaved are coloured against master through the preview's own comparison
  (`ShowComparedDefinition`; Item Details' better/worse), master never. It refills on every selection and edit, and is
  reopened when the tab's windows are rebuilt.
