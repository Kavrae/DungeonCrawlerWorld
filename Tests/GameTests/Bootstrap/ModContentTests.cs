using Engine.Content;
using Engine.Math;
using Engine.Modules;
using Game.Bootstrap;
using Game.Content;
using Game.Modules;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.World;

namespace Tests.GameTests.Bootstrap;

/// <summary>Mods with content: each folder in the mods directory is one mod -- its DLLs and its Definitions folder, a Mod content layer -- kept or dropped as a whole.</summary>
[TestClass]
public sealed class ModContentTests
{
    private static readonly Guid ExampleTonicId = new("e6f2a017-4b3d-4a1e-9c72-000000000101");

    private string _modsDirectory = null!;

    [TestInitialize]
    public void CreateDirectory() => _modsDirectory = Directory.CreateTempSubdirectory().FullName;

    /// <summary>A loaded mod's DLL stays locked for the rest of the run (TestDirectory.TryDelete), so the folder may be left behind.</summary>
    [TestCleanup]
    public void DeleteDirectory()
    {
        try
        {
            Directory.Delete(_modsDirectory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The whole of projectName's build output folder, or one folder inside it, copied into the mods directory as the mod modName.</summary>
    private void CopyModFolder(string projectName, string modName, string? outputSubfolder = null)
    {
        var output = Path.GetDirectoryName(GameBootstrapperTests.FindAssemblyPath(projectName))!;
        var source = outputSubfolder is null ? output : Path.Combine(output, outputSubfolder);
        var target = Path.Combine(_modsDirectory, modName);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }

    private GameSession BuildWithMods(ValidatedMods validated) =>
        GameBootstrapper.Build(validated, new Map(new Vector3Int(5, 5, 1)), TestContent.Layers, sessionSeed: 0, initialEntityCapacity: 100, initialComponentCapacity: 50);

    [TestMethod]
    public void AModFolder_IsOneMod_ItsModulesAndItsDefinitionsTogether_AndALooseDllsModulesAreEachTheirOwn()
    {
        CopyModFolder("Mods.ExampleMod", "ExampleMod");
        GameBootstrapperTests.CopyModTo(_modsDirectory, "Mods.TestFixtures");

        var loaded = ModuleLoader.LoadMods<GameModuleContext>(_modsDirectory);

        var example = loaded.Packages.Single(package => package.Name == "ExampleMod");
        Assert.AreEqual("ExampleModule", Assert.ContainsSingle(example.Modules).ModuleType.Name);
        Assert.AreEqual("Mod ExampleMod", example.Content!.Name);
        Assert.AreEqual(ContentLayerKind.Mod, example.Content.Kind);
        Assert.IsTrue(loaded.Packages.Where(package => package.Name != "ExampleMod").All(package => package.Modules.Count == 1 && package.Content is null));
    }

    [TestMethod]
    public void InstalledMods_AreEachFolderWithADllOrDefinitions_AndEachLooseDll()
    {
        CopyModFolder("Mods.ExampleMod", "ExampleMod");
        GameBootstrapperTests.CopyModTo(_modsDirectory, "Mods.TestFixtures");
        Directory.CreateDirectory(Path.Combine(_modsDirectory, "ContentOnly", ModuleLoader.DefinitionsDirectoryName));
        Directory.CreateDirectory(Path.Combine(_modsDirectory, "NotAMod"));
        File.WriteAllText(Path.Combine(_modsDirectory, "readme.txt"), "text");

        CollectionAssert.AreEqual(new[] { "ContentOnly", "ExampleMod", "Mods.TestFixtures.dll" }, ModuleLoader.InstalledMods(_modsDirectory).ToArray());
        Assert.IsEmpty(ModuleLoader.InstalledMods(Path.Combine(_modsDirectory, "NoSuchFolder")));
    }

    [TestMethod]
    public void AModThatIsOff_IsNeverLoaded_AFolderOrALooseDll()
    {
        CopyModFolder("Mods.ExampleMod", "SwitchedOffMod");
        CopyModFolder("Mods.ExampleMod", "ExampleMod");
        var looseDll = Path.Combine(_modsDirectory, "SwitchedOffLoose.dll");
        File.Copy(GameBootstrapperTests.FindAssemblyPath("Mods.TestFixtures"), looseDll);
        File.WriteAllText(Path.Combine(_modsDirectory, "SwitchedOffMod", "settings.json"), "{ not json");

        var validated = ModValidation.Validate(_modsDirectory, TestContent.Layers, [], modsToLoad: new HashSet<string> { "ExampleMod" });

        Assert.IsEmpty(validated.Failures);
        Assert.ContainsSingle(validated.Mods);
        Assert.AreEqual("Mod ExampleMod", Assert.ContainsSingle(validated.ContentLayers).Name);
        Assert.IsEmpty(validated.SettingsSources);
        Assert.IsFalse(System.Runtime.Loader.AssemblyLoadContext.All.Any(static context => context.Name is "SwitchedOffMod" or "SwitchedOffLoose"));
    }

    [TestMethod]
    public void ALooseDllThatIsOn_IsLoadedAlone()
    {
        CopyModFolder("Mods.ExampleMod", "ExampleMod");
        GameBootstrapperTests.CopyModTo(_modsDirectory, "Mods.TestFixtures");

        var loaded = ModuleLoader.LoadMods<GameModuleContext>(_modsDirectory, new HashSet<string> { "Mods.TestFixtures.dll" });

        Assert.IsNotEmpty(loaded.Packages);
        Assert.IsFalse(loaded.Packages.Any(static package => package.Name == "ExampleMod"));
    }

    [TestMethod]
    public void AModsContent_AddsAndReplacesRecords_AndEachKnowsItCameFromTheMod()
    {
        CopyModFolder("Mods.ExampleMod", "ExampleMod");

        var validated = ModValidation.Validate(_modsDirectory, TestContent.Layers, []);
        var session = BuildWithMods(validated);

        Assert.IsEmpty(validated.Failures);
        Assert.AreEqual("Mod ExampleMod", Assert.ContainsSingle(validated.ContentLayers).Name);
        var items = session.Catalogs.ItemCatalog;
        Assert.AreEqual("Example Tonic", items.Get(ExampleTonicId).Name);
        Assert.AreEqual(0.75f, ((Game.Effects.Entries.DirectHeal)items.Get(BuiltInItemIds.HealthPotion).Effects[0].Entries[0]).PercentOfMaxHealth);
        Assert.IsTrue(session.Content.TryGetLocation(GameContent.ItemsTable, BuiltInItemIds.HealthPotion, out var location));
        Assert.AreEqual("Mod ExampleMod", location.Layer.Name);
        Assert.Contains(ExampleTonicId, items.Summaries.Select(summary => summary.Id));
    }

    [TestMethod]
    public void AModsActions_AddASpellAndADodge_ReplaceHeal_AndAMasterScrollCastsTheModsHeal()
    {
        CopyModFolder("Mods.ExampleMod", "ExampleMod");

        var validated = ModValidation.Validate(_modsDirectory, TestContent.Layers, []);
        var session = BuildWithMods(validated);

        Assert.IsEmpty(validated.Failures);
        var actions = session.Catalogs.ActionCatalog;
        var spark = actions.Get(ExampleSparkId);
        Assert.AreEqual("Example Spark", spark.Name);
        Assert.IsTrue(Game.Modules.Actions.Dodges.IsDodge(actions.Get(ExampleLongStepId)), "A dodge under its own Guid.");
        var heal = actions.Get(Game.Modules.Actions.BuiltInActionIds.Heal);
        Assert.AreEqual(0.25f, ((Game.Effects.Entries.DirectHeal)heal.Effects[0].Entries[0]).PercentOfMaxHealth);
        Assert.IsTrue(session.Content.TryGetLocation(GameContent.ActionsTable, Game.Modules.Actions.BuiltInActionIds.Heal, out var location));
        Assert.AreEqual("Mod ExampleMod", location.Layer.Name);

        var items = session.Catalogs.ItemCatalog;
        Assert.AreSame(heal, ((Game.Modules.Actions.Activators.ScrollActivator)items.Get(BuiltInItemIds.ScrollOfHealing).Activator!).Spell, "Master's Scroll of Healing casts the Heal the game loads: the mod's.");
        Assert.AreSame(spark, ((Game.Modules.Actions.Activators.ScrollActivator)items.Get(ScrollOfExampleSparkId).Activator!).Spell);
    }

    private static readonly Guid ExampleSparkId = new("ebe307c4-8130-4405-aab0-56c94f8d1a48");
    private static readonly Guid ExampleLongStepId = new("e1d469ef-58da-40d3-bb7f-7474af2064ef");
    private static readonly Guid ScrollOfExampleSparkId = new("4821d424-9673-4d90-a6fe-2c056c3a11f9");
    private static readonly Guid ExampleChillId = new("e8b8760d-d991-4ace-b99d-d0870c06eeb0");
    private static readonly Guid ExampleChillStoneId = new("f8ac2436-f316-4052-bfdd-6d5ea356f718");

    [TestMethod]
    public void AModsAuras_ReplaceLanternsLight_EverywhereItIsGranted_AndAModItemGrantsTheModsOwnAura()
    {
        CopyModFolder("Mods.ExampleMod", "ExampleMod");

        var validated = ModValidation.Validate(_modsDirectory, TestContent.Layers, []);
        var session = BuildWithMods(validated);

        Assert.IsEmpty(validated.Failures);
        var lanternGrant = session.Catalogs.ActionCatalog.Get(Game.Modules.Actions.BuiltInActionIds.Lantern).Effects.SelectMany(static effect => effect.Entries).OfType<Game.Modules.Auras.AuraSourceGrant>().Single();
        Assert.AreEqual(new Microsoft.Xna.Framework.Color(0x40, 0xE0, 0x60), lanternGrant.Aura.GlowColor, "Master's Lantern action lights the mod's green.");
        Assert.IsTrue(session.Content.TryGetLocation(GameContent.AurasTable, Game.Modules.Auras.BuiltInAuraIds.Lantern, out var location));
        Assert.AreEqual("Mod ExampleMod", location.Layer.Name);

        var stoneGrant = session.Catalogs.ItemCatalog.Get(ExampleChillStoneId).Effects.SelectMany(static effect => effect.Entries).OfType<Game.Modules.Auras.AuraSourceGrant>().Single();
        Assert.AreEqual(ExampleChillId, stoneGrant.Aura.Id);
        Assert.AreEqual("Example Chill", stoneGrant.Aura.Name);
        Assert.IsTrue(session.Catalogs.Auras.TryGetId(ExampleChillId, out _), "The mod's aura is registered as its item names it.");
    }

    [TestMethod]
    public void AModWhoseRecordFails_IsDropped_NamingItsLayerFileAndLine_AndTheGameStillBuilds()
    {
        CopyModFolder("Mods.TestFixtures", "BrokenContentMod", "BrokenContentMod");

        var validated = ModValidation.Validate(_modsDirectory, TestContent.Layers, []);
        var session = BuildWithMods(validated);

        var failure = Assert.ContainsSingle(validated.Failures);
        StringAssert.EndsWith(failure.Source, "BrokenContentMod");
        StringAssert.Contains(failure.Exception.Message, "[Mod BrokenContentMod] Items.jsonl:2");
        Assert.IsEmpty(validated.ContentLayers);
        Assert.IsFalse(session.Content.Layers.Layers.Any(layer => layer.Kind == ContentLayerKind.Mod));
    }

    [TestMethod]
    public void TheRedirectsTable_IsReadAcrossLayers_AndKept()
    {
        var removed = Guid.NewGuid();
        var mod = ContentLayer.FromText("Mod Redirecting", ContentLayerKind.Mod, new Dictionary<string, string>
        {
            [GameContent.RedirectsFileName] = ContentTable.Header(GameContent.RedirectsTable) + "\n" +
                $"{{\"id\":\"{ContentGuid.Format(removed)}\",\"to\":\"{ContentGuid.Format(BuiltInItemIds.HealthPotion)}\",\"tb\":\"{GameContent.ItemsTable}\"}}\n",
        });

        var content = GameContent.Load(TestContent.Layers.With(mod), Engine.Bootstrap.EcsBuilder.Declare(GameBootstrapper.BuiltInModules()).ContentTypes);

        Assert.IsEmpty(content.Failures);
        Assert.AreEqual(new ContentRedirect(removed, BuiltInItemIds.HealthPotion, GameContent.ItemsTable), Assert.ContainsSingle(content.Redirects));
    }

    [TestMethod]
    public void AModsArea_IsPlacedBesideTheStartingArea_AndKnowsItCameFromTheMod()
    {
        CopyModFolder("Mods.ExampleMod", "ExampleMod");
        var validated = ModValidation.Validate(_modsDirectory, TestContent.Layers, []);
        var pass = GameBuildPass.Run(GameBootstrapper.BuiltInModules(), validated.Mods, new Map(new Engine.Tiles.MapBounds(0, 0, 80, 40, 3)), ValidatedLayers(validated), sessionSeed: 1, [], initialEntityCapacity: 5000, initialComponentCapacity: 5000, new UniqueNumberAllocator(1, 1, 24));
        var context = pass.Context;
        var builder = new Game.TestMapBuilder(pass.EcsContext.EntityManager, pass.Factory, context.Terrain, context.Auras, context.Definitions, context.Areas, context.UniqueEntities);

        var plan = builder.Plan(pass.World.Map, new NeighborhoodRecord(0, 0, seed: 42), populationSeed: 7);

        Assert.IsEmpty(validated.Failures);
        Assert.IsEmpty(context.ContentFailures);
        var chest = context.Definitions.GetId(Game.Blueprints.Objects.TreasureChest.Id);
        Assert.IsTrue(plan.Areas.Spawns.Any(spawn => spawn.Request.BlueprintId == chest && spawn.Request.X == 41 && spawn.Request.Y == 13), "Example room's chest, at its offset (36, 10) plus (5, 3).");
        Assert.IsTrue(context.Content.TryGetLocation(GameContent.AreasTable, ExampleRoomId, out var location));
        Assert.AreEqual("Mod ExampleMod", location.Layer.Name);
    }

    [TestMethod]
    public void AModsTerrain_IsLaidByItsArea_AndKnowsItCameFromTheMod()
    {
        CopyModFolder("Mods.ExampleMod", "ExampleMod");
        var validated = ModValidation.Validate(_modsDirectory, TestContent.Layers, []);
        var pass = GameBuildPass.Run(GameBootstrapper.BuiltInModules(), validated.Mods, new Map(new Engine.Tiles.MapBounds(0, 0, 80, 40, 3)), ValidatedLayers(validated), sessionSeed: 1, [], initialEntityCapacity: 5000, initialComponentCapacity: 5000, new UniqueNumberAllocator(1, 1, 24));
        var context = pass.Context;
        var builder = new Game.TestMapBuilder(pass.EcsContext.EntityManager, pass.Factory, context.Terrain, context.Auras, context.Definitions, context.Areas, context.UniqueEntities);

        var plan = builder.Plan(pass.World.Map, new NeighborhoodRecord(0, 0, seed: 42), populationSeed: 7);

        Assert.IsEmpty(validated.Failures);
        Assert.IsTrue(context.Terrain.TryGet(MossId, out var moss));
        Assert.AreEqual("Moss", moss.Name);
        Assert.IsTrue(moss.HasContact);
        Assert.AreEqual(context.Terrain.GetId(MossId), plan.Layout.GetTerrain(37, 11, TerrainLayer.Ground).TypeId, "Example room's moss at its offset (36, 10) plus (1, 1).");
        Assert.AreNotEqual(context.Terrain.GetId(MossId), plan.Layout.GetTerrain(39, 11, TerrainLayer.Ground).TypeId, "(3, 1) of the room is plain floor.");
        Assert.IsTrue(context.Content.TryGetLocation(GameContent.TerrainTable, MossId, out var location));
        Assert.AreEqual("Mod ExampleMod", location.Layer.Name);
    }

    [TestMethod]
    public void AModWhoseAreaHasAnUndefinedSymbol_IsDropped_NamingItsFileRowAndColumn()
    {
        CopyModFolder("Mods.TestFixtures", "BrokenAreaMod", "BrokenAreaMod");

        var validated = ModValidation.Validate(_modsDirectory, TestContent.Layers, []);

        var failure = Assert.ContainsSingle(validated.Failures);
        StringAssert.Contains(failure.Exception.Message, "[Mod BrokenAreaMod] Areas/broken-area.json:14:9");
        StringAssert.Contains(failure.Exception.Message, "Symbol 'q'");
        Assert.IsEmpty(validated.ContentLayers);
    }

    [TestMethod]
    public void AModsPlacementOverTheStartingArea_IsRefused_AndTheStartingAreaKeepsItsPlace()
    {
        var definitions = Path.Combine(Path.GetDirectoryName(GameBootstrapperTests.FindAssemblyPath("Mods.ExampleMod"))!, "Definitions");
        var mod = ContentLayer.FromText("Mod Overlapping", ContentLayerKind.Mod, new Dictionary<string, string>
        {
            [$"{GameContent.AreasDirectoryName}/example-room.json"] = File.ReadAllText(Path.Combine(definitions, "Areas", "example-room.json")),
            [GameContent.TerrainFileName] = File.ReadAllText(Path.Combine(definitions, GameContent.TerrainFileName)),
            [GameContent.AreaPlacementsFileName] = ContentTable.Header(GameContent.AreaPlacementsTable) + "\n" +
                $"{{\"id\":\"{ContentGuid.Format(ExampleRoomPlacementId)}\",\"ar\":\"{ContentGuid.Format(ExampleRoomId)}\"}}\n",
        });

        var pass = GameBuildPass.Run(GameBootstrapper.BuiltInModules(), [], new Map(new Engine.Tiles.MapBounds(0, 0, 80, 40, 3)), TestContent.Layers.With(mod), sessionSeed: 1, [], initialEntityCapacity: 5000, initialComponentCapacity: 5000, new UniqueNumberAllocator(1, 1, 24));
        var areas = pass.Context.Areas;

        var refusal = Assert.ContainsSingle(pass.Context.ContentFailures);
        Assert.AreEqual("Mod Overlapping", refusal.Layer);
        StringAssert.Contains(refusal.Reason, "is refused: it overlaps 'Starting area'");
        Assert.IsFalse(areas.Placements.TryGet(ExampleRoomPlacementId, out _));
        Assert.ContainsSingle(areas.Placements.Definitions);
    }

    [TestMethod]
    public void ThePlayersFolders_AreUnderLocalAppData_AndNoModsFolderLoadsNone()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var folders = PlayerFolders.Default;
        Assert.AreEqual(Path.Combine(localAppData, "DungeonCrawlerWorld", "Mods"), folders.Mods);
        Assert.AreEqual(Path.Combine(localAppData, "DungeonCrawlerWorld", "Characters"), folders.Characters);

        var validated = ModValidation.Validate(modsDirectory: null, TestContent.Layers, []);

        Assert.IsEmpty(validated.Mods);
        Assert.IsEmpty(validated.Failures);
        Assert.IsEmpty(validated.ContentLayers);
    }

    [TestMethod]
    public void AModFolderWithADllThatFailsToLoad_IsLeftOutWhole_ItsContentWithIt()
    {
        CopyModFolder("Mods.ExampleMod", "ExampleMod");
        File.WriteAllBytes(Path.Combine(_modsDirectory, "ExampleMod", "Broken.dll"), [0x4D, 0x5A, 0x00, 0x01]);

        var loaded = ModuleLoader.LoadMods<GameModuleContext>(_modsDirectory);

        Assert.IsEmpty(loaded.Packages);
        Assert.IsTrue(loaded.Failures.Any(failure => failure.Source.EndsWith("Broken.dll", StringComparison.Ordinal)));
        Assert.IsTrue(loaded.Failures.Any(failure => failure.Source == Path.Combine(_modsDirectory, "ExampleMod")));
    }

    private static readonly Guid ExampleRoomId = new("e6f2a017-4b3d-4a1e-9c72-000000000202");
    private static readonly Guid ExampleRoomPlacementId = new("e6f2a017-4b3d-4a1e-9c72-000000000203");
    private static readonly Guid MossId = new("64957a57-47b7-43b8-bc9b-fa55693e2a7e");

    private static ContentLayers ValidatedLayers(ValidatedMods validated)
    {
        var layers = TestContent.Layers;
        foreach (var layer in validated.ContentLayers)
        {
            layers = layers.With(layer);
        }

        return layers;
    }
}
