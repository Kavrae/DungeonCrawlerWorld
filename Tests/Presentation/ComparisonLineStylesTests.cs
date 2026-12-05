using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Tags;
using Presentation.UI;
using Presentation.UI.Details;

namespace Tests.Presentation;

/// <summary>How the compared side of a comparison is coloured and numbered against its baseline, how its cooldown and cost lines are coloured -- lower is better and none is best, and a cost compares only with the same resource -- and how Dodge's cooldown and a windup read.</summary>
[TestClass]
public sealed class ComparisonLineStylesTests
{
    private static ComparisonLineStyles ComparedAgainst(Guid actionId)
    {
        var styles = new ComparisonLineStyles(EffectTextNames.None);
        styles.SetBaseline(TestContent.Action(actionId), preview: null);
        return styles;
    }

    private static ComparisonLineStyles StylesAgainstStat(ItemComparisonStat baselineStat)
    {
        var styles = new ComparisonLineStyles(EffectTextNames.None);
        styles.SetBaseline([baselineStat]);
        return styles;
    }

    private static ItemComparisonStat LineOf(Guid actionId, string keyPrefix) =>
        ItemComparisonStatExtraction.Extract(TestContent.Action(actionId), EffectTextNames.None).Single(stat => stat.Key.StartsWith(keyPrefix, StringComparison.Ordinal));

    [TestMethod]
    public void BothDirections_AreNumberedAndMarked_AgainstTheBaseline_InBodyText()
    {
        var better = new ItemComparisonStat("effect:damage", "Damage 15", 15, HigherIsBetter: true);
        var worse = new ItemComparisonStat("effect:damage", "Damage 5", 5, HigherIsBetter: true);
        var baseline = StylesAgainstStat(new ItemComparisonStat("effect:damage", "Damage 10", 10, HigherIsBetter: true));

        Assert.AreEqual(new LineStyle(ActivatableDetailsSections.BodyTextColor, "(+5)", ActivatableDetailsSections.BodyTextColor, ComparisonMark.Better), baseline.Resolve(better));
        Assert.AreEqual(new LineStyle(ActivatableDetailsSections.BodyTextColor, "(-5)", ActivatableDetailsSections.BodyTextColor, ComparisonMark.Worse), baseline.Resolve(worse));
    }

    [TestMethod]
    public void AnEqualLine_IsPlain_AndNeverCarriesItsAdvancedChange()
    {
        var withChange = new ItemComparisonStat("effect:damage", "Damage 10", 10, HigherIsBetter: true, ChangeText: "(+3)", ChangeIsBuff: true);
        var styles = StylesAgainstStat(new ItemComparisonStat("effect:damage", "Damage 10", 10, HigherIsBetter: true));

        Assert.AreEqual(new LineStyle(ActivatableDetailsSections.BodyTextColor), styles.Resolve(withChange));
        Assert.AreEqual(new LineStyle(ActivatableDetailsSections.BodyTextColor), ComparisonLineStyles.Plain(withChange));
        Assert.AreEqual("(+3)", new ComparisonLineStyles(EffectTextNames.None).Resolve(withChange).Suffix, "With no baseline, a line keeps its own change.");
    }

    [TestMethod]
    public void ALineTheBaselineLacks_IsMarkedBetter_WithNoNumber()
    {
        var styles = ComparedAgainst(BuiltInActionIds.QuickAttack);
        var line = new ItemComparisonStat("effect:only-here", "Something only this does", 1, HigherIsBetter: true);

        Assert.AreEqual(new LineStyle(ActivatableDetailsSections.BodyTextColor, Mark: ComparisonMark.Better), styles.Resolve(line));
    }

