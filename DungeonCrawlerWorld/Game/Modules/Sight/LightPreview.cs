using Engine.Math;
using Engine.Tiles;

namespace Game.Modules.Sight;

/// <summary>A layout's light with no player, for a tool that previews it: the session's LightField worked out over a rectangle the tool names, and read with each wall in the light of the side its face is drawn toward.</summary>
/// <remarks>
/// GameSessionInternals.LightPreview, never a view: Refresh points the session's one LightField at the rectangle, so in a
/// session a player plays, where PlayerSight refreshes it every frame, the two would fight. The Workshop's Map tab
/// (AreaLightingSight) uses it over a session it never simulates. PLAN-field-of-view-and-darkness.md, Decision 12.
/// </remarks>
public sealed class LightPreview(ILightLevels light, ISightBlockers walls)
{
    /// <summary>The light level a tile must have to be seen.</summary>
    public float SeenLightLevel => light.SeenLightLevel;

    /// <summary>Works the light out over the rectangle on layer, where anything that decides it may have changed since it last did.</summary>
    /// <returns>Whether any tile's light may have changed.</returns>
    public bool Refresh(int minX, int minY, int width, int height, int layer) => light.Refresh(minX, minY, width, height, layer);

    /// <summary>The light on tile looked at from the side one (facingStepX, facingStepY) step away: a wall shows the light of its tile on that side (LightTileFacing), dark when that tile is a wall too.</summary>
    public LightSample LightAt(Vector3Int tile, int facingStepX, int facingStepY) =>
        LightTileFacing(tile, facingStepX, facingStepY) is { } lightTile ? light.LightAt(lightTile.X, lightTile.Y, lightTile.Z) : LightSample.Dark;

    /// <summary>The tile whose light tile is shown in when it is looked at from the side one (facingStepX, facingStepY) step away: tile itself, or for a wall the tile on that side, so a wall shows the light on the side its face is drawn toward and never light from behind it.</summary>
    /// <returns>tile when it isn't a wall; null for a wall whose tile on that side blocks sight too.</returns>
    public Vector3Int? LightTileFacing(Vector3Int tile, int facingStepX, int facingStepY)
    {
        var layer = PlayerSight.SightLayerOf(tile.Z);
        if (!walls.BlocksSight(tile.X, tile.Y, layer))
        {
            return tile with { Z = layer };
        }

        var facing = new Vector3Int(tile.X + facingStepX, tile.Y + facingStepY, layer);
        return walls.BlocksSight(facing.X, facing.Y, layer) ? null : facing;
    }
}
