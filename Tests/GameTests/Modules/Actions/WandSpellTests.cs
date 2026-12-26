using Engine.Bootstrap;
using Engine.Content;
using Engine.Math;
using Engine.Tiles;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.AbilityScores;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Spawning;
using Game.Tags;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Actions;

/// <summary>A wand casts its spell -- the spell's effects, targeting and tags -- at its own timing and at a power its user's Intelligence never changes.</summary>
[TestClass]
public sealed class WandSpellTests
{
    private const int Ground = (int)MapLayer.Ground;

    private static readonly ContentTypeRegistry Types = EcsBuilder.Declare(GameBootstrapper.BuiltInModules()).ContentTypes;

    private static string ItemLine(ItemDefinition item) => ContentTable.WriteLine(item, Types);

    private static ContentLayer ModLayer(string fileName, string tableName, string line) =>
        ContentLayer.FromText("Mod", ContentLayerKind.Mod, new Dictionary<string, string> { [fileName] = ContentTable.Header(tableName) + "\n" + line + "\n" });

    private static ItemDefinition ItemHolding(IActionActivator activator) =>
        new(Guid.NewGuid(), "Test Item", null, "w", Color.White, Tags: [], Effects: [], Activator: activator);

    /// <summary>A Delayed spell with a cooldown, tagged to add its caster's Intelligence to its damage.</summary>
    private static ActionDefinition IntelligenceSpell() =>
        new(Guid.NewGuid(), "Test Spell", null, "s", Color.White, [GameTags.TraitDodgeable, GameTags.StatsAbilityScoreIntelligence],
            [new Effect([new DirectDamage(GameTags.DamageFire, 10, 10)])],
            new SpellActivator(new TargetingSpec(TargetShape.Circle, MaximumRange: 6, AreaSize: 2), new ActionTiming(ActionTimingCategory.Delayed, ActionLockFrames: 45, CooldownFrames: 120)));

    [TestMethod]
    public void AWand_HasItsSpellsEffectsAndTargeting_AndItsOwnTiming()
    {
        var spell = IntelligenceSpell();
        var timing = new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 20);

        var wand = ItemHolding(TestActivatables.Wand(spell, timing));

