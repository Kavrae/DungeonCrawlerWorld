using Engine.Math;
using Game.Bootstrap;
using Game.Modules.Inventory.Components;
using Game.World;
using Presentation.UI;
using UIEngine.UI;

namespace Tests.Presentation;

[TestClass]
public sealed class AdminContextMenuOptionsTests
{
    private static GameSession BuildSession() =>
        GameBootstrapper.Build(ValidatedMods.None, new Map(new Vector3Int(20, 20, 3)), TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 50);

    [TestMethod]
    public void AddTileOptions_OffersTheNeighborhoodGroup_ThenTheTileGroupOfSpawnHereBuildStoneWallAndTeleportHere()
    {
        var adminContextMenuOptions = new AdminContextMenuOptions(TestAdminTools.Create(), static _ => { });
        List<DropdownOption> options = [];

        adminContextMenuOptions.AddTileOptions(options, new Vector3Int(5, 6, 0));

        Assert.IsTrue(options[0].IsHeader);
        StringAssert.StartsWith(options[0].Label.Text, "Neighborhood (0, 0)");
        StringAssert.StartsWith(options[1].Label.Text, "Regenerate");
        Assert.IsTrue(options[2].IsHeader);
        Assert.AreEqual("Tile (5, 6)", options[2].Label);
        Assert.AreEqual("Spawn here", options[3].Label);
        Assert.IsNotEmpty(options[3].Submenu!);
        StringAssert.StartsWith(options[4].Label.Text, "Build stone wall");
        Assert.AreEqual("Teleport here", options[5].Label);
        Assert.HasCount(6, options);
    }

    [TestMethod]
    public void BuildStoneWall_ThenRemoveWall_PutsAStoneWallOnTheTileAndTakesItAway()
    {
        var gameSession = BuildSession();
        var adminContextMenuOptions = new AdminContextMenuOptions(TestAdminTools.Create(gameSession), static _ => { });
        var tile = new Vector3Int(5, 5, 0);
        List<DropdownOption> options = [];
        adminContextMenuOptions.AddTileOptions(options, tile);

        var build = options.Single(option => option.Label == "Build stone wall");
        Assert.IsTrue(build.Enabled);
        build.OnSelect();

        Assert.AreEqual(gameSession.World.Terrain.GetId(Game.Terrain.BuiltInTerrainIds.StoneWall), gameSession.World.GetStructureAt(tile).TypeId);

        options.Clear();
        adminContextMenuOptions.AddTileOptions(options, tile);
        options.Single(option => option.Label == "Remove wall").OnSelect();

        Assert.IsTrue(gameSession.World.GetStructureAt(tile).IsEmpty);
        Assert.AreEqual(gameSession.World.Terrain.GetId(Game.Terrain.BuiltInTerrainIds.Grass), gameSession.World.GetTerrainAt(tile).TypeId);
    }

    [TestMethod]
    public void BuildStoneWall_OnATileWithABlockingOccupant_IsDisabledWithTheReason()
    {
        var gameSession = BuildSession();
        var tile = new Vector3Int(6, 6, (int)Game.Modules.Core.Components.MapLayer.Ground);
        gameSession.Internals.Factory.Spawn(Game.Blueprints.Races.Goblin.Id, tile.X, tile.Y);
        var adminContextMenuOptions = new AdminContextMenuOptions(TestAdminTools.Create(gameSession), static _ => { });
        List<DropdownOption> options = [];

        adminContextMenuOptions.AddTileOptions(options, tile);

        var build = options.Single(option => option.Label.Text.StartsWith("Build stone wall", StringComparison.Ordinal));
        Assert.IsFalse(build.Enabled);
        Assert.AreEqual("Build stone wall (occupied)", build.Label);
    }

    [TestMethod]
    public void AddEntityOptions_OffersApplyAndGrantLootBox()
    {
        var adminContextMenuOptions = new AdminContextMenuOptions(TestAdminTools.Create(), static _ => { });
        List<DropdownOption> options = [];

        adminContextMenuOptions.AddEntityOptions(options, entityId: 0);

        CollectionAssert.AreEqual(new[] { "Apply", "Grant loot box" }, options.Select(option => option.Label.Text).ToArray());
        Assert.IsTrue(options.All(option => option.Submenu is { Count: > 0 }));
    }

    [TestMethod]
    public void RemoveClass_IsOfferedForAClassThePlayerGained_AndTakesItBack()
    {
        var gameSession = BuildSession();
        var definitions = gameSession.Catalogs.Definitions;
        var feature = new Game.Blueprints.BlueprintDefinition(Guid.NewGuid(), "Test Feature") { ClassFeature = new Game.Blueprints.ClassFeatureFacet() };
        definitions.Register(feature);
        var classId = definitions.Register(new Game.Blueprints.BlueprintDefinition(Guid.NewGuid(), "Test Class") { Class = new Game.Blueprints.ClassFacet(), Includes = [feature.Id] });
        var player = gameSession.Internals.Factory.Spawn(Game.Blueprints.Races.Goblin.Id, 5, 5);
        gameSession.World.PlayerEntityId = player;
        gameSession.Internals.Factory.Apply(player, classId);
        var adminContextMenuOptions = new AdminContextMenuOptions(TestAdminTools.Create(gameSession), static _ => { });
        List<DropdownOption> options = [];
        adminContextMenuOptions.AddEntityOptions(options, player);

        Assert.IsFalse(options.Single(option => option.Label == "Apply").Submenu!.Any(option => option.Label == "Test Feature"), "A feature comes only with its class.");
        var removeTestClass = Assert.ContainsSingle(options.Single(option => option.Label == "Remove class").Submenu!);
        Assert.AreEqual("Test Class", removeTestClass.Label);
        removeTestClass.OnSelect();

        options.Clear();
        adminContextMenuOptions.AddEntityOptions(options, player);
        Assert.IsFalse(options.Any(option => option.Label == "Remove class"));
    }

    [TestMethod]
    public void GrantLootBox_SelectingARarity_GrantsOneBoxToTheEntity()
    {
        var gameSession = BuildSession();
        var entityId = gameSession.EcsContext.EntityManager.CreateEntity();
        var adminContextMenuOptions = new AdminContextMenuOptions(TestAdminTools.Create(gameSession), static _ => { });
        List<DropdownOption> options = [];
        adminContextMenuOptions.AddEntityOptions(options, entityId);

        var grantLootBox = options.Single(option => option.Label == "Grant loot box");
        grantLootBox.Submenu![0].Submenu![0].OnSelect();

        Assert.AreEqual(1, gameSession.EcsContext.ComponentManager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(entityId));
    }

    [TestMethod]
    public void SpawnHere_SelectingABlueprint_SpawnsAnEntity()
    {
        var gameSession = BuildSession();
        var adminContextMenuOptions = new AdminContextMenuOptions(TestAdminTools.Create(gameSession), static _ => { });
        List<DropdownOption> options = [];
        adminContextMenuOptions.AddTileOptions(options, new Vector3Int(5, 5, 0));
        var livingBefore = gameSession.EcsContext.EntityManager.LivingEntityCount;

        options.Single(option => option.Label == "Spawn here").Submenu![0].OnSelect();

        Assert.AreEqual(livingBefore + 1, gameSession.EcsContext.EntityManager.LivingEntityCount);
    }
}
