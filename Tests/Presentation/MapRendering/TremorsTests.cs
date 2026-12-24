using Engine.Math;
using Game.Blueprints;
using Game.Modules.Core.Components;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class TremorsTests
{
    private const int Ground = (int)MapLayer.Ground;
    private const int UnderGround = (int)MapLayer.UnderGround;

    private readonly FakeMapView _map = new();

    private static TestMapSight Feeling(params int[] entityIds) => new([], static _ => false) { FeltAbove = [.. entityIds] };

    /// <summary>A tile the player can't see, inside a wall or in the dark, tells it all the same.</summary>
    [TestMethod]
    [DataRow((byte)1, EntitySizeCategory.Normal, "Something is moving above this tile.")]
    [DataRow((byte)2, EntitySizeCategory.Large, "Something large is moving above this tile.")]
    [DataRow((byte)3, EntitySizeCategory.Huge, "Something huge is moving above this tile.")]
    public void WhatIsFelt_NamesItsSizeOnEveryTileItIsOver(byte footprintSide, EntitySizeCategory expectedSize, string expectedDescription)
    {
        var felt = _map.AddBlocking(20, 20, new Vector2Byte(footprintSide, footprintSide), layer: Ground);
        var farCorner = 20 + footprintSide - 1;

        Assert.IsTrue(Tremors.TryGetLargestSize(_map, Feeling(felt), farCorner, farCorner, UnderGround, out var size));
        Assert.AreEqual(expectedSize, size);
        Assert.AreEqual(expectedDescription, Tremors.DescriptionFor(size));
    }

    [TestMethod]
    public void WhatIsNotFelt_NamesNothing_NorDoesAnyLayerButUnderground()
    {
        var felt = _map.AddBlocking(20, 20, layer: Ground);
        _map.AddBlocking(22, 20, layer: Ground);

        Assert.IsFalse(Tremors.TryGetLargestSize(_map, Feeling(felt), 22, 20, UnderGround, out _));
        Assert.IsFalse(Tremors.TryGetLargestSize(_map, Feeling(felt), 20, 20, Ground, out _));
        Assert.IsFalse(Tremors.TryGetLargestSize(_map, FullMapSight.Instance, 20, 20, UnderGround, out _));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Rings_AreCentredOnTheFootprint_AndWiderForALargerOne(bool isometric)
    {
        var camera = new TileMapCamera(new MapViewTileArea(_map), isometric ? new IsometricProjection() : new ThreeQuarterProjection(), 64);
        camera.Initialize(new Vector2(1280, 768));
        camera.CenterOn(new Point(25, 25));
        var small = camera.FootprintOnScreen(new Point(25, 25), new Point(1, 1));
        var huge = camera.FootprintOnScreen(new Point(25, 25), new Point(3, 3));

        Assert.AreEqual(small.Bounds.Center.X, Tremors.RingsAround(small).Center.X, 1f);
        Assert.AreEqual(small.Bounds.Center.Y, Tremors.RingsAround(small).Center.Y, 1f);
        Assert.IsGreaterThan(small.Bounds.Width, Tremors.RingsAround(small).Width);
        Assert.AreEqual(Tremors.RingsAround(small).Width * 3, Tremors.RingsAround(huge).Width, 3f);
    }

    [TestMethod]
    public void NeighbouringEntities_RingAtDifferentTimes()
    {
        for (var entityId = 0; entityId < 100; entityId++)
        {
            var offset = Tremors.PhaseOffsetOf(entityId);
            Assert.IsTrue(offset is >= 0f and <= 1f);
            Assert.IsGreaterThan(0.1f, Math.Abs(offset - Tremors.PhaseOffsetOf(entityId + 1)));
        }
    }
}
