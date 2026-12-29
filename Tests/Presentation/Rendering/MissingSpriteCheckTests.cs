using Engine.Content;
using Game.Blueprints;
using Game.Content;
using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Modules.Lootboxes;
using Game.Terrain;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.Rendering;
using Tests.UIEngine;

namespace Tests.Presentation.Rendering;

[TestClass]
public sealed class MissingSpriteCheckTests
{
    private static readonly Guid NoSuchSprite = new("00000000-0000-0000-0000-00000000a001");

    private static ContentSpriteIds IdsOf(BlueprintRegistry blueprints, TerrainRegistry? terrain = null)
    {
        var items = new ItemCatalog();
        return new ContentSpriteIds(blueprints, terrain ?? new TerrainRegistry(), new ActionCatalog(), items, new LootboxCatalog(items));
    }

    private static BlueprintDefinition Blueprint(string name, Guid spriteId) =>
        new(Guid.NewGuid(), name) { Appearance = new AppearanceFacet { SpriteId = spriteId } };

    [TestMethod]
    public void Report_TheBuiltInContent_IsMissingNoSprite()
    {
        var context = BuiltInTestModules.Build(new Map(new Engine.Math.Vector3Int(5, 5, 3))).Context;
        var output = new StringWriter();

        var missing = MissingSpriteCheck.Report(new ContentSpriteIds(context.Definitions, context.Terrain, context.Actions, context.Items, context.Lootboxes), TestSprites.Resolver, output);

        Assert.IsEmpty(missing, output.ToString());
    }

    [TestMethod]
    public void Report_ASpriteTheManifestLacks_IsReportedOnce_NamingWhatDeclaredItFirst()
    {
        var blueprints = new BlueprintRegistry();
        blueprints.Register(Blueprint("Wisp", NoSuchSprite));
        blueprints.Register(Blueprint("Second wisp", NoSuchSprite));
        var output = new StringWriter();

        var missing = MissingSpriteCheck.Report(IdsOf(blueprints), TestSprites.Resolver, output);

        Assert.HasCount(1, missing);
        Assert.AreEqual($"Sprite {ContentGuid.Format(NoSuchSprite)} (blueprint Wisp) is not in the sprite manifest; it draws its glyph." + Environment.NewLine, output.ToString());
    }

    [TestMethod]
    public void Report_ASpriteTheManifestHas_OrADeliberateGlyphOnly_IsNotReported()
    {
        var blueprints = new BlueprintRegistry();
        blueprints.Register(Blueprint("Goblin-ish", BuiltInSpriteIds.Goblin));
        blueprints.Register(Blueprint("Glyph only", AppearanceFacet.NoSprite));
        var terrain = new TerrainRegistry();
        terrain.Register(TestTerrain.Define("test:glyph", "Glyph", "", "~", Color.White));

        var missing = MissingSpriteCheck.Report(IdsOf(blueprints, terrain), TestSprites.Resolver, TextWriter.Null);

        Assert.IsEmpty(missing);
    }

    [TestMethod]
    public void Report_ALootboxTypeWhoseSpriteTheManifestLacks_IsReportedOnce_NamingTheType()
    {
        var items = new ItemCatalog();
        var lootboxes = new LootboxCatalog(items);
        var spriteId = new Guid("00000000-0000-0000-0000-0000000b0000");
        lootboxes.Register(new LootboxTypeDefinition(Guid.NewGuid(), "Modded", SpriteId: spriteId));

        var missing = MissingSpriteCheck.Report(new ContentSpriteIds(new BlueprintRegistry(), new TerrainRegistry(), new ActionCatalog(), items, lootboxes), TestSprites.Resolver, TextWriter.Null);

        CollectionAssert.AreEqual(new[] { new DeclaredSpriteId(spriteId, "loot box type Modded") }, missing.ToArray());
    }

    [TestMethod]
    public void Report_TheDefaultLootboxType_NamesTheBuiltInSprite_WhichTheManifestHas()
    {
        var items = new ItemCatalog();
        var lootboxes = new LootboxCatalog(items);
        lootboxes.Register(new LootboxTypeDefinition(Guid.NewGuid(), "Plain"));
        var contentSprites = new ContentSpriteIds(new BlueprintRegistry(), new TerrainRegistry(), new ActionCatalog(), items, lootboxes);

        Assert.IsEmpty(MissingSpriteCheck.Report(contentSprites, TestSprites.Resolver, TextWriter.Null));
        Assert.AreEqual(BuiltInSpriteIds.Lootbox, contentSprites.Collect().Single().SpriteId);
    }

    [TestMethod]
    public void Report_AnItemsMapSprite_IsChecked()
    {
        var items = new ItemCatalog();
        var potion = TestContent.Item(BuiltInItemIds.HealthPotion) with { MapSpriteId = NoSuchSprite };
        items.Register(potion);

        var missing = MissingSpriteCheck.Report(new ContentSpriteIds(new BlueprintRegistry(), new TerrainRegistry(), new ActionCatalog(), items, new LootboxCatalog(items)), TestSprites.Resolver, TextWriter.Null);

        CollectionAssert.AreEqual(new[] { new DeclaredSpriteId(NoSuchSprite, $"item {potion.Name}, on the ground") }, missing.ToArray());
    }

    [TestMethod]
    public void Report_TerrainSprites_AreChecked()
    {
        var terrain = new TerrainRegistry();
        terrain.Register(TestTerrain.Define("test:mire", "Mire", "", "~", Color.White, SpriteId: NoSuchSprite));

        var missing = MissingSpriteCheck.Report(IdsOf(new BlueprintRegistry(), terrain), TestSprites.Resolver, TextWriter.Null);

        CollectionAssert.AreEqual(new[] { new DeclaredSpriteId(NoSuchSprite, $"terrain 'Mire' ({TestTerrain.IdOf("test:mire")})") }, missing.ToArray());
    }
}