    [TestMethod]
    public void ACooldown_IsWorseThanNone_AndAShorterOneIsBetter()
    {
        var battleFuryCooldown = LineOf(BuiltInActionIds.BattleFury, "activator:cooldown");

        Assert.AreEqual(ComparisonMark.Worse, ComparedAgainst(BuiltInActionIds.QuickAttack).Resolve(battleFuryCooldown).Mark, "Quick Attack has no cooldown.");
        Assert.AreEqual(ComparisonMark.Worse, ComparedAgainst(BuiltInActionIds.Lantern).Resolve(battleFuryCooldown).Mark, "30s against Lantern's 1s.");
        Assert.AreEqual(ComparisonMark.Better, ComparedAgainst(BuiltInActionIds.BattleFury).Resolve(LineOf(BuiltInActionIds.Lantern, "activator:cooldown")).Mark);
    }

    [TestMethod]
    public void AManaCost_IsWorseThanNone_AndASmallerOneIsBetter()
    {
        var fireballMana = LineOf(BuiltInActionIds.Fireball, "cost:use:Mana");

        Assert.AreEqual(ComparisonMark.Worse, ComparedAgainst(BuiltInActionIds.QuickAttack).Resolve(fireballMana).Mark, "Quick Attack costs nothing.");
        Assert.AreEqual(ComparisonMark.Worse, ComparedAgainst(BuiltInActionIds.Heal).Resolve(fireballMana).Mark, "15 mana against Heal's 2.");
        Assert.AreEqual(ComparisonMark.Better, ComparedAgainst(BuiltInActionIds.Fireball).Resolve(LineOf(BuiltInActionIds.Heal, "cost:use:Mana")).Mark);
    }

    [TestMethod]
    public void CostsOfDifferentResources_AreNeverCompared_EachIsAgainstNoneOfItsOwnKind()
    {
        var health = new ItemComparisonStat("cost:use:Health", "Health Drain 5", 5, HigherIsBetter: false, ValueWhenAbsent: 0);
        var styles = ComparedAgainst(BuiltInActionIds.Heal);

        Assert.AreEqual(ComparisonMark.Worse, styles.Resolve(health).Mark, "Heal drains mana, not health: none of this kind is better.");
        Assert.AreEqual("(+5)", styles.Resolve(health).Suffix, "Against none, at 0.");
    }

    [TestMethod]
    public void ADelayedActionsLock_ReadsAsItsWindup_AndComparesOnlyWithWindups()
    {
        var fireball = ItemComparisonStatExtraction.ExtractActivatorStats(TestContent.Action(BuiltInActionIds.Fireball).Activator).ToList();

        CollectionAssert.Contains(fireball.Select(stat => stat.DisplayText.Text).ToList(), "Windup: 3s");
        Assert.IsFalse(fireball.Any(stat => stat.Key == "activator:actionLock"), "Its lock is its windup: nothing locks after it.");
    }

    [TestMethod]
    public void AnActionLock_IsWorseThanNone_AndALongerOneIsWorse()
    {
        var withLock = new ItemComparisonStat("activator:actionLock", "Action Lock: 1s", 60, HigherIsBetter: false, ValueWhenAbsent: 0, Unit: StatUnit.Frames);
        var noLock = StylesAgainstStat(new ItemComparisonStat("activator:timingCategory", "Immediate", null, HigherIsBetter: true));
        var shorterLock = StylesAgainstStat(new ItemComparisonStat("activator:actionLock", "Action Lock: 0.5s", 30, HigherIsBetter: false, ValueWhenAbsent: 0, Unit: StatUnit.Frames));

        Assert.AreEqual(ComparisonMark.Worse, noLock.Resolve(withLock).Mark);
        Assert.AreEqual(ComparisonMark.Worse, shorterLock.Resolve(withLock).Mark);
    }

