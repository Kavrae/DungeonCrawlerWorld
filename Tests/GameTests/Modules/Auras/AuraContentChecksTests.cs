using Engine.Math;
using Game.Bootstrap;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Game.Terrain;
using Game.World;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Auras;

/// <summary>The per-record and whole-build checks of an aura: entries its tick can place, and one definition per Guid against what the checker holds.</summary>
[TestClass]
public sealed class AuraContentChecksTests
{
    private static readonly Guid HolderAuraGuid = new("00000000-0000-0000-0000-0000000000e1");

    private static GameModuleContext Context() => BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 1))).Context;

    private static ContentChecks ChecksOf(GameModuleContext context) =>
        new(context.GameplayTags, context.ContentTypes.TextColorNames, context.Auras, context.Terrain, context.StatusEffectAppliers, context.Immunities);

    private static AuraDefinition AuraHolding(IEffectEntry entry) => new(HolderAuraGuid, "Odd Aura", Color.Green, [new Effect([entry])]);

    [TestMethod]
    public void EveryMasterAura_PassesItsChecks()
    {
        var checks = ChecksOf(Context());

        foreach (var aura in TestContent.Auras)
        {
            Assert.IsEmpty(checks.ProblemsOf(aura), aura.Name);
        }
    }

    [TestMethod]
    public void AnAuraHoldingAnAuraSourceGrant_FailsAtItsEffectsEachTick()
    {
        var grant = new AuraSourceGrant(TestContent.Aura(BuiltInAuraIds.TorchLight), Power: 4, Size: 2);

        var problem = Assert.ContainsSingle(ChecksOf(Context()).ProblemsOf(AuraHolding(grant)));

        Assert.Contains("Aura 'Odd Aura' holds a AuraSourceGrant in its effects each tick, placed once per activation", problem);
    }

    [TestMethod]
    public void AnAuraHoldingATerrainChange_FailsPlacedOnEachTile()
    {
        var problem = Assert.ContainsSingle(ChecksOf(Context()).ProblemsOf(AuraHolding(new TerrainChange(BuiltInTerrainIds.Lava))));

        Assert.Contains("TerrainChange in its effects each tick, placed on each tile", problem);
    }

    [TestMethod]
    public void ABuildWhoseTerrainRadiatesAnAuraHoldingAnAuraSourceGrant_Throws()
    {
        var aura = AuraHolding(new AuraSourceGrant(TestContent.Aura(BuiltInAuraIds.TorchLight), Power: 4, Size: 2));

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => GameBuildPass.BuildModules(
            GameBootstrapper.BuiltInModules(), [], GameBuildPass.CreatePlaceholderMap(),
            TestContent.WithContent([aura], [TestTerrain.Define("test:bog", "Bog", "", "~", default, Aura: new AuraSourceGrant(aura, 4, 2))]), sessionSeed: 0, [], initialEntityCapacity: 10, initialComponentCapacity: 10));

        Assert.Contains("Aura 'Odd Aura' holds a AuraSourceGrant", exception.Message);
    }

    [TestMethod]
    public void ARecordNamingAnotherDefinitionOfARegisteredGuid_FailsAgainstTheCatalog_AndPassesAgainstAHolderOfThatDefinition()
    {
        var context = Context();
        var edited = TestContent.Aura(BuiltInAuraIds.ToxicIdolPoison) with { Falloff = Engine.Tiles.AuraFalloff.None };
        var idol = TestContent.Item(BuiltInItemIds.ToxicIdol);
        var idolNamingTheEdit = idol with { Effects = [new Effect([new AuraSourceGrant(edited, Power: 16, Size: 4)])] };

        Assert.IsTrue(ChecksOf(context).ProblemsOf(idolNamingTheEdit).Any(problem => problem.Contains("already holds another definition", StringComparison.Ordinal)));
        Assert.IsEmpty(ChecksOf(context).ResolvingAurasThrough(guid => guid == edited.Id ? edited : null).ProblemsOf(idolNamingTheEdit));
    }
}
