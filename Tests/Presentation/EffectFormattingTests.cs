using Engine.Tags;
using Game.Modules.Immunity;
using Engine.Text;
using Game.Bootstrap;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules;
using Game.Modules.Actions;
using Game.Modules.Actions.Effects;
using Game.Modules.Auras;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.Inventory;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Tags;
using Presentation.Rendering;
using Presentation.UI;
using Presentation.UI.Details;

namespace Tests.Presentation;

/// <summary>Every effect entry reads as one short line, its keyword bold in its colour, the same in either mode, with the names a session's catalogs give.</summary>
[TestClass]
public sealed class EffectFormattingTests
{
    private static readonly Lazy<GameBuildPassResult> Build = new(() => BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()));

    private static GameModuleContext Context => Build.Value.Context;

    private static EffectTextNames Names => new(Context.GameplayTags, Context.Terrain, Context.StatusEffectDisplays, Immunities: Context.Immunities);

    private static FormattedText Simple(IEffectEntry entry) => EffectFormatting.FormatEntry(entry, new EffectTextContext(Names, DetailsMode.Simple));

    private static FormattedText Advanced(IEffectEntry entry) => EffectFormatting.FormatEntry(entry, new EffectTextContext(Names, DetailsMode.Advanced));

    private static string SimpleText(IEffectEntry entry) => Simple(entry).Text;

    private static string AdvancedText(IEffectEntry entry) => Advanced(entry).Text;

    /// <summary>The style of the first character of keyword in line.</summary>
    private static TextStyle StyleOf(FormattedText line, string keyword)
    {
        var index = line.Text.IndexOf(keyword, StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, index, $"'{keyword}' is not in '{line.Text}'.");
        return line.StyleAt(index);
    }

    private static TextStyle Keyword(string? colorName) => EffectKeywords.Style(colorName);

    private static ActionDefinition Action(string name) => Context.Actions.Definitions.Single(action => action.Name == name);

    private static IEnumerable<(IEffectEntry Entry, string HeldBy)> EveryBuiltInEntry()
    {
        var entries = new List<(IEffectEntry, string)>();
        foreach (var action in Context.Actions.Definitions)
        {
            EffectEntries.ForEach(action, entry => entries.Add((entry, $"Action '{action.Name}'")));
        }

        foreach (var item in Context.Items.Definitions)
        {
            EffectEntries.ForEach(item, entry => entries.Add((entry, $"Item '{item.Name}'")));
        }

        for (var terrainTypeId = 1; terrainTypeId <= Context.Terrain.Count; terrainTypeId++)
        {
            if (Context.Terrain.TryGet((ushort)terrainTypeId, out var terrain))
            {
                EffectEntries.ForEach(terrain.Effects, entry => entries.Add((entry, $"Terrain '{terrain.Name}'")));
            }
        }

        for (var auraId = 0; auraId < Context.Auras.Count; auraId++)
        {
            var aura = Context.Auras.Get((byte)auraId);
            EffectEntries.ForEach(aura.Effects, entry => entries.Add((entry, $"Aura '{aura.Name}'")));
        }

        return entries;
    }

    [TestMethod]
    public void NoBuiltInEntry_FormatsAsItsTypeName_InEitherMode()
    {
        var entries = EveryBuiltInEntry().ToList();
        Assert.IsNotEmpty(entries);

        foreach (var (entry, heldBy) in entries)
        {
            var typeName = entry.GetType().Name;
            Assert.AreNotEqual(typeName, SimpleText(entry), $"{heldBy}: {typeName} has no simple text.");
            Assert.AreNotEqual(typeName, AdvancedText(entry), $"{heldBy}: {typeName} has no advanced text.");
        }
    }

    [TestMethod]
    public void BothModes_WordAndColourEveryLineTheSame()
    {
        foreach (var (entry, heldBy) in EveryBuiltInEntry())
        {
            Assert.AreEqual(Simple(entry), Advanced(entry), heldBy);
        }
    }

    [TestMethod]
    public void NoBuiltInLine_HasAnEmptyTooltip_AndOneWithNothingToSayHasNone()
    {
        foreach (var (entry, heldBy) in EveryBuiltInEntry())
        {
            foreach (var stat in ItemComparisonStatExtraction.ExtractEntryStats(entry, Names, DetailsMode.Advanced))
            {
                Assert.IsFalse(stat.TooltipText is { IsEmpty: true }, $"{heldBy}: '{stat.DisplayText}' has an empty tooltip.");
                Assert.IsFalse(stat.TooltipTitle is { IsEmpty: true }, $"{heldBy}: '{stat.DisplayText}' has an empty tooltip title.");
            }
        }

        Assert.IsNull(ItemComparisonStatExtraction.ExtractEntryStats(Action("Ring of Lava").Effects[0].Entries[0], Names, DetailsMode.Simple).Single().TooltipText);
    }

    [TestMethod]
    public void TheCurePoisonPotion_CuresPoison_AndGrantsAnImmunityForItsDuration()
    {
        var entries = TestContent.Item(BuiltInItemIds.CurePoisonPotion).Effects[0].Entries;

        Assert.AreEqual("Cures ☠ Poison", SimpleText(entries[0]));
        Assert.AreEqual("☠ Toxic Immunity (5m)", SimpleText(entries[1]));
        Assert.AreEqual(Keyword(GameTextColorNames.Toxic), StyleOf(Simple(entries[1]), "Toxic"));
        Assert.IsTrue(StyleOf(Simple(entries[1]), "Immunity").IsPlain);
    }

    [TestMethod]
    public void AnImmunityGrantsLine_CarriesTheTooltipItsHeldRowShows()
    {
        var grant = new ImmunityGrant(BuiltInImmunityIds.Fire, 300);

        var stat = ItemComparisonStatExtraction.ExtractEntryStats(grant, Names, DetailsMode.Simple).Single();

        Assert.AreEqual(EffectFormatting.DescribeImmunity(Context.Immunities.Get(Context.Immunities.GetId(BuiltInImmunityIds.Fire)), Names), stat.TooltipText);
        Assert.AreEqual("Damage: 🔥 Fire\nStatus effects: 🔥 Burning", stat.TooltipText?.Text);
        Assert.AreEqual("🔥 Fire Immunity", stat.TooltipTitle?.Text);
    }

    [TestMethod]
    public void AStatusEffectGrantsLine_IsTitledByTheEffect_AndSaysWhatItDoes()
    {
        var stat = ItemComparisonStatExtraction.ExtractEntryStats(new StatusEffectGrant(StatusEffectType.Poison, 2), Names, DetailsMode.Simple).Single();

        Assert.AreEqual("☠ Poison", stat.TooltipTitle?.Text);
        Assert.AreEqual("Takes 1 ☠ toxic damage per stack every second until it wears off.", stat.TooltipText?.Text);
    }

    [TestMethod]
    public void AModifierGrantsLine_IsTitledByWhatItChanges_AndSaysWhatItDoes()
    {
        var grant = new StatModifierGrant(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, CanModify: true, -0.5f, DurationFrames: 600, ConditionTag: GameTags.DamageFire);

        var stat = ItemComparisonStatExtraction.ExtractEntryStats(grant, Names, DetailsMode.Simple).Single();

        Assert.AreEqual("🛡 🔥 Fire Resist", stat.TooltipTitle?.Text);
        Assert.AreEqual("Takes less 🔥 fire damage, including status effects (min 1).", stat.TooltipText?.Text);
    }

    [TestMethod]
    public void AnImmunityWithNoDuration_SaysNone()
    {
        Assert.AreEqual("☠ Toxic Immunity", SimpleText(new ImmunityGrant(BuiltInImmunityIds.Toxic)));
    }

    [TestMethod]
    public void TheNullZones_PreventTheirTagsByTheirPlurals_ForTheirDuration()
    {
        var antiMagic = TestContent.Aura(BuiltInAuraIds.AntiMagic).Effects[0].Entries[0];

        Assert.AreEqual("No spells (2s)", SimpleText(antiMagic));

        var scrollsAndTomes = new ActivationDisableGrant(GameplayTagQuery.Any([GameTags.ItemConsumableScroll, GameTags.ItemConsumableTome]), DurationFrames: 90);
        var simple = SimpleText(scrollsAndTomes);
        Assert.IsTrue(simple is "No scrolls and tomes (2s)" or "No tomes and scrolls (2s)", simple);
    }

    [TestMethod]
    public void ADisableWithoutADeclaredPlural_UsesTheDisplayName_AndNamesWhatItExcepts()
    {
        var disable = new ActivationDisableGrant(new GameplayTagQuery(requireAny: [GameTags.Magic], exclude: [GameTags.ItemWand]), DurationFrames: 600);

        Assert.AreEqual("No magic except wands (10s)", SimpleText(disable));
    }

    [TestMethod]
    public void ATerrainChange_NamesTheTerrain_InItsContactsDamageColour()
    {
        var ringOfLava = Action("Ring of Lava").Effects[0].Entries[0];

        Assert.AreEqual("Ground becomes Lava", SimpleText(ringOfLava));
        Assert.AreEqual(Keyword(GameTextColorNames.Fire), StyleOf(Simple(ringOfLava), "Lava"));
        var unknown = new Guid("5d1a7c3e-92b4-4e08-a6f1-3c8e0d2b9f47");
        Assert.AreEqual($"Ground becomes {unknown}", EffectFormatting.FormatEntry(new TerrainChange(unknown), new EffectTextContext(EffectTextNames.None, DetailsMode.Simple)).Text);
    }

    [TestMethod]
    public void AMapLayerMove_AndASense_AreNamed()
    {
        Assert.AreEqual("Rise one layer", SimpleText(new LayerChange(LayerDirection.Up)));
        Assert.AreEqual("Sink one layer", SimpleText(new LayerChange(LayerDirection.Down)));
        Assert.AreEqual("Sky Sense", SimpleText(new LayerSenseGrant(Game.Modules.Sight.LayerSense.Sky)));
        Assert.AreEqual("Earth Sense", SimpleText(new LayerSenseGrant(Game.Modules.Sight.LayerSense.Earth)));
    }

    [TestMethod]
    public void ASizeChange_NamesItsWay_AndHowLongItLasts()
    {
        Assert.AreEqual("Grow one size (10s)", SimpleText(new SizeChange(Game.Modules.Core.Components.SizeChangeDirection.Grow, DurationFrames: 600)));
        Assert.AreEqual("Shrink one size (10s)", SimpleText(new SizeChange(Game.Modules.Core.Components.SizeChangeDirection.Shrink, DurationFrames: 600)));
    }

    [TestMethod]
    public void Dodge_StepsOneTile()
    {
        Assert.AreEqual("Dodge one tile", SimpleText(new DodgeActivation()));
    }

    [TestMethod]
    public void AStatusGrant_AddsItsStacks_ATopUpNamesItsCap_AndADurationGoesLast()
    {
        var topUp = new StatusEffectGrant(StatusEffectType.Poison, StackCount: 5, Mode: StatusEffectGrantMode.TopUpTo, BodyPart: BodyPartTargeting.Random, DurationTicks: 6);

        Assert.AreEqual("+5 ☠ Poison (max 5, 6s)", SimpleText(topUp));
        Assert.AreEqual("+5 ☠ Poison (max 5)", SimpleText(topUp with { DurationTicks = null }));
        Assert.AreEqual("+1 🔥 Burning", SimpleText(new StatusEffectGrant(StatusEffectType.Burning)));
        Assert.AreEqual("+2 ☠ Poison (6 ticks)", EffectFormatting.FormatEntry(new StatusEffectGrant(StatusEffectType.Poison, 2, DurationTicks: 6), new EffectTextContext(EffectTextNames.None, DetailsMode.Simple)).Text);
        Assert.AreEqual(Keyword(GameTextColorNames.Fire), StyleOf(Simple(new StatusEffectGrant(StatusEffectType.Burning)), "Burning"));
    }

    [TestMethod]
    public void Damage_ShowsItsAmounts_AndNeverWhereItLands()
    {
        Assert.AreEqual("35-40 ⚔ damage", SimpleText(new DirectDamage(GameTags.DamagePhysical, 35, 40)));
        Assert.AreEqual("5 + 10% max health ⚔ damage", SimpleText(new DirectDamage(GameTags.DamagePhysical, 5, 5, percentageDamage: 0.1f)));
        Assert.AreEqual("10% max health ⚔ damage", SimpleText(new DirectDamage(GameTags.DamagePhysical, 0, 0, percentageDamage: 0.1f)));
        Assert.AreEqual("3 ⚔ damage", AdvancedText(new DirectDamage(GameTags.DamagePhysical, 3, 3, bodyPart: BodyPartTargeting.Of(BodyPartType.Foot))));
        Assert.AreEqual("3 ⚔ damage", AdvancedText(new DirectDamage(GameTags.DamagePhysical, 3, 3, bodyPartTargetMode: BodyPartTargetMode.All)));
    }

    [TestMethod]
    public void Damage_NamesItsType_InTheTypesColour_ThenDamage()
    {
        AssertDamageLine(Action("Fire Fan"), "fire", GameTextColorNames.Fire);
        AssertDamageLine(Action("Lightning Bolt"), "lightning", GameTextColorNames.Lightning);

        var physical = ItemComparisonStatExtraction.ExtractEffectStats(Action("Power Attack"), Names, DetailsMode.Simple).Single(stat => stat.Key.StartsWith("effect:damage:", StringComparison.Ordinal)).DisplayText;
        Assert.DoesNotContain("physical", physical.Text, physical.Text);
        Assert.AreEqual(Keyword(null), StyleOf(physical, "damage"));

        var magic = Simple(new DirectDamage(GameTags.DamageMagic, 3, 3));
        Assert.AreEqual("3 ✦ magic damage", magic.Text);
        Assert.AreEqual(Keyword(GameTextColorNames.Magic), StyleOf(magic, "magic"));
        Assert.IsTrue(StyleOf(magic, "3").IsPlain);
    }

    [TestMethod]
    public void APhysicalSubtype_IsNamed_InWhite()
    {
        var blunt = Simple(new DirectDamage(GameTags.DamagePhysicalBlunt, 4, 4));

        Assert.AreEqual("4 ⚔ blunt damage", blunt.Text);
        Assert.AreEqual(Keyword(null), StyleOf(blunt, "blunt"));
        Assert.AreEqual("4 ⚔ damage", SimpleText(new DirectDamage(GameTags.DamagePhysical, 4, 4)));
    }

    [TestMethod]
    public void AHitOfSeveralTypes_OnOneLine_IsEachTypesLine_InItsOwnColour()
    {
        var line = Simple(new DirectDamage([new DamagePortion(GameTags.DamageFire, 2, 3), new DamagePortion(GameTags.DamageBlast, 1, 1)]));

        Assert.AreEqual("2-3 🔥 fire damage, 1 💥 blast damage", line.Text);
        Assert.AreEqual(Keyword(GameTextColorNames.Fire), StyleOf(line, "fire"));
        Assert.AreEqual(Keyword(GameTextColorNames.Blast), StyleOf(line, "blast"));
    }

    [TestMethod]
    public void WhatIsColouredByItsDamage_TakesTheColourOfTheFirstHitsFirstType()
    {
        var fireball = Action("Fireball");
        Assert.AreEqual(Keyword(GameTextColorNames.Fire), StyleOf(Simple(new SpellGrant(fireball)), fireball.Name));
        Assert.IsTrue(StyleOf(Simple(new SpellGrant(Action("Heal"))), "Heal").Color.IsNone);
        Assert.AreEqual(GameTextColorNames.Fire, Names.TerrainColorOf(Game.Terrain.BuiltInTerrainIds.Lava));
        Assert.AreEqual(Keyword(GameTextColorNames.Lightning), StyleOf(Simple(new StatusEffectGrant(StatusEffectType.Paralysis)), "Paralysis"));
    }

    private static void AssertDamageLine(ActionDefinition action, string typeWord, string colorName)
    {
        var line = ItemComparisonStatExtraction.ExtractEffectStats(action, Names, DetailsMode.Simple).Single(stat => stat.Key.StartsWith("effect:damage:", StringComparison.Ordinal)).DisplayText;
        StringAssert.EndsWith(line.Text, $" {typeWord} damage", action.Name);
        Assert.AreEqual(Keyword(colorName), StyleOf(line, typeWord), action.Name);
        Assert.AreEqual(Keyword(null), StyleOf(line, "damage"), action.Name);
    }

    [TestMethod]
    public void Healing_IsHealInTheHealthColour_AndNeverWhereItLands()
    {
        var heal = new DirectHeal(0.5f);

        Assert.AreEqual("50% Heal", SimpleText(heal));
        Assert.AreEqual("50% Heal", AdvancedText(heal with { BodyPartTargetMode = BodyPartTargetMode.LowestPercentage }));
        Assert.AreEqual("16 Heal", SimpleText(new DirectHeal(0f, FlatAmount: 16f)));
        Assert.AreEqual(Keyword(GameTextColorNames.Health), StyleOf(Simple(heal), "Heal"));
    }

    [TestMethod]
    public void Costs_NameTheResource_InItsColour()
    {
        var manaDrain = Simple(new ManaDrain(3));
        Assert.AreEqual("Mana Drain 3", manaDrain.Text);
        Assert.AreEqual(Keyword(GameTextColorNames.Mana), StyleOf(manaDrain, "Mana"));
        Assert.AreEqual("Health Drain 2", SimpleText(new HealthDrain(2)));
        Assert.AreEqual("25% Mana", SimpleText(new DirectManaRestore(0.25f)));
    }

    [TestMethod]
    public void AStatModifier_IsItsAmountAndShortSubject_ItsDurationLast()
    {
        var dread = TestContent.Aura(BuiltInAuraIds.DreadAura).Effects[0].Entries[0];
        Assert.AreEqual("x4 😨 Caution (2s)", SimpleText(dread));
        Assert.AreEqual(Keyword(null), StyleOf(Simple(dread), "Caution"));

        var fireDamage = new StatModifierGrant(StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, CanModify: true, Magnitude: 1f, DurationFrames: 7200, ConditionTag: GameTags.DamageFire);
        Assert.AreEqual("x2 🗡 🔥 Fire Damage (2m)", SimpleText(fireDamage));
        Assert.AreEqual(Keyword(GameTextColorNames.Fire), StyleOf(Simple(fireDamage), "Fire Damage"));
        Assert.AreEqual("+50% 🗡 Damage (10s)", SimpleText(fireDamage with { Magnitude = 0.5f, DurationFrames = 600, ConditionTag = default }));
        Assert.AreEqual("+3 ★ Strength (permanent)", SimpleText(fireDamage with { Target = StatModifierTarget.Strength, Operation = StatModifierOperation.Additive, Magnitude = 3f, DurationFrames = null, ConditionTag = default }));
    }

    [TestMethod]
    public void Qualifiers_AreLockedDurationWithItsTooltip_ForAFixedDurationOnly()
    {
        var dread = TestContent.Aura(BuiltInAuraIds.DreadAura).Effects[0].Entries[0];
        CollectionAssert.AreEqual(new[] { (EffectFormatting.LockedDuration, (string?)EffectFormatting.LockedDurationTooltip) }, EffectFormatting.AdvancedQualifiers(dread).ToList());

        var insulation = TestContent.Item(BuiltInItemIds.ResistanceTestPotion).Effects[0].Entries[0];
        Assert.IsEmpty(EffectFormatting.AdvancedQualifiers(insulation));

        var antiMagic = TestContent.Aura(BuiltInAuraIds.AntiMagic).Effects[0].Entries[0];
        CollectionAssert.AreEqual(new[] { (EffectFormatting.LockedDuration, (string?)EffectFormatting.LockedDurationTooltip) }, EffectFormatting.AdvancedQualifiers(antiMagic).ToList());

        Assert.IsEmpty(EffectFormatting.AdvancedQualifiers(new DirectDamage(GameTags.DamagePhysical, 1, 1)));
    }

    [TestMethod]
    public void QualifierLines_FollowTheirEntry_InAdvancedMode_Only()
    {
        var dread = TestContent.Aura(BuiltInAuraIds.DreadAura);

        var advanced = ItemComparisonStatExtraction.ExtractEffectStats(dread.Effects, Names, DetailsMode.Advanced);
        Assert.HasCount(2, advanced);
        Assert.AreEqual("x4 😨 Caution (2s)", advanced[0].DisplayText.Text);
        Assert.AreEqual(EffectFormatting.LockedDuration, advanced[1].DisplayText.Text);
        Assert.AreEqual(EffectFormatting.LockedDurationTooltip, advanced[1].TooltipText);

        Assert.HasCount(1, ItemComparisonStatExtraction.ExtractEffectStats(dread.Effects, Names, DetailsMode.Simple));
    }

    [TestMethod]
    public void ADamageReduction_ReadsAsAResist_InTheTypesColour()
    {
        var insulation = Simple(TestContent.Item(BuiltInItemIds.ResistanceTestPotion).Effects[0].Entries[0]);

        Assert.AreEqual("50% 🛡 🔥 Fire Resist (10m)", insulation.Text);
        Assert.AreEqual(Keyword(GameTextColorNames.Fire), StyleOf(insulation, "Fire"));
    }

    [TestMethod]
    public void AnAuraGrant_IsOneLine_ItsDotAndNameInItsGlowColour()
    {
        var torch = TestContent.Item(BuiltInItemIds.ScrollOfTorch);
        var torchLine = Simple(torch.Effects[0].Entries[0]);
        Assert.AreEqual("● Size 3 Light Aura (10s)", torchLine.Text);
        var glow = TestContent.Aura(BuiltInAuraIds.TorchLight).GlowColor.PackedValue;
        Assert.AreEqual(glow, StyleOf(torchLine, "●").Color.PackedRgba);
        Assert.AreEqual(new TextStyle(TextEmphasis.Bold, TextColorReference.FromPackedRgba(glow)), StyleOf(torchLine, "Light"));
        Assert.IsTrue(StyleOf(torchLine, "Size").IsPlain);

        var toxicIdol = TestContent.Item(BuiltInItemIds.ToxicIdol);
        var itemDetailsLines = ItemComparisonStatExtraction.ExtractEffectStats(toxicIdol, Names, DetailsMode.Simple);
        Assert.HasCount(1, itemDetailsLines);
        Assert.AreEqual("● Size 4 Poison Aura", itemDetailsLines[0].DisplayText.Text);
        Assert.AreEqual(16, itemDetailsLines[0].ComparableValue);
    }

    [TestMethod]
    public void AChainedEffect_IsItsChanceThenItsEntries()
    {
        var chained = new ChainedEffect(0.25f, [new Effect([new StatusEffectGrant(StatusEffectType.Burning, 3)])]);
        var line = Simple(chained);

        Assert.AreEqual("25%: +3 🔥 Burning", line.Text);
        Assert.AreEqual(Keyword(GameTextColorNames.Fire), StyleOf(line, "Burning"));
    }

    [TestMethod]
    public void AnAurasStrengthLines_DescribeItsStrength_AndAGlowOnlyAuraHasNone()
    {
        CollectionAssert.AreEqual(new[] { "Effects scale with its strength", "Strength fading to the edge of its reach" }, AuraDetailsContent.StrengthLines(TestContent.Aura(BuiltInAuraIds.ToxicIdolPoison)).ToList());
        CollectionAssert.AreEqual(new[] { "Full strength to the edge of its reach" }, AuraDetailsContent.StrengthLines(TestContent.Aura(BuiltInAuraIds.DreadAura)).ToList());
        Assert.IsEmpty(AuraDetailsContent.StrengthLines(TestContent.Aura(BuiltInAuraIds.TorchLight)));
    }

    [TestMethod]
    [DataRow(60, "1s")]
    [DataRow(61, "2s")]
    [DataRow(3540, "59s")]
    [DataRow(3600, "1m")]
    [DataRow(5400, "2m")]
    [DataRow(36000, "10m")]
    [DataRow(216000, "1h")]
    public void Durations_ReadInTheLargestWholeUnit_RoundedUp(int frames, string expected)
    {
        Assert.AreEqual(expected, EffectFormatting.FormatDuration(frames));
    }

    [TestMethod]
    public void AStatusEffectsName_FollowsItsGlyph_InItsColour_TheGlyphNeverBold()
    {
        var line = Simple(new StatusEffectGrant(StatusEffectType.Poison));
        var glyphStyle = StyleOf(line, StatusEffectTypeFacts.GlyphOf(StatusEffectType.Poison));

        Assert.AreEqual("+1 ☠ Poison", line.Text);
        Assert.AreEqual(Keyword(GameTextColorNames.Toxic) with { Emphasis = TextEmphasis.None, Icon = PresentationSpriteIds.ToxicDamage }, glyphStyle);
        Assert.AreEqual(Keyword(GameTextColorNames.Toxic), StyleOf(line, "Poison"));
    }

    [TestMethod]
    [DataRow(StatModifierTarget.OutgoingDamage, 0.5f, "", "Deals more damage.")]
    [DataRow(StatModifierTarget.IncomingDamage, -0.5f, "Damage.Fire", "Takes less 🔥 fire damage, including status effects (min 1).")]
    [DataRow(StatModifierTarget.IncomingDamage, 0.5f, "Damage.Toxic", "Takes more ☠ toxic damage, including status effects.")]
    [DataRow(StatModifierTarget.IncomingDamage, -0.5f, "Damage.Physical", "Takes less ⚔ physical damage.")]
    [DataRow(StatModifierTarget.OutgoingDamage, 0.25f, "Delivery.Melee", "Deals more damage (Melee only).")]
    [DataRow(StatModifierTarget.MovementCooldownFrames, 0.5f, "", "Moves slower.")]
    [DataRow(StatModifierTarget.ActionLockFrames, -2f, "", "Acts faster.")]
    [DataRow(StatModifierTarget.MaximumHealth, -10f, "", "Has less maximum health.")]
    [DataRow(StatModifierTarget.BehaviorCaution, 3f, "", "Is more likely to choose a cautious action.")]
    [DataRow(StatModifierTarget.Strength, 2f, "", "Raises Strength.")]
    public void AModifiersDescription_SaysWhetherItRaisesOrLowersWhatItChanges(StatModifierTarget target, float magnitude, string conditionTagName, string expected)
    {
        var conditionTag = conditionTagName.Length == 0 ? GameplayTag.None : GameplayTag.Get(conditionTagName);

        Assert.AreEqual(expected, EffectFormatting.DescribeModifier(target, magnitude, conditionTag, Names).Text);
    }

    [TestMethod]
    public void EveryModifierTarget_HasASentenceOfItsOwn()
    {
        foreach (var target in Enum.GetValues<StatModifierTarget>())
        {
            Assert.IsFalse(EffectFormatting.DescribeModifier(target, 1f, GameplayTag.None, Names).Text.StartsWith("Changes ", StringComparison.Ordinal), target.ToString());
        }
    }

    [TestMethod]
    public void EveryBuiltInDamageType_HasItsIconBeforeItsName_InEveryKindOfText()
    {
        foreach (var damageType in GameTags.DamageTypes.Concat([GameTags.DamagePhysicalSlashing]))
        {
            var icon = HeldEffectIcons.DamageType(damageType)!.Value.Glyph;
            var name = Names.DisplayNameOf(damageType);
            var lowerName = name.ToLowerInvariant();

            StringAssert.Contains(SimpleText(new DirectDamage(damageType, 1, 1)), damageType == GameTags.DamagePhysical ? $"{icon} damage" : $"{icon} {lowerName} damage");
            Assert.AreEqual($"50% 🛡 {icon} {name} Resist", EffectFormatting.FormatModifier(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, -0.5f, damageType, Names).Text);
            Assert.AreEqual($"Deals more {icon} {lowerName} damage.", EffectFormatting.DescribeModifier(StatModifierTarget.OutgoingDamage, 1f, damageType, Names).Text);
            Assert.AreEqual($"Damage: {icon} {name}", EffectFormatting.DescribeImmunity(new ImmunityDefinition(Guid.NewGuid(), "Test", GameplayTagSet.Create([damageType]), []), Names).Text);
            Assert.AreEqual($"{icon} {name}", EffectFormatting.AppendTagName(new FormattedTextBuilder(), damageType, Names).Build().Text);
            Assert.AreEqual($"Modifier ({icon} {name}): +2", PreviewedValueText.ContributionText(new ValueContribution(ValueContributionKind.Modifier, StatModifierOperation.Additive, 2f, ConditionTag: damageType), Names).Text);
        }
    }

    [TestMethod]
    public void WhereverADamageTypeOrStatusEffectIsNamed_ItsIconIsItsSprite()
    {
        FormattedText[] fireTexts =
        [
            EffectFormatting.FormatEntry(new DirectDamage(GameTags.DamageFire, 4, 4), new EffectTextContext(Names, DetailsMode.Simple)),
            EffectFormatting.FormatModifier(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, -0.5f, GameTags.DamageFire, Names),
            EffectFormatting.DescribeModifier(StatModifierTarget.OutgoingDamage, 1f, GameTags.DamageFire, Names),
            EffectFormatting.FormatImmunity(new ImmunityDefinition(Guid.NewGuid(), "Test", GameplayTagSet.Create([GameTags.DamageFire]), [])),
            EffectFormatting.AppendStatusEffectName(new FormattedTextBuilder(), StatusEffectType.Burning, isBold: true).Build(),
            AuthoredText.Parse("a [color=Fire]fire[/color]"),
        ];

        foreach (var text in fireTexts)
        {
            var iconIndex = text.Text.IndexOf("🔥", StringComparison.Ordinal);
            Assert.AreEqual(PresentationSpriteIds.FireDamage, text.StyleAt(iconIndex).Icon, text.Text);
            Assert.IsNull(text.StyleAt(iconIndex + "🔥".Length).Icon, text.Text);
        }
    }

    [TestMethod]
    public void ADamageTypeWithNoIcon_ShowsOnlyItsName()
    {
        var unknown = GameplayTag.Get("Damage.EffectFormattingTestsVoid");
        var names = EffectTextNames.None;

        Assert.AreEqual("4 effectformattingtestsvoid damage", EffectFormatting.FormatEntry(new DirectDamage(unknown, 4, 4), new EffectTextContext(names, DetailsMode.Simple)).Text);
        Assert.AreEqual("50% 🛡 EffectFormattingTestsVoid Resist", EffectFormatting.FormatModifier(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, -0.5f, unknown, names).Text);
        Assert.AreEqual("Test Immunity", EffectFormatting.FormatImmunity(new ImmunityDefinition(Guid.NewGuid(), "Test", GameplayTagSet.Create([unknown]), [])).Text);
    }

    [TestMethod]
    public void ATagThatIsNoDamageType_HasNoIcon()
    {
        Assert.AreEqual("Magic", EffectFormatting.AppendTagName(new FormattedTextBuilder(), GameTags.Magic, Names).Build());
    }
}
