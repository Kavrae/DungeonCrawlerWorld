using Engine.Math;
using Game.Blueprints;
using Game.Modules.Core.Components;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class ChurnedGroundTests
{
    private const int Ground = (int)MapLayer.Ground;
    private const int UnderGround = (int)MapLayer.UnderGround;

    private readonly FakeMapView _map = new();
    private readonly TestEntitySteps _steps = new();
    private readonly TileMapCamera _camera;
    private readonly MapEntityMotion _motion;

    public ChurnedGroundTests()
    {
        _camera = new TileMapCamera(new MapViewTileArea(_map), new ThreeQuarterProjection(), 64);
        _camera.Initialize(new Vector2(1280, 768));
        _camera.CenterOn(new Point(25, 25));
        _motion = new MapEntityMotion(_steps);
    }

    private MapChurnTexels Build(IMapSight sight, int mapLayer = Ground)
    {
        var texels = new MapChurnTexels(_map, _motion);
        texels.Build(_camera.GridRegionWith(TileOverscan.None), mapLayer, sight);
        return texels;
    }

    private static TestMapSight Feeling(params int[] entityIds) => new([]) { FeltBelow = [.. entityIds] };

    [TestMethod]
    [DataRow((byte)1, EntitySizeCategory.Normal, "Something is moving under this tile.")]
    [DataRow((byte)2, EntitySizeCategory.Large, "Something large is moving under this tile.")]
    [DataRow((byte)3, EntitySizeCategory.Huge, "Something huge is moving under this tile.")]
    public void WhatIsFelt_NamesItsSizeOnEveryTileItIsUnder(byte footprintSide, EntitySizeCategory expectedSize, string expectedDescription)
    {
        var felt = _map.AddBlocking(20, 20, new Vector2Byte(footprintSide, footprintSide), layer: UnderGround);
        var farCorner = 20 + footprintSide - 1;

        Assert.IsTrue(ChurnedGround.TryGetLargestSize(_map, Feeling(felt), farCorner, farCorner, Ground, out var size));
        Assert.AreEqual(expectedSize, size);
        Assert.AreEqual(expectedDescription, ChurnedGround.DescriptionFor(size));
    }

    [TestMethod]
    public void WhatIsNotFelt_NamesNothing_NorAnythingOnALayerOtherThanGround()
    {
        var felt = _map.AddBlocking(20, 20, layer: UnderGround);
        _map.AddBlocking(22, 20, new Vector2Byte(3, 3), layer: UnderGround);

        Assert.IsFalse(ChurnedGround.TryGetLargestSize(_map, Feeling(felt), 22, 20, Ground, out _));
        Assert.IsFalse(ChurnedGround.TryGetLargestSize(_map, Feeling(felt), 20, 20, UnderGround, out _));
        Assert.IsFalse(ChurnedGround.TryGetLargestSize(_map, FullMapSight.Instance, 20, 20, Ground, out _));
    }

    [TestMethod]
    public void EveryTileOfAStillFootprint_IsWhollyChurned_AndNoOther()
    {
        var felt = _map.AddBlocking(24, 24, new Vector2Byte(2, 2), layer: UnderGround);
        _map.AddBlocking(28, 24, layer: UnderGround);

        var texels = Build(Feeling(felt));

        for (var y = 22; y < 28; y++)
        {
            for (var x = 22; x < 30; x++)
            {
                var isUnder = x is 24 or 25 && y is 24 or 25;
                Assert.AreEqual(isUnder ? 1f : 0f, texels.StrengthAt(x, y), $"({x}, {y})");
                Assert.AreEqual(isUnder, texels.ShowsOn(x, y), $"({x}, {y})");
            }
        }
    }

    [TestMethod]
    public void NothingFelt_ChurnsNothing()
    {
        var felt = _map.AddBlocking(24, 24, layer: UnderGround);

        Assert.IsFalse(Build(TestMapSight.SeeingNoEntity).HasAny);
        Assert.IsFalse(Build(Feeling(felt), (int)MapLayer.Flying).HasAny);
        Assert.IsFalse(Build(Feeling(felt + 1)).ShowsOn(24, 24));
    }

    /// <summary>Mid-step the patch is over both tiles, moving from the old to the new, and never too weak to show.</summary>
    [TestMethod]
    public void AStepUnderground_CarriesThePatchFromTheOldTileToTheNew()
    {
        var felt = _map.AddBlocking(25, 24, layer: UnderGround);
        var sight = Feeling(felt);
        _steps.Advance(new Game.World.EntityMovedEvent(felt, new Vector3Int(24, 24, UnderGround), new Vector3Int(25, 24, UnderGround), new Vector2Byte(1, 1)));
        _motion.Update(new TestMapSight([felt]), _camera);

        var previousOld = float.MaxValue;
        var previousNew = -1f;
        while (_motion.IsAnythingSliding)
        {
            var texels = Build(sight);
            var (old, current) = (texels.StrengthAt(24, 24), texels.StrengthAt(25, 24));
            Assert.IsLessThanOrEqualTo(previousOld, old);
            Assert.IsGreaterThanOrEqualTo(previousNew, current);
            Assert.IsGreaterThan(0.7f, Math.Max(old, current));
            (previousOld, previousNew) = (old, current);
            _steps.Advance();
            _motion.Update(sight, _camera);
        }

        Assert.AreEqual(0f, Build(sight).StrengthAt(24, 24));
        Assert.AreEqual(1f, Build(sight).StrengthAt(25, 24));
    }

    [TestMethod]
    public void TheTileInTheCornerOfThreeChurnedOnes_ShowsWhereTheyMeet()
    {
        var texels = Build(Feeling(_map.AddBlocking(24, 24, layer: UnderGround), _map.AddBlocking(25, 24, layer: UnderGround), _map.AddBlocking(24, 25, layer: UnderGround)));

        Assert.AreEqual(0f, texels.StrengthAt(25, 25));
        Assert.IsTrue(texels.ShowsOn(25, 25));
        Assert.IsFalse(texels.ShowsOn(26, 25));
    }

    [TestMethod]
    public void TheTexels_AreUploadedAgainOnlyWhenTheyChange()
    {
        var sight = Feeling(_map.AddBlocking(24, 24, layer: UnderGround));
        var texels = Build(sight);
        Assert.IsTrue(texels.HasChanged);

        texels.Build(_camera.GridRegionWith(TileOverscan.None), Ground, sight);
        Assert.IsFalse(texels.HasChanged);

        sight.FeltBelow.Add(_map.AddBlocking(27, 24, layer: UnderGround));
        texels.Build(_camera.GridRegionWith(TileOverscan.None), Ground, sight);
        Assert.IsTrue(texels.HasChanged);
    }
}
