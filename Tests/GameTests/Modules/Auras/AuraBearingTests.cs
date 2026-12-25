using Engine.Events;
using Engine.Math;
using Game.Effects;
using Game.Modules.Auras;
using Game.Modules.Immunity;
using Game.Views;
using Game.World;

namespace Tests.GameTests.Modules.Auras;

/// <summary>What each built-in aura means to the player (AuraView.BearingOnPlayer).</summary>
[TestClass]
public sealed class AuraBearingTests
{
    private const int NoPlayerEntityId = -1;

    private static readonly Dictionary<Guid, EffectBearing?> Expected = new()
    {
        [BuiltInAuraIds.Lava] = EffectBearing.Harmful,
        [BuiltInAuraIds.ToxicIdolPoison] = EffectBearing.Harmful,
        [BuiltInAuraIds.ToxicAura] = EffectBearing.Harmful,
        [BuiltInAuraIds.AntiMagic] = EffectBearing.Harmful,
        [BuiltInAuraIds.AntiLiteracy] = EffectBearing.Harmful,
        [BuiltInAuraIds.HealingShrine] = EffectBearing.Beneficial,
        [BuiltInAuraIds.HolyGround] = EffectBearing.Beneficial,
        [BuiltInAuraIds.DreadAura] = EffectBearing.Neutral,
        [BuiltInAuraIds.TorchLight] = null,
        [BuiltInAuraIds.Lantern] = null,
        [BuiltInAuraIds.CrawlersLight] = null,
        [BuiltInAuraIds.RadiantSteady] = null,
        [BuiltInAuraIds.RadiantFading] = null,
    };

    private static (AuraCatalog Auras, AuraView View) BuildView()
    {
        var auras = new AuraCatalog();
        foreach (var aura in TestContent.Auras)
        {
            auras.Register(aura);
        }

        var world = TestWorlds.Create(new Map(new Vector3Int(8, 8, 1)));
        var field = new AuraField(world, world, new Game.Terrain.TerrainRegistry(), auras, new EventBus());
        return (auras, TestAuraViews.Over(field, auras));
    }

    [TestMethod]
    public void EveryBuiltInAura_HasItsMeaning()
    {
        var (auras, view) = BuildView();

        foreach (var aura in TestContent.Auras)
        {
            Assert.IsTrue(Expected.TryGetValue(aura.Id, out var expected), $"'{aura.Name}' has no expected meaning here.");
            Assert.AreEqual(expected, view.BearingOnPlayer(auras.GetId(aura.Id)), aura.Name);
        }
    }

    [TestMethod]
    [DataRow(NoPlayerEntityId, EffectBearing.Harmful)]
    [DataRow(5, EffectBearing.Neutral)]
    public void OnlyThePlayersOwnImmunity_Counts_AndAskingAnnouncesNothing(int playerEntityId, EffectBearing expected)
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(8, 8, 3)));
        TestImmunities.GrantPermanent(build.EcsContext.ComponentManager, 5, BuiltInImmunityIds.Fire);
        build.World.PlayerEntityId = playerEntityId;
        var blocked = 0;
        build.EcsContext.EventBus.Subscribe<ImmunityBlockedEvent>(_ => blocked++);
        var view = TestAuraViews.Of(build.Context);

        Assert.AreEqual(expected, view.BearingOnPlayer(build.Context.Auras.GetId(BuiltInAuraIds.Lava)));
        Assert.AreEqual(0, blocked);
    }
}
