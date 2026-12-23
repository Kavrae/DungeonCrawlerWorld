using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Entities;
using Engine.ECS.Systems;
using Game.Blueprints;
using Game.Modules.Containers;
using Game.Modules.Core.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;

namespace Game.Modules.Actions;

/// <summary>The one rule for what a click attacks: anything else on the attacker's layer that is alive, has health, and has no loot or shop window.</summary>
public sealed class AttackTargets(ComponentManager componentManager, BlueprintRegistry creatures, EntityKeys entityKeys, SimulationClock simulationClock)
{
    private readonly DirectComponentPool<TransformComponent> _transforms = componentManager.GetDirectPool<TransformComponent>();
    private readonly PackedComponentPool<SimpleHealthComponent> _simpleHealth = componentManager.GetPackedPool<SimpleHealthComponent>();
    private readonly EntityBodyParts _bodyParts = EntityBodyParts.For(componentManager, creatures);
    private readonly ContainerAccess _containerAccess = new(componentManager, entityKeys, simulationClock);

    /// <summary>Whether a click by attackerEntityId on entityId attacks it. The dead open a loot window, so they never do.</summary>
    public bool CanBeAttacked(int attackerEntityId, int entityId) =>
        entityId != attackerEntityId &&
        _transforms.TryGetReadonly(attackerEntityId, out var attacker) &&
        _transforms.TryGetReadonly(entityId, out var target) &&
        attacker.Position.Z == target.Position.Z &&
        _containerAccess.WindowKindOf(entityId) == ContainerWindowKind.None &&
        HealthQueries.TryGetBaseMaximum(_simpleHealth, _bodyParts, entityId, out _);
}
