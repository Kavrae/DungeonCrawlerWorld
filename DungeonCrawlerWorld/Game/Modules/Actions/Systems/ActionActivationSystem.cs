using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Game.Effects;
using Game.Modules.Actions.Components;
using Game.Modules.BodyPartEffects.Components;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.Modules.Movement.Components;
using Game.Modules.ProcessingTier;
using Game.World;

namespace Game.Modules.Actions.Systems;

/// <summary>Consumes a PendingActionActivationComponent (queued by Presentation or an NPC) and uses the action through Activations.</summary>
/// <cleanupVersion>1</cleanupVersion>
public sealed class ActionActivationSystem : ISystem, IToggleTurnOff
{
    private const byte StripeCountValue = 1;

    public byte StripeCount => StripeCountValue;

    private readonly PackedComponentPool<PendingActionActivationComponent> _pendingActivations;
    private readonly EntityActions _actions;
    private readonly PackedComponentPool<DeadComponent> _deadEntities;
    private readonly Toggles _toggles;
    private readonly TargetResolution _targetResolution;
    private readonly ActionResolution _resolution;
    private readonly EntityStripeSet _stripeSet;
    private readonly Activations _activations;

    public ActionActivationSystem(
        PackedComponentPool<PendingActionActivationComponent> pendingActivations,
        PackedComponentPool<ActionLockComponent> actionLocks,
        PackedComponentPool<MovementComponent> movements,
        EntityActions actions,
        PackedComponentPool<PendingWindupComponent> pendingWindups,
        EffectServices effectServices,
        IMapQuery mapQuery,
        PackedComponentPool<MeleeDisabledComponent> meleeDisabled,
        PackedComponentPool<DodgingComponent> dodgingEntities,
        ProcessingTierQuery processingTiers,
        Toggles toggles,
        TargetResolution targetResolution)
    {
        _pendingActivations = pendingActivations;
        _actions = actions;
        _deadEntities = effectServices.DeadEntities;
        _toggles = toggles;
        _targetResolution = targetResolution;
        _resolution = new ActionResolution(effectServices, mapQuery, dodgingEntities, processingTiers, toggles, targetResolution);

        _stripeSet = EntityStripeSet.CreateAndWire(StripeCount, pendingActivations);
        _activations = new Activations(actionLocks, movements, pendingWindups, meleeDisabled, effectServices);
    }

    /// <summary>Activates the pending actions for the entities in the specified entity stripe.</summary>
    /// <remarks>Each request runs through Activations, the sequence an item's use runs through too: cooldown, blocker, lock, activation effects, then its timing.</remarks>
    public void Update(EngineTime time, byte stripeIndex)
    {
        foreach (var entityId in _stripeSet.GetBucket(stripeIndex))
        {
            if (_deadEntities.Has(entityId))
            {
                _pendingActivations.Remove(entityId);
                continue;
            }

            if (!_pendingActivations.TryGetReadonly(entityId, out var request))
            {
                continue;
            }

            // Removed up front, not after dispatch -- every path below is a one-shot attempt,
            // so there's no outcome that should leave this request standing for a future visit.
            _pendingActivations.Remove(entityId);

            if (!_actions.TryGetEffectiveAction(entityId, request.ActionId, out var action))
            {
                continue;
            }

            var use = UseOf(entityId, action, request.Selection);
            _activations.TryUse(entityId, ref use, time.FrameCount);
        }
    }

    public bool TryTurnOffAtOnce(int holderEntityId, in ActivatableReference toggle, HotkeySlot? activatedFromSlot, long now)
    {
        if (_deadEntities.Has(holderEntityId) || !_actions.TryGetEffectiveAction(holderEntityId, toggle.ActionId, out var action))
        {
            return false;
        }

        var use = UseOf(holderEntityId, action, selection: default);
        return Activations.TryTurnOffAtOnce(ref use, now);
    }

    private ActionUse UseOf(int entityId, ActionDefinition action, TargetSelection selection)
    {
        var toggleKey = 0u;
        var isToggledOn = action.Toggle is not null && _toggles.TryGetKey(entityId, ActivatableReference.Action(action.Id), out toggleKey);
        return new ActionUse(this, entityId, action, selection, isToggledOn, toggleKey);
    }

    /// <summary>An action's side of the activation sequence: its cooldown is the entity's for that action, it spends nothing but its activation effects, and it applies through ActivationEffectResolver.</summary>
    private readonly struct ActionUse(ActionActivationSystem system, int entityId, ActionDefinition action, TargetSelection selection, bool isToggledOn, uint toggleKey) : IActivationUse
    {
        public ActivatableDefinition Definition => action;

        public ActionTiming Timing => action.Activator.Timing;

        public bool IsToggle => action.Toggle is not null;

        public bool IsToggledOn => isToggledOn;

        public bool IsAimedInReachOfLayer => system._targetResolution.LayerAimRefusalOf(entityId, action.Activator.Targeting, selection.AimedTile.Z) == LayerAimRefusal.None;

        public bool IsOnCooldown(long now) => system._actions.IsOnCooldown(entityId, action.Id, now);

        public void StartCooldown(long now)
        {
            if (action.Activator.Timing.CooldownFrames is { } cooldownFrames)
            {
                system._actions.SetCooldown(entityId, action.Id, cooldownFrames, now);
            }
        }

        public bool TrySpend(long now) => true;

        public void ApplyNow(long now) => system._resolution.Apply(entityId, action, selection, now);

        public void TurnOn(long now) => system._resolution.TurnOn(entityId, action, selection, now);

        public void TurnOff(long now) => system._resolution.TurnOff(entityId, action, toggleKey, now);

        public PendingWindupComponent CreateWindup() => PendingWindupComponent.ForAction(action, selection, readyAtFrame: 0);
    }
}
