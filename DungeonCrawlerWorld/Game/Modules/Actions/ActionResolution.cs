using Engine.ECS.Components.Stores;
using Engine.Math;
using Game.Effects;
using Game.Modules.Actions.Components;
using Game.Modules.ProcessingTier;
using Game.World;

namespace Game.Modules.Actions;

/// <summary>Carries out a used action: at once when it is confirmed (ActionActivationSystem), or when its windup ends (DelayedActionSystem).</summary>
internal sealed class ActionResolution(
    EffectServices effectServices,
    IMapQuery mapQuery,
    PackedComponentPool<DodgingComponent> dodgingEntities,
    ProcessingTierQuery processingTiers,
    Toggles toggles,
    TargetResolution targetResolution)
{
    private readonly List<Vector3Int> _targetTilesScratch = [];
    private readonly HashSet<int> _reachedScratch = [];

    /// <summary>Resolves selection into tiles now and applies action there, so it lands where its target is at this moment.</summary>
    public void Apply(int entityId, ActionDefinition action, TargetSelection selection, long now)
    {
        var resolved = targetResolution.Resolve(entityId, action.Activator.Targeting, selection, _targetTilesScratch);
        var everyTarget = default(EveryTargetRule);
        ActivationEffectResolver.Apply(action, ActivatableKind.Action, entityId, _targetTilesScratch, resolved, effectServices, mapQuery, now, dodgingEntities, processingTiers, _reachedScratch, ref everyTarget);
    }

    /// <summary>Turns a toggle action on: its Effects are what it holds while on (Toggles), applied to the entity itself, or placed on the aimed tile in Ground mode.</summary>
    public void TurnOn(int entityId, ActionDefinition action, TargetSelection selection, long now)
    {
        PublishUsed(entityId, action);
        toggles.TurnOn(entityId, ActivatableReference.Action(action.Id), action, now, placedAt: selection.Mode == TargetingMode.Ground ? selection.AimedTile : null);
    }

    /// <summary>Turns a toggle action off.</summary>
    public void TurnOff(int entityId, ActionDefinition action, uint toggleKey, long now)
    {
        PublishUsed(entityId, action);
        toggles.TurnOff(entityId, toggleKey, action, now);
    }

    private void PublishUsed(int entityId, ActionDefinition action) =>
        effectServices.EventBus.Publish(new ActivationUsedEvent(entityId, ActivatableKind.Action, action.Id, action.Tags));
}
