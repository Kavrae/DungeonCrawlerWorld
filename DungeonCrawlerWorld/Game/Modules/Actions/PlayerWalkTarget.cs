using Engine.ECS.Entities;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Core.Components;

namespace Game.Modules.Actions;

/// <summary>What a walk of the player's is for, and so where it stops.</summary>
public enum PlayerWalkTargetKind : byte
{
    /// <summary>Until the player's footprint covers a tile.</summary>
    Tile,

    /// <summary>Until the player's footprint touches an entity's, following it as it moves.</summary>
    Entity,

    /// <summary>Until the player stands where an aim is allowed from (AimRule), following a marked entity as it moves.</summary>
    Aim,
}

/// <summary>Where the player is asked to walk: a tile, an entity, or into range of an aim (IMPLEMENTATION-NOTES "Pathfinding and click-to-move").</summary>
/// <param name="Kind">What the walk is for.</param>
/// <param name="Tile">The tile to cover, or the aimed tile when nothing is marked.</param>
/// <param name="TargetEntity">The entity to touch, or the marked entity of an aim; EntityKey.None for none.</param>
/// <param name="MarkedFootprintOffset">Which tile of the marked entity's footprint is aimed at, from its top-left.</param>
/// <param name="AimRanges">The range band the aim is held to (TargetingSpec.AimRanges).</param>
/// <param name="AimLineOfSight">Whether the aim needs sight of its tile.</param>
/// <param name="CrossLayers">The map layers the aim reaches between (TargetingSpec.CrossLayers); the walk itself stays on the player's.</param>
/// <param name="IsForceMove">Force Move: every tile costs neutral, whatever its terrain or the auras over it.</param>
public readonly record struct PlayerWalkTarget(
    PlayerWalkTargetKind Kind,
    Vector3Int Tile,
    EntityKey TargetEntity,
    Vector2Byte MarkedFootprintOffset,
    TargetRanges AimRanges,
    LineOfSightRule AimLineOfSight,
    MapLayers CrossLayers,
    bool IsForceMove)
{
    /// <summary>Whether a walker on walkerLayer can reach what is on layer: its own, or for an aim one of CrossLayers with it.</summary>
    public bool ReachesLayer(int walkerLayer, int layer) => walkerLayer == layer || (CrossLayers.Contains(walkerLayer) && CrossLayers.Contains(layer));

    public static PlayerWalkTarget ToTile(Vector3Int tile, bool isForceMove = false) =>
        new(PlayerWalkTargetKind.Tile, tile, EntityKey.None, default, default, default, MapLayers.None, isForceMove);

    public static PlayerWalkTarget ToEntity(EntityKey entity) =>
        new(PlayerWalkTargetKind.Entity, default, entity, default, default, default, MapLayers.None, false);

    /// <summary>Into range of selection under effectiveSpec, following the marked entity, or else followedEntity, aimed at its tile followedFootprintOffset (a swing at whatever was clicked, which no mode marks); with isForceMove, ignoring every path cost on the way.</summary>
    public static PlayerWalkTarget ToAim(TargetingSpec effectiveSpec, TargetSelection selection, EntityKey followedEntity = default, Vector2Byte followedFootprintOffset = default, bool isForceMove = false) =>
        selection.HasMarkedEntity
            ? new(PlayerWalkTargetKind.Aim, selection.AimedTile, selection.MarkedEntity, selection.MarkedFootprintOffset, effectiveSpec.AimRanges, effectiveSpec.AimLineOfSight, effectiveSpec.CrossLayers, isForceMove)
            : new(PlayerWalkTargetKind.Aim, selection.AimedTile, followedEntity, followedFootprintOffset, effectiveSpec.AimRanges, effectiveSpec.AimLineOfSight, effectiveSpec.CrossLayers, isForceMove);
}
