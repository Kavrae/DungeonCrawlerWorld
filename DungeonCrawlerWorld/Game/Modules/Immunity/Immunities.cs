using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Tags;
using Game.Modules.Immunity.Components;
using Game.Modules.StatusEffects;
using Game.World;

namespace Game.Modules.Immunity;

/// <summary>The one place an entity's immunities are asked about and granted: every status applier, StatusEffectGrant and HealthDamage ask here, and every grant goes through here.</summary>
/// <remarks>
/// Each source holds its own instance of an immunity outside a toggle: a source granting it again extends its instance
/// to the later deadline (FrameDeadline.Never being the latest), another source adds one beside it under the next free
/// instance number, so every source shows with its own time left and the timer wheel never sees two timers with one
/// identity. A toggle's is an instance of its own under its key (GrantHeld), beside any other, and RevokeHeld takes
/// back only that one.
/// </remarks>
public static class Immunities
{
    /// <summary>Whether entityId holds an immunity stopping effectType, publishing ImmunityBlockedEvent when it does and the player is involved.</summary>
    /// <param name="announcesRefusal">False to leave the blocked event unpublished: the caller already reported this refusal.</param>
    public static bool IsImmuneToStatus(ComponentManager componentManager, int entityId, StatusEffectType effectType, ActionSource source, EventBus eventBus, IPlayerQuery playerQuery, bool announcesRefusal = true) =>
        IsImmuneToStatus(componentManager.GetMultiPool<ImmunityComponent>(), entityId, effectType, source, eventBus, playerQuery, announcesRefusal);

    /// <inheritdoc cref="IsImmuneToStatus(ComponentManager, int, StatusEffectType, ActionSource, EventBus, IPlayerQuery, bool)"/>
    public static bool IsImmuneToStatus(MultiComponentPool<ImmunityComponent> immunities, int entityId, StatusEffectType effectType, ActionSource source, EventBus eventBus, IPlayerQuery playerQuery, bool announcesRefusal = true)
    {
        var immune = HasStatusImmunity(immunities, entityId, effectType);
        if (immune && announcesRefusal && (entityId == playerQuery.PlayerEntityId || source.IsEntity(playerQuery.PlayerEntityKey)))
        {
            eventBus.Publish(new ImmunityBlockedEvent(entityId, effectType, source));
        }

        return immune;
    }

    /// <summary>Whether entityId holds an immunity stopping effectType, reporting nothing.</summary>
    public static bool HasStatusImmunity(ComponentManager componentManager, int entityId, StatusEffectType effectType) =>
        HasStatusImmunity(componentManager.GetMultiPool<ImmunityComponent>(), entityId, effectType);

