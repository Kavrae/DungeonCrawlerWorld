using Engine.Math;
using Game.Modules.Sight;
using Microsoft.Xna.Framework;

namespace Presentation.MapRendering;

/// <summary>Whether a tile is seen now, only remembered, or has never been seen.</summary>
public enum MapTileSightState : byte
{
    Unexplored = 0,
    Remembered = 1,
    Seen = 2,
}

/// <summary>What MapRenderer is told about a tile: whether it is seen and, if so, the light on it.</summary>
/// <param name="Level">How lit the tile is, from 0 to 1; meaningful only when seen.</param>
/// <param name="LightColor">The colour of the light on the tile; meaningful only when seen.</param>
public readonly record struct MapTileSight(MapTileSightState State, float Level, Color LightColor)
{
    public static MapTileSight Unexplored => default;

    public static MapTileSight Remembered => new(MapTileSightState.Remembered, 0f, Color.Black);

    public static MapTileSight FullyLit => new(MapTileSightState.Seen, 1f, Color.White);
}

/// <summary>What MapRenderer may show and how lit it is: the game hands it the player's sight, a tool everything fully lit or its own preview of the light.</summary>
/// <remarks>PLAN-field-of-view-and-darkness.md, Decision 12. CanSee is whether an entity may be drawn or named: some tile of its footprint is seen (Decision 10). What Target mode marks and which container takes a drop are Game's to decide (IEntitySight), never this.</remarks>
public interface IMapSight
{
    /// <summary>Changes whenever any tile's sight or light may have changed, so what is built from them can be kept until it does.</summary>
    int Version { get; }

    /// <summary>The light level a tile must have to be seen: where MapLightTexels starts drawing a seen tile's brightness from.</summary>
    float SeenLightLevel { get; }

    /// <summary>Whether entityId may be drawn or named: some tile of its footprint is seen.</summary>
    bool CanSee(int entityId);

    /// <summary>The tile's sight and light on layer.</summary>
    MapTileSight At(int x, int y, int layer);

    /// <summary>Whether the tile is seen: At's state without working out its light.</summary>
    bool IsSeen(int x, int y, int layer) => At(x, y, layer).State == MapTileSightState.Seen;

    /// <summary>Whether the tile has ever been seen: At's state without working out its light.</summary>
    bool IsExplored(int x, int y, int layer) => At(x, y, layer).State != MapTileSightState.Unexplored;

    /// <summary>Whether the player themselves sees the tile now, whatever else is shown: walls between the viewer and it are cut low only then. With no player, as in a tool, false leaves every wall tall and true cuts every wall that hides a floor.</summary>
    bool IsInPlayersView(int x, int y, int layer) => false;

    /// <summary>Whether any tile of the footprint at position, size tiles across (an empty size one tile), is seen.</summary>
    bool SeesAnyOf(Vector3Int position, Vector2Byte size)
    {
        var width = System.Math.Max(1, (int)size.X);
        var height = System.Math.Max(1, (int)size.Y);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (IsSeen(position.X + x, position.Y + y, position.Z))
                {
                    return true;
                }
            }
        }

        return false;
    }
}

/// <summary>Everything seen and fully lit: what a tool shows by default, and the map with no sight at all.</summary>
public sealed class FullMapSight : IMapSight
{
    public static readonly FullMapSight Instance = new(cutsNearWalls: false);

    /// <summary>The same with every wall that stands between the viewer and a floor cut low.</summary>
    public static readonly FullMapSight WithNearWallsCut = new(cutsNearWalls: true);

    private readonly bool _cutsNearWalls;

    private FullMapSight(bool cutsNearWalls) => _cutsNearWalls = cutsNearWalls;

    public int Version => 0;

    public float SeenLightLevel => LightField.DefaultSeenLightLevel;

    public MapTileSight At(int x, int y, int layer) => MapTileSight.FullyLit;

    public bool IsInPlayersView(int x, int y, int layer) => _cutsNearWalls;

    public bool CanSee(int entityId) => true;
}
