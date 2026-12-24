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

    /// <summary>The layers the map may be switched to; every one by default.</summary>
    public Func<int, bool> ViewsLayer { get; set; } = static _ => true;

    public bool CanView(int layer) => ViewsLayer(layer);

    /// <summary>What it feels moving under Ground; nothing by default.</summary>
    public HashSet<int> FeltBelow { get; init; } = [];

    public bool FeelsBelowGround => FeltBelow.Count > 0;

    public bool FeelsBelow(int entityId) => FeltBelow.Contains(entityId);

    /// <summary>What it feels moving on Ground from Underground; nothing by default.</summary>
    public HashSet<int> FeltAbove { get; init; } = [];

    public bool FeelsAboveUnderground => FeltAbove.Count > 0;

    public bool FeelsAbove(int entityId) => FeltAbove.Contains(entityId);

    /// <summary>What it makes out on Ground from Flying; nothing by default.</summary>
    public HashSet<int> MadeOutBelow { get; init; } = [];

    public bool MakesOutGroundFromAbove => MadeOutBelow.Count > 0;

    public bool MakesOutBelow(int entityId) => MadeOutBelow.Contains(entityId);

    public bool CanSee(int entityId) => _seenEntityIds.Contains(entityId);
}
