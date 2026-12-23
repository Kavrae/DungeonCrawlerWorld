using Engine.ECS.Properties;

namespace Game.Modules.Death.Components;

/// <summary>
/// Marks an entity (a corpse, or a container such as a treasure chest) as having had its loot
/// opened at least once, by anyone -- the player's loot window opening, or an NPC with the rights to
/// it starting to loot it (NpcLooting) -- regardless of whether anything is actually taken.
/// Distinct from "has loot" (stacks or currency): a container with an opened sprite is drawn open
/// (AppearanceFacet.OpenedSpriteId), a corpse's LootBag badge is drawn grey, and it keeps NPCs from returning to a corpse already opened.
/// </summary>
[DescribedComponent]
public readonly partial record struct LootedComponent
{
}