        Assert.AreSame(spell.Effects, wand.Effects);
        Assert.AreEqual(spell.Activator.Targeting, wand.Activator!.Targeting);
        Assert.AreEqual(timing, wand.Activator.Timing);
    }

    [TestMethod]
    public void AWand_CarriesItsSpellsTags_ButNoAbilityScore()
    {
        var spell = IntelligenceSpell();

        var wand = ItemHolding(TestActivatables.Wand(spell));

        foreach (var tag in new[] { GameTags.ItemWand, GameTags.Spell, GameTags.Magic, GameTags.TraitDodgeable, GameTags.DamageFire })
        {
            Assert.IsTrue(wand.Tags.HasExact(tag), $"{tag.Name}: {wand.Tags}.");
        }

        Assert.IsTrue(spell.Tags.Has(GameTags.StatsAbilityScore), "Precondition.");
        Assert.IsFalse(wand.Tags.Has(GameTags.StatsAbilityScore));
    }

    [TestMethod]
    public void AtIntelligence300_AWandsRangeAreaDurationsAndDamageAreAsDeclared_WhileItsSpellsScrollScales()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(20, 20, 3)), sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(new Vector3Int(5, 5, Ground));
        var casterId = build.Factory.Spawn(SpawnRequest.At(build.Context.Definitions.GetId(Goblin.Id), new Vector3Int(5, 5, Ground)) with { Seed = 1 });
        AbilityScoreEffects.Grant(build.EcsContext.ComponentManager, casterId, AbilityScoreType.Intelligence, baseValue: 300);
        var previews = new ActivationPreviews(build.Context.EffectServices, build.Context.SimulationClock);
        var spell = IntelligenceSpell();
        var wand = ItemHolding(TestActivatables.Wand(spell));
        var scroll = ItemHolding(TestActivatables.Scroll(spell));
        var hit = spell.Effects[0].Entries[0];
        float DamageOf(ItemDefinition item) => previews.Preview(casterId, item).Of(hit)!.ValueOr(EffectAmount.DamageMaximum, -1f);
        float DurationMultiplierOf(ItemDefinition item) => SpellScalingEffects.MultiplierFor(build.Context.EffectServices.AbilityScores, casterId, item.Activator);

        Assert.AreEqual(spell.Activator.Targeting, build.Context.TargetResolution.EffectiveSpec(casterId, wand.Activator!));
        Assert.IsNull(previews.Preview(casterId, wand).Range);
        Assert.AreEqual(1f, DurationMultiplierOf(wand));
        Assert.AreEqual(10f, DamageOf(wand));

        Assert.AreEqual(24, build.Context.TargetResolution.EffectiveSpec(casterId, scroll.Activator!).MaximumRange);
        Assert.AreEqual(4f, DurationMultiplierOf(scroll));
        Assert.IsGreaterThan(10f, DamageOf(scroll));
    }

    [TestMethod]
    public void AWandRecord_WritesItsSpellAndNoEffectsOrTargeting_AndReadsBackToTheSameBytes()
    {
        var line = ItemLine(TestContent.Item(BuiltInItemIds.WandOfFireball));

        Assert.DoesNotContain("\"fx\"", line);
        Assert.DoesNotContain("\"tg\"", line);
        StringAssert.Contains(line, $"\"ac\":{{\"$\":\"Wand\",\"sp\":\"{ContentGuid.Format(BuiltInActionIds.Fireball)}\"");

        var content = GameContent.Open(TestContent.Layers.With(ModLayer(GameContent.ItemsFileName, GameContent.ItemsTable, line)), Types);
        Assert.IsTrue(content.ItemTable.TryLoad(BuiltInItemIds.WandOfFireball, out var readBack));
        Assert.AreEqual(line, ItemLine(readBack));
    }

    [TestMethod]
    public void AWandHoldingEffectsOfItsOwn_FailsToLoad()
    {
        var withEffects = ItemLine(TestContent.Item(BuiltInItemIds.WandOfFireball)).Replace("\"ac\":", "\"fx\":[{\"e\":[{\"$\":\"DirectHeal\",\"pct\":0.5}]}],\"ac\":");

        StringAssert.Contains(FailureOf(withEffects), "A wand's effects are its spell's");
    }

    [TestMethod]
    public void AWandNamingNoSpell_FailsToLoad()
    {
        var unknown = ItemLine(TestContent.Item(BuiltInItemIds.WandOfFireball)).Replace(ContentGuid.Format(BuiltInActionIds.Fireball), ContentGuid.Format(Guid.NewGuid()));

        StringAssert.Contains(FailureOf(unknown), "which no ActionDefinition has");
    }

    private static string FailureOf(string wandLine)
    {
        var content = GameContent.OpenCollectingFailures(TestContent.Layers.With(ModLayer(GameContent.ItemsFileName, GameContent.ItemsTable, wandLine)), Types);
        content.ItemTable.TryLoad(BuiltInItemIds.WandOfFireball, out _);
        return Assert.ContainsSingle(content.Failures).Reason;
    }

    [TestMethod]
    public void AWandNamingADisabledSpell_CastsItsReplacement_AndKeepsTheGuidItNames()
    {
        var disabledFireball = ContentTable.WriteDisabled(TestContent.Action(BuiltInActionIds.Fireball), BuiltInActionIds.MagicMissile, Types);
        var content = GameContent.Open(TestContent.Layers.With(ModLayer(GameContent.ActionsFileName, GameContent.ActionsTable, disabledFireball)), Types);

        Assert.IsTrue(content.ItemTable.TryLoad(BuiltInItemIds.WandOfFireball, out var wand));

        Assert.AreEqual(BuiltInActionIds.MagicMissile, ((WandActivator)wand.Activator!).Spell.Id);
        StringAssert.Contains(ItemLine(wand), ContentGuid.Format(BuiltInActionIds.Fireball));
    }

    [TestMethod]
    public void AWandOfAToggle_OrOfSomethingThatIsntASpell_FailsItsChecks()
    {
        var context = BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 1))).Context;
        var checks = new ContentChecks(context.GameplayTags, context.ContentTypes.TextColorNames, context.Auras, context.Terrain, context.StatusEffectAppliers, context.Immunities);
        var toggleSpell = TestActivatables.Spell(new TargetingSpec(TargetShape.Self, MaximumRange: 0, Anchor: TargetAnchor.Caster)) with { Toggle = ToggleSpec.HoldsEffectsOnly };

        Assert.IsTrue(checks.ProblemsOf(ItemHolding(TestActivatables.Wand(toggleSpell))).Any(problem => problem.Contains("is a wand of", StringComparison.Ordinal) && problem.Contains("a toggle", StringComparison.Ordinal)));
        Assert.IsTrue(checks.ProblemsOf(ItemHolding(TestActivatables.Wand(TestContent.Action(BuiltInActionIds.QuickAttack)))).Any(problem => problem.Contains("isn't a spell", StringComparison.Ordinal)));
        Assert.IsEmpty(checks.ProblemsOf(TestContent.Item(BuiltInItemIds.WandOfFireball)));
    }
}
