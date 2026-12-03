using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Inventory;
using Presentation.UI;
using Presentation.UI.Content;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>How a toggle is described in text: "Active" while it is on, what turning it on takes, and its upkeep.</summary>
[TestClass]
public sealed class ToggleTextTests
{
    private static readonly ToggleItemActivator LitActivator = new(new ActionTiming(ActionTimingCategory.Delayed), IsToggledOn: true);

    [TestMethod]
    public void ASpellThatIsNotAToggle_DescribesItsCostAsWhatUsingItTakes()
    {
        var line = CostText.ActivationLine(TestContent.Action(BuiltInActionIds.Fireball), EffectTextNames.None);

        Assert.AreEqual("Mana Drain 15", line?.Text);
        Assert.AreEqual(Engine.Text.TextColorReference.FromName(Game.Content.GameTextColorNames.Mana), line!.Value.StyleAt(0).Color);
        Assert.IsNull(CostText.UpkeepLine(TestContent.Action(BuiltInActionIds.Fireball), EffectTextNames.None));
    }

    [TestMethod]
    public void EveryCostAUseTakes_IsListed()
    {
        var action = TestContent.Action(BuiltInActionIds.Fireball) with { ActivationEffects = [new Effect([new ManaDrain(5), new HealthDrain(3)])] };

        Assert.AreEqual("Mana Drain 5; Health Drain 3", CostText.ActivationLine(action, EffectTextNames.None)?.Text);
    }

    [TestMethod]
    public void ToxicAura_DescribesItsUpkeep_AndNoTurnOnCost()
    {
        var action = TestContent.Action(BuiltInActionIds.ToxicAura);

        Assert.IsNull(CostText.ActivationLine(action, EffectTextNames.None));
        Assert.AreEqual("Every 1s: Mana Drain 1", CostText.UpkeepLine(action, EffectTextNames.None)?.Text);
    }

    [TestMethod]
    public void ActivationEffects_AreDescribedAsWhatTurningOnTakes()
    {
        var item = TestContent.Item(BuiltInItemIds.ToxicIdol) with { ActivationEffects = [new Effect([new ManaDrain(5)])] };

        Assert.AreEqual("On: Mana Drain 5", CostText.ActivationLine(item, EffectTextNames.None)?.Text);
        Assert.IsNull(CostText.UpkeepLine(item, EffectTextNames.None));
    }

    [TestMethod]
    public void ItemHoverSummary_PutsActiveFirstForALitUnit_AndOnlyThen()
    {
        var unlit = TestContent.Item(BuiltInItemIds.ToxicIdol);
        var lit = unlit with { Activator = LitActivator };

        Assert.StartsWith(ToggleText.Active + "\n", ItemHoverSummary.For(lit, showCharges: true).Text);
        Assert.DoesNotContain(ToggleText.Active, ItemHoverSummary.For(unlit, showCharges: true).Text);
    }

    [TestMethod]
    public void ItemHoverSummary_ListsATogglesUpkeep()
    {
        var item = TestContent.Item(BuiltInItemIds.ToxicIdol) with { Toggle = new ToggleSpec(new TogglePeriodicEffects([new Effect([new ManaDrain(2)])], IntervalFrames: 30)) };

        Assert.Contains("Every 0.5s: Mana Drain 2", ItemHoverSummary.For(item, showCharges: true).Text);
    }

    [TestMethod]
    public void ItemHoverSummary_KeepsTheSummarysFormatting_AndAddsItsCostLines_WithNoTargetShape()
    {
        var item = TestContent.Item(BuiltInItemIds.HealthPotion) with { Summary = "Heals [b]you[/b]", ActivationEffects = [new Effect([new ManaDrain(2)])] };

        var summary = ItemHoverSummary.For(item, showCharges: true);

        Assert.AreEqual("Heals you\nMana Drain 2", summary.Text);
        Assert.AreEqual(Engine.Text.TextEmphasis.Bold, summary.StyleAt("Heals ".Length).Emphasis);
        Assert.IsTrue(summary.StyleAt(summary.Length - 1).IsPlain);
    }

    [TestMethod]
    public void AToggleHeldAura_IsNotDescribedAsPermanent()
    {
        var line = EffectFormatting.FormatEntry(TestContent.Item(BuiltInItemIds.ToxicIdol).Effects[0].Entries[0], new EffectTextContext(EffectTextNames.None, DetailsMode.Simple));

        Assert.AreEqual("● Size 4 Poison Aura", line.Text);
    }
}
