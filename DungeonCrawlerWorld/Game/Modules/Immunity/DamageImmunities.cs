using Engine.ECS.Components.Stores;
using Engine.Tags;
using Game.Modules.Immunity.Components;

namespace Game.Modules.Immunity;

/// <summary>What HealthDamage asks of a hit's portions: whether the target holds an immunity stopping each one's damage type (Immunities.IsImmuneToDamage, FindStoppedDamage for every portion at once).</summary>
public readonly record struct DamageImmunities(MultiComponentPool<ImmunityComponent> Pool, ImmunityCatalog Catalog)
{
    public bool IsImmuneTo(int entityId, GameplayTag damageType) => Immunities.IsImmuneToDamage(Pool, Catalog, entityId, damageType);

    /// <summary>For each damageTypes[i], whether the target is immune to it, in one walk of its immunities (Immunities.FindStoppedDamage); returns whether any is.</summary>
    public bool FindStopped(int entityId, ReadOnlySpan<GameplayTag> damageTypes, Span<bool> stopped) => Immunities.FindStoppedDamage(Pool, Catalog, entityId, damageTypes, stopped);
}
