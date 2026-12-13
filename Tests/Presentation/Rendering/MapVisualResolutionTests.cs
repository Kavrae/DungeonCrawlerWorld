using Game.Views;
using Presentation.Rendering;
using Tests.UIEngine;

namespace Tests.Presentation.Rendering;

[TestClass]
public sealed class MapVisualResolutionTests
{
    private static readonly Guid GrassSprite = new("0e8fdeba-22f9-87f3-93b6-2d61401ba94a");

    [TestMethod]
    public void Resolve_AnEntityWhoseSpriteTheManifestLacks_KeepsItsGlyph()
    {
        var visual = TestSprites.Resolver.Resolve(new EntityVisualView(new Guid("00000000-0000-0000-0000-00000000a001"), 3, "g", Microsoft.Xna.Framework.Color.Red, IsDead: true));

        Assert.IsNull(visual.Sprite);
        Assert.AreEqual("g", visual.Glyph);
        Assert.IsTrue(visual.IsDead);
    }

    [TestMethod]
    public void Resolve_ATerrainCell_IsItsFloorOptionForTheSeed_OrItsGlyph()
    {
        Assert.IsTrue(TestSprites.Resolver.TryGetTerrainSprites(GrassSprite, out var grass));
        Assert.IsTrue(grass.TryGetFace(7, mask: null, out var expected));

        Assert.AreEqual(expected, TestSprites.Resolver.Resolve(new TerrainVisualView(GrassSprite, 7, ",", default)).Sprite);
        Assert.AreEqual("~", TestSprites.Resolver.Resolve(new TerrainVisualView(null, 7, "~", default)).Glyph);
    }
}
