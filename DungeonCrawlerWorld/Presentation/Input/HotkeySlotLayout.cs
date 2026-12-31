using Game.Modules.Actions;
using Game.Views;
using UIEngine.Input;

namespace Presentation.Input;

/// <summary>Which of the hotbar's groups a slot belongs to -- see HotkeySlotLayout's own doc comment for the groups' growth rules.</summary>
public enum HotkeyCategory : byte
{
    Base,

    /// <summary>One column of two between Base and Expansion: the default attack on top, Utility1 under it.</summary>
    Utility,

    Expansion,

    /// <summary>The menu sidebar: Menu1-Menu5, one column, never locked -- slots like any other, which hold anything a slot can.</summary>
    Menu,
}

/// <summary>
/// A single slot's grid position. Row/Column/Page are local to
/// the slot's own Category (e.g. Expansion's Row runs 0-1 and Page runs 0-1, Base's Row/Page are
/// always 0) -- HotbarContent (Presentation) is what turns these into actual on-screen pixel
/// positions, this record only carries the layout data itself. Page distinguishes Expansion's two
/// 2x5 blocks (see HotkeySlotLayout's own doc comment) -- irrelevant (always 0) for Base/
/// Utility. The slot's key is its input action's (GameInputActions.ForSlot).
/// </summary>
public readonly record struct HotkeySlotLayoutEntry(HotkeySlot Slot, HotkeyCategory Category, int Page, int Row, int Column);

/// <summary>
/// Where each slot sits -- deliberately separate from the HotkeySlot enum itself (Game layer) and from its key
/// (GameInputActions), so slot identity, key and display layout stay three independently-changeable concerns. Four
/// fixed categories (see HotkeyCategory): Base (Base1-3, always exactly 3) and Utility (DefaultAttack, which has no key, over
/// Utility1) never grow or shrink; Expansion (Slot1-20) is the one that grows, as two 2x5 pages placed
/// side by side (page 1 on the left, page 2 to its right -- not stacked below). How many of the 20 Expansion slots are
/// actually unlocked for a given entity lives on HotkeyExpansionUnlockComponent, not here -- this table is the static layout
/// for all 30 slots regardless of how many any one entity currently has unlocked. Menu (Menu1-5) is the
/// menu sidebar's column, never locked.
/// </summary>
public static class HotkeySlotLayout
{
    private const int MenuSidebarSlotCount = 5;

    /// <summary>What the DefaultAttack slot shows in place of a key: a cursor, since a click uses it.</summary>
    private const string ClickLabel = "⬉";

    private const int ExpansionColumnsPerRow = 5;
    private const int ExpansionRowsPerPage = 2;
    private const int SlotsPerExpansionPage = ExpansionColumnsPerRow * ExpansionRowsPerPage;

    public static readonly IReadOnlyList<HotkeySlotLayoutEntry> Entries = BuildEntries();

    private static readonly IReadOnlyDictionary<HotkeySlot, HotkeySlotLayoutEntry> EntryBySlot =
        Entries.ToDictionary(entry => entry.Slot);

    private static List<HotkeySlotLayoutEntry> BuildEntries()
    {
        var entries = new List<HotkeySlotLayoutEntry>
        {
            new(HotkeySlot.Base1, HotkeyCategory.Base, Page: 0, Row: 0, Column: 0),
            new(HotkeySlot.Base2, HotkeyCategory.Base, Page: 0, Row: 0, Column: 1),
            new(HotkeySlot.Base3, HotkeyCategory.Base, Page: 0, Row: 0, Column: 2),
            new(HotkeySlot.Utility1, HotkeyCategory.Utility, Page: 0, Row: 1, Column: 0),
        };

        AddExpansionRow(entries, HotkeySlot.Slot1, page: 0, row: 0);
        AddExpansionRow(entries, HotkeySlot.Slot6, page: 0, row: 1);
        AddExpansionRow(entries, HotkeySlot.Slot11, page: 1, row: 0);
        AddExpansionRow(entries, HotkeySlot.Slot16, page: 1, row: 1);

        for (var row = 0; row < MenuSidebarSlotCount; row++)
        {
            entries.Add(new HotkeySlotLayoutEntry((HotkeySlot)((int)HotkeySlot.Menu1 + row), HotkeyCategory.Menu, Page: 0, Row: row, Column: 0));
        }

        // Last, so an action that is also on a slot with a key is labelled by that key (BoundHotkeyLabels).
        entries.Add(new HotkeySlotLayoutEntry(HotkeySlot.DefaultAttack, HotkeyCategory.Utility, Page: 0, Row: 0, Column: 0));

        return entries;
    }

