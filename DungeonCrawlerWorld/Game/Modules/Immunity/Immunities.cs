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
/// Each definition granting an immunity holds its own instance of it outside a toggle, whoever used it: granted again, its
/// instance keeps the later deadline (FrameDeadline.Never being the latest), and another definition adds one beside it
/// under the next free instance number, so every source shows with its own time left and the timer wheel never sees two
/// timers with one identity. A toggle's is an instance of its own under its key (GrantHeld), beside any other, and RevokeHeld takes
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

    /// <summary>Makes entityId immune under immunityId until expiresAtFrame (FrameDeadline.Never for permanent), credited to source: the instance grantorId already granted outside a toggle keeps the later deadline and is credited to source now, and another grantor's stays as it is beside a new one.</summary>
    /// <remarks>A grant with no grantor (Guid.Empty) matches none. An entity holding an instance of the immunity from every one of 256 grantors extends the first instead: no instance number is left for another.</remarks>
    /// <param name="grantorId">The definition whose effect this is (EffectContext.GrantorId), or the blueprint whose immunity it is.</param>
    public static void Grant(MultiComponentPool<ImmunityComponent> immunities, ImmunityCatalog catalog, int entityId, byte immunityId, uint expiresAtFrame, ActionSource source, Guid grantorId)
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

            if (grantorId != Guid.Empty && immunity.GrantorId == grantorId)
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

        immunities.Add(entityId, new ImmunityComponent(immunityId, catalog.Get(immunityId).StatusEffectBits, expiresAtFrame, source, ImmunityComponent.NoHeldGrantKey, newInstance, grantorId));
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
    public static void GrantPermanent(MultiComponentPool<ImmunityComponent> immunities, ImmunityCatalog catalog, int entityId, byte immunityId, ActionSource source, Guid grantorId) =>
        Grant(immunities, catalog, entityId, immunityId, FrameDeadline.Never, source, grantorId);

    /// <summary>Ends every immunity entityId holds outside a toggle that one of grantorIds granted.</summary>
    public static void RemoveGrantedBy(MultiComponentPool<ImmunityComponent> immunities, int entityId, IReadOnlyCollection<Guid> grantorIds)
    {
        foreach (var grantorId in grantorIds)
        {
            while (grantorId != Guid.Empty && immunities.RemoveFirst(entityId, new GrantorMatcher(grantorId)))
            {
            }
        }
    }

    /// <summary>Credits every immunity grantorId granted entityId outside a toggle to cause; the immunities are otherwise unchanged.</summary>
    public static void CreditGrantedBy(MultiComponentPool<ImmunityComponent> immunities, int entityId, Guid grantorId, SourceCause cause)
    {
        for (var denseIndex = immunities.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = immunities.GetNextDenseIndex(denseIndex))
        {
            var immunity = immunities.GetReadonlyByDenseIndex(denseIndex);
            if (immunity.HeldGrantKey == ImmunityComponent.NoHeldGrantKey && immunity.GrantorId == grantorId)
            {
                using var write = immunities.WriteByDenseIndex(denseIndex);
                write.Value = immunity with { Source = immunity.Source.WithCause(cause) };
            }
        }
    }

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

    private readonly struct GrantorMatcher(Guid grantorId) : IComponentMatcher<ImmunityComponent>
    {
        public bool Matches(in ImmunityComponent immunity) => immunity.HeldGrantKey == ImmunityComponent.NoHeldGrantKey && immunity.GrantorId == grantorId;
    }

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
