using Engine.Content;
using Engine.Math;
using Game.Blueprints.Objects;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Modules.Core.Components;
using Game.Spawning;
using Game.Terrain;
using Game.World;

namespace Tests.GameTests.Modules.Auras;

/// <summary>A disabled aura's replacement is what everything holding its Guid radiates: terrain and blueprints, which name auras by Guid in code, as well as content.</summary>
[TestClass]
public sealed class AuraReplacementTests
{
    private static readonly Vector3Int ShrinePosition = new(10, 10, (int)MapLayer.Ground);

    private static GameBuildPassResult BuildWithDisabled(params (Guid Disabled, Guid Replacement)[] replacements)
    {
        var lines = replacements.Select(replacement => ContentTable.WriteDisabled(TestContent.Aura(replacement.Disabled), replacement.Replacement, TestContent.Types));
        var mod = ContentLayer.FromText("Test replacements", ContentLayerKind.Mod, new Dictionary<string, string>
        {
            [GameContent.AurasFileName] = string.Join('\n', [ContentTable.Header(GameContent.AurasTable), .. lines]) + "\n",
        });
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(40, 40, 3)), sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100, content: TestContent.Layers.With(mod));
        build.Context.ProcessingTierResolver.SetReferencePosition(ShrinePosition);
        return build;
    }

    [TestMethod]
    public void Lava_DisabledWithAReplacement_RadiatesTheReplacement()
    {
        var build = BuildWithDisabled((BuiltInAuraIds.Lava, BuiltInAuraIds.HolyGround));
        var terrain = build.Context.Terrain;

        var aura = Assert.ContainsSingle(TerrainAuraSources.AurasOf(terrain, build.Context.Auras, terrain.GetId(BuiltInTerrainIds.Lava)));
        Assert.AreEqual(build.Context.Auras.GetId(BuiltInAuraIds.HolyGround), aura.AuraId);
    }

    [TestMethod]
    public void AShrinesAura_DisabledWithAReplacement_IsTheReplacementOnTheShrine()
    {
        var build = BuildWithDisabled((BuiltInAuraIds.HealingShrine, BuiltInAuraIds.ToxicIdolPoison));

        var shrineId = build.Factory.Spawn(SpawnRequest.At(build.Context.Definitions.GetId(HealingShrine.Id), ShrinePosition) with { Seed = 1 });

        var sources = build.EcsContext.ComponentManager.GetMultiPool<AuraSourceComponent>();
        var source = sources.GetReadonlyByDenseIndex(sources.GetFirstDenseIndex(shrineId));
        Assert.AreEqual(build.Context.Auras.GetId(BuiltInAuraIds.ToxicIdolPoison), source.AuraId);
        Assert.AreEqual(BuiltInAuraIds.ToxicIdolPoison, build.Context.Auras.Get(source.AuraId).Id);
    }

    [TestMethod]
    public void ADisabledAura_IsNeverRegistered_ItsGuidNamesTheReplacementsId()
    {
        var build = BuildWithDisabled((BuiltInAuraIds.Lava, BuiltInAuraIds.HolyGround));
        var auras = build.Context.Auras;

        Assert.IsTrue(auras.TryGetId(BuiltInAuraIds.Lava, out var lavaId));
        Assert.AreEqual(auras.GetId(BuiltInAuraIds.HolyGround), lavaId);
        Assert.IsFalse(Enumerable.Range(0, auras.Count).Any(id => auras.Get((byte)id).Id == BuiltInAuraIds.Lava));
    }
}
