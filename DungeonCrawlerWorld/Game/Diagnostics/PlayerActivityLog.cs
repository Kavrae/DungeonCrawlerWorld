using Engine.Diagnostics;
using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Events;
using Game.Blueprints;
using Game.Modules.Immunity;
using Game.Spawning;
using Game.Views;
using Game.World;

namespace Game.Diagnostics;

/// <summary>
/// Narrow, purpose-built debug tool: logs the player's Burning damage and movement to a file
/// so Burning's tick-by-tick behavior is observable without a debugger. Deliberately not a
/// general logging facility -- no levels, no other event types, no other entities. See
/// TODO.md's "Debug/event logging with levels" item for what a real version of this would need.
/// </summary>
public sealed class PlayerActivityLog : IDisposable
{
    private readonly Game.World.World _world;
    private readonly EntityNaming _naming;
    private readonly RollingLogFile _writer;
    private readonly SimulationClock _simulationClock;
    private readonly ActionSourceNaming _actionSourceNaming;

    /// <param name="logFilePath">The log's name and folder: lines go to a file per day beside it (RollingLogFile).</param>
    /// <param name="simulationClock">The frame each line is stamped with.</param>
    /// <param name="actionSourceNaming">Names the source of each damage and blocked-effect line.</param>
    public PlayerActivityLog(Game.World.World world, ComponentManager componentManager, EventBus eventBus, SimulationClock simulationClock, string logFilePath, BlueprintRegistry creatures, ActionSourceNaming actionSourceNaming)
    {
        _world = world;
        _simulationClock = simulationClock;
        _actionSourceNaming = actionSourceNaming;
        _naming = EntityNaming.For(componentManager, creatures);

        _writer = new RollingLogFile(logFilePath);

        eventBus.Subscribe<EntityMovedEvent>(OnEntityMoved);
        eventBus.Subscribe<EntityDamagedEvent>(OnEntityDamaged);
        eventBus.Subscribe<EntityHealedEvent>(OnEntityHealed);
        eventBus.Subscribe<ImmunityBlockedEvent>(OnImmunityBlocked);
        eventBus.Subscribe<DamageImmunityBlockedEvent>(OnDamageImmunityBlocked);
        eventBus.Subscribe<ToggleEndedEvent>(OnToggleEnded);
    }

    /// <summary>The file lines are written to now.</summary>
    public string FilePath => _writer.CurrentPath;

    private void OnEntityMoved(EntityMovedEvent moved)
    {
        if (moved.EntityId != _world.PlayerEntityId)
        {
            return;
        }

        Write($"MOVE from={moved.OldPosition} to={moved.NewPosition}");
    }

    /// <summary>
    /// Logs both directions the player can appear in a damage event: damage taken (EntityId is
    /// the player) and damage dealt to an NPC (Source is the player -- HealthDamage.Apply
    /// already publishes this case too, see its own playerInvolved check; only this log's own
    /// EntityId-only filter was dropping it). Target is logged explicitly now that EntityId
    /// isn't always the player, unlike before.
    /// </summary>
    private void OnEntityDamaged(EntityDamagedEvent damaged)
    {
        var playerIsTarget = damaged.EntityId == _world.PlayerEntityId;
        var playerIsSource = damaged.Source.IsEntity(_world.PlayerEntityKey);

        if (!playerIsTarget && !playerIsSource)
        {
            return;
        }

        Write($"DAMAGE amount={damaged.Amount:0.##} type={damaged.DamageType} source={_actionSourceNaming.Describe(damaged.Source, damaged.EntityId)} target={DescribeEntity(damaged.EntityId)} currentHealth={damaged.CurrentHealth} maximumHealth={damaged.MaximumHealth}");
    }

    /// <summary>Mirrors OnEntityDamaged exactly -- both directions the player can appear in a heal event (healed, or the source that healed someone else) are logged, same reasoning as the DAMAGE line above.</summary>
    private void OnEntityHealed(EntityHealedEvent healed)
    {
        var playerIsTarget = healed.EntityId == _world.PlayerEntityId;
        var playerIsSource = healed.SourceEntityId == _world.PlayerEntityId;

        if (!playerIsTarget && !playerIsSource)
        {
            return;
        }

        Write($"HEAL amount={healed.Amount:0.##} type={healed.HealType} source={DescribeHealer(healed)} target={DescribeEntity(healed.EntityId)} currentHealth={healed.CurrentHealth:0.##} maximumHealth={healed.MaximumHealth:0.##}");
    }

    /// <summary>Mirrors OnEntityDamaged/OnEntityHealed exactly -- Immunities.IsImmuneToStatus already gates the publish itself on player-involvement, so this handler's own check is defense in depth, not the only guard.</summary>
    private void OnImmunityBlocked(ImmunityBlockedEvent blocked)
    {
        var playerIsTarget = blocked.EntityId == _world.PlayerEntityId;
        var playerIsSource = blocked.Source.IsEntity(_world.PlayerEntityKey);

        if (!playerIsTarget && !playerIsSource)
        {
            return;
        }

        Write($"BLOCKED type={blocked.EffectType} source={_actionSourceNaming.Describe(blocked.Source, blocked.EntityId)} target={DescribeEntity(blocked.EntityId)} (immune)");
    }

    private void OnDamageImmunityBlocked(DamageImmunityBlockedEvent blocked)
    {
        if (blocked.EntityId != _world.PlayerEntityId && !blocked.Source.IsEntity(_world.PlayerEntityKey))
        {
            return;
        }

        Write($"BLOCKED type={blocked.DamageType} source={_actionSourceNaming.Describe(blocked.Source, blocked.EntityId)} target={DescribeEntity(blocked.EntityId)} (immune)");
    }

    /// <summary>One of the player's toggles was switched off without the player asking: its upkeep couldn't be met, or the player died.</summary>
    private void OnToggleEnded(ToggleEndedEvent ended)
    {
        if (ended.EntityId != _world.PlayerEntityId)
        {
            return;
        }

        Write($"TOGGLE_OFF name={ended.ToggleName} reason={ended.Reason}");
    }

    /// <summary>"Self" when the healed entity healed itself, "Admin" when no entity did, otherwise the healer -- the event carries the two ids from the same frame, so comparing them can't be fooled by a recycled id.</summary>
    private string DescribeHealer(EntityHealedEvent healed) => healed.SourceEntityId switch
    {
        null => "Admin",
        { } healerEntityId when healerEntityId == healed.EntityId => ActionSourceNaming.SelfName,
        { } healerEntityId => DescribeEntity(healerEntityId),
    };

    /// <summary>entityId alone, or "Name (#entityId)" when anything names it (its own DisplayTextComponent, or its race -- see EntityNaming) -- shared by both the source and target sides of a DAMAGE line.</summary>
    private string DescribeEntity(int entityId) =>
        _naming.TryGetName(entityId, out var name)
            ? $"{name} (#{entityId})"
            : entityId.ToString();

    private void Write(string message) =>
        _writer.WriteLine($"[{DateTime.Now:O}] [Frame {_simulationClock.CurrentFrame}] {message}");

    public void Dispose() => _writer.Dispose();
}
