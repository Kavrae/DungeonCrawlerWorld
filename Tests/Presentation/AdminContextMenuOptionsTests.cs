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
        GameBootstrapper.Build(ValidatedMods.None, new Map(new Vector3Int(20, 20, 3)), TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 50, crawlerNumbers: new UniqueNumberAllocator(1, 1, 24));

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
        StringAssert.StartsWith(options[6].Label.Text, "Finish floor");
        Assert.HasCount(7, options);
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
    public void Apply_GivesAnNpcTwoClasses_ThenDisablesTheRestWithTheReason_AndThePlayerGainsThemAll()
    {
        var gameSession = BuildSession();
        var definitions = gameSession.Catalogs.Definitions;
        string[] names = ["Test Class 1", "Test Class 2", "Test Class 3"];
        foreach (var name in names)
        {
            definitions.Register(new Game.Blueprints.BlueprintDefinition(Guid.NewGuid(), name) { Class = new Game.Blueprints.ClassFacet() });
        }

        var npc = gameSession.Internals.Factory.Spawn(Game.Blueprints.Races.Goblin.Id, 5, 5);
        var player = gameSession.Internals.Factory.Spawn(Game.Blueprints.Races.Goblin.Id, 8, 8);
        gameSession.World.PlayerEntityId = player;
        var adminContextMenuOptions = new AdminContextMenuOptions(TestAdminTools.Create(gameSession), static _ => { });

        ApplyOption(npc, names[0]).OnSelect();
        ApplyOption(npc, names[1]).OnSelect();
        foreach (var name in names)
        {
            ApplyOption(player, name).OnSelect();
        }

        var held = ApplyOption(npc, names[0]);
        Assert.IsFalse(held.Enabled);
        Assert.AreEqual("Test Class 1 (already has it)", held.Label);
        var third = ApplyOption(npc, names[2]);
        Assert.IsFalse(third.Enabled);
        Assert.AreEqual("Test Class 3 (an NPC can have 2 classes)", third.Label);
        Assert.AreEqual("Test Class 1, Test Class 2, Test Class 3", Game.Spawning.EntityHeritage.ClassNamesOf(gameSession.EcsContext.ComponentManager, player, definitions));

        DropdownOption ApplyOption(int entityId, string name)
        {
            List<DropdownOption> options = [];
            adminContextMenuOptions.AddEntityOptions(options, entityId);
            return options.Single(option => option.Label == "Apply").Submenu!.Single(option => option.Label.Text.StartsWith(name, StringComparison.Ordinal));
        }
    }

    [TestMethod]
    public void FinishFloor_OpensThePlayersClassOffers_AndTakingOneClosesIt()
    {
        var gameSession = BuildSession();
        gameSession.Internals.FloorProgress.Enter(1);
        var npc = gameSession.Internals.Factory.Spawn(Game.Blueprints.Races.Goblin.Id, 5, 5);
        var player = gameSession.Internals.Factory.Spawn(Game.Blueprints.Races.Goblin.Id, 8, 8);
        gameSession.World.PlayerEntityId = player;
        var adminContextMenuOptions = new AdminContextMenuOptions(TestAdminTools.Create(gameSession), static _ => { });
        Assert.IsNull(ClassOffersOf(player));

        List<DropdownOption> tileOptions = [];
        adminContextMenuOptions.AddTileOptions(tileOptions, new Vector3Int(1, 1, 0));
        tileOptions.Single(static option => option.Label == "Finish floor 1").OnSelect();

        Assert.IsNull(ClassOffersOf(npc));
        var floorTwo = Assert.ContainsSingle(ClassOffersOf(player)!.Submenu!);
        Assert.AreEqual("Floor 2", floorTwo.Label);
        floorTwo.Submenu![0].OnSelect();

        Assert.IsNull(ClassOffersOf(player));
        Assert.AreEqual(floorTwo.Submenu[0].Label.Text, Game.Spawning.EntityHeritage.ClassNamesOf(gameSession.EcsContext.ComponentManager, player, gameSession.Catalogs.Definitions));

        DropdownOption? ClassOffersOf(int entityId)
        {
            List<DropdownOption> options = [];
            adminContextMenuOptions.AddEntityOptions(options, entityId);
            return options.SingleOrDefault(static option => option.Label == "Class offers");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFirstClass_AppliedOrTakenFromItsOffer_SetsTheSamePath(bool isApplied)
    {
        var gameSession = BuildSession();
        var definitions = gameSession.Catalogs.Definitions;
        var actress = new Game.Blueprints.BlueprintDefinition(Guid.NewGuid(), "Test Actress")
        {
            Class = new Game.Blueprints.ClassFacet { IsStartingClass = true, Advancement = [new(3) { IsForEachFloor = true, OffersStartingClasses = true }] },
        };
        definitions.Register(actress);
        definitions.Register(new Game.Blueprints.BlueprintDefinition(Guid.NewGuid(), "Test Class") { Class = new Game.Blueprints.ClassFacet { IsStartingClass = true } });
        var player = SpawnCrawler(gameSession);
        gameSession.World.PlayerEntityId = player;
        gameSession.Internals.FloorProgress.Enter(1);
        var adminContextMenuOptions = new AdminContextMenuOptions(TestAdminTools.Create(gameSession), static _ => { });

        Assert.IsNull(OptionOf("Class offers"));
        var refused = OptionOf("Apply")!.Submenu!.Single(static option => option.Label.Text.StartsWith("Test Actress", StringComparison.Ordinal));
        Assert.AreEqual("Test Actress (from floor 2)", refused.Label);
        Assert.IsFalse(refused.Enabled);

        gameSession.Internals.FloorProgress.Complete();
        Choose(isApplied ? OptionOf("Apply")!.Submenu! : Assert.ContainsSingle(OptionOf("Class offers")!.Submenu!).Submenu!, "Test Actress");
        Assert.IsNull(OptionOf("Class offers"), "The first class is chosen.");

        gameSession.Internals.FloorProgress.Complete();
        var offer = Assert.ContainsSingle(OptionOf("Class offers")!.Submenu!);
        Assert.AreEqual("Floor 3 only", offer.Label);
        Choose(offer.Submenu!, "Test Class");
        Assert.AreEqual("Test Actress, Test Class", ClassNames());

        gameSession.Internals.FloorProgress.Complete();
        Assert.AreEqual("Test Actress", ClassNames());

        string? ClassNames() => Game.Spawning.EntityHeritage.ClassNamesOf(gameSession.EcsContext.ComponentManager, player, definitions);

        static void Choose(IReadOnlyList<DropdownOption> choices, string name) => choices.Single(choice => choice.Label == name).OnSelect();

        DropdownOption? OptionOf(string label)
        {
            List<DropdownOption> options = [];
            adminContextMenuOptions.AddEntityOptions(options, player);
            return options.SingleOrDefault(option => option.Label == label);
        }
    }

    /// <summary>A goblin spawned as a crawler, as the player is.</summary>
    private static int SpawnCrawler(GameSession gameSession) =>
        gameSession.Internals.Factory.Spawn(Game.Spawning.SpawnRequest.At(gameSession.Catalogs.Definitions.GetId(Game.Blueprints.Races.Goblin.Id), new Vector3Int(8, 8, (int)Game.Modules.Core.Components.MapLayer.Ground)) with { Crawler = true });

    [TestMethod]
    public void ClassOffers_NamesAnOfferThatEndsWithItsFloor()
    {
        var gameSession = BuildSession();
        var actress = new Game.Blueprints.BlueprintDefinition(Guid.NewGuid(), "Test Actress")
        {
            Class = new Game.Blueprints.ClassFacet { IsStartingClass = true, Advancement = [new(3) { IsForEachFloor = true, OffersStartingClasses = true }] },
        };
        var actressId = gameSession.Catalogs.Definitions.Register(actress);
        gameSession.World.PlayerEntityId = gameSession.Internals.Factory.Spawn(Game.Blueprints.Races.Goblin.Id, 8, 8);
        gameSession.Internals.FloorProgress.Enter(3);
        Assert.IsTrue(gameSession.Internals.ClassAdvancement.Take(2, actressId));

        List<DropdownOption> options = [];
        new AdminContextMenuOptions(TestAdminTools.Create(gameSession), static _ => { }).AddEntityOptions(options, gameSession.World.PlayerEntityId);

        var offer = Assert.ContainsSingle(options.Single(static option => option.Label == "Class offers").Submenu!);
        Assert.AreEqual("Floor 3 only", offer.Label);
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
