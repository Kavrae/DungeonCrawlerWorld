using System.Diagnostics.CodeAnalysis;
using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Entities;
using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tiles;
using Game.Blueprints;
using Game.Effects;
using Game.Modules.Actions.Components;
using Game.Modules.BodyPartEffects.Components;
using Game.Modules.Core.Components;
using Game.Modules.Sight;

namespace Game.Modules.Actions;

/// <summary>Why the player's default attack didn't start, or couldn't go on.</summary>
public enum PlayerAttackRefusal : byte
{
    None,

    /// <summary>The DefaultAttack slot holds no action the player has.</summary>
    NoAttackBound,

    /// <summary>The target is dead, gone, out of sight or nothing a click attacks.</summary>
    TargetGone,

    /// <summary>The action can't be used now (PlayerAttackResult.Blocker): a cost, disabled arms, a null zone.</summary>
    Blocked,

    /// <summary>The target is out of range and the player is winding up, which only a Dodge moves them during.</summary>
    DuringWindup,

    /// <summary>No place the player can reach has the target in range.</summary>
    OutOfReach,

    /// <summary>Something stood in the way of the walk into range and didn't move.</summary>
    WayBlocked,
}

/// <summary>How asking for a default attack went; Refusal None when it started.</summary>
/// <param name="Blocker">What blocks the action, for PlayerAttackRefusal.Blocked.</param>
public readonly record struct PlayerAttackResult(PlayerAttackRefusal Refusal, ActivationBlocker Blocker = ActivationBlocker.None);

/// <summary>What the player's default attack asks of the game: which action it is, whom it may be used on, and where it aims. PlayerCommands holds the attack itself.</summary>
/// <remarks>It aims at the target's footprint tile nearest the player that is in range, whichever tile was clicked, and in Target mode wherever the action offers it, whatever mode the player is in: what was clicked is a creature, never a tile.</remarks>
public sealed class PlayerAttackRules(
    ComponentManager componentManager,
    EntityActions entityActions,
    AttackTargets attackTargets,
    TargetResolution targetResolution,
    EffectServices effectServices,
    IEntitySight sight,
    EntityKeys entityKeys,
    SimulationClock simulationClock)
{
    private readonly DirectComponentPool<TransformComponent> _transforms = componentManager.GetDirectPool<TransformComponent>();
    private readonly MultiComponentPool<ActionHotkeyBindingComponent> _bindings = componentManager.GetMultiPool<ActionHotkeyBindingComponent>();
    private readonly PackedComponentPool<MeleeDisabledComponent> _meleeDisabled = componentManager.GetPackedPool<MeleeDisabledComponent>();
    private readonly List<Vector3Int> _aimableTiles = [];
    private readonly List<Vector3Int> _reachedTiles = [];

    public static PlayerAttackRules For(GameModuleContext context) =>
        new(
            context.ComponentManager,
            EntityActions.For(context.ComponentManager, context.Actions, context.Definitions),
            new AttackTargets(context.ComponentManager, context.Definitions, context.EntityKeys, context.SimulationClock),
            context.TargetResolution,
            context.EffectServices,
            context.PlayerSight,
            context.EntityKeys,
            context.SimulationClock);

    /// <summary>The action in playerEntityId's DefaultAttack slot, as they have it.</summary>
    public bool TryGetAction(int playerEntityId, [MaybeNullWhen(false)] out ActionDefinition action)
    {
        action = null;
        return ActionHotkeyBindingQueries.TryGet(_bindings, playerEntityId, HotkeySlot.DefaultAttack, out var actionId) &&
            entityActions.TryGetEffectiveAction(playerEntityId, actionId, out action);
    }

    public ActivationBlocker BlockerOf(int playerEntityId, ActionDefinition action) =>
        ActivationQueries.GetBlocker(playerEntityId, action, action.Activator, isToggledOn: false, _meleeDisabled, effectServices, simulationClock.CurrentFrame);

    /// <summary>Whether targetEntityId is something a click attacks (AttackTargets) that the player sees now.</summary>
    public bool CanAttack(int playerEntityId, int targetEntityId) =>
        attackTargets.CanBeAttacked(playerEntityId, targetEntityId) && sight.Sees(playerEntityId, targetEntityId);

    public EntityKey KeyOf(int entityId) => entityKeys.GetKey(entityId);

    public bool TryGetEntityId(EntityKey key, out int entityId) => entityKeys.TryGetEntityId(key, out entityId);

    public TargetingSpec EffectiveSpec(int playerEntityId, ActionDefinition action) => targetResolution.EffectiveSpec(playerEntityId, action.Activator);

    /// <summary>targetEntityId's footprint tiles, nearest the player first.</summary>
    public List<Vector3Int> FootprintNearestFirst(int playerEntityId, int targetEntityId)
    {
        var tiles = new List<Vector3Int>();
        if (!_transforms.TryGetReadonly(playerEntityId, out var player) || !_transforms.TryGetReadonly(targetEntityId, out var target))
        {
            return tiles;
        }

        for (var offsetY = 0; offsetY < target.Size.Y; offsetY++)
        {
            for (var offsetX = 0; offsetX < target.Size.X; offsetX++)
            {
                tiles.Add(new Vector3Int(target.Position.X + offsetX, target.Position.Y + offsetY, target.Position.Z));
            }
        }

        if (tiles.Count > 1)
        {
            var oneTile = new Vector2Byte(1, 1);
            tiles.Sort((left, right) => (GridDistance.ChebyshevDistance(player.Position, player.Size, left, oneTile), GridDistance.ManhattanDistance(player.Position, left))
                .CompareTo((GridDistance.ChebyshevDistance(player.Position, player.Size, right, oneTile), GridDistance.ManhattanDistance(player.Position, right))));
        }

        return tiles;
    }

    /// <summary>The selection that uses action on targetEntityId from where the player stands; false when no tile of it is in range.</summary>
    public bool TrySelect(int playerEntityId, ActionDefinition action, int targetEntityId, out TargetSelection selection)
    {
        var spec = EffectiveSpec(playerEntityId, action);
        foreach (var tile in FootprintNearestFirst(playerEntityId, targetEntityId))
        {
            if (targetResolution.IsAimable(playerEntityId, spec, tile))
            {
                selection = targetResolution.Select(playerEntityId, action.Activator, TargetingMode.Target, tile, simulationClock.CurrentFrame, targetEntityId);
                return true;
            }
        }

        selection = default;
        return false;
    }

    /// <summary>The selection that uses action as far as reach goes toward targetEntityId, out of range of it; false when nothing can be aimed at.</summary>
    public bool TrySelectToward(int playerEntityId, ActionDefinition action, int targetEntityId, out TargetSelection selection)
    {
        selection = default;
        if (!_transforms.TryGetReadonly(playerEntityId, out var player) || FootprintNearestFirst(playerEntityId, targetEntityId) is not [var nearestTile, ..])
        {
            return false;
        }

        var spec = EffectiveSpec(playerEntityId, action);
        if (TargetShapeResolver.IsAimIndependent(spec.Shape, spec.Anchor))
        {
            selection = TargetSelection.Ground(player.Position, spec);
            return true;
        }

        targetResolution.ResolveReachable(spec, player.Position, player.Size, player.Position.Z, _aimableTiles, _reachedTiles);
        if (ClosestPointSelector.SelectClosest(nearestTile, player.Position, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_aimableTiles)) is not { } aimedTile)
        {
            return false;
        }

        selection = TargetSelection.Ground(aimedTile, spec);
        return true;
    }
}
