using Engine.Math;
using Game.Modules.Sight;

namespace Game.Views;

/// <summary>What the player can see and has seen, and how lit it is, for everything outside Game: the tiles seen, in view and explored, their light, and whether an entity can be seen.</summary>
/// <remarks>Read-only, over the player's view. A tool previewing a layout's light with no player uses GameSessionInternals.LightPreview.</remarks>
public sealed class SightView(PlayerSight playerSight, LightField light)
{
    /// <summary>Changes whenever what is seen, in view or explored may have changed, or SeesEverything has, so a cache of any of them can be kept until it does.</summary>
    public int Version => playerSight.Version;

    /// <summary>Changes whenever the light over the view may have changed.</summary>
    public int LightVersion => light.Version;

    /// <summary>Admin Mode's sight (PlayerSight.SeesEverything): every entity is seen, and the map is drawn all lit.</summary>
    public bool SeesEverything => playerSight.SeesEverything;

    /// <summary>The light level a tile in view must have to be seen.</summary>
    public float SeenLightLevel => playerSight.SeenLightLevel;

    /// <summary>Whether tile is seen: in the player's view and lit.</summary>
    public bool IsSeen(Vector3Int tile) => playerSight.IsSeen(tile);

    /// <summary>Whether tile is in the player's view, lit or not.</summary>
    public bool IsInView(Vector3Int tile) => playerSight.IsInView(tile);

    /// <summary>Whether tile has been seen at any time this session.</summary>
    public bool IsExplored(Vector3Int tile) => playerSight.IsExplored(tile);

    /// <summary>Whether the player can see entityId: some tile of its footprint is seen, or any while SeesEverything is on.</summary>
    public bool CanSee(int entityId) => playerSight.CanSee(entityId);

    /// <summary>How lit tile is, from 0 to 1; 0 outside the player's view. A wall is as lit as the brightest open tile beside it the player sees (PlayerSight.LightTileOf).</summary>
    public float LightLevelAt(Vector3Int tile) => playerSight.LightTileOf(tile) is { } lightTile ? light.LevelAt(lightTile.X, lightTile.Y, lightTile.Z) : 0f;

    /// <summary>Whether tile is seen and, when it is, its light level and colour, from one look at the light (PlayerSight.TryGetSeenLight).</summary>
    public bool TryGetSeenLight(Vector3Int tile, out LightSample seenLight) => playerSight.TryGetSeenLight(tile, out seenLight);
}
