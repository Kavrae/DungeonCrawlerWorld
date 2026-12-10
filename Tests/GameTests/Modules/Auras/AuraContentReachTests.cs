using Game.Blueprints.Objects;
using Game.Effects;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Game.Terrain;

namespace Tests.GameTests.Modules.Auras;

/// <summary>The built-in auras kept their numbers when strength split into power and size: each one's old strength is its power, and its old reach (log2 of the strength) is its size.</summary>
[TestClass]
public sealed class AuraContentReachTests
{
    private static AuraSourceGrant OnlyAuraGrant(IReadOnlyList<Effect> effects) => effects.SelectMany(effect => effect.Entries).OfType<AuraSourceGrant>().Single();

    [TestMethod]
    public void Lava_PowerEightSizeThree()
    {
        var grant = OnlyAuraGrant(TestContent.Terrain(BuiltInTerrainIds.Lava).Effects);
        Assert.AreEqual((BuiltInAuraIds.Lava, (ushort)8, (byte)3), (grant.Aura.Id, grant.Power, grant.Size));
    }

    [TestMethod]
    public void HolyGround_PowerEightSizeThree()
    {
        var grant = OnlyAuraGrant(TestContent.Terrain(BuiltInTerrainIds.HolyGround).Effects);
        Assert.AreEqual((BuiltInAuraIds.HolyGround, (ushort)8, (byte)3), (grant.Aura.Id, grant.Power, grant.Size));
    }

    [TestMethod]
    public void HealingShrine_PowerSixteenSizeFour()
    {
        var grant = HealingShrine.Definition.Auras.Single();

        Assert.AreEqual((16, 4), (grant.Power, grant.Size));
    }

    [TestMethod]
    public void ToxicIdolAndToxicAura_PowerSixteenSizeFour()
    {
        var idol = OnlyAuraGrant(TestContent.Item(BuiltInItemIds.ToxicIdol).Effects);
        var action = OnlyAuraGrant(TestContent.Action(BuiltInActionIds.ToxicAura).Effects);

        Assert.AreEqual((16, 4), (idol.Power, idol.Size));
        Assert.AreEqual((16, 4), (action.Power, action.Size));
    }

    [TestMethod]
    public void ScrollOfTorch_PowerEightSizeThree()
    {
        var grant = OnlyAuraGrant(TestContent.Item(BuiltInItemIds.ScrollOfTorch).Effects);

        Assert.AreEqual((8, 3), (grant.Power, grant.Size));
    }

    [TestMethod]
    public void EveryBuiltInAura_FallsOffLinearly()
    {
        AuraDefinition[] auras = [TestContent.Aura(BuiltInAuraIds.Lava), TestContent.Aura(BuiltInAuraIds.HolyGround), TestContent.Aura(BuiltInAuraIds.HealingShrine), TestContent.Aura(BuiltInAuraIds.ToxicIdolPoison), TestContent.Aura(BuiltInAuraIds.ToxicAura), TestContent.Aura(BuiltInAuraIds.TorchLight)];

        Assert.IsTrue(auras.All(aura => aura.Falloff == Engine.Tiles.AuraFalloff.Linear));
    }
}
