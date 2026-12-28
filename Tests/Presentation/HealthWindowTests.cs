using Engine.Text;
using Game.Modules.Immunity;
using Game.Content;
using Engine.ECS.Systems;
using Game.Tags;
using Game.Views;
using Engine.ECS.Components;
using Game.Modules.Actions.Activators;
using Game.Modules.Burning;
using Game.Modules.Burning.Components;
using Game.Modules.Health.Components;
using Game.Modules.Inventory;
using Game.Modules.Paralysis.Components;
using Game.Modules.Poison;
using Game.Modules.Poison.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Modules.StatusEffects;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI;

namespace Tests.Presentation;

/// <summary>
/// Drives HealthWindow's pure data-assembly statics (BuildBodyPartRows/BuildStatusEffectRows)
/// directly against hand-built pools -- no GraphicsDevice-backed rendering pipeline needed, the
/// same shape InspectionWindowContentTests.ReplaceHealthEntriesWithEffectiveMaximum and
/// PlayerHealthHoverContentTests.BuildRows already use for their own body-part row assembly.
/// </summary>
[TestClass]
public sealed class HealthWindowTests
{
    private const int EntityId = 0;

    private static void BuildBodyPartRows(List<HealthWindow.BodyPartRow> rows, BodyPartTestWorld bodyPartWorld) =>
        HealthWindow.BuildBodyPartRows(rows, EntityId, new HealthView(bodyPartWorld.Components, bodyPartWorld.BodyParts, TestContent.Immunities), bodyPartWorld.BodyParts, new StatModifierView(bodyPartWorld.Components));

    [TestMethod]
    public void BuildBodyPartRows_ComplexFixture_OneRowPerBodyPart()
    {
        var bodyPartWorld = BodyPartTestWorld.WithParts(EntityId, ("Head", BodyPartType.Head, 10, 10, true), ("Torso", BodyPartType.Torso, 15, 20, true), ("Left Arm", BodyPartType.Arm, 8, 8, false), ("Right Arm", BodyPartType.Arm, 8, 8, false), ("Left Leg", BodyPartType.Leg, 4, 9, false), ("Right Leg", BodyPartType.Leg, 9, 9, false));

        List<HealthWindow.BodyPartRow> rows = [];
        BuildBodyPartRows(rows, bodyPartWorld);

        Assert.HasCount(6, rows);
        var torsoRow = rows.Single(row => row.Name == "Torso");
        Assert.AreEqual(15f, torsoRow.CurrentHealth);
        Assert.AreEqual(20f, torsoRow.MaximumHealth);
    }

    [TestMethod]
    public void BuildBodyPartRows_MaximumHealthBuffActive_ShowsEffectiveMaximumNotRaw()
    {
        // A part sitting at its raw maximum (10/10) must still read below that once a +50%
        // MaximumHealth buff makes its true cap 15 -- regression for the same bug
        // ComplexHealthHeal/BodyPartSelection/PlayerHealthHoverContent had.
        var bodyPartWorld = BodyPartTestWorld.WithParts(EntityId, ("Head", BodyPartType.Head, 10, 10, true));
        bodyPartWorld.Components.GetMultiPool<StatModifierComponent>().Add(EntityId, new StatModifierComponent(StatModifierTarget.MaximumHealth, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff,
            canModify: true, magnitude: 0.5f, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin));

        List<HealthWindow.BodyPartRow> rows = [];
        BuildBodyPartRows(rows, bodyPartWorld);

        Assert.HasCount(1, rows);
        Assert.AreEqual(10f, rows[0].CurrentHealth);
        Assert.AreEqual(15f, rows[0].MaximumHealth, "Raw maximum is 10, but a +50% buff makes the effective maximum 15.");
    }

    [TestMethod]
    public void BuildBodyPartRows_SimpleHealthFixture_OneRowNamedHP()
    {
        var bodyPartWorld = new BodyPartTestWorld();
        bodyPartWorld.Components.Merge(EntityId, new SimpleHealthComponent(currentHealth: 50, baseMaximumHealth: 100));

        List<HealthWindow.BodyPartRow> rows = [];
        BuildBodyPartRows(rows, bodyPartWorld);

        Assert.HasCount(1, rows);
        Assert.AreEqual("HP", rows[0].Name);
        Assert.AreEqual(50f, rows[0].CurrentHealth);
        Assert.AreEqual(100f, rows[0].MaximumHealth);
    }

