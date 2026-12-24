using Engine.Math;
using Game.Modules.Core.Components;
using Game.Modules.Sight;
using Game.Views;

namespace Presentation.MapRendering;

/// <summary>The player's sight as the map reads it (SightView): a tile seen with its light, remembered, or unexplored -- or, while Game's Admin Mode sight is on (SightView.SeesEverything), everything seen and fully lit.</summary>
/// <remarks>
/// That is the player's own layer. A layer next to it that the player can sense (LayerSenseView) may be shown too, as far as
/// a sense reaches from the player and black beyond: Ground and Flying in the sight and light they share, Underground and
/// Ground wholly lit, since Earth Sense feels through walls and darkness. A creature there can be seen when the player senses
/// it, and nothing at all of a layer the player can't sense.
/// </remarks>
public sealed class PlayerMapSight(SightView sight, LayerSenseView layerSenses) : IMapSight
{
    private readonly record struct Inputs(int SightVersion, int LightVersion, Vector3Int PlayerPosition, Vector2Byte PlayerSize, LayerSense? Below, LayerSense? Above);

    private int _version;
    private Inputs _versionedInputs;

    /// <summary>Goes up whenever the sight's version (which Admin Mode's sight moves too), the light's version, where the player stands or what they sense differs from when it was last read, so two different states never share a value.</summary>
    public int Version
    {
        get
        {
            layerSenses.TryGetPlayerFootprint(out var position, out var size);
            var inputs = new Inputs(sight.Version, sight.LightVersion, position, size, layerSenses.SenseOf(position.Z - 1), layerSenses.SenseOf(position.Z + 1));
            if (inputs != _versionedInputs)
            {
                _versionedInputs = inputs;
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

        switch (ReachOf(x, y, layer))
        {
            case LayerReach.None:
                return MapTileSight.Unexplored;
            case LayerReach.Felt:
                return MapTileSight.FullyLit;
        }

        var tile = new Vector3Int(x, y, layer);
        if (sight.TryGetSeenLight(tile, out var seenLight))
        {
            return new MapTileSight(MapTileSightState.Seen, seenLight.Level, seenLight.Color);
        }

        return sight.IsExplored(tile) ? MapTileSight.Remembered : MapTileSight.Unexplored;
    }

    public bool IsSeen(int x, int y, int layer) => sight.SeesEverything || ReachOf(x, y, layer) switch
    {
        LayerReach.None => false,
        LayerReach.Felt => true,
        _ => sight.IsSeen(new Vector3Int(x, y, layer)),
    };

    public bool IsExplored(int x, int y, int layer) => sight.SeesEverything || ReachOf(x, y, layer) switch
    {
        LayerReach.None => false,
        LayerReach.Felt => true,
        _ => sight.IsExplored(new Vector3Int(x, y, layer)),
    };

    /// <summary>The player's own sight even while Admin Mode shows everything.</summary>
    public bool IsInPlayersView(int x, int y, int layer) => ReachOf(x, y, layer) switch
    {
        LayerReach.None => false,
        LayerReach.Felt => true,
        _ => sight.IsSeen(new Vector3Int(x, y, layer)),
    };

    public bool CanSee(int entityId) =>
        sight.SeesEverything || (layerSenses.IsOnAnotherLayer(entityId) ? layerSenses.Senses(entityId) : sight.CanSee(entityId));

    public bool CanView(int layer) =>
        sight.SeesEverything || !layerSenses.TryGetPlayerFootprint(out var position, out _) || position.Z == layer || layerSenses.SenseOf(layer) is not null;

    /// <summary>Not on Ground felt from underground: a flyer's shadow has no weight.</summary>
    public bool ShowsFlyingShadowsOn(int layer) => sight.SeesEverything || layerSenses.SenseOf(layer) != LayerSense.Earth;

    /// <summary>With Earth Sense from Ground, or in Admin Mode.</summary>
    public bool FeelsBelowGround => SensesFrom(MapLayer.Ground, MapLayer.UnderGround);

    public bool FeelsBelow(int entityId) => FeelsBelowGround && SensesCreature(entityId);

    /// <summary>With Earth Sense from Underground, or in Admin Mode.</summary>
    public bool FeelsAboveUnderground => SensesFrom(MapLayer.UnderGround, MapLayer.Ground);

    public bool FeelsAbove(int entityId) => FeelsAboveUnderground && SensesCreature(entityId);

    /// <summary>With Sky Sense from Flying, or in Admin Mode.</summary>
    public bool MakesOutGroundFromAbove => SensesFrom(MapLayer.Flying, MapLayer.Ground);

    public bool MakesOutBelow(int entityId) => MakesOutGroundFromAbove && SensesCreature(entityId);

    private bool SensesFrom(MapLayer playersLayer, MapLayer sensedLayer) =>
        sight.SeesEverything || (layerSenses.TryGetPlayerFootprint(out var position, out _) && position.Z == (int)playersLayer && layerSenses.SenseOf((int)sensedLayer) is not null);

    private bool SensesCreature(int entityId) =>
        layerSenses.IsLivingCreature(entityId) && (sight.SeesEverything || layerSenses.Senses(entityId));

    private enum LayerReach : byte
    {
        /// <summary>Nothing of the tile's layer reaches the player there.</summary>
        None,

        /// <summary>The player's own sight decides.</summary>
        BySight,

        /// <summary>Earth Sense reaches it, lit or not.</summary>
        Felt,
    }

    private LayerReach ReachOf(int x, int y, int layer)
    {
        if (!layerSenses.TryGetPlayerFootprint(out var position, out var size) || position.Z == layer)
        {
            return LayerReach.BySight;
        }

        if (layerSenses.SenseOf(layer) is not { } sense || !LayerSenseView.IsInRange(position, size, x, y))
        {
            return LayerReach.None;
        }

        return sense == LayerSense.Earth ? LayerReach.Felt : LayerReach.BySight;
    }
}
