using Engine.Tiles;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Presentation.UI;
using Presentation.UI.Details;

namespace Tests.Presentation.Targeting;

/// <summary>The target schematic's labels are targeting stats: one per dimension the schematic draws, named in their tooltips, and compared like any line.</summary>
[TestClass]
public sealed class TargetingStatsTests
{
    private static ActionDefinition Fireball => TestContent.Action(BuiltInActionIds.Fireball);

    private static ActionDefinition FireballWith(TargetingSpec targeting) =>
        Fireball with { Activator = new SpellActivator(targeting, Fireball.Activator.Timing) };

    [TestMethod]
    [DataRow(DetailsMode.Simple)]
    [DataRow(DetailsMode.Advanced)]
    public void TheLayersItReachesBetween_AreALine_AndNoLineForNone(DetailsMode mode)
    {
        static string? ReachesOf(Guid actionId, DetailsMode shown) => ItemComparisonStatExtraction.ExtractActivatorStats(TestContent.Action(actionId).Activator, mode: shown)
            .Where(static stat => stat.Key == "activator:reaches").Select(static stat => stat.DisplayText.Text).SingleOrDefault();

        Assert.AreEqual("Reaches: Ground, Flying", ReachesOf(Game.Modules.Actions.BuiltInActionIds.MagicMissile, mode));
        Assert.AreEqual("Reaches: Underground, Ground", ReachesOf(Game.Modules.Actions.BuiltInActionIds.EarthMissile, mode));
        Assert.IsNull(ReachesOf(Game.Modules.Actions.BuiltInActionIds.Fireball, mode));
    }

    [TestMethod]
    public void Fireball_LabelsItsRange_AndItsRadius_EachTitledAndExplainedInItsTooltip()
    {
        var stats = ItemComparisonStatExtraction.ExtractTargetingStats(Fireball.Activator, mode: DetailsMode.Advanced);

        var range = stats.Single(static stat => stat.Key == ItemComparisonStatExtraction.TargetingRangeKey);
        Assert.AreEqual("10", range.DisplayText.Text);
        Assert.AreEqual("Direct 10", range.TooltipTitle?.Text);
        Assert.AreEqual($"{TargetPathText.Of(Fireball.Activator.Targeting)}\nCan be aimed up to 10 tiles away.", range.TooltipText);
        Assert.AreEqual(10.0, range.ComparableValue);

        var radius = stats.Single(static stat => stat.Key == ItemComparisonStatExtraction.TargetingAreaSizeKey);
        Assert.AreEqual("r 3", radius.DisplayText.Text);
        Assert.AreEqual("Circle 3", radius.TooltipTitle?.Text);
        Assert.AreEqual("Affects everything within 3 tiles of where it lands.", radius.TooltipText);
    }

    [TestMethod]
    public void SimpleMode_ListsRangeAndSizeAsLines_WithNoSchematicOnlyLabels()
    {
        var fireball = ItemComparisonStatExtraction.ExtractTargetingStats(Fireball.Activator, mode: DetailsMode.Simple);
        CollectionAssert.AreEqual(new[] { "Range 10", "Radius 3" }, fireball.Select(static stat => stat.DisplayText.Text).ToArray());

        var cone = new SpellActivator(new TargetingSpec(TargetShape.Cone, 0, 4, Anchor: TargetAnchor.Caster), Fireball.Activator.Timing);
        CollectionAssert.AreEqual(new[] { "Cone 4" }, ItemComparisonStatExtraction.ExtractTargetingStats(cone, mode: DetailsMode.Simple).Select(static stat => stat.DisplayText.Text).ToArray());
    }

