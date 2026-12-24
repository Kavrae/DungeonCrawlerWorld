using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Blueprints;
using Game.Modules.Death.Components;
using Game.Modules.Race.Components;

namespace Game.Spawning;

/// <summary>The one rule for what is a living creature: spawned from a blueprint with a race or given one since, and not dead.</summary>
/// <remarks>So a chest or a shop, which may have health, is one only once it gains a race. The spawn blueprint answers for a skeleton, which holds no RaceSlotsComponent yet.</remarks>
public sealed class LivingCreatures(ComponentManager componentManager, BlueprintRegistry creatures)
{
    private readonly DirectComponentPool<SpawnRecordComponent> _spawnRecords = componentManager.GetDirectPool<SpawnRecordComponent>();
    private readonly PackedComponentPool<RaceSlotsComponent> _raceSlots = componentManager.GetPackedPool<RaceSlotsComponent>();
    private readonly PackedComponentPool<DeadComponent> _deadEntities = componentManager.GetPackedPool<DeadComponent>();

    public bool Contains(int entityId) => ContainsOrCorpseOf(entityId) && !_deadEntities.Has(entityId);

    /// <summary>Whether entityId is a living creature or the corpse of one.</summary>
    public bool ContainsOrCorpseOf(int entityId) =>
        (_spawnRecords.TryGetReadonly(entityId, out var spawnRecord) && creatures.Resolve(spawnRecord.BlueprintId).Races.Count > 0)
        || _raceSlots.Has(entityId);
}
