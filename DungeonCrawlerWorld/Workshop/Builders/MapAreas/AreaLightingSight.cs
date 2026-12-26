using Engine.Math;
using Game.Modules.Sight;
using Presentation.MapRendering;

namespace Builders.MapAreas;

/// <summary>A preview's light as the map would show it with every tile in view: lit tiles seen in their light, the rest dark; every entity drawn.</summary>
/// <remarks>
/// IMPLEMENTATION-NOTES "Field of view and darkness": the Map tab's Lighting toggle. The build's own light sources (wall
/// torches, lava) and the ambient level light it, worked out over the scene's rectangle -- the area's box, or the whole map
/// for a neighborhood -- through the session's LightPreview (GameSessionInternals), since a preview has no player. Entities
/// stay drawn wherever they are, so a designer sees what stands in the dark. With no player's side to read, a wall
/// shows the brightest light beside it (LightPreview.BrightestLightAt), as the game does.
/// </remarks>
public sealed class AreaLightingSight(LightPreview preview, int minX, int minY, int width, int height) : IMapSight
{
    private int _version;

    public int Version => _version;

    /// <summary>Whether every wall that stands between the viewer and a floor is cut low.</summary>
    public bool CutsNearWalls { get; set; }

    public bool IsInPlayersView(int x, int y, int layer) => CutsNearWalls;

    public float SeenLightLevel => preview.SeenLightLevel;

    /// <summary>Works the light out again for layer if anything that decides it changed.</summary>
    public void Refresh(int layer)
    {
        if (preview.Refresh(minX, minY, width, height, layer))
        {
            _version++;
        }
    }

    public MapTileSight At(int x, int y, int layer)
    {
        var light = preview.BrightestLightAt(new Vector3Int(x, y, layer));
        return light.Level >= preview.SeenLightLevel
            ? new MapTileSight(MapTileSightState.Seen, light.Level, light.Color)
            : MapTileSight.Unexplored;
    }

    public bool IsSeen(int x, int y, int layer) => preview.IsLit(new Vector3Int(x, y, layer));

    public bool IsExplored(int x, int y, int layer) => IsSeen(x, y, layer);

    public bool CanSee(int entityId) => true;
}
