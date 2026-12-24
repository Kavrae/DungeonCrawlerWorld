using Engine.Math;
using Game.Blueprints;
using Game.Modules.Core.Components;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class BirdsEyeViewTests
{
    private const int Ground = (int)MapLayer.Ground;
    private const int Flying = (int)MapLayer.Flying;

    private readonly FakeMapView _map = new();

    private static TestMapSight MakingOut(params int[] entityIds) => new([], static _ => false) { MadeOutBelow = [.. entityIds] };

    [TestMethod]
    [DataRow((byte)1, EntitySizeCategory.Normal, "Something is on the ground below this tile.")]
    [DataRow((byte)2, EntitySizeCategory.Large, "Something large is on the ground below this tile.")]
    [DataRow((byte)3, EntitySizeCategory.Huge, "Something huge is on the ground below this tile.")]
    public void WhatIsMadeOut_NamesItsSizeOnEveryTileItIsUnder(byte footprintSide, EntitySizeCategory expectedSize, string expectedDescription)
    {
        var below = _map.AddBlocking(20, 20, new Vector2Byte(footprintSide, footprintSide), layer: Ground);
        var farCorner = 20 + footprintSide - 1;

        Assert.IsTrue(BirdsEyeView.TryGetLargestSize(_map, MakingOut(below), farCorner, farCorner, Flying, out var size));
        Assert.AreEqual(expectedSize, size);
        Assert.AreEqual(expectedDescription, BirdsEyeView.DescriptionFor(size));
    }

    [TestMethod]
    public void WhatIsNotMadeOut_NamesNothing_NorDoesAnyLayerButFlying()
    {
        var below = _map.AddBlocking(20, 20, layer: Ground);
        _map.AddBlocking(22, 20, layer: Ground);

        Assert.IsFalse(BirdsEyeView.TryGetLargestSize(_map, MakingOut(below), 22, 20, Flying, out _));
        Assert.IsFalse(BirdsEyeView.TryGetLargestSize(_map, MakingOut(below), 20, 20, Ground, out _));
        Assert.IsFalse(BirdsEyeView.TryGetLargestSize(_map, FullMapSight.Instance, 20, 20, Flying, out _));
    }

    [TestMethod]
    [DataRow(8)]
    [DataRow(64)]
    [DataRow(1024)]
    public void Blur_StaysWithinWhatTheEffectCanDraw(int tileScale)
    {
        var camera = new TileMapCamera(new MapViewTileArea(_map), new ThreeQuarterProjection(), tileScale);
        camera.Initialize(new Vector2(1280, 768));

        Assert.IsTrue(BirdsEyeView.BlurRadiusPixels(camera.FootprintOnScreen(new Point(25, 25), new Point(1, 1))) is >= 2 and <= SpriteEffectVertexStyle.MaximumBlurRadiusPixels);
    }
}
