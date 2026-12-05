using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Tags;
using Game.Modules.Burning.Components;
using Game.Modules.Death.Components;
using Game.Modules.Health;
using Game.Modules.Immunity;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers.Components;
using Game.Modules.StatusEffects;
using Game.Resources;
using Game.World;

namespace Game.Modules.Burning.Systems;

/// <summary>
/// Body-part-scoped counterpart to BurningSystem: on each currently-burning body part's tick,
/// deals damage equal to the current stack count to the exact part its timer names
/// (BodyPartSelection.FindByPartId, not a fresh targeting resolution), attributed to
/// timer.Source (set once on the 0-to-1 transition -- see
/// BurningApplier.ApplyBodyPartScopedStack), and removes exactly one stack -- same "not
/// per-stack damage" rule BurningSystem's own Tick uses.
/// </summary>
/// <remarks>
/// Driven by a keyed timer wheel (MultiTimerWheel) -- several concurrently-burning parts per
/// entity are possible, told apart by PartId (the component's TimerKey). Only parts due this frame
/// are touched, on their exact frame at every processing tier. A tick on an entity immune to fire damage
/// (one that gained the immunity while already burning) lands nothing -- no damage, ledger record, regen lockout
/// or event, as HealthDamage does for a stopped hit -- and only counts its stack down.
/// </remarks>
public sealed class BodyPartBurningSystem : ISystem
{
    /// <summary>Every frame; the wheel only touches parts actually due.</summary>
    public byte StripeCount => 1;

    private readonly MultiComponentPool<BodyPartBurningTimerComponent> _timers;
    private readonly EntityBodyParts _bodyParts;
    private readonly PackedComponentPool<SimpleHealthComponent> _health;
    private readonly MultiComponentPool<StatModifierComponent> _statModifiers;
    private readonly DamageImmunities _immunities;
    private readonly EventBus _eventBus;
    private readonly IPlayerQuery _playerQuery;
    private readonly FloatingTextFeed _floatingTextFeed;
    private readonly PackedComponentPool<DeadComponent> _deadEntities;
    private readonly DamageLedger _damageLedger;
    private readonly MultiTimerWheel<BodyPartBurningTimerComponent> _wheel;

    // Cached once instead of passing the Tick method group every Update -- an instance method
    // group conversion allocates a fresh delegate every evaluation.
    private readonly TimerFired<BodyPartBurningTimerComponent> _tick;

    public BodyPartBurningSystem(
        MultiComponentPool<BodyPartBurningTimerComponent> timers,
        EntityBodyParts bodyParts,
        PackedComponentPool<SimpleHealthComponent> health,
        EventBus eventBus,
        IPlayerQuery playerQuery,
        MultiComponentPool<StatModifierComponent> statModifiers,
        DamageImmunities immunities,
        PackedComponentPool<DeadComponent> deadEntities,
        DamageLedger damageLedger,
        FloatingTextFeed floatingTextFeed)
    {
        _timers = timers;
        _bodyParts = bodyParts;
        _health = health;
        _statModifiers = statModifiers;
        _immunities = immunities;
        _eventBus = eventBus;
        _playerQuery = playerQuery;
        _deadEntities = deadEntities;
        _damageLedger = damageLedger;
        _floatingTextFeed = floatingTextFeed;
        _tick = Tick;
        _wheel = new MultiTimerWheel<BodyPartBurningTimerComponent>(timers, SimulationScope.Unscoped);
    }

    public void Update(EngineTime time, byte stripeIndex) => _wheel.Tick(time.FrameCount, _tick);

    /// <summary>Returns whether this specific part's timer entry should be removed entirely (stacks fully decayed) -- see TimerFired's contract. The wheel removes that one instance by PartId.</summary>
    private bool Tick(int entityId, BodyPartBurningTimerComponent timer, long now)
    {
        var stackCount = timer.StackCount;
        if (stackCount == 0)
        {
            return true;
        }

        var source = timer.Source;

        if (_bodyParts.TryGet(entityId, timer.PartId, out _) && !_immunities.IsImmuneTo(entityId, StatusEffectTypeFacts.DamageTypeOf(StatusEffectType.Burning)))
        {
            var effectiveAmount = MathF.Max(HealthDamage.MinimumStatusEffectTickDamage, HealthDamage.ReducedByModifiers(_statModifiers, entityId, new DamagePortionAmount(StatusEffectTypeFacts.DamageTypeOf(StatusEffectType.Burning), stackCount), GameplayTagSet.Empty));
            var wasDead = _deadEntities.Has(entityId);

            var healthRemoved = BodyPartDamageEffects.ApplyToPart(_bodyParts, entityId, timer.PartId, _statModifiers, effectiveAmount, now);
            _damageLedger.Record(entityId, source, healthRemoved, now);
            // Refreshed unconditionally, not only when ApplyToPart's own 0-only lockout fires --
            // a part that gets singed but never fully disabled (a small part like a Foot against
            // a lightly-stacked burn) would otherwise have zero regen protection once the fire's
            // stacks run out, since BodyPartSelection.PickLowestPercentage's separate "is
            // currently burning" exclusion stops applying the instant the last stack ticks off.
            BodyPartDamageEffects.ResetRegenLockout(_bodyParts, entityId, timer.PartId, now);
            BodyPartDamageEffects.PublishDamageEvents(_health, _bodyParts, _eventBus, entityId, timer.PartId, effectiveAmount, source, _playerQuery, StatusEffectLabel.Describe(StatusEffectType.Burning), _statModifiers, _deadEntities);

            if (!wasDead)
            {
                HealthDamage.PublishDamageTaken(_floatingTextFeed, entityId, effectiveAmount, ResourceLossCategory.StatusEffect);
            }
        }

        var remainingStacks = (byte)(stackCount - 1);
        if (remainingStacks == 0)
        {
            return true;
        }

        _timers.TryUpdateFirst(entityId, new TimerKeyMatcher<BodyPartBurningTimerComponent>(timer.PartId), new BurnTickUpdate(remainingStacks));

        return false;
    }

    private readonly struct BurnTickUpdate(byte remainingStacks) : IComponentUpdater<BodyPartBurningTimerComponent>
    {
        public void Update(ref BodyPartBurningTimerComponent timer)
        {
            timer.StackCount = remainingStacks;
            timer.AdvanceOnePeriod(BurningEffects.TickIntervalFrames);
        }
    }
}
