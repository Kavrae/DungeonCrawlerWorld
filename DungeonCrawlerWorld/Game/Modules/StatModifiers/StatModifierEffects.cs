using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Tags;
using Game.Modules.StatModifiers.Components;
using Game.World;

namespace Game.Modules.StatModifiers;

/// <summary>Grants stat modifiers: Apply always adds a new one, ApplyOrRefresh keeps one per definition granting it.</summary>
public static class StatModifierEffects
{
    /// <summary>Adds a modifier no definition's effect granted -- a race's, a class's, an injured body part's -- beside whatever entityId holds, identical ones included.</summary>
    /// <remarks>It holds no grantor, so an effect's grant never renews or replaces it.</remarks>
    /// <param name="expiresAtFrame">The frame the modifier is removed on -- FrameDeadline.After(now, duration), or FrameDeadline.Never for a permanent one. Expiry scheduling is automatic: StatModifierExpirySystem watches the pool, so nothing else has to be written alongside it.</param>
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
        GameplayTag conditionTag = default) =>
        componentManager.GetMultiPool<StatModifierComponent>().Add(entityId, new StatModifierComponent(
            target, operation, polarity, canModify, magnitude, expiresAtFrame, source, conditionTag));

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
