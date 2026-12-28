using Engine.Math;

namespace Presentation.UI;

/// <summary>What is under the pointer on the layer shown: the entity drawn there, if any, the tile it stands on and everything on that tile, topmost first.</summary>
/// <remarks>
/// With nothing drawn under the pointer, Tile is GroundTile. Topmost is the picked entity, then the order the map draws them,
/// reversed: a Phasing occupant over the Blocking one, over Tiny occupants, over corpses (MapDrawOrder); anything the map
/// doesn't draw comes last. Made by MapWindow.TryGetPointerHit, the one place a screen position becomes a tile and its
/// occupants -- click selection, the right-tap menu and drops read it.
/// </remarks>
public sealed record MapPointerHit(Vector3Int Tile, int[] OccupantEntityIds)
{
    /// <summary>The tile of ground under the pointer, whatever is drawn over it: where walking, Ground-mode aiming and drops on the ground go.</summary>
    public Vector3Int GroundTile { get; init; } = Tile;

    /// <summary>The entity whose sprite, or item label, is under the pointer; null when the ground is.</summary>
    public int? PickedEntityId { get; init; }

    /// <summary>Whether the pointer is on an item label (MapItemLabels).</summary>
    public bool IsOnItemLabel { get; init; }

    /// <summary>Whether a drop here is refused: the item label under the pointer names something the drop wouldn't go into (MapEntityPick.RefusesDrop).</summary>
    public bool RefusesDrop { get; init; }
}
