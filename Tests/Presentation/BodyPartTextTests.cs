using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.StatusEffects;
using Presentation.UI;
using Game.Tags;

namespace Tests.Presentation;

/// <summary>The Activation section's body-part line: one when every entry agrees, one per rule led by its keyword when they don't, none when nothing names a part.</summary>
[TestClass]
public sealed class BodyPartTextTests
{
    private static ActionDefinition With(params IEffectEntry[] entries) => TestContent.Action(BuiltInActionIds.PowerAttack) with { Effects = [new Effect(entries)] };

    [TestMethod]
    public void Heal_IsSplitBetweenAllBodyParts()
    {
        var stat = BodyPartText.StatsOf(TestContent.Action(BuiltInActionIds.Heal)).Single();

        Assert.AreEqual(BodyPartText.Split, stat.DisplayText.Text);
        Assert.AreEqual(BodyPartText.SplitTooltip, stat.TooltipText);
    }

    [TestMethod]
    public void DamageToOnePart_IsASingleBodyPart_ItsRuleInTheTooltip()
    {
        Assert.AreEqual("Lands on a random body part.", BodyPartText.StatsOf(With(new DirectDamage(GameTags.DamagePhysical, 3, 5))).Single().TooltipText);
        Assert.AreEqual("Lands on the most hurt body part.", BodyPartText.StatsOf(With(new DirectDamage(GameTags.DamagePhysical, 3, 5, bodyPartTargetMode: BodyPartTargetMode.LowestPercentage))).Single().TooltipText);
        Assert.AreEqual("Lands on the head.", BodyPartText.StatsOf(With(new DirectDamage(GameTags.DamagePhysical, 3, 5, bodyPart: BodyPartTargeting.Of(BodyPartType.Head)))).Single().TooltipText);
        Assert.AreEqual(BodyPartText.Single, BodyPartText.StatsOf(With(new DirectDamage(GameTags.DamagePhysical, 3, 5))).Single().DisplayText.Text);
    }

    [TestMethod]
    public void EntriesThatAgree_ShowOneLine_AndOnesThatDont_OnePerRule_LedByTheirKeyword()
    {
        Assert.HasCount(1, BodyPartText.StatsOf(With(new DirectDamage(GameTags.DamagePhysical, 3, 5), new StatusEffectGrant(StatusEffectType.Burning, 2, BodyPart: BodyPartTargeting.Random))));

        var mixed = BodyPartText.StatsOf(With(new DirectDamage(GameTags.DamagePhysical, 3, 5), new DirectHeal(10, 0f)));

        CollectionAssert.AreEqual(new[] { $"Damage: {BodyPartText.Single}", $"Heal: {BodyPartText.Split}" }, mixed.Select(static stat => stat.DisplayText.Text).ToArray());
    }

    [TestMethod]
    public void NothingThatNamesAPart_ShowsNoLine()
    {
        Assert.IsEmpty(BodyPartText.StatsOf(TestContent.Action(BuiltInActionIds.BattleFury)));
        Assert.IsEmpty(BodyPartText.StatsOf(With(new StatusEffectGrant(StatusEffectType.Poison, 2))));
    }
}
