using Engine.Math;
using Presentation.MapRendering;

namespace Tests.Fixtures;

/// <summary>A sight that sees only the entities it is given, and every tile or only those seesTile accepts.</summary>
internal sealed class TestMapSight(IEnumerable<int> seenEntityIds, Func<Vector3Int, bool>? seesTile = null) : IMapSight
{
    private readonly HashSet<int> _seenEntityIds = [.. seenEntityIds];

    /// <summary>Sees every tile and none of the entities.</summary>
    public static TestMapSight SeeingNoEntity => new([]);

    public int Version => 0;

    public float SeenLightLevel => Game.Modules.Sight.LightField.DefaultSeenLightLevel;

    public MapTileSight At(int x, int y, int layer) =>
        seesTile is null || seesTile(new Vector3Int(x, y, layer)) ? MapTileSight.FullyLit : MapTileSight.Unexplored;

    public bool CanSee(int entityId) => _seenEntityIds.Contains(entityId);
}
