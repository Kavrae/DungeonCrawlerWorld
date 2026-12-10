using Engine.Content;
using Engine.Math;
using Game;
using Game.Bootstrap;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Auras;
using Game.Modules.Health;
using Game.Modules.StatusEffects;
using Game.Tags;
using Game.Terrain;
using Game.World;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Terrain;

/// <summary>Every terrain is a record of the Terrain table: read through TerrainModule's codec, registered from the content's layers, replaced or disabled by a later layer, and checked for what a cell can do.</summary>
[TestClass]
public sealed class TerrainContentTests
{
    private static readonly AuraDefinition UnheldAura = new(new Guid("8e2f4b61-3c9d-4a07-b5e8-1d6c0f9a2b74"), "Nowhere Glow", Color.Teal);

    private static GameBuildPassResult BuildWith(ContentLayers content) =>
        BuiltInTestModules.Build(new Map(new Vector3Int(40, 40, 3)), sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100, content: content);

    private static ContentLayers WithTerrainLines(params string[] lines) =>
        TestContent.Layers.With(ContentLayer.FromText("Test terrain", ContentLayerKind.Mod, new Dictionary<string, string>
        {
            [GameContent.TerrainFileName] = string.Join('\n', [ContentTable.Header(GameContent.TerrainTable), .. lines]) + "\n",
        }));

    [TestMethod]
    public void TheTerrainTable_ReadsBackWhatItWrites()
    {
        var types = TestContent.Types;
        var failures = new List<ContentFailure>();
        var builtIns = new[] { BuiltInTerrainIds.StoneFloor, BuiltInTerrainIds.Dirt, BuiltInTerrainIds.Grass, BuiltInTerrainIds.Lava, BuiltInTerrainIds.StoneWall, BuiltInTerrainIds.HolyGround }.Select(TestContent.Terrain).ToList();

        var records = ContentTable.Read<TerrainDefinition>(ContentTable.Write(GameContent.TerrainTable, builtIns, types), GameContent.TerrainFileName, GameContent.TerrainTable, types, new AuraReferences(), failures).Records;

        Assert.IsEmpty(failures);
        CollectionAssert.AreEqual(builtIns, records.Select(record => record.Value).ToList());
    }

    [TestMethod]
    public void TheMasterTerrainTable_IsWrittenCanonically_InFileOrder()
    {
        var path = Path.Combine(TestRepository.Root, "DungeonCrawlerWorld", "Content", "Definitions", "Master", GameContent.TerrainFileName);
        var registry = TestContent.TerrainRegistry();
        var records = Enumerable.Range(1, registry.Count).Select(typeId => registry.TryGet((ushort)typeId, out var definition) ? definition : throw new AssertFailedException()).ToList();

        Assert.AreEqual(ContentTable.Write(GameContent.TerrainTable, records.OrderBy(definition => definition.Id, ContentGuid.FileOrder), TestContent.Types), File.ReadAllText(path).ReplaceLineEndings("\n"));
    }

    [TestMethod]
    public void TheBuiltIns_AreRegisteredInTheirTableOrder()
    {
        var registry = TestContent.TerrainRegistry();

        Assert.AreEqual(6, registry.Count);
        CollectionAssert.AreEqual(
            new ushort[] { 1, 2, 3, 4, 5, 6 },
            new[] { BuiltInTerrainIds.StoneFloor, BuiltInTerrainIds.Dirt, BuiltInTerrainIds.Grass, BuiltInTerrainIds.Lava, BuiltInTerrainIds.StoneWall, BuiltInTerrainIds.HolyGround }.Select(registry.GetId).ToArray());
    }

    /// <summary>Lava as its C# definition was: fire damage and Burning on the feet each second, tagged Fire, radiating Lava's aura.</summary>
    [TestMethod]
    public void Lava_HoldsItsContactAndItsAura()
    {
        var lava = TestContent.Terrain(BuiltInTerrainIds.Lava);

        var contact = lava.Effects.SelectMany(effect => effect.Entries).Where(entry => entry.Placement == EffectPlacement.OnEachTarget).ToList();
        Assert.AreEqual(new DirectDamage(GameTags.DamageFire, 10, 10, bodyPart: BodyPartTargeting.GroundContact), contact[0]);
        Assert.AreEqual(new StatusEffectGrant(StatusEffectType.Burning, 8, StatusEffectGrantMode.TopUpTo, BodyPartTargeting.GroundContact), contact[1]);
        Assert.HasCount(2, contact);
        Assert.IsTrue(lava.ContactTags.HasExact(GameTags.DamageFire));
        Assert.AreEqual(GameFrameRate.FramesPerSecond, (int)lava.ContactRepeatEveryFrames!);
        Assert.AreEqual(BuiltInAuraIds.Lava, Assert.ContainsSingle(lava.Auras).Aura.Id);
        Assert.IsTrue(lava.HasContact);
    }

