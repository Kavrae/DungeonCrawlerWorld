using Engine.Math;
using Engine.Tiles;

namespace Game.Modules.Sight;

/// <summary>A layout's light with no player, for a tool that previews it: the session's LightField worked out over a rectangle the tool names, and read with each wall in the light of the side its face is drawn toward.</summary>
/// <remarks>
/// GameSessionInternals.LightPreview, never a view: Refresh points the session's one LightField at the rectangle, so in a
/// session a player plays, where PlayerSight refreshes it every frame, the two would fight. The Workshop's Map tab
/// (AreaLightingSight) uses it over a session it never simulates. IMPLEMENTATION-NOTES "Field of view and darkness".
/// </remarks>
public sealed class LightPreview(ILightLevels light, ISightBlockers walls)
{
    /// <summary>The light level a tile must have to be seen.</summary>
    public float SeenLightLevel => light.SeenLightLevel;

    /// <summary>Works the light out over the rectangle on layer, where anything that decides it may have changed since it last did.</summary>
    /// <returns>Whether any tile's light may have changed.</returns>
    public bool Refresh(int minX, int minY, int width, int height, int layer) => light.Refresh(minX, minY, width, height, layer);

    /// <summary>The brightest light on any open tile beside the wall at tile, its own for a tile that isn't a wall, dark for a wall inside other walls: what a player who could see all round it would see it in (PlayerSight.LightTileOf).</summary>
    public LightSample BrightestLightAt(Vector3Int tile)
    {
        var layer = PlayerSight.SightLayerOf(tile.Z);
        if (!walls.BlocksSight(tile.X, tile.Y, layer))
        {
            return light.LightAt(tile.X, tile.Y, layer);
        }

        var brightestLevel = 0f;
        (int X, int Y)? brightest = null;
        for (var y = tile.Y - 1; y <= tile.Y + 1; y++)
        {
            for (var x = tile.X - 1; x <= tile.X + 1; x++)
            {
                if (!walls.BlocksSight(x, y, layer) && light.LevelAt(x, y, layer) is var level && level > brightestLevel)
                {
                    brightestLevel = level;
                    brightest = (x, y);
                }
            }
        }

        return brightest is { } lit ? light.LightAt(lit.X, lit.Y, layer) : LightSample.Dark;
    }

    /// <summary>Whether BrightestLightAt is light enough to be seen, without its colour.</summary>
    public bool IsLit(Vector3Int tile)
    {
        var layer = PlayerSight.SightLayerOf(tile.Z);
        if (!walls.BlocksSight(tile.X, tile.Y, layer))
        {
            return light.LevelAt(tile.X, tile.Y, layer) >= light.SeenLightLevel;
        }

        for (var y = tile.Y - 1; y <= tile.Y + 1; y++)
        {
            for (var x = tile.X - 1; x <= tile.X + 1; x++)
            {
                if (!walls.BlocksSight(x, y, layer) && light.LevelAt(x, y, layer) >= light.SeenLightLevel)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