    /// <summary>Fresh ComponentManager with every timer component pool registered -- BuildStatusEffectRows reads both presence and duration through TimerBasedStatusEffectDisplay's own GetPackedPool lookup, so the pools have to live behind a real ComponentManager instead of standing alone.</summary>
    private static ComponentManager CreateComponentManagerWithStatusEffectPools()
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 8));
        return componentManager;
    }

    /// <summary>Mirrors PoisonModule/BurningModule/ParalysisModule's own real Configure registrations -- same formulas, just assembled directly instead of via GameBootstrapper.</summary>
    private static StatusEffectDisplayRegistry CreateStatusEffectDisplayRegistry(ComponentManager componentManager)
    {
        var registry = new StatusEffectDisplayRegistry();
        registry.Register(new TimerBasedStatusEffectDisplay<PoisonTimerComponent>(StatusEffectType.Poison, PoisonEffects.MaxStacks, componentManager.GetPackedPool<PoisonTimerComponent>(),
            (poison, now) => TimedStatusEffectStacks.RemainingFrames(poison, now, PoisonEffects.TickIntervalFrames)));
        registry.Register(new TimerBasedStatusEffectDisplay<BurningTimerComponent>(StatusEffectType.Burning, BurningEffects.MaxStacks, componentManager.GetPackedPool<BurningTimerComponent>(),
            (burning, now) => FrameDeadline.Remaining(burning.NextTickFrame, now) + (burning.StackCount - 1) * BurningEffects.TickIntervalFrames));
        registry.Register(new TimerBasedStatusEffectDisplay<ParalysisTimerComponent>(StatusEffectType.Paralysis, maxStacks: 1, componentManager.GetPackedPool<ParalysisTimerComponent>(),
            (paralysis, now) => FrameDeadline.Remaining(paralysis.ExpiresAtFrame, now)));
        return registry;
    }

    [TestMethod]
    public void BuildStatusEffectRows_NoActiveEffects_Empty()
    {
        var componentManager = CreateComponentManagerWithStatusEffectPools();
        List<HealthWindow.StatusEffectRow> rows = [];
        List<StatusEffectType> scratch = [];

        HealthWindow.BuildStatusEffectRows(rows, scratch, EntityId, CreateStatusEffectDisplayRegistry(componentManager), now: 0, StatModifierPolarity.Debuff);

        Assert.IsEmpty(rows);
    }

    [TestMethod]
    public void BuildStatusEffectRows_PoisonActive_RemainingSecondsMatchesTimerFormula()
    {
        var componentManager = CreateComponentManagerWithStatusEffectPools();
        // FramesUntilNextTick 30 + (RemainingDurationTicks 3 - 1) * TickIntervalFrames 60 = 150 frames = 2.5s -> ceil to 3.
        componentManager.GetPackedPool<PoisonTimerComponent>().Add(EntityId, new PoisonTimerComponent(nextTickFrame: 30, stackCount: 1, remainingDurationTicks: 3, ActionSource.Admin));

        List<HealthWindow.StatusEffectRow> rows = [];
        List<StatusEffectType> scratch = [];
        HealthWindow.BuildStatusEffectRows(rows, scratch, EntityId, CreateStatusEffectDisplayRegistry(componentManager), now: 0, StatModifierPolarity.Debuff);

        Assert.HasCount(1, rows);
        Assert.AreEqual(StatusEffectType.Poison, rows[0].Type);
        Assert.AreEqual(3, rows[0].RemainingSeconds);
        Assert.AreEqual(1, rows[0].StackCount);
    }

    [TestMethod]
    public void BuildStatusEffectRows_BuffRows_LeaveOutEveryDebuff()
    {
        var componentManager = CreateComponentManagerWithStatusEffectPools();
        componentManager.GetPackedPool<PoisonTimerComponent>().Add(EntityId, new PoisonTimerComponent(nextTickFrame: 30, stackCount: 1, remainingDurationTicks: 3, ActionSource.Admin));
        componentManager.GetPackedPool<ParalysisTimerComponent>().Add(EntityId, new ParalysisTimerComponent(expiresAtFrame: 61));

        List<HealthWindow.StatusEffectRow> rows = [];
        List<StatusEffectType> scratch = [];
        HealthWindow.BuildStatusEffectRows(rows, scratch, EntityId, CreateStatusEffectDisplayRegistry(componentManager), now: 0, StatModifierPolarity.Buff);

        Assert.IsEmpty(rows);
    }

    [TestMethod]
    public void BuildStatusEffectRows_BurningActive_RemainingSecondsMatchesTimerFormula()
    {
        var componentManager = CreateComponentManagerWithStatusEffectPools();
        // FramesUntilNextTick 45 + (StackCount 2 - 1) * TickIntervalFrames 60 = 105 frames = 1.75s -> ceil to 2.
        componentManager.GetPackedPool<BurningTimerComponent>().Add(EntityId, new BurningTimerComponent(nextTickFrame: 45, stackCount: 2, ActionSource.Admin));

        List<HealthWindow.StatusEffectRow> rows = [];
        List<StatusEffectType> scratch = [];
        HealthWindow.BuildStatusEffectRows(rows, scratch, EntityId, CreateStatusEffectDisplayRegistry(componentManager), now: 0, StatModifierPolarity.Debuff);

        Assert.HasCount(1, rows);
        Assert.AreEqual(StatusEffectType.Burning, rows[0].Type);
        Assert.AreEqual(2, rows[0].RemainingSeconds);
        Assert.AreEqual(2, rows[0].StackCount);
    }

    [TestMethod]
    public void BuildStatusEffectRows_ParalysisActive_RemainingSecondsUsesFramesUntilNextTickDirectly()
    {
        var componentManager = CreateComponentManagerWithStatusEffectPools();
        // 61 frames = 1.017s -> ceil to 2, straight off FramesUntilNextTick (no repeating tick to add on top).
        componentManager.GetPackedPool<ParalysisTimerComponent>().Add(EntityId, new ParalysisTimerComponent(expiresAtFrame: 61));

        List<HealthWindow.StatusEffectRow> rows = [];
        List<StatusEffectType> scratch = [];
        HealthWindow.BuildStatusEffectRows(rows, scratch, EntityId, CreateStatusEffectDisplayRegistry(componentManager), now: 0, StatModifierPolarity.Debuff);

        Assert.HasCount(1, rows);
        Assert.AreEqual(StatusEffectType.Paralysis, rows[0].Type);
        Assert.AreEqual(2, rows[0].RemainingSeconds);
        Assert.AreEqual(1, rows[0].StackCount);
    }

    [TestMethod]
    [DataRow(5, "5 🔥 Burning", DisplayName = "FormatStatusEffectRow_BurningWithMultipleStacks_ShowsStackCountNoDuration")]
    [DataRow(1, "🔥 Burning", DisplayName = "FormatStatusEffectRow_BurningWithOneStack_OmitsStackCountAndDuration")]
    public void FormatStatusEffectRow_Burning_ShowsMoreThanOneStackAndNoDuration(int stackCount, string expected)
    {
        var row = new HealthWindow.StatusEffectRow(StatusEffectType.Burning, RemainingSeconds: 5, StackCount: stackCount);

        Assert.AreEqual(expected, HealthWindow.FormatStatusEffectRow(row).Text);
    }

    [TestMethod]
    [DataRow(21, "21 ☠ Poison (18s)", DisplayName = "FormatStatusEffectRow_PoisonWithMultipleStacksAndDuration_ShowsStackCountThenBracketedDuration")]
    [DataRow(1, "☠ Poison (18s)", DisplayName = "FormatStatusEffectRow_PoisonWithOneStack_OmitsStackCount")]
    public void FormatStatusEffectRow_Poison_ShowsMoreThanOneStackThenTheDuration(int stackCount, string expected)
    {
        var row = new HealthWindow.StatusEffectRow(StatusEffectType.Poison, RemainingSeconds: 18, StackCount: stackCount);

        Assert.AreEqual(expected, HealthWindow.FormatStatusEffectRow(row).Text);
    }

    /// <summary>Paralysis's own StackCount is always exactly 1 (never a stacking effect -- see ParalysisTimerComponent), so it never enters the stack-count-shown branch at all.</summary>
    [TestMethod]
    public void FormatStatusEffectRow_Paralysis_NeverShowsStackCount()
    {
        var row = new HealthWindow.StatusEffectRow(StatusEffectType.Paralysis, RemainingSeconds: 2, StackCount: 1);

        Assert.AreEqual("⚡ Paralysis (2s)", HealthWindow.FormatStatusEffectRow(row).Text);
    }

    [TestMethod]
    public void FormatStatusEffectRow_StylesItsNameAsAStatusEffectGrantLineDoes()
    {
        var row = new HealthWindow.StatusEffectRow(StatusEffectType.Poison, RemainingSeconds: 18, StackCount: 3);
        var text = HealthWindow.FormatStatusEffectRow(row);
        var granted = EffectFormatting.FormatStatusEffect("+3 ", StatusEffectType.Poison);

        Assert.AreEqual(granted.StyleAt(granted.Text.IndexOf("Poison", StringComparison.Ordinal)), text.StyleAt(text.Text.IndexOf("Poison", StringComparison.Ordinal)));
        Assert.AreEqual(TextStyle.Plain, text.StyleAt(0));
        Assert.AreEqual(TextStyle.Plain, text.StyleAt(text.Length - 1));
    }

    [TestMethod]
    public void ColumnOrder_PermanentThenTemporary_EachByWhatTheyChangeThenAdditiveThenAmount_NeverByTimeLeft()
    {
        HealthWindow.ColumnOrderKey Permanent(string subject, StatModifierOperation operation, float magnitude) => new(null, subject, operation, magnitude);
        HealthWindow.ColumnOrderKey Temporary(int frames, string subject) => new(frames, subject, StatModifierOperation.Additive, 1f);

        var expected = new[]
        {
            Permanent("Caution", StatModifierOperation.Multiplicative, 3f),
            Permanent("damage", StatModifierOperation.Additive, 1f),
            Permanent("damage", StatModifierOperation.Additive, 2f),
            Permanent("Damage", StatModifierOperation.Multiplicative, 0.5f),
            Permanent("max Health", StatModifierOperation.Additive, 5f),
            Temporary(600, "Caution"),
            Temporary(120, "damage"),
            Temporary(120, "max Health"),
            Temporary(60, "Poison"),
        };

        var shuffled = new[] { expected[7], expected[3], expected[5], expected[0], expected[8], expected[2], expected[6], expected[4], expected[1] };

        CollectionAssert.AreEqual(expected, shuffled.OrderBy(static key => key, HealthWindow.ColumnOrder.Instance).ToArray());
    }

    [TestMethod]
    public void ColumnOrderKeyOf_AModifier_IsWhatItsRowNamesAfterTheAmount()
    {
        var resist = ModifierRow(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, -0.5f, GameTags.DamageToxic);
        var timed = ModifierRow(StatModifierTarget.OutgoingDamage, StatModifierOperation.Additive, 2f) with { RemainingDurationFrames = 90 };

        Assert.AreEqual(new HealthWindow.ColumnOrderKey(null, "Toxic Resist", StatModifierOperation.Multiplicative, -0.5f), HealthWindow.ColumnOrderKeyOf(resist, Names));
        Assert.AreEqual(new HealthWindow.ColumnOrderKey(90, "Damage", StatModifierOperation.Additive, 2f), HealthWindow.ColumnOrderKeyOf(timed, Names));
    }

    [TestMethod]
    public void TryGetBodyPartBurningLine_PartHasActiveBodyPartScopedBurn_ReturnsFormattedLine()
    {
        var bodyPartBurningTimers = new List<BodyPartBurningTimerComponent>();
        // FramesUntilNextTick 45 + (StackCount 2 - 1) * TickIntervalFrames 60 = 105 frames = 1.75s -> ceil to 2 -- same formula the entity-scoped BurningTimerComponent display uses.
        bodyPartBurningTimers.Add(new BodyPartBurningTimerComponent(partId: 1, stackCount: 2, nextTickFrame: 45, ActionSource.Admin));

        var found = HealthWindow.TryGetBodyPartBurningLine(bodyPartBurningTimers, partId: 1, now: 0, out var text);

        Assert.IsTrue(found);
        Assert.AreEqual("2 🔥 Burning", text.Text);
    }

    [TestMethod]
    public void TryGetBodyPartBurningLine_DifferentPartOnFire_ThisPartReturnsFalse()
    {
        var bodyPartBurningTimers = new List<BodyPartBurningTimerComponent>();
        bodyPartBurningTimers.Add(new BodyPartBurningTimerComponent(partId: 1, stackCount: 2, nextTickFrame: 45, ActionSource.Admin));

        var found = HealthWindow.TryGetBodyPartBurningLine(bodyPartBurningTimers, partId: 0, now: 0, out var text);

        Assert.IsFalse(found);
        Assert.AreEqual(string.Empty, text.Text);
    }

    private static ItemCatalog CreateItemCatalogWithHealthPotion()
    {
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(TestContent.Item(BuiltInItemIds.HealthPotion));
        return itemCatalog;
    }

    [TestMethod]
    public void TryGetPotionCooldownLine_NoActiveCooldown_ReturnsFalse()
    {
        PotionCooldownComponent? potionCooldown = null;

        var found = HealthWindow.TryGetPotionCooldownLine(potionCooldown, CreateItemCatalogWithHealthPotion(), now: 0, out _);

        Assert.IsFalse(found);
    }

    [TestMethod]
    public void TryGetPotionCooldownLine_FramesRemainingZero_ReturnsFalse()
    {
        PotionCooldownComponent? potionCooldown = null;
        potionCooldown = new PotionCooldownComponent(totalFrames: 1200, expiresAtFrame: 0);

        var found = HealthWindow.TryGetPotionCooldownLine(potionCooldown, CreateItemCatalogWithHealthPotion(), now: 0, out _);

        Assert.IsFalse(found);
    }

    [TestMethod]
    public void TryGetPotionCooldownLine_ActiveCooldown_ReturnsFormattedLine()
    {
        PotionCooldownComponent? potionCooldown = null;
        // 121 frames = 2.017s -> ceil to 3, same PotionCooldownEffects.RemainingSeconds rounding PlayerStatusEffectsContent already relies on.
        potionCooldown = new PotionCooldownComponent(totalFrames: 1200, expiresAtFrame: 121);

        var found = HealthWindow.TryGetPotionCooldownLine(potionCooldown, CreateItemCatalogWithHealthPotion(), now: 0, out var text);

        Assert.IsTrue(found);
        Assert.AreEqual("Potion Cooldown (3s)", text.Text);
        Assert.AreEqual(new TextStyle(TextEmphasis.Bold, TextColorReference.FromPackedRgba(Color.Green.PackedValue)), text.StyleAt(0));
        Assert.AreEqual(TextStyle.Plain, text.StyleAt(text.Length - 1));
    }

    [TestMethod]
    public void TryGetPotionCooldownLine_HealthPotionNotInCatalog_UsesTheBodyTextColour()
    {
        PotionCooldownComponent? potionCooldown = null;
        potionCooldown = new PotionCooldownComponent(totalFrames: 1200, expiresAtFrame: 60);

        var found = HealthWindow.TryGetPotionCooldownLine(potionCooldown, new ItemCatalog(), now: 0, out var text);

        Assert.IsTrue(found);
        Assert.AreEqual("Potion Cooldown (1s)", text.Text);
        Assert.AreEqual(TextColorReference.FromPackedRgba(Color.White.PackedValue), text.StyleAt(0).Color);
    }

    private static List<StatModifierComponent> CreateStatModifiers() => [];

    [TestMethod]
    public void BuildModifierRows_NoActiveModifiers_Empty()
    {
        var statModifiers = CreateStatModifiers();
        List<HealthWindow.ModifierRow> rows = [];

        HealthWindow.BuildModifierRows(rows, statModifiers, StatModifierPolarity.Buff, now: 0);

        Assert.IsEmpty(rows);
    }

    [TestMethod]
    public void BuildModifierRows_TimedBuffActive_RemainingSecondsMatchesFrames()
    {
        var statModifiers = CreateStatModifiers();
        // 121 frames = 2.017s -> ceil to 3.
        statModifiers.Add(new StatModifierComponent(StatModifierTarget.MaximumHealth, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff,
            canModify: true, magnitude: 0.5f, expiresAtFrame: 121, ActionSource.Admin));

        List<HealthWindow.ModifierRow> rows = [];
        HealthWindow.BuildModifierRows(rows, statModifiers, StatModifierPolarity.Buff, now: 0);

        Assert.HasCount(1, rows);
        Assert.AreEqual(StatModifierTarget.MaximumHealth, rows[0].Target);
        Assert.AreEqual(StatModifierOperation.Multiplicative, rows[0].Operation);
        Assert.AreEqual(StatModifierPolarity.Buff, rows[0].Polarity);
        Assert.AreEqual(0.5f, rows[0].Magnitude);
        Assert.AreEqual(3, rows[0].RemainingSeconds);
    }

    [TestMethod]
    public void BuildModifierRows_PermanentDebuffActive_RemainingSecondsIsNull()
    {
        var statModifiers = CreateStatModifiers();
        statModifiers.Add(new StatModifierComponent(StatModifierTarget.MovementCooldownFrames, StatModifierOperation.Additive, StatModifierPolarity.Debuff,
            canModify: true, magnitude: 10f, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin));

        List<HealthWindow.ModifierRow> rows = [];
        HealthWindow.BuildModifierRows(rows, statModifiers, StatModifierPolarity.Debuff, now: 0);

        Assert.HasCount(1, rows);
        Assert.AreEqual(StatModifierPolarity.Debuff, rows[0].Polarity);
        Assert.IsNull(rows[0].RemainingSeconds);
    }

    [TestMethod]
    public void BuildModifierRows_TwoBuffsOnSameTarget_BothListedAsSeparateRows()
    {
        var statModifiers = CreateStatModifiers();
        statModifiers.Add(new StatModifierComponent(StatModifierTarget.OutgoingDamage, StatModifierOperation.Additive, StatModifierPolarity.Buff,
            canModify: true, magnitude: 5f, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin));
        statModifiers.Add(new StatModifierComponent(StatModifierTarget.OutgoingDamage, StatModifierOperation.Additive, StatModifierPolarity.Buff,
            canModify: true, magnitude: 2f, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin));

        List<HealthWindow.ModifierRow> rows = [];
        HealthWindow.BuildModifierRows(rows, statModifiers, StatModifierPolarity.Buff, now: 0);

        Assert.HasCount(2, rows);
    }

    [TestMethod]
    public void BuildModifierRows_WrongPolarity_Excluded()
    {
        var statModifiers = CreateStatModifiers();
        statModifiers.Add(new StatModifierComponent(StatModifierTarget.OutgoingDamage, StatModifierOperation.Additive, StatModifierPolarity.Debuff,
            canModify: true, magnitude: 2f, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin));

        List<HealthWindow.ModifierRow> rows = [];
        HealthWindow.BuildModifierRows(rows, statModifiers, StatModifierPolarity.Buff, now: 0);

        Assert.IsEmpty(rows);
    }

    [TestMethod]
    public void BuildModifierRows_AbilityScoreTarget_Excluded()
    {
        // Strength/Intelligence/etc. modifiers are AbilityScoreWindow's own territory (see
        // AbilityScoreModifierFormatter) -- HealthWindow must not duplicate them.
        var statModifiers = CreateStatModifiers();
        statModifiers.Add(new StatModifierComponent(StatModifierTarget.Strength, StatModifierOperation.Additive, StatModifierPolarity.Buff,
            canModify: true, magnitude: 3f, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin));

        List<HealthWindow.ModifierRow> rows = [];
        HealthWindow.BuildModifierRows(rows, statModifiers, StatModifierPolarity.Buff, now: 0);

        Assert.IsEmpty(rows);
    }

    [TestMethod]
    public void BuildModifierRows_ConditionTagPresent_CarriedOntoTheRow()
    {
        var statModifiers = CreateStatModifiers();
        statModifiers.Add(new StatModifierComponent(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff,
            canModify: false, magnitude: -0.5f, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin, conditionTag: GameTags.DamageToxic));

        List<HealthWindow.ModifierRow> rows = [];
        HealthWindow.BuildModifierRows(rows, statModifiers, StatModifierPolarity.Buff, now: 0);

        Assert.HasCount(1, rows);
        Assert.AreEqual(GameTags.DamageToxic, rows[0].ConditionTag);
    }

    private static readonly EffectTextNames Names = new(TestGameplayTags.BuiltIn);

    private static HealthWindow.ModifierRow ModifierRow(StatModifierTarget target, StatModifierOperation operation, float magnitude, Engine.Tags.GameplayTag conditionTag = default, int? remainingSeconds = null) =>
        new(target, operation, magnitude >= 0 ? StatModifierPolarity.Buff : StatModifierPolarity.Debuff, magnitude, conditionTag, remainingSeconds);

    [TestMethod]
    [DataRow(600, "50% 🛡 ☠ Toxic Resist (10m)", DisplayName = "FormatModifierRow_TaggedIncomingDamageReduction_TenMinutes")]
    [DataRow(45, "50% 🛡 ☠ Toxic Resist (45s)", DisplayName = "FormatModifierRow_DurationUnderSixtySeconds_StaysInSeconds")]
    [DataRow(60, "50% 🛡 ☠ Toxic Resist (1m)", DisplayName = "FormatModifierRow_DurationExactlySixtySeconds_SwitchesToMinutes")]
    public void FormatModifierRow_ADamageReduction_ReadsAsItsResistWithItsDuration(int remainingSeconds, string expected)
    {
        var row = ModifierRow(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, -0.5f, GameTags.DamageToxic, remainingSeconds);

        Assert.AreEqual(expected, HealthWindow.FormatModifierRow(row, Names).Text);
    }

    [TestMethod]
    public void FormatModifierRow_ReadsAsItemDetailsGrantsTheSameModifier()
    {
        var row = ModifierRow(StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, 0.5f, remainingSeconds: 12);
        var granted = EffectFormatting.FormatModifier(row.Target, row.Operation, row.Magnitude, row.ConditionTag, Names);

        Assert.AreEqual($"{granted.Text} (12s)", HealthWindow.FormatModifierRow(row, Names).Text);
    }

    [TestMethod]
    [DataRow(StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, 0.5f, "+50% 🗡 Damage")]
    [DataRow(StatModifierTarget.OutgoingDamage, StatModifierOperation.Additive, -1f, "-1 🗡 Damage")]
    [DataRow(StatModifierTarget.OutgoingDamage, StatModifierOperation.Additive, 2.3333333f, "+2.3 🗡 Damage")]
    [DataRow(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, -0.3f, "30% 🛡 Damage Resist")]
    [DataRow(StatModifierTarget.MaximumHealth, StatModifierOperation.Multiplicative, -0.25f, "-25% ♥ Max Health")]
    [DataRow(StatModifierTarget.ActionLockFrames, StatModifierOperation.Multiplicative, -0.1f, "-10% ⏱ Action Lock")]
    [DataRow(StatModifierTarget.MovementCooldownFrames, StatModifierOperation.Multiplicative, 9f, "x10 👣 Move Delay")]
    [DataRow(StatModifierTarget.IncomingManaDrain, StatModifierOperation.Multiplicative, -0.5f, "-50% 💧 Mana Costs")]
    [DataRow(StatModifierTarget.CritChance, StatModifierOperation.Additive, 5f, "+5 🎯 Crit Chance")]
    public void FormatModifierRow_UsesTheShortEffectWords(StatModifierTarget target, StatModifierOperation operation, float magnitude, string expected)
    {
        Assert.AreEqual(expected, HealthWindow.FormatModifierRow(ModifierRow(target, operation, magnitude), Names).Text);
    }

    [TestMethod]
    public void FormatModifierRow_AConditionTag_NamesItBeforeWhatItChanges()
    {
        var row = ModifierRow(StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, -1f, GameTags.DeliveryMelee);

        Assert.AreEqual("-100% 🗡 Melee Damage", HealthWindow.FormatModifierRow(row, Names).Text);
    }

    [TestMethod]
    public void FormatModifierRow_OnlyTheKeywordIsStyled()
    {
        var text = HealthWindow.FormatModifierRow(ModifierRow(StatModifierTarget.MaximumHealth, StatModifierOperation.Multiplicative, 0.5f, remainingSeconds: 12), Names);
        var keywordStart = text.Text.IndexOf("Max Health", StringComparison.Ordinal);

        Assert.AreEqual(TextStyle.Plain, text.StyleAt(0));
        Assert.AreEqual(EffectKeywords.Style(GameTextColorNames.Health), text.StyleAt(keywordStart));
        Assert.AreEqual(TextStyle.Plain, text.StyleAt(text.Length - 1));
    }

    private static List<ActiveImmunity> CreateImmunities() => [];

    private static ImmunityDefinition Immunity(Guid immunityId) => TestImmunities.Catalog.Get(TestImmunities.Catalog.GetId(immunityId));

    [TestMethod]
    public void BuildImmunityRows_NoActiveImmunities_Empty()
    {
        var immunities = CreateImmunities();
        List<HealthWindow.ImmunityRow> rows = [];

        HealthWindow.BuildImmunityRows(rows, immunities, now: 0);

        Assert.IsEmpty(rows);
    }

    [TestMethod]
    public void BuildImmunityRows_TwoActiveImmunities_OneRowEach()
    {
        var immunities = CreateImmunities();
        immunities.Add(new ActiveImmunity(Immunity(BuiltInImmunityIds.Fire), ExpiresAtFrame: 36_000));
        immunities.Add(new ActiveImmunity(Immunity(BuiltInImmunityIds.Toxic), ExpiresAtFrame: 36_000));

        List<HealthWindow.ImmunityRow> rows = [];
        HealthWindow.BuildImmunityRows(rows, immunities, now: 0);

        Assert.HasCount(2, rows);
    }

    [TestMethod]
    public void BuildImmunityRows_PermanentImmunity_RemainingSecondsIsNull()
    {
        var immunities = CreateImmunities();
        immunities.Add(new ActiveImmunity(Immunity(BuiltInImmunityIds.Electrical), FrameDeadline.Never));

        List<HealthWindow.ImmunityRow> rows = [];
        HealthWindow.BuildImmunityRows(rows, immunities, now: 0);

        Assert.HasCount(1, rows);
        Assert.IsNull(rows[0].RemainingSeconds);
    }

    [TestMethod]
    public void BuildImmunitySourceRows_NamesEachSourceWithItsOwnTimeLeft()
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 10));
        componentManager.Keys.Issue(1);
        var playerSource = ActionSource.FromEntity(componentManager, componentManager.Keys, 1, TestSources.NamingIn(componentManager), new SourceCause(SourceCauseKind.Race, "Player"));
        var potionSource = ActionSource.FromEntity(componentManager, componentManager.Keys, 1, TestSources.NamingIn(componentManager), new SourceCause(SourceCauseKind.Item, "Fire Ward"));
        List<ActiveImmunity> instances =
        [
            new(Immunity(BuiltInImmunityIds.Fire), FrameDeadline.Never, playerSource),
            new(Immunity(BuiltInImmunityIds.Fire), ExpiresAtFrame: 700, potionSource),
        ];

        var rows = HealthWindow.BuildImmunitySourceRows(instances, TestActionSources.Naming(entityKeys: componentManager.Keys), entityId: 1, now: 100);

        Assert.HasCount(2, rows);
        Assert.AreEqual("Player", rows[0].LeftText.Text);
        Assert.AreEqual(ModifierDisplayFormatting.FormatDuration(null), rows[0].RightText.Text);
        Assert.AreEqual("Fire Ward", rows[1].LeftText.Text);
        Assert.AreEqual(ModifierDisplayFormatting.FormatDuration(600), rows[1].RightText.Text);
    }

    [TestMethod]
    public void AnImmunitysTooltip_IsTitledByItsRow_ThenWhatItStopsAndItsTimeLeft_ThenAnEmptyLineBeforeItsSources()
    {
        var sourceRows = new List<global::UIEngine.UI.TooltipRow> { new("Player", "Permanent", Microsoft.Xna.Framework.Color.White) };

        var tooltip = HeldEffectTooltip.Immunity(Immunity(BuiltInImmunityIds.Fire), 300, sourceRows, EffectTextNames.None);

        Assert.AreEqual("🔥 Fire Immunity", tooltip.Title.Text);
        Assert.AreEqual("Damage: 🔥 Fire\nStatus effects: 🔥 Burning\n5m remaining\n", tooltip.Body.Text);
        Assert.AreSame<object>(sourceRows, tooltip.Rows);
    }

    [TestMethod]
    public void FormatImmunityRow_ReadsAsAnImmunityGrantLine_WithHowLongItLasts()
    {
        var text = HealthWindow.FormatImmunityRow(new HealthWindow.ImmunityRow(Immunity(BuiltInImmunityIds.Fire), 300));

        Assert.AreEqual("🔥 Fire Immunity (5m)", text.Text);
        Assert.AreEqual(EffectKeywords.Style(GameTextColorNames.Fire), text.StyleAt(text.Text.IndexOf("Fire", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void FormatImmunityRow_APermanentImmunity_HasNoDuration()
    {
        Assert.AreEqual("☇ Electrical Immunity", HealthWindow.FormatImmunityRow(new HealthWindow.ImmunityRow(Immunity(BuiltInImmunityIds.Electrical), null)).Text);
    }

    [TestMethod]
    public void ColumnOrderKeyOf_AnImmunity_IsWhatItsRowReadsAfterTheIcon()
    {
        var row = new HealthWindow.ImmunityRow(Immunity(BuiltInImmunityIds.Fire), null);
        var rowText = HealthWindow.FormatImmunityRow(row).Text;

        Assert.AreEqual(rowText[(rowText.IndexOf(' ') + 1)..], HealthWindow.ColumnOrderKeyOf(row).Subject);
    }

    [TestMethod]
    public void FormatImmunityRow_AStatusOnlyImmunity_TakesItsStatusColour()
    {
        var statusOnly = new ImmunityDefinition(Guid.NewGuid(), "Paralysis", default, [StatusEffectType.Paralysis]);
        var text = HealthWindow.FormatImmunityRow(new HealthWindow.ImmunityRow(statusOnly, null));

        Assert.AreEqual(EffectKeywords.Style(EffectKeywords.StatusColorOf(StatusEffectType.Paralysis)), text.StyleAt(text.Text.IndexOf("Paralysis", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void FormatImmunityRow_Electrical_TakesLightningsColour()
    {
        var text = HealthWindow.FormatImmunityRow(new HealthWindow.ImmunityRow(Immunity(BuiltInImmunityIds.Electrical), null));

        Assert.AreEqual(EffectKeywords.Style(GameTextColorNames.Lightning), text.StyleAt(text.Text.IndexOf("Electrical", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void DescribeImmunity_ListsTheDamageItStops_ThenTheStatusEffects()
    {
        var names = new EffectTextNames(TestGameplayTags.BuiltIn);

        var text = EffectFormatting.DescribeImmunity(Immunity(BuiltInImmunityIds.Electrical), names);

        Assert.AreEqual("Damage: ☇ Lightning\nStatus effects: ⚡ Paralysis", text.Text);
    }
}
