# Tree of choices and the tag selector (2026-12-28)

A tree with checkboxes and a search box, used for every tag field in the Workshop inspector and for the browsers' Tags filter. The
controls (`Cadence/UIEngine/UI/Trees`) know nothing of tags; `TagChoiceTree` (`Cadence/Workshop/Editing`) makes the tree from the tag
registry. Examples are in the Workshop's Controls tab.

## The pieces

- **`TreeChoiceNode`** is one row's data, listed depth first. A node with no `ChoiceIndex` only groups: no checkbox, and a press
  anywhere on it opens or closes it.
- **`TreeChoices`** is the model with no drawing: what is open, chosen and shown, and what choosing a node would leave (`ChosenAfter`).
- **`TreeView`** draws it. Every node keeps its row, hidden while it isn't shown, so opening a branch or searching never takes focus from
  a row still in sight.
- **`TreeChoicePopup`** is a search box over the tree, opened under its owner, or above where there is more room. It isn't a menu window,
  which would dim what is behind it, its owner included. `Dropdown` couldn't host it: its typed characters move a highlight, so it has no
  place for a search box.
- **`TreeChoiceField`** is the closed field, sharing `ChosenLabelsField` with `MultiChoiceField`. A `FieldRow` uses it for a `MultiChoice` or
  `SearchableChoice` whose `FieldEditorDescription` has a `ChoiceTree`; values stay choice indices either way.

`MultiChoiceField` and `SearchableChoiceField` stay for everything that isn't a tree (flags enums, sprites, references).

## Rules

- **On one branch at most one is chosen.** Ticking a node drops its ticked ancestors and everything ticked under it, however deep, hidden
  or not, in one change, so no row is ever refused for it. Both together would say nothing more than one does.
- **A held pair that breaks the rule is kept**, both ticked, until the user changes one. It is redundant, not an error.
- **It opens fully expanded**; branches closed in it are forgotten when it closes. A search shows its matches and their ancestors, all
  open, and closes again what was closed before once it is cleared.
- **The keys are the W3C's for a tree**, except that Enter on a parent ticks it instead of opening it. Down in the search box goes to the tree.
  There are no range gestures (Shift+click, Ctrl+A): a range over a tree would mostly run into the branch rule.
- **Choosing the only one allowed closes the popup on its next update**, never inside the press, which is still running in one of its rows.
- **Counts** (`TreeView.Configure`'s `countOf`): each unticked row shows what ticking it would leave, branch rule included, and one that would
  leave nothing is dimmed and can't be ticked, though its branch still opens. They are worked out as it opens and after each change.

## Tags

- **A row reads the tag's last segment**, since `Magic` and `Damage.Magic` have the same display name; the closed field and the chips read
  the full name. The tooltip is the declared description, and a search matches the full name and the display name.
- **A parent the field doesn't offer** (`Damage` where a type is wanted) is a grouping row. A leaf it doesn't offer (`Item.Junk`) isn't listed,
  unless the record already holds it.
- **Each tick is its own undo step**, unlike other fields, where a run of changes to one field is one step.
