using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tags;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.AbilityScores;
using Game.Modules.Core.Components;
using Game.Spawning;
using Game.Tags;
using Game.World;

namespace Game.Modules.ItemPiles;

/// <summary>What a drop let go of in the air adds to a drop: the action lock it takes, and the hit to whoever it lands on.</summary>
/// <remarks>
/// One hit however much is dropped, until items have weight (TODO.md "Item weight"). It is credited to the dropper but no
/// stat of theirs shapes it, as terrain's isn't shaped by whoever laid it: no ability bonus, no Outgoing modifiers, no crit.
/// The lock is what stops a stack dropped one unit at a time from being a hit each at no cost.
/// </remarks>
public sealed class FallingDrops(EffectServices effectServices, SimulationClock simulationClock)
{
    public const short Damage = 5;

    private const string FallingItemName = "Falling item";

    private static readonly DirectDamage Hit = new(GameTags.DamagePhysicalBlunt, Damage, Damage);

    private readonly PackedComponentPool<ActionLockComponent> _actionLocks = effectServices.ComponentManager.GetPackedPool<ActionLockComponent>();
    private readonly LivingCreatures _livingCreatures = new(effectServices.ComponentManager, effectServices.Definitions);
    private readonly List<int> _creaturesHit = [];

    /// <summary>Whether dropperEntityId's action lock keeps it from dropping anything through the air now.</summary>
    public bool IsLocked(int dropperEntityId) => ActionLockGate.IsBlocked(_actionLocks, dropperEntityId, simulationClock.CurrentFrame);

    /// <summary>Gives dropperEntityId its standard action lock.</summary>
    public void Lock(int dropperEntityId) =>
        ActionLockGate.Lock(_actionLocks, dropperEntityId, simulationClock.CurrentFrame, StandardActionLockFrames.ResolveForEntity(effectServices.AbilityScores, effectServices.StatModifiers, dropperEntityId));

    /// <summary>Hits every living creature on landingTile once.</summary>
    public void HitCreaturesOn(Vector3Int landingTile, int dropperEntityId)
    {
        _creaturesHit.Clear();
        foreach (var occupantEntityId in effectServices.World.GetOccupantEntityIdSpanAt(landingTile))
        {
            if (_livingCreatures.Contains(occupantEntityId))
            {
                _creaturesHit.Add(occupantEntityId);
            }
        }

        if (_creaturesHit.Count == 0)
        {
            return;
        }

        var source = ActionSource.FromEntity(effectServices.ComponentManager, effectServices.EntityKeys, dropperEntityId, effectServices.EntityNaming);
        var context = new EffectContext(effectServices, source, GrantorId: Guid.Empty, SourceEntityId: null, EffectContext.NoTargetEntity, FallingItemName, GameplayTagSet.Empty, simulationClock.CurrentFrame);
        foreach (var creatureEntityId in _creaturesHit)
        {
            Hit.Apply(context with { TargetEntityId = creatureEntityId });
        }
    }
}
