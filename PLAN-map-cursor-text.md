# Plan: Cursor text over the map

**Status:** confirmed and built 2026-12-23, in-game checks pending. From TODO.md "Cursor text over the map: Inspect,
Force Move, Open, Loot, Trade".

## Goal

While the cursor is over the map, a word beside it says what a left click there will do, whenever that is more than
walking.

## Today

- The click rules are in `MapWindow`: the press walks or opens (`TryActOnPress`), and the click inspects or confirms what
  is armed (`OnContentClickAction`). Nothing says beforehand which it will be, except the hovered outline.
- **The TODO is out of date on one key.** It gives Shift as Force Move. Force Move is now Alt, and Shift stands still: a
  Shift press does nothing unless something is armed. This plan follows the game.
- The right-click menu and the label over a walk's destination already name the same actions (`OpenOptionLabel`): "Shop"
  for a shop, "Loot" for everything else, "Loot (reserved)" when the loot is someone else's.
- `CursorTextContent` has one message line. A brief message ("Loot reserved") ends a held one ("Drop") for good, and a
  new held one cuts a brief one short.

## Decisions

### 1. What it says

The first row that applies wins.

| Situation | Text |
|---|---|
| Something is armed, a drop included | Nothing: the armed action's own preview and text show |
| Ctrl held, anywhere on the map | Inspect |
| Shift held | The default attack's name over something it attacks from there, otherwise nothing: the player stands |
| Alt held, not on an item label, over a tile known to be blocked | Can't move there, with the refusal cursor |
| Alt held, not on an item label | Force Move |
| A shop | Trade |
| A chest, an item pile or a destroyed shop | Open |
| A corpse | Loot |
| A corpse in reach whose loot is someone else's | Loot (reserved) |
| A destroyed container in reach whose loot is someone else's | Open (reserved) |
| Something a click attacks | The default attack's name; nothing while paused, when an attack is refused |
| Any other creature, or plain ground | Nothing: the click walks |

- **Alt on an item label** says what the label's entity says, because that click goes to the entity and isn't a Force Move.
- **Out of reach still shows the word**, since the click walks there and opens it. A reservation is only known in reach,
  as in the menu today.
- **Open and Loot split where "Take All" and "Loot All" already do:** containers against corpses.
- Only what the player can see is named. The map's pointer hit already leaves out the rest.
- Force Move is shown without searching for a path, so it still shows on open floor that can't be reached.

### 2. One answer for the press and the text

- `TryActOnPress` is split in two: a function that decides what a press here with these modifiers would do, and the code
  that does it. The decision is a small value: nothing, Force Move, walk, walk up to a creature, or open a container, with
  the entity it is about.
- The press carries out that decision and the cursor text reads it, so the two can't disagree. The click's Ctrl rule moves
  into the same function as Inspect.
- The default attack landed first, so attacking is among the kinds. Its word is the attack's name (added after the first check).

### 3. The same words everywhere

The menu option and the walk's destination label use the new words too: "Trade" replaces "Shop", and "Open" replaces
"Loot" on chests, piles and destroyed shops. All three keep reading one function, `OpenOptionLabel`.

### 4. When it hides

- The cursor is off the map or over another window.
- Something is being dragged.
- **A mouse button is down.** A held walk ignores what the cursor passes over, so a word then would be wrong.
- **A menu or a details popup is open.** The next press only closes it and never reaches the map
  (`UiLayerStack.TopmostLightDismiss`).

It still shows while paused: containers open, and walks are queued.

### 5. Brief messages show over held ones

- In `CursorTextContent`, a brief message is drawn in place of the held one while it lasts, then the held one comes back.
  Showing or hiding a held message no longer touches a brief one.
- Without this, clicking a reserved corpse would lose either "Loot reserved" or the hover word.
- It also fixes "Drop" vanishing for good when a brief message appears while a drop is armed.
- No new priority system: the drop's text and this one never want the line together, because this one hides whenever
  something is armed or dragged.

### 6. No cache

The TODO asks for a `KeyedCache`. Every text is a constant, so there is no string to build. The decision is
read once a frame for the one tile under the cursor, as the hovered outline already does, and the shared line is
only written when the word changes.

## Build

One phase.

- **`MapWindow`**: the decision function and its value type (`MapClickAction`); `TryActOnPress`, `OnContentClickAction` and
  `OpenOptionLabel` use it; `Update` sets `ClickText`, the word for now or null.
- **`MapClickCursorText`** (new, in `Presentation/UI` beside `DropCursorText`): updated each frame after the windows, it
  shows `ClickText` through `ShowPersistent`/`HidePersistent`, hiding it while a menu or popup is open. Built in
  `ShellBootstrapper`.
- **`CursorTextContent`**: Decision 5.
- **Documents**: IMPLEMENTATION-NOTES ("The map's mouse", and the `CursorTextContent` entry), CLAUDE.md's "The map's
  mouse", and the comments that name the "Loot"/"Shop" option. Delete the TODO item.

## Tests

- **Every row of the table**, and each pair that competes: Ctrl over a chest, Ctrl with Shift, Ctrl with Alt, Alt over a
  chest, Alt on an item label, anything armed over a chest.
- **The text matches the press:** for each kind of target, pressing does what the word said.
- A corpse in reach changes from "Loot (reserved)" to "Loot" when the reservation ends, with the mouse still. In Admin
  Mode it says "Loot" throughout.
- An unseen container gives no text.
- Each hiding case in Decision 4, and the word returning afterwards.
- `CursorTextContent`: a held message returns after a brief one; hiding the held one leaves the brief one showing.
- Existing menu tests change for the new words.

## Check in game

- Hover a chest, a dropped item, a corpse and a shop, near and far: Open, Open, Loot, Trade. Click each and see it do that.
- Right-click each: the menu uses the same word, as does the label over the destination while walking there.
- Hold Ctrl over ground, a chest and yourself: Inspect. Hold Alt: Force Move, but Open or Loot on an item label. Hold
  Shift: nothing.
- Release the key without moving the mouse: the word goes at once.
- Arm Magic Missile over a chest: no word. Drop an item from the menu: "Drop", and "Add" over the chest, as before.
- With a drop armed, press T: the targeting mode shows for a second, then "Drop" comes back.
- Hold the button and walk across a chest: no word until you let go.
- Read the word over the brightest and darkest floors. It is plain white text with no background, like "Drop".

- Hold Alt over a wall, a chest and a shop: "Can't move there" and the refusal cursor; a click there is refused.
- Right-click a chest, a corpse and a shop: "Open *", "Loot *", "Trade *".
- Open a chest, leave something in it and hold Alt: it is named as a pile is. An unopened or emptied one isn't.

## Changes after the first check (2026-12-23)

1. The menu marks the option the cursor text names with "*".
2. Alt over a blocked tile is a refusal, and the click is refused too.
3. Opened chests holding something show item labels, as piles do.
4. Something a click would attack shows the default attack's name, and "Attack" in the menu gets the "*" too.
5. "Walk here" gets the "*" where a plain click walks, and isn't offered on a tile known to be blocked.

## Answered questions

1. **The menu and the destination label change to the new words too** (Decision 3).
2. **An item pile says "Open"** (Decision 1).
3. **A reserved corpse says "Loot (reserved)"**, as the menu does (Decision 1).
