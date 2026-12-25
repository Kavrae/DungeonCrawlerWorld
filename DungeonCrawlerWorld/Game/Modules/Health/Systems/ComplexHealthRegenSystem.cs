using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Game.Modules.AbilityScores.Components;
using Game.Modules.Death.Components;
using Game.Modules.Health.Components;
using Game.Modules.ProcessingTier;
using Game.Modules.ProcessingTier.Components;
using Game.Modules.StatModifiers.Components;
using Game.Resources;
using Game.World;

namespace Game.Modules.Health.Systems;

/// <summary>Complex-health counterpart to SimpleHealthRegenSystem -- regenerates one body part per due entity per visit, adjusting for ability scores, modifiers, and processing tier.</summary>
/// <remarks>
/// Routes each visit through HealthHeal.Apply (targetMode: LowestPercentage, sourceEntityId:
/// entityId -- a self-heal), which is what BodyPartSelection.PickLowestPercentage and its
/// regen-lockout exclusion actually run against now (ComplexHealthHeal.ApplyToSinglePart
/// -- see its own doc comment); this system no longer picks a part or mutates health itself.
/// Requires a SimpleHealthComponent pool purely to satisfy HealthHeal.Apply's Simple-vs-Complex
/// dispatch check -- every entity this system's own stripe set drives owns BodyPartComponent, so
/// that check always resolves to the Complex branch, mirroring ComplexHealthDamage.Apply's
/// identical requirement. The regen lockout costs this system nothing per visit: it is a deadline
/// on each part (BodyPartComponent.RegenLockedUntilFrame), consulted only when a part is being
/// considered for healing, rather than a countdown this system had to walk every part to advance.
/// </remarks>
public sealed class ComplexHealthRegenSystem : ITieredSystem
{
    public byte StripeCount => (byte)GameFrameRate.FramesPerSecond;

    private readonly EntityBodyParts _bodyParts;
    private readonly PackedComponentPool<SimpleHealthComponent> _health;
    private readonly MultiComponentPool<StatModifierComponent> _statModifiers;
    private readonly PackedComponentPool<DeadComponent> _deadEntities;
    private readonly PackedComponentPool<AbilityScoresComponent> _abilityScores;
    private readonly EventBus _eventBus;
    private readonly IPlayerQuery _playerQuery;
    private readonly FloatingTextFeed _floatingTextFeed;
    private readonly TieredEntityStripeSet _tieredStripeSet;

    public ComplexHealthRegenSystem(
        EntityBodyParts bodyParts,
        PackedComponentPool<BodyPartStateComponent> bodyPartStates,
        PackedComponentPool<SimpleHealthComponent> health,
        DirectComponentPool<ProcessingTierComponent> processingTiers,
        ProcessingTierEvents processingTierEvents,
        MultiComponentPool<StatModifierComponent> statModifiers,
        PackedComponentPool<DeadComponent> deadEntities,
        PackedComponentPool<AbilityScoresComponent> abilityScores,
        EventBus eventBus,
        IPlayerQuery playerQuery,
        FloatingTextFeed floatingTextFeed)
    {
        _bodyParts = bodyParts;
        _health = health;
        _statModifiers = statModifiers;
        _deadEntities = deadEntities;
        _abilityScores = abilityScores;
        _eventBus = eventBus;
        _playerQuery = playerQuery;
        _floatingTextFeed = floatingTextFeed;

        // Driven by the state pool, not by "has a body plan": an entity nothing has happened to
        // has every part at full health, so there is nothing for a regen tick to do.
        _tieredStripeSet = ProcessingTierWiring.CreateAndWire(StripeCount, bodyPartStates, processingTiers, processingTierEvents);
    }

    /// <summary>Updates the selected body part's current health, and decrements every part's regen lockout, for all entities in the current stripe.</summary>
    /// <param name="time"></param>
    /// <param name="stripeIndex"></param>
    public void Update(EngineTime time, byte stripeIndex) => TieredSystemRunner.Run(this, time);

    public TieredEntityStripeSet Tiers => _tieredStripeSet;

    /// <summary>One tier's due entities, scaled by that tier's framesPerVisit -- see ITieredSystem.UpdateBucket.</summary>
    public void UpdateBucket(EngineTime time, ReadOnlySpan<int> entityIds, ushort framesPerVisit)
    {
        var secondsPerVisit = framesPerVisit / (float)GameFrameRate.FramesPerSecond;

        foreach (var entityId in entityIds)
        {
            Regenerate(entityId, secondsPerVisit, time.FrameCount);
        }
    }

    private void Regenerate(int entityId, float seconds, long now)
    {
        // A corpse shouldn't regenerate back above 0.
        if (_deadEntities.Has(entityId) || !HealthQueries.HasMissingHealth(_health, _bodyParts, _statModifiers, entityId))
        {
            return;
        }

        // No per-part lockout walk here any more: the lockout is a deadline that
        // BodyPartSelection.PickLowestPercentage compares against the current frame, so nothing
        // has to visit a part for its lockout to end.

        var effectiveRegen = HealthRegeneration.LandedPerSecond(_abilityScores, _statModifiers, entityId) * seconds;

        if (effectiveRegen == 0f)
        {
            return;
        }

        HealthHeal.ApplyToMissingHealth(_health, entityId, percentOfMaxHealth: 0f, now, _statModifiers, _bodyParts, _eventBus, _playerQuery, _floatingTextFeed, ResourceGainCategory.Regeneration, flatAmount: effectiveRegen, sourceEntityId: entityId, activatorTags: default, BodyPartTargetMode.LowestPercentage, targetRule: null, mathUtility: null, healType: "Regeneration", appliesHealingModifiers: false);
    }
}
