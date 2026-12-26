using Engine.ECS.Components.Stores;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Core.Components;
using Game.World;

namespace Game.Modules.Sight;

/// <summary>The walls the player knows of: the map's, less those they have yet to see.</summary>
/// <remarks>
/// IMPLEMENTATION-NOTES "In Ground mode a wall stands for the floor beside it". What the player's aim is shown over, so a highlight or preview never gives away
/// a wall the map draws as unexplored; what an activation lands on is worked out over the map's own walls. A wall is known
/// once explored (PlayerSight.IsExplored), while Earth Sense feels it (LayerSenses.Feels), and always in Admin Mode
/// (PlayerSight.SeesEverything): exactly when the map draws it. Off the map always blocks.
/// </remarks>
public sealed class KnownWalls(IMapQuery map, ISightBlockers walls, PlayerSight playerSight, LayerSenses layerSenses, IPlayerQuery playerQuery, DirectComponentPool<TransformComponent> transforms) : ISightBlockers
{
    /// <summary>Everything BlocksSight's answers depend on. The player's footprint only while they have Earth Sense, so a step without it changes nothing.</summary>
    private readonly record struct Inputs(int WallsVersion, int ExploredVersion, bool SeesEverything, Vector3Int? FeltFrom, Vector2Byte FeltFromSize);

    private int _version;
    private Inputs _versionedInputs;

    public int Version
    {
        get
        {
            var playerEntityId = playerQuery.PlayerEntityId;
            var feels = transforms.TryGetReadonly(playerEntityId, out var transform) && layerSenses.Has(playerEntityId, LayerSense.Earth);
            var inputs = new Inputs(walls.Version, playerSight.ExploredVersion, playerSight.SeesEverything, feels ? transform.Position : null, feels ? transform.Size : default);
            if (inputs != _versionedInputs)
            {
                _versionedInputs = inputs;
                _version++;
            }

            return _version;
        }
    }

    public bool BlocksSight(int x, int y, int z)
    {
        if (!walls.BlocksSight(x, y, z))
        {
            return false;
        }

        var tile = new Vector3Int(x, y, z);
        return playerSight.SeesEverything || playerSight.IsExplored(tile) || !map.IsOnMap(tile) || layerSenses.Feels(playerQuery.PlayerEntityId, tile);
    }
}