    /// <inheritdoc cref="HasStatusImmunity(ComponentManager, int, StatusEffectType)"/>
    public static bool HasStatusImmunity(MultiComponentPool<ImmunityComponent> immunities, int entityId, StatusEffectType effectType)
    {
        var bit = ImmunityDefinition.BitOf(effectType);
        for (var denseIndex = immunities.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = immunities.GetNextDenseIndex(denseIndex))
        {
            if ((immunities.GetReadonlyByDenseIndex(denseIndex).StatusEffectBits & bit) != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether entityId holds an immunity stopping damage of damageType, parent-aware (ImmunityDefinition.StopsDamage).</summary>
    public static bool IsImmuneToDamage(MultiComponentPool<ImmunityComponent> immunities, ImmunityCatalog catalog, int entityId, GameplayTag damageType)
    {
        for (var denseIndex = immunities.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = immunities.GetNextDenseIndex(denseIndex))
        {
            if (catalog.Get(immunities.GetReadonlyByDenseIndex(denseIndex).ImmunityId).StopsDamage(damageType))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>For each damageTypes[i], whether an immunity entityId holds stops it (stopped[i]), in one walk of its immunities; returns whether any is stopped.</summary>
    public static bool FindStoppedDamage(MultiComponentPool<ImmunityComponent> immunities, ImmunityCatalog catalog, int entityId, ReadOnlySpan<GameplayTag> damageTypes, Span<bool> stopped)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(damageTypes.Length, stopped.Length);

        stopped.Clear();
        var anyStopped = false;
        for (var denseIndex = immunities.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = immunities.GetNextDenseIndex(denseIndex))
        {
            var definition = catalog.Get(immunities.GetReadonlyByDenseIndex(denseIndex).ImmunityId);
            for (var portion = 0; portion < damageTypes.Length; portion++)
            {
                if (!stopped[portion] && definition.StopsDamage(damageTypes[portion]))
                {
                    stopped[portion] = true;
                    anyStopped = true;
                }
            }
        }

        return anyStopped;
    }

    /// <summary>Makes entityId immune under immunityId until expiresAtFrame (FrameDeadline.Never for permanent), held for source: the instance the same grantor already holds outside a toggle (IsSameGrantor) keeps the later deadline and takes source as it is now, and another grantor's stays as it is beside a new one.</summary>
    /// <remarks>An entity holding an instance of the immunity from every one of 256 grantors extends the first instead: no instance number is left for another.</remarks>
    public static void Grant(MultiComponentPool<ImmunityComponent> immunities, ImmunityCatalog catalog, int entityId, byte immunityId, uint expiresAtFrame, ActionSource source)
    {
        var sameGrantorDenseIndex = -1;
        var firstUnheldDenseIndex = -1;
        Span<ulong> takenInstances = stackalloc ulong[InstanceMaskWords];
        for (var denseIndex = immunities.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = immunities.GetNextDenseIndex(denseIndex))
        {
            ref readonly var immunity = ref immunities.GetReadonlyByDenseIndex(denseIndex);
            if (immunity.ImmunityId != immunityId || immunity.HeldGrantKey != ImmunityComponent.NoHeldGrantKey)
            {
                continue;
            }

            if (IsSameGrantor(immunity.Source, source))
            {
                sameGrantorDenseIndex = denseIndex;
                break;
            }

            if (firstUnheldDenseIndex == -1)
            {
                firstUnheldDenseIndex = denseIndex;
            }

            takenInstances[immunity.Instance >> 6] |= 1UL << (immunity.Instance & 63);
        }

        if (sameGrantorDenseIndex != -1)
        {
            immunities.UpdateByDenseIndex(sameGrantorDenseIndex, new ExtendFromSourceUpdate(expiresAtFrame, source));
            return;
        }

        byte newInstance = 0;
        if (firstUnheldDenseIndex != -1)
        {
            if (FirstFreeInstance(takenInstances) is not { } freeInstance)
            {
                immunities.UpdateByDenseIndex(firstUnheldDenseIndex, new ExtendExpiryUpdate(expiresAtFrame));
                return;
            }

            newInstance = freeInstance;
        }

        immunities.Add(entityId, new ImmunityComponent(immunityId, catalog.Get(immunityId).StatusEffectBits, expiresAtFrame, source, ImmunityComponent.NoHeldGrantKey, newInstance));
    }

    /// <summary>Words of the mask of instance numbers taken (one bit each, 256 in all).</summary>
    private const int InstanceMaskWords = 4;

    /// <summary>The lowest instance number takenInstances leaves free; null when every one is taken.</summary>
    private static byte? FirstFreeInstance(ReadOnlySpan<ulong> takenInstances)
    {
        for (var word = 0; word < InstanceMaskWords; word++)
        {
            if (takenInstances[word] != ulong.MaxValue)
            {
                return (byte)((word << 6) + System.Numerics.BitOperations.TrailingZeroCount(~takenInstances[word]));
            }
        }

        return null;
    }

    /// <summary>Grant with no expiry, for an entity immune by what it is (a blueprint's immunities).</summary>
    public static void GrantPermanent(MultiComponentPool<ImmunityComponent> immunities, ImmunityCatalog catalog, int entityId, byte immunityId, ActionSource source) =>
        Grant(immunities, catalog, entityId, immunityId, FrameDeadline.Never, source);

    /// <summary>Makes entityId immune under immunityId for as long as the toggle heldGrantKey holds it: an instance of its own, beside any other, which only RevokeHeld under the same key ends.</summary>
    public static void GrantHeld(MultiComponentPool<ImmunityComponent> immunities, ImmunityCatalog catalog, int entityId, byte immunityId, uint heldGrantKey, ActionSource source)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(heldGrantKey, ImmunityComponent.NoHeldGrantKey);

        immunities.Add(entityId, new ImmunityComponent(immunityId, catalog.Get(immunityId).StatusEffectBits, FrameDeadline.Never, source, heldGrantKey));
    }

    /// <summary>Ends entityId's immunityId held under heldGrantKey, if it has it; any other instance stays.</summary>
    public static void RevokeHeld(MultiComponentPool<ImmunityComponent> immunities, int entityId, byte immunityId, uint heldGrantKey) =>
        immunities.RemoveFirst(entityId, new ImmunityMatcher(immunityId, heldGrantKey));

    private readonly struct ImmunityMatcher(byte immunityId, uint heldGrantKey) : IComponentMatcher<ImmunityComponent>
    {
        public bool Matches(in ImmunityComponent immunity) => immunity.ImmunityId == immunityId && immunity.HeldGrantKey == heldGrantKey;
    }

    /// <summary>Whether two sources are the same grantor: one entity through one cause (its name or crawler number at the time aside, which an identity also holds), or the same terrain, aura or other source.</summary>
    private static bool IsSameGrantor(ActionSource held, ActionSource granting) =>
        held == granting
        || (held.Kind == ActionSourceKind.Entity && granting.Kind == ActionSourceKind.Entity && held.Key == granting.Key && held.Cause == granting.Cause);

    private readonly struct ExtendFromSourceUpdate(uint expiresAtFrame, ActionSource source) : IComponentUpdater<ImmunityComponent>
    {
        public void Update(ref ImmunityComponent immunity)
        {
            immunity.ExpiresAtFrame = System.Math.Max(immunity.ExpiresAtFrame, expiresAtFrame);
            immunity.Source = source;
        }
    }

    private readonly struct ExtendExpiryUpdate(uint expiresAtFrame) : IComponentUpdater<ImmunityComponent>
    {
        public void Update(ref ImmunityComponent immunity) => immunity.ExpiresAtFrame = System.Math.Max(immunity.ExpiresAtFrame, expiresAtFrame);
    }
}
