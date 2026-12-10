using Game.Terrain;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Terrain;

[TestClass]
public sealed class TerrainRegistryTests
{
    private static TerrainDefinition Definition(string key, string name = "Sand", string? spriteName = null) =>
        TestTerrain.Define(key, name, "", "~", Color.White, SpriteName: spriteName);

    private const string WallSpriteName = "wall-stone";

    [TestMethod]
    public void GetLinkGroup_AnExplicitGroup_JoinsDefinitionsDrawnWithDifferentSprites()
    {
        var registry = new TerrainRegistry();
        var stone = registry.Register(Definition("test:stone", spriteName: WallSpriteName) with { LinkGroup = "masonry" });
        var doorFrame = registry.Register(Definition("test:door-frame", spriteName: "door-frame") with { LinkGroup = "masonry" });
        var plainStone = registry.Register(Definition("test:plain-stone", spriteName: WallSpriteName));

        Assert.AreEqual(registry.GetLinkGroup(stone), registry.GetLinkGroup(doorFrame));
        Assert.AreNotEqual(registry.GetLinkGroup(stone), registry.GetLinkGroup(plainStone));
    }

    [TestMethod]
    public void GetLinkGroup_DefinitionsDrawnWithTheSameWallEntry_ShareOne_AndOthersDont()
    {
        var registry = new TerrainRegistry();
        var stone = registry.Register(Definition("test:stone", spriteName: WallSpriteName));
        var moreStone = registry.Register(Definition("test:more-stone", spriteName: WallSpriteName));
        var dirt = registry.Register(Definition("test:dirt", spriteName: "Dirt"));
        var pillar = registry.Register(Definition("test:pillar"));
        var otherPillar = registry.Register(Definition("test:other-pillar"));

        Assert.AreEqual(registry.GetLinkGroup(stone), registry.GetLinkGroup(moreStone));
        Assert.AreNotEqual(registry.GetLinkGroup(stone), registry.GetLinkGroup(dirt));
        Assert.AreNotEqual(registry.GetLinkGroup(pillar), registry.GetLinkGroup(otherPillar));
        Assert.AreNotEqual(registry.GetLinkGroup(pillar), registry.GetLinkGroup(stone));
    }

    [TestMethod]
    public void GetLinkGroup_ADefinitionWithNoGroupOrSprite_JoinsOnlyItself()
    {
        var registry = new TerrainRegistry();
        var pillar = registry.Register(Definition("test:pillar"));
        var otherPillar = registry.Register(Definition("test:other-pillar"));

        Assert.AreNotEqual(0, registry.GetLinkGroup(pillar));
        Assert.AreNotEqual(registry.GetLinkGroup(pillar), registry.GetLinkGroup(otherPillar));
    }

    [TestMethod]
    public void Register_AssignsIdsFromOne_AndNoneIsNeverAValidId()
    {
        var registry = new TerrainRegistry();

        var first = registry.Register(Definition("test:a"));
        var second = registry.Register(Definition("test:b"));

        Assert.AreEqual((ushort)1, first);
        Assert.AreEqual((ushort)2, second);
        Assert.AreEqual(2, registry.Count);
        Assert.IsFalse(registry.TryGet(TerrainRegistry.None, out _));
    }

    [TestMethod]
    public void Register_TheSameGuidAgain_Throws_ADefinitionIsFixedOnceRegistered()
    {
        var registry = new TerrainRegistry();
        registry.Register(Definition("test:a", name: "Sand"));

        Assert.ThrowsExactly<InvalidOperationException>(() => registry.Register(Definition("test:a", name: "Glass")));
        Assert.AreEqual(1, registry.Count);
    }

    [TestMethod]
    public void BlocksMovement_FollowsTheDefinition()
    {
        var registry = new TerrainRegistry();
        var wall = registry.Register(Definition("test:a") with { BlocksMovement = true });
        var floor = registry.Register(Definition("test:b"));

        Assert.IsTrue(registry.BlocksMovement(wall));
        Assert.IsFalse(registry.BlocksMovement(floor));
        Assert.IsFalse(registry.BlocksMovement(TerrainRegistry.None));
        Assert.IsFalse(registry.BlocksMovement(99));
    }

    [TestMethod]
    public void TryGetId_ADisabledTerrain_ResolvesToItsReplacement_ThroughEveryHop()
    {
        var registry = new TerrainRegistry();
        var glass = registry.Register(Definition("test:glass", name: "Glass"));
        registry.AddRedirect(TestTerrain.IdOf("test:sand"), TestTerrain.IdOf("test:quartz"));
        registry.AddRedirect(TestTerrain.IdOf("test:quartz"), TestTerrain.IdOf("test:glass"));

        Assert.IsTrue(registry.TryGetId(TestTerrain.IdOf("test:sand"), out var resolved));
        Assert.AreEqual(glass, resolved);
        Assert.IsTrue(registry.TryGet(TestTerrain.IdOf("test:sand"), out var definition));
        Assert.AreEqual("Glass", definition.Name);
    }

    [TestMethod]
    public void TryGetId_ARedirectCycle_FindsNothing()
    {
        var registry = new TerrainRegistry();
        registry.AddRedirect(TestTerrain.IdOf("test:a"), TestTerrain.IdOf("test:b"));
        registry.AddRedirect(TestTerrain.IdOf("test:b"), TestTerrain.IdOf("test:a"));

        Assert.IsFalse(registry.TryGetId(TestTerrain.IdOf("test:a"), out _));
    }

    [TestMethod]
    public void GetId_UnknownGuid_Throws() =>
        Assert.ThrowsExactly<KeyNotFoundException>(() => new TerrainRegistry().GetId(TestTerrain.IdOf("test:missing")));
}
