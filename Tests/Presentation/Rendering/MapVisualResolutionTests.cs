using Game.Views;
using Presentation.Rendering;
using Tests.UIEngine;

namespace Tests.Presentation.Rendering;

[TestClass]
public sealed class MapVisualResolutionTests
{
    private static readonly Guid FloorSprite = new("9804c9eb-cda7-8217-a405-16f8881ac380");

    [TestMethod]
    public void Resolve_AnEntityWhoseSpriteTheManifestLacks_KeepsItsGlyph()
    {
        var visual = TestSprites.Resolver.Resolve(new EntityVisualView(new Guid("00000000-0000-0000-0000-00000000a001"), 3, "g", Microsoft.Xna.Framework.Color.Red, IsDead: true));

        Assert.IsNull(visual.Sprite);
        Assert.AreEqual("g", visual.Glyph);
        Assert.IsTrue(visual.IsDead);
    }

    [TestMethod]
    public void Resolve_AnItem_IsTheCellItsIconShows_WhateverTheSeed()
    {
        Assert.IsTrue(TestSprites.Resolver.TryGetFirst(FloorSprite, out var icon));

        for (var seed = 0u; seed < 20; seed++)
        {
            Assert.AreEqual(icon, TestSprites.Resolver.Resolve(new EntityVisualView(FloorSprite, seed, "!", default, IsDead: false, IsItem: true)).Sprite);
        }
    }

    [TestMethod]
    public void Resolve_ATerrainCell_IsItsFloorOptionForTheSeed_OrItsGlyph()
    {
        Assert.IsTrue(TestSprites.Resolver.TryGetTerrainSprites(FloorSprite, out var floor));
        Assert.IsTrue(floor.TryGetFace(7, mask: null, out var expected));

        Assert.AreEqual(expected, TestSprites.Resolver.Resolve(new TerrainVisualView(FloorSprite, 7, ",", default)).Sprite);
        Assert.AreEqual("~", TestSprites.Resolver.Resolve(new TerrainVisualView(null, 7, "~", default)).Glyph);
    }
}
