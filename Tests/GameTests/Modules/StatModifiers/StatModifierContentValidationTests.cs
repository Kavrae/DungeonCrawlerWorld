using Engine.Content;
using Engine.Math;
using Engine.Tiles;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Modules.StatModifiers;
using Game.Tags;
using Game.World;

namespace Tests.GameTests.Modules.StatModifiers;

/// <summary>A definition granting one stat modifier twice is refused, since only one of the two would ever hold.</summary>
[TestClass]
public sealed class StatModifierContentValidationTests
{
    private static StatModifierGrant Grant(float magnitude = -0.1f, StatModifierTarget target = StatModifierTarget.IncomingDamage, Engine.Tags.GameplayTag conditionTag = default) =>
        new(target, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, CanModify: true, magnitude, DurationFrames: 60, conditionTag);

    private static ItemDefinition PotionOf(params IEffectEntry[] entries) =>
        TestContent.Item(BuiltInItemIds.HealthPotion) with { Effects = [new Effect(entries)] };

    private static ContentChecks Checks()
    {
        var context = BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 3))).Context;
        return new ContentChecks(context.GameplayTags, context.ContentTypes.TextColorNames, context.Auras, context.Terrain, context.StatusEffectAppliers, context.Immunities, spriteExists: context.Content.HasSprite);
    }

    [TestMethod]
    public void AModRecordGrantingAModifierTwice_StopsTheBuild_AtTheSecondGrantsLineAndColumn()
    {
        var line = ContentTable.WriteLine(PotionOf(Grant(), Grant(-0.2f)), TestContent.Types);
        var layer = ContentLayer.FromText("Edited", ContentLayerKind.Mod, new Dictionary<string, string> { [GameContent.ItemsFileName] = $"{ContentTable.Header(GameContent.ItemsTable)}\n{line}\n" });

        var thrown = Assert.ThrowsExactly<InvalidOperationException>(() => BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 3)), content: TestContent.Layers.With(layer)));

        var column = line.LastIndexOf("{\"$\":\"StatModifierGrant\"", StringComparison.Ordinal) + 1;
        StringAssert.Contains(thrown.Message, $"[Edited] {GameContent.ItemsFileName}:2:{column} ");
        StringAssert.Contains(thrown.Message, nameof(StatModifierTarget.IncomingDamage));
    }

    [TestMethod]
    public void TheRecordChecks_RefuseARepeatedGrant_WhereverTheDefinitionHoldsIt()
    {
        var checks = Checks();
        var chained = new ChainedEffect(0.5f, [new Effect([Grant(-0.3f)])]);

        Assert.ContainsSingle(checks.ProblemsOf(PotionOf(Grant(), Grant())));
        Assert.ContainsSingle(checks.ProblemsOf(PotionOf(Grant(), chained)));
        Assert.ContainsSingle(checks.ProblemsOf(PotionOf(Grant()) with { ActivationEffects = [new Effect([Grant()])] }));
        Assert.ContainsSingle(checks.ProblemsOf(TestContent.Auras.Single(aura => aura.Name == "Dread") with { Effects = [new Effect([Grant(), Grant()])] }));
        Assert.ContainsSingle(checks.ProblemsOf(TestTerrain.Define("test:bog", "Bog", "", "~", default, Contact: new TestTerrainContact([new Effect([Grant(), Grant()])]))));
    }

    [TestMethod]
    public void GrantsOfDifferentTargetsOrConditions_Pass()
    {
        var checks = Checks();

        Assert.IsEmpty(checks.ProblemsOf(PotionOf(Grant(), Grant(target: StatModifierTarget.OutgoingDamage), Grant(conditionTag: GameTags.DamageFire))));
    }

    /// <summary>A scroll's own activation effects are the scroll's, so one alike to its spell's holds beside it.</summary>
    [TestMethod]
    public void AScrollGrantingWhatItsSpellGrants_Passes()
    {
        var spell = TestActivatables.Spell(new TargetingSpec(TargetShape.Self, MaximumRange: 0, Anchor: TargetAnchor.Caster), effects: [new Effect([Grant()])]);
        var scroll = TestContent.Item(BuiltInItemIds.ScrollOfHealing) with { Activator = TestActivatables.Scroll(spell), ActivationEffects = [new Effect([Grant()])] };

        Assert.IsEmpty(Checks().ProblemsOf(scroll));
    }
}