    [TestMethod]
    public void AModReplacingATerrainByGuid_IsWhatTheBuildRegisters()
    {
        var magma = TestContent.Terrain(BuiltInTerrainIds.Lava) with { Name = "Magma" };

        var build = BuildWith(WithTerrainLines(ContentTable.WriteLine(magma, TestContent.Types)));

        Assert.IsTrue(build.Context.Terrain.TryGet(BuiltInTerrainIds.Lava, out var registered));
        Assert.AreEqual("Magma", registered.Name);
        Assert.AreEqual(6, build.Context.Terrain.Count);
    }

    /// <summary>A disabled terrain's Guid resolves to its replacement, so code and content naming lava -- world generation, Ring of Lava -- lay dirt.</summary>
    [TestMethod]
    public void AModDisablingATerrain_ResolvesItsGuidToTheReplacement()
    {
        var build = BuildWith(WithTerrainLines(ContentTable.WriteDisabled(TestContent.Terrain(BuiltInTerrainIds.Lava), BuiltInTerrainIds.Dirt, TestContent.Types)));
        var terrain = build.Context.Terrain;

        Assert.AreEqual(terrain.GetId(BuiltInTerrainIds.Dirt), terrain.GetId(BuiltInTerrainIds.Lava));
        Assert.AreEqual(5, terrain.Count);
    }

    [TestMethod]
    public void ATerrainNamingAnAuraNoLayerHolds_FailsTheBuild_AtItsFileAndLine()
    {
        var line = ContentTable.WriteLine(TestTerrain.Define("test:nowhere", "Nowhere", Aura: new AuraSourceGrant(UnheldAura, 4, 2)), TestContent.Types);

        var exception = Assert.Throws<Exception>(() => BuildWith(WithTerrainLines(line)));

        Assert.Contains($"{GameContent.TerrainFileName}:2", exception.Message);
        Assert.Contains(ContentGuid.Format(UnheldAura.Id), exception.Message);
    }

    [TestMethod]
    public void TheBuiltIns_PassTheContentCheck()
    {
        foreach (var terrainId in new[] { BuiltInTerrainIds.StoneFloor, BuiltInTerrainIds.Dirt, BuiltInTerrainIds.Grass, BuiltInTerrainIds.Lava, BuiltInTerrainIds.StoneWall, BuiltInTerrainIds.HolyGround })
        {
            Assert.IsEmpty(TerrainContentValidation.ProblemsOf(TestContent.Terrain(terrainId)));
        }
    }

    [TestMethod]
    public void ATerrainHoldingATerrainChange_Fails()
    {
        var problem = Assert.ContainsSingle(TerrainContentValidation.ProblemsOf(TestTerrain.Define("test:spreading", "Spreading") with
        {
            Effects = [new Effect([new TerrainChange(BuiltInTerrainIds.Lava)])],
        }));

        Assert.Contains("Terrain 'Spreading' holds a TerrainChange", problem);
    }

    [TestMethod]
    public void ATerrainRadiatingAnAuraForASetTime_Fails()
    {
        var problem = Assert.ContainsSingle(TerrainContentValidation.ProblemsOf(TestTerrain.Define("test:fading", "Fading", Aura: new AuraSourceGrant(TestContent.Aura(BuiltInAuraIds.TorchLight), 4, 2, DurationFrames: 60))));

        Assert.Contains("for a set time", problem);
    }

    [TestMethod]
    public void ATerrainRadiatingOneAuraTwice_Fails()
    {
        var torch = TestContent.Aura(BuiltInAuraIds.TorchLight);

        var problem = Assert.ContainsSingle(TerrainContentValidation.ProblemsOf(TestTerrain.Define("test:doubled", "Doubled") with
        {
            Effects = [new Effect([new AuraSourceGrant(torch, 4, 2)]), new Effect([new AuraSourceGrant(torch, 6, 3)])],
        }));

        Assert.Contains($"radiates aura '{torch.Name}' twice", problem);
    }

    [TestMethod]
    public void ABuildWhoseTerrainHoldsATerrainChange_Throws()
    {
        var line = ContentTable.WriteLine(TestTerrain.Define("test:spreading", "Spreading") with { Effects = [new Effect([new TerrainChange(BuiltInTerrainIds.Lava)])] }, TestContent.Types);

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => BuildWith(WithTerrainLines(line)));

        Assert.Contains("Terrain 'Spreading' holds a TerrainChange", exception.Message);
    }

    /// <summary>Resolves the built-in auras a terrain record names, as the content does when it reads the table.</summary>
    private sealed class AuraReferences : IContentReferences
    {
        public bool TryResolve<T>(Guid id, out T value)
            where T : class
        {
            value = (TestContent.Auras.FirstOrDefault(aura => aura.Id == id) as T)!;
            return value is not null;
        }
    }
}
