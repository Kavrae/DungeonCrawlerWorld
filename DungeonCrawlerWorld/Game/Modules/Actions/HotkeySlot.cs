namespace Game.Modules.Actions;

/// <summary>
/// Named by category+number, not by physical key, so slots never need renaming once rebinding
/// becomes player-configurable (see Presentation's HotkeySlotLayout for the current default
/// slot-to-physical-key mapping, category grouping, and Expansion unlock/row-reveal behavior).
/// Base1-3, Utility1 and DefaultAttack are fixed, always-available slots. DefaultAttack has no key: it holds
/// what a click on a creature uses, so only an action that can be aimed at one (DefaultAttacks). Slot1-Slot20 are the Expansion
/// group -- Slot1-10 is "page 1", Slot11-20 is "page 2" (reached via Shift); how many of the 20
/// are actually unlocked for a given entity is tracked separately by
/// HotkeyExpansionUnlockComponent, not by this enum itself. 20 is the current cap; see
/// HotkeyExpansionUnlockComponent's own doc comment for why. Menu1-Menu5 are the menu sidebar's,
/// always available, bound by default to the menu commands (BuiltInMenuCommandIds). A new slot is
/// appended last, so no earlier slot's value moves.
/// </summary>
public enum HotkeySlot : byte
{
    Base1,
    Base2,
    Base3,
    Utility1,
    Slot1,
    Slot2,
    Slot3,
    Slot4,
    Slot5,
    Slot6,
    Slot7,
    Slot8,
    Slot9,
    Slot10,
    Slot11,
    Slot12,
    Slot13,
    Slot14,
    Slot15,
    Slot16,
    Slot17,
    Slot18,
    Slot19,
    Slot20,
    Menu1,
    Menu2,
    Menu3,
    Menu4,
    Menu5,
    DefaultAttack,
}

/// <summary>
/// Shared shape for anything a hotkey slot can be bound to -- ActionHotkeyBindingComponent and
/// MenuCommandHotkeyBindingComponent (Game.Modules.Actions.Components) and ItemHotkeyBindingComponent
/// (Game.Modules.Inventory.Components) all implement this rather than sharing a base class:
/// every component pool in this ECS is constrained "where T : struct" (see
/// PackedComponentPool/MultiComponentPool/DirectComponentPool), so C#'s no-struct-inheritance
/// rule rules out a real base type -- an interface is the actual available equivalent. A slot
/// binds to at most one of {action, item, menu command} at a time; whatever writes a new binding for a slot is
/// responsible for clearing the other kinds' entries for that same slot first. BoundId is the
/// bound ActionId/StackInstanceId under one shared name, generic because the two are not the same
/// type (an action is a catalog Guid; a stack is a session counter -- see InventoryItemStackComponent) -- explicit interface implementation on
/// each struct, so the concrete, better-named property (ActionId, ItemDefinitionId) stays the
/// public-facing one and BoundId only surfaces to the generic HotkeySlotBindingQueries helpers.
/// </summary>
public interface IHotkeySlotBinding<out TBoundId>
{
    HotkeySlot Slot { get; }

    TBoundId BoundId { get; }
}
