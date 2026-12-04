using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Modules.AbilityScores.Components;
using Game.Modules.Burning.Components;
using Game.Modules.Death.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers.Components;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;

namespace Game.Views;

/// <summary>An entity's health, the timers and immunities shown beside it, and how it died.</summary>
public sealed class HealthView(ComponentManager componentManager, EntityBodyParts entityBodyParts, ImmunityCatalog immunityCatalog)
{
    private readonly PackedComponentPool<SimpleHealthComponent> _simpleHealth = componentManager.GetPackedPool<SimpleHealthComponent>();
    private readonly MultiComponentPool<BodyPartBurningTimerComponent> _bodyPartBurningTimers = componentManager.GetMultiPool<BodyPartBurningTimerComponent>();
    private readonly MultiComponentPool<ImmunityComponent> _immunities = componentManager.GetMultiPool<ImmunityComponent>();
    private readonly PackedComponentPool<DeadComponent> _deaths = componentManager.GetPackedPool<DeadComponent>();
    private readonly PackedComponentPool<AbilityScoresComponent> _abilityScores = componentManager.GetPackedPool<AbilityScoresComponent>();
    private readonly MultiComponentPool<StatModifierComponent> _statModifiers = componentManager.GetMultiPool<StatModifierComponent>();

    /// <summary>entityId's simple health, if it has simple rather than complex health.</summary>
    public bool TryGetSimpleHealth(int entityId, out SimpleHealthComponent health) => _simpleHealth.TryGetReadonly(entityId, out health);

    /// <inheritdoc cref="HealthQueries.TryGetBaseMaximum"/>
    public bool TryGetBaseMaximum(int entityId, out float baseMaximum) => HealthQueries.TryGetBaseMaximum(_simpleHealth, entityBodyParts, entityId, out baseMaximum);

    /// <inheritdoc cref="HealthQueries.TryGetTotals"/>
    public bool TryGetTotals(int entityId, out float current, out float maximum) =>
        HealthQueries.TryGetTotals(_simpleHealth, entityBodyParts, _statModifiers, entityId, out current, out maximum);

    /// <inheritdoc cref="HealthRegeneration.LandedPerSecond"/>
    public float RegenerationPerSecond(int entityId) => HealthRegeneration.LandedPerSecond(_abilityScores, _statModifiers, entityId);

    /// <summary>Replaces destination's contents with every burning timer on entityId's body parts.</summary>
    public void CopyBodyPartBurningTimers(int entityId, List<BodyPartBurningTimerComponent> destination) => CopyAll(_bodyPartBurningTimers, entityId, destination);

    /// <summary>Replaces destination's contents with every immunity entityId holds, once each, and until when.</summary>
    /// <remarks>An immunity held several times (under two toggles' keys, or for good and for a while) is one entry: its latest-lasting instance, with that instance's source.</remarks>
    public void CopyImmunities(int entityId, List<ActiveImmunity> destination)
    {
        destination.Clear();
        for (var denseIndex = _immunities.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = _immunities.GetNextDenseIndex(denseIndex))
        {
            var immunity = _immunities.GetReadonlyByDenseIndex(denseIndex);
            var active = new ActiveImmunity(immunityCatalog.Get(immunity.ImmunityId), immunity.ExpiresAtFrame, immunity.Source);
            var existingIndex = IndexOf(destination, active.Immunity.Id);
            if (existingIndex == -1)
            {
                destination.Add(active);
            }
            else if (active.ExpiresAtFrame > destination[existingIndex].ExpiresAtFrame)
            {
                destination[existingIndex] = active;
            }
        }
    }

    /// <summary>Replaces destination's contents with every instance of immunityId entityId holds, each with its own expiry and source, longest-lasting first.</summary>
    public void CopyImmunityInstances(int entityId, Guid immunityId, List<ActiveImmunity> destination)
    {
        destination.Clear();
        for (var denseIndex = _immunities.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = _immunities.GetNextDenseIndex(denseIndex))
        {
            var immunity = _immunities.GetReadonlyByDenseIndex(denseIndex);
            var definition = immunityCatalog.Get(immunity.ImmunityId);
            if (definition.Id == immunityId)
            {
                destination.Add(new ActiveImmunity(definition, immunity.ExpiresAtFrame, immunity.Source));
            }
        }

        destination.Sort(static (first, second) => second.ExpiresAtFrame.CompareTo(first.ExpiresAtFrame));
    }

    private static int IndexOf(List<ActiveImmunity> immunities, Guid immunityId)
    {
        for (var index = 0; index < immunities.Count; index++)
        {
            if (immunities[index].Immunity.Id == immunityId)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Who killed entityId and when, if it's dead.</summary>
    public bool TryGetDeath(int entityId, out DeadComponent death) => _deaths.TryGetReadonly(entityId, out death);

    private static void CopyAll<T>(MultiComponentPool<T> pool, int entityId, List<T> destination) where T : struct
    {
        destination.Clear();
        for (var denseIndex = pool.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            destination.Add(pool.GetReadonlyByDenseIndex(denseIndex));
        }
    }
}
