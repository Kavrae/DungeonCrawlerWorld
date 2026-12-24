using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Blueprints;
using Game.Modules.Death.Components;

namespace Game.Spawning;

/// <summary>The one rule for what is a living creature: spawned from a blueprint with a race, and not dead.</summary>
/// <remarks>So a chest or a shop, which may have health, is never one, and nor is a pile or a corpse.</remarks>
public sealed class LivingCreatures(ComponentManager componentManager, BlueprintRegistry creatures)
{
    private readonly DirectComponentPool<SpawnRecordComponent> _spawnRecords = componentManager.GetDirectPool<SpawnRecordComponent>();
    private readonly PackedComponentPool<DeadComponent> _deadEntities = componentManager.GetPackedPool<DeadComponent>();

    public bool Contains(int entityId) =>
        _spawnRecords.TryGetReadonly(entityId, out var spawnRecord) && creatures.Resolve(spawnRecord.BlueprintId).Races.Count > 0 && !_deadEntities.Has(entityId);
}
