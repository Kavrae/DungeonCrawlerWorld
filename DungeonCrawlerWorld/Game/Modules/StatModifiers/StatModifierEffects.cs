using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Events;
using Engine.Tags;
using Game.Modules.StatModifiers.Components;
using Game.World;

namespace Game.Modules.StatModifiers;

/// <summary>Grants stat modifiers: Apply always adds a new one, ApplyOrRefresh keeps one per definition granting it.</summary>
public static class StatModifierEffects
{
    /// <summary>Adds a modifier no definition's effect granted -- a race's, a class's, an injured body part's -- beside whatever entityId holds, identical ones included.</summary>
    /// <remarks>An effect's grant never renews or replaces it: it holds no grantor, or the blueprint that declares it (BlueprintDefinition.StatModifiers), which no effect grants as.</remarks>
    /// <param name="expiresAtFrame">The frame the modifier is removed on -- FrameDeadline.After(now, duration), or FrameDeadline.Never for a permanent one. Expiry scheduling is automatic: StatModifierExpirySystem watches the pool, so nothing else has to be written alongside it.</param>
    /// <param name="grantorId">The blueprint that declares it, which RemoveGrantedBy takes it back by; Guid.Empty for one nothing takes back.</param>
    public static void Apply(
        ComponentManager componentManager,
        int entityId,
        StatModifierTarget target,
        StatModifierOperation operation,
        StatModifierPolarity polarity,
        bool canModify,
        float magnitude,
        uint expiresAtFrame,
        ActionSource source,
        GameplayTag conditionTag = default,
        Guid grantorId = default) =>
        componentManager.GetMultiPool<StatModifierComponent>().Add(entityId, new StatModifierComponent(
            target, operation, polarity, canModify, magnitude, expiresAtFrame, source, conditionTag, grantorId));

    /// <summary>Takes back every modifier entityId holds that one of grantorIds granted.</summary>
    /// <remarks>Publishes what StatModifierExpirySystem does for modifiers that run out, once for the whole batch, so current health and ability score totals follow the same way.</remarks>
    public static void RemoveGrantedBy(MultiComponentPool<StatModifierComponent> statModifiers, EventBus eventBus, int entityId, IReadOnlyCollection<Guid> grantorIds)
    {
        var removedTargets = new List<StatModifierTarget>();
        for (var denseIndex = statModifiers.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = statModifiers.GetNextDenseIndex(denseIndex))
        {
            ref readonly var modifier = ref statModifiers.GetReadonlyByDenseIndex(denseIndex);
            if (modifier.GrantorId != Guid.Empty && grantorIds.Contains(modifier.GrantorId))
            {
                removedTargets.Add(modifier.Target);
            }
        }

        if (removedTargets.Count == 0)
        {
            return;
        }

        eventBus.Publish(new StatModifierExpiringEvent(entityId));

        foreach (var grantorId in grantorIds)
        {
            while (grantorId != Guid.Empty && statModifiers.RemoveFirst(entityId, new GrantorMatcher(grantorId)))
            {
            }
        }

        foreach (var target in removedTargets)
        {
            eventBus.Publish(new StatModifierExpiredEvent(entityId, target));
        }
    }

    /// <summary>Credits every modifier grantorId granted entityId to cause; the modifiers are otherwise unchanged.</summary>
    public static void CreditGrantedBy(MultiComponentPool<StatModifierComponent> statModifiers, int entityId, Guid grantorId, SourceCause cause)
    {
        for (var denseIndex = statModifiers.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = statModifiers.GetNextDenseIndex(denseIndex))
        {
            var modifier = statModifiers.GetReadonlyByDenseIndex(denseIndex);
            if (modifier.GrantorId == grantorId)
            {
                using var write = statModifiers.WriteByDenseIndex(denseIndex);
                write.Value = modifier with { Source = modifier.Source.WithCause(cause) };
            }
        }
    }

    /// <summary>Grants the modifier, or -- if entityId already holds the same modifier from the same definition -- renews or replaces that one instead of adding a second.</summary>
    /// <remarks>
    /// "The same" is the grantor, target, operation, polarity and condition tag, whoever source is: two casters of one
    /// spell give one modifier. Strength is the magnitude's size. An equally strong grant keeps the later of the two
    /// expiries, so a renewal never shortens it, and credits the latest source; a stronger one replaces the held one
    /// whole; a weaker one changes nothing. A grant with no grantor (Guid.Empty) is always added. The entity's expiry
    /// timer follows on its own -- StatModifierExpirySystem watches the pool.
    /// </remarks>
    /// <param name="grantorId">The definition whose effect this is (EffectContext.GrantorId).</param>
    public static void ApplyOrRefresh(
        MultiComponentPool<StatModifierComponent> statModifiers,
        int entityId,
        StatModifierTarget target,
        StatModifierOperation operation,
        StatModifierPolarity polarity,
        bool canModify,
        float magnitude,
        uint expiresAtFrame,
        ActionSource source,
        Guid grantorId,
        GameplayTag conditionTag = default)
    {
        var modifier = new StatModifierComponent(target, operation, polarity, canModify, magnitude, expiresAtFrame, source, conditionTag, grantorId);

        using (var heldModifier = statModifiers.TryWriteFirst(entityId, new SameGrantMatcher(modifier)))
        {
            if (heldModifier.Found)
            {
                heldModifier.Value = Combine(in heldModifier.Value, in modifier);
                return;
            }
        }

        statModifiers.Add(entityId, modifier);
    }

    /// <summary>What an entity holding held has once granted, the same modifier, is granted too.</summary>
    private static StatModifierComponent Combine(in StatModifierComponent held, in StatModifierComponent granted)
    {
        var heldStrength = MathF.Abs(held.Magnitude);
        var grantedStrength = MathF.Abs(granted.Magnitude);
        if (grantedStrength != heldStrength)
        {
            return grantedStrength > heldStrength ? granted : held;
        }

        return granted with { ExpiresAtFrame = Math.Max(held.ExpiresAtFrame, granted.ExpiresAtFrame) };
    }

    private readonly struct GrantorMatcher(Guid grantorId) : IComponentMatcher<StatModifierComponent>
    {
        public bool Matches(in StatModifierComponent modifier) => modifier.GrantorId == grantorId;
    }

    private readonly struct SameGrantMatcher(StatModifierComponent granted) : IComponentMatcher<StatModifierComponent>
    {
        public bool Matches(in StatModifierComponent held) =>
            held.Target == granted.Target
            && held.Operation == granted.Operation
            && held.Polarity == granted.Polarity
            && held.ConditionTag == granted.ConditionTag
            && held.GrantorId == granted.GrantorId
            && granted.GrantorId != Guid.Empty;
    }
}
