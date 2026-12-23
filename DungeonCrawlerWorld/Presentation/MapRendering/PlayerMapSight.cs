using Engine.Math;
using Game.Views;

namespace Presentation.MapRendering;

/// <summary>The player's sight as the map reads it (SightView): a tile seen with its light, remembered, or unexplored -- or, while Game's Admin Mode sight is on (SightView.SeesEverything), everything seen and fully lit.</summary>
public sealed class PlayerMapSight(SightView sight) : IMapSight
{
    private int _version;
    private int _versionedSightVersion;
    private int _versionedLightVersion;

    /// <summary>Goes up whenever the sight's version (which Admin Mode's sight moves too) or the light's version differs from when it was last read, so two different states never share a value.</summary>
    public int Version
    {
        get
        {
            if (sight.Version != _versionedSightVersion || sight.LightVersion != _versionedLightVersion)
            {
                _versionedSightVersion = sight.Version;
                _versionedLightVersion = sight.LightVersion;
                _version++;
            }

            return _version;
        }
    }

    public float SeenLightLevel => sight.SeenLightLevel;

    public MapTileSight At(int x, int y, int layer)
    {
        if (sight.SeesEverything)
        {
            return MapTileSight.FullyLit;
        }

        var tile = new Vector3Int(x, y, layer);
        if (sight.TryGetSeenLight(tile, out var seenLight))
        {
            return new MapTileSight(MapTileSightState.Seen, seenLight.Level, seenLight.Color);
        }

        return sight.IsExplored(tile) ? MapTileSight.Remembered : MapTileSight.Unexplored;
    }

    public bool IsSeen(int x, int y, int layer) => sight.SeesEverything || sight.IsSeen(new Vector3Int(x, y, layer));

    public bool IsExplored(int x, int y, int layer) => sight.SeesEverything || sight.IsExplored(new Vector3Int(x, y, layer));

    /// <summary>The player's own sight even while Admin Mode shows everything.</summary>
    public bool IsInPlayersView(int x, int y, int layer) => sight.IsSeen(new Vector3Int(x, y, layer));

    public bool CanSee(int entityId) => sight.CanSee(entityId);
}