    /// <summary>Adds 5 consecutive HotkeySlot values (firstSlot..firstSlot+4) as one Expansion page's row -- relies on HotkeySlot's declaration order (Slot1..Slot20 contiguous) matching this row-of-5 layout.</summary>
    private static void AddExpansionRow(List<HotkeySlotLayoutEntry> entries, HotkeySlot firstSlot, int page, int row)
    {
        for (var column = 0; column < ExpansionColumnsPerRow; column++)
        {
            var slot = (HotkeySlot)((int)firstSlot + column);
            entries.Add(new HotkeySlotLayoutEntry(slot, HotkeyCategory.Expansion, page, row, column));
        }
    }

    public static HotkeySlotLayoutEntry GetEntry(HotkeySlot slot) => EntryBySlot[slot];

    /// <summary>What an entity with no HotkeyExpansionUnlockComponent, or no player yet, counts as having unlocked: one whole page. Every real player gets the component from PlayerKit.</summary>
    private const short DefaultUnlockedExpansionSlots = SlotsPerExpansionPage;

    /// <summary>How many Expansion slots playerEntityId has unlocked, for IsLocked; playerEntityId may be World's unset -1, before the player is spawned.</summary>
    public static short UnlockedExpansionSlotsOf(HotkeyBindingView hotkeyBindingView, int playerEntityId) =>
        playerEntityId >= 0 && hotkeyBindingView.TryGetUnlockedExpansionSlots(playerEntityId, out var unlockedSlotCount) ? unlockedSlotCount : DefaultUnlockedExpansionSlots;

    /// <summary>
    /// Whether slot is still locked given unlockedExpansionSlots -- Base/Utility slots are
    /// never locked; only Expansion slots grow. globalIndex is 1-based (page*10 + row*5 +
    /// column + 1), matching HotkeyExpansionUnlockComponent.UnlockedSlotCount's own "how many
    /// are unlocked" counting, which runs Slot1..Slot20 in order regardless of page 2 sitting to
    /// the right rather than below. Shared by HotbarContent (rendering/drag-bind refusal) and
    /// ActionTargetingController (activation gating) so the two can't disagree about which slots
    /// are actually usable -- a binding placed on a locked slot (e.g. by a blueprint grant that
    /// doesn't go through HotbarContent.BindItem's own lock check) must still refuse to activate.
    /// </summary>
    public static bool IsLocked(HotkeySlot slot, short unlockedExpansionSlots)
    {
        var entry = GetEntry(slot);
        if (entry.Category != HotkeyCategory.Expansion)
        {
            return false;
        }

        var globalIndex = entry.Page * SlotsPerExpansionPage + entry.Row * ExpansionColumnsPerRow + entry.Column + 1;
        return globalIndex > unlockedExpansionSlots;
    }

    /// <summary>Display label for the key slot has now -- e.g. "Q", "1", "⬆1" -- or a cursor for the default attack's, which a click uses; null for one without a key.</summary>
    public static string? GetKeyLabel(HotkeySlot slot, InputActionMap inputActions)
    {
        if (GameInputActions.ForSlot(slot) is not { } action)
        {
            return ClickLabel;
        }

        return inputActions.BindingOf(action).IsNone ? null : inputActions.ShortNameOf(action);
    }
}
