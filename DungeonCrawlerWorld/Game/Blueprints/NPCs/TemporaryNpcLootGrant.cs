using Engine.ECS.Components;
using Engine.Math;
using Game.Modules.Inventory;

namespace Game.Blueprints.NPCs;

/// <summary>
/// TEMPORARY: no real loot table exists yet, so NPCs get a random starting inventory instead so
/// corpses actually have something in them to loot -- replace with a real loot table once one
/// exists (see TODO.md's Corpse looting entry), at which point this whole file goes away.
/// Generalizes the ad-hoc random-potion-count precedent Goblin.Build used to have inline.
/// </summary>
public static class TemporaryNpcLootGrant
{
    private const int MaxStackCount = 20;

    /// <summary>The items an NPC can be granted, by their BuiltInItemIds Guid.</summary>
    public static readonly Guid[] AllCoreItemIds =
    [
        BuiltInItemIds.HealthPotion,
        BuiltInItemIds.ManaPotion,
        BuiltInItemIds.HotkeyExpansionPotion,
        BuiltInItemIds.DamagePotion,
        BuiltInItemIds.ToxicPotion,
        BuiltInItemIds.ToxicIdol,
        BuiltInItemIds.ScrollOfHealing,
        BuiltInItemIds.ScrollOfTorch,
    ];

    /// <summary>
    /// Rolls 0-20 stacks of a randomly selected item each, quantity 1-entityId's own effective max
    /// stack size (see InventoryActions.GetEffectiveMaxStackSize). AddItem merges same-item rolls
    /// into one stack rather than stacking distinct entries, so the actual resulting distinct-stack
    /// count usually lands well under the roll with only 8 possible items to pick from --
    /// acceptable for throwaway test content.
    /// </summary>
    public static void GrantRandomStartingLoot(ComponentManager componentManager, int entityId, MathUtility mathUtility)
    {
        var stackCount = mathUtility.Next(0, MaxStackCount + 1);
        for (var i = 0; i < stackCount; i++)
        {
            var itemId = AllCoreItemIds[mathUtility.Next(0, AllCoreItemIds.Length)];
            var quantity = (ushort)mathUtility.Next(1, InventoryActions.GetEffectiveMaxStackSize(componentManager, entityId) + 1);

            InventoryActions.AddItem(componentManager, entityId, itemId, quantity);
        }
    }
}