    [TestMethod]
    public void ExtractedActionLockAndWindup_AreWorthNothingWhenAbsent()
    {
        var fireball = ItemComparisonStatExtraction.ExtractActivatorStats(TestContent.Action(BuiltInActionIds.Fireball).Activator);
        var potion = ItemComparisonStatExtraction.ExtractActivatorStats(new Game.Modules.Actions.Activators.PotionActivator(new TargetingSpec(Engine.Tiles.TargetShape.Circle, MaximumRange: 3, AreaSize: 1), new ActionTiming(ActionTimingCategory.Immediate, 60, null)));

        Assert.AreEqual(0.0, fireball.Single(static stat => stat.Key == "activator:windup").ValueWhenAbsent);
        Assert.AreEqual(0.0, potion.Single(static stat => stat.Key == "activator:actionLock").ValueWhenAbsent);
    }

    [TestMethod]
    public void DodgesCooldown_IsTheUsersActionLock_WithItsReasonInTheTooltip_InBothModes()
    {
        var dodge = TestContent.Action(BuiltInActionIds.Dodge).Activator;
        var preview = new Game.Views.ActivatablePreview(new Dictionary<Game.Effects.IEffectEntry, Game.Effects.EffectAmountPreview>(), dodge.Targeting, Range: null, AreaSize: null, ActionLockFrames: 30);

        var advanced = ItemComparisonStatExtraction.ExtractActivatorStats(dodge, preview, DetailsMode.Advanced).Single(stat => stat.Key == "activator:cooldown");
        var simple = ItemComparisonStatExtraction.ExtractActivatorStats(dodge, preview, DetailsMode.Simple).Single(stat => stat.Key == "activator:cooldown");

        Assert.AreEqual("Cooldown: 0.5s", advanced.DisplayText.Text);
        Assert.AreEqual(30.0, advanced.ComparableValue);
        Assert.AreEqual(ItemComparisonStatExtraction.CooldownMatchesActionLockTooltip, advanced.TooltipText);
        Assert.AreEqual(ItemComparisonStatExtraction.CooldownMatchesActionLockTooltip, simple.TooltipText);
        StringAssert.DoesNotMatch(TestContent.Action(BuiltInActionIds.Dodge).Description, new System.Text.RegularExpressions.Regex("action lock"));
    }

    [TestMethod]
    public void TheTimingLine_CarriesTheSameTooltip_InBothModes()
    {
        var fireball = TestContent.Action(BuiltInActionIds.Fireball).Activator;

        var advanced = ItemComparisonStatExtraction.ExtractActivatorStats(fireball, mode: DetailsMode.Advanced).Single(static stat => stat.Key == "activator:timingCategory");
        var simple = ItemComparisonStatExtraction.ExtractActivatorStats(fireball, mode: DetailsMode.Simple).Single(static stat => stat.Key == "activator:timingCategory");

        Assert.AreEqual("Delayed", simple.DisplayText.Text);
        Assert.IsNotNull(simple.TooltipText);
        Assert.AreEqual(advanced.TooltipText, simple.TooltipText);
    }

    [TestMethod]
    public void AHitsLines_CompareEachDamageTypeWithTheSameType()
    {
        var fireOnly = TestActivatables.Action() with { Effects = [new Effect([new DirectDamage(GameTags.DamageFire, 10, 10)])] };
        var fireAndMagic = TestActivatables.Action() with { Effects = [new Effect([new DirectDamage([new DamagePortion(GameTags.DamageFire, 4, 4), new DamagePortion(GameTags.DamageMagic, 4, 4)])])] };
        var styles = new ComparisonLineStyles(EffectTextNames.None);
        styles.SetBaseline(fireOnly, preview: null);

        var lines = ItemComparisonStatExtraction.ExtractEffectStats(fireAndMagic, EffectTextNames.None, DetailsMode.Simple);

        Assert.AreEqual(ComparisonMark.Worse, styles.Resolve(lines[0]).Mark, "4 fire against 10 fire.");
        Assert.AreEqual(ComparisonMark.Better, styles.Resolve(lines[1]).Mark, "The other deals no magic damage.");
        Assert.HasCount(2, lines);
    }
}