    [TestMethod]
    [DataRow(TargetPath.Placed, (ushort)1, TargetPathText.Placed)]
    [DataRow(TargetPath.Lobbed, (ushort)1, TargetPathText.Lobbed)]
    [DataRow(TargetPath.Projectile, (ushort)1, TargetPathText.Direct)]
    [DataRow(TargetPath.Projectile, (ushort)3, TargetPathText.Direct + " Passes through up to 2 creatures.")]
    [DataRow(TargetPath.Projectile, (ushort)2, TargetPathText.Direct + " Passes through up to 1 creature.")]
    [DataRow(TargetPath.Projectile, TargetingSpec.AllEntitiesOnPath, TargetPathText.Direct + " Passes through every creature.")]
    public void TheRangesTooltip_SaysWhatItsPathDoes_InBothModes(TargetPath path, ushort hitCount, string pathText)
    {
        var activator = new SpellActivator(Fireball.Activator.Targeting with { Path = path, ProjectileHitCount = hitCount }, Fireball.Activator.Timing);

        foreach (var mode in new[] { DetailsMode.Simple, DetailsMode.Advanced })
        {
            var range = ItemComparisonStatExtraction.ExtractTargetingStats(activator, mode: mode).Single(static stat => stat.Key == ItemComparisonStatExtraction.TargetingRangeKey);
            Assert.AreEqual($"{TargetPathText.Word(activator.Targeting)} 10", range.TooltipTitle?.Text, mode.ToString());
            Assert.AreEqual($"{pathText}\nCan be aimed up to 10 tiles away.", range.TooltipText, mode.ToString());
        }
    }

    [TestMethod]
    public void AShapeAtTheCaster_HasNoRangeLabel_AndALengthIsNoRadius()
    {
        var cone = new SpellActivator(new TargetingSpec(TargetShape.Cone, 0, 4, Anchor: TargetAnchor.Caster), Fireball.Activator.Timing);

        var length = ItemComparisonStatExtraction.ExtractTargetingStats(cone).Single(static stat => stat.Key == ItemComparisonStatExtraction.TargetingAreaSizeKey);

        Assert.AreEqual(ItemComparisonStatExtraction.TargetingAreaSizeKey, length.Key);
        Assert.AreEqual("4", length.DisplayText.Text);
        Assert.AreEqual("Cone 4", length.TooltipTitle?.Text);
        Assert.AreEqual("Affects a cone 4 tiles long that widens as it goes, from you toward where you aim.", length.TooltipText);
    }

    [TestMethod]
    public void AShapeWithNoSize_HasNoAreaLabel()
    {
        var bolt = new SpellActivator(new TargetingSpec(TargetShape.SingleTarget, 6), Fireball.Activator.Timing);

        Assert.AreEqual(ItemComparisonStatExtraction.TargetingRangeKey, ItemComparisonStatExtraction.ExtractTargetingStats(bolt).Single().Key);
    }

    [TestMethod]
    public void TargetingIsNeverAnActivatorLine()
    {
        var lines = ItemComparisonStatExtraction.ExtractActivatorStats(Fireball.Activator, mode: DetailsMode.Advanced);

        Assert.IsFalse(lines.Any(static stat => stat.Key is ItemComparisonStatExtraction.TargetingRangeKey or ItemComparisonStatExtraction.TargetingAreaSizeKey or "activator:shape"));
    }

    [TestMethod]
    public void ALongerRange_IsBetter_WhateverTheShapesCompared()
    {
        var styles = new ComparisonLineStyles(EffectTextNames.None);
        styles.SetBaseline(FireballWith(new TargetingSpec(TargetShape.SingleTarget, 6)), preview: null);

        var range = ItemComparisonStatExtraction.ExtractTargetingStats(Fireball.Activator).Single(static stat => stat.Key == ItemComparisonStatExtraction.TargetingRangeKey);

        Assert.AreEqual(ComparisonMark.Better, styles.Resolve(range).Mark);
    }

    [TestMethod]
    public void ASmallerRadius_IsWorse()
    {
        var styles = new ComparisonLineStyles(EffectTextNames.None);
        styles.SetBaseline(FireballWith(Fireball.Activator.Targeting with { AreaSize = 5 }), preview: null);

        var radius = ItemComparisonStatExtraction.ExtractTargetingStats(Fireball.Activator).Single(static stat => stat.Key == ItemComparisonStatExtraction.TargetingAreaSizeKey);

        Assert.AreEqual(ComparisonMark.Worse, styles.Resolve(radius).Mark);
    }
}
