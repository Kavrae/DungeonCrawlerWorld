using Engine.Tags;
using Game.Content;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Tags;
using Presentation.Rendering;
using Presentation.UI;
using Tests.UIEngine;

namespace Tests.Presentation;

/// <summary>Every held or granted effect has one icon, read by every view: a status effect's glyph, a damage type's (or its ancestor's), a modifier's by what it changes, an immunity's by what it stops, inside a shield.</summary>
[TestClass]
public sealed class HeldEffectIconsTests
{
    private static ImmunityDefinition Immunity(Guid immunityId) => TestImmunities.Catalog.Get(TestImmunities.Catalog.GetId(immunityId));

    [TestMethod]
    [DataRow(StatusEffectType.Burning, GameTextColorNames.Fire)]
    [DataRow(StatusEffectType.Poison, GameTextColorNames.Toxic)]
    [DataRow(StatusEffectType.Paralysis, GameTextColorNames.Lightning)]
    public void AStatusEffect_IsItsGameGlyph_InItsNamesColour(StatusEffectType effectType, string colorName)
    {
        var icon = HeldEffectIcons.StatusEffect(effectType);

        Assert.AreEqual(StatusEffectTypeFacts.GlyphOf(effectType), icon.Glyph);
        Assert.AreEqual(colorName, icon.ColorName);
        Assert.AreEqual(HeldEffectIconMark.None, icon.Mark);
    }

    [TestMethod]
    public void AStatusEffectThatDealsDamage_HasItsDamageTypesSprite_AndParalysisItsOwn()
    {
        Assert.AreEqual(PresentationSpriteIds.FireDamage, HeldEffectIcons.StatusEffect(StatusEffectType.Burning).SpriteId);
        Assert.AreEqual(PresentationSpriteIds.ToxicDamage, HeldEffectIcons.StatusEffect(StatusEffectType.Poison).SpriteId);
        Assert.AreEqual(PresentationSpriteIds.Paralysis, HeldEffectIcons.StatusEffect(StatusEffectType.Paralysis).SpriteId);
    }

    [TestMethod]
    public void EveryBuiltInDamageType_HasASpriteOfItsOwn_AndASubtypeAndAnImmunityTakeIt()
    {
        var spriteIds = GameTags.DamageTypes.Select(static damageType => HeldEffectIcons.DamageType(damageType)?.SpriteId).ToList();

        CollectionAssert.AllItemsAreNotNull(spriteIds);
        CollectionAssert.AllItemsAreUnique(spriteIds);
        Assert.AreEqual(PresentationSpriteIds.PhysicalDamage, HeldEffectIcons.DamageType(GameTags.DamagePhysicalSlashing)?.SpriteId);
        Assert.AreEqual(PresentationSpriteIds.LightningDamage, HeldEffectIcons.Immunity(Immunity(BuiltInImmunityIds.Electrical)).SpriteId);
    }

    [TestMethod]
    public void EveryStatusEffect_HasAGlyphAndADescription()
    {
        foreach (var effectType in Enum.GetValues<StatusEffectType>())
        {
            Assert.AreNotEqual("?", StatusEffectTypeFacts.GlyphOf(effectType), effectType.ToString());
            Assert.IsFalse(string.IsNullOrEmpty(StatusEffectTypeFacts.DescriptionOf(effectType)), effectType.ToString());
        }
    }

    [TestMethod]
    public void EveryBuiltInDamageType_HasAGlyphOfItsOwn_AndASubtypeTakesItsParents()
    {
        var glyphs = GameTags.DamageTypes.Select(static damageType => HeldEffectIcons.DamageType(damageType)?.Glyph).ToList();

        CollectionAssert.AllItemsAreNotNull(glyphs);
        CollectionAssert.AllItemsAreUnique(glyphs);
        Assert.AreEqual(HeldEffectIcons.DamageType(GameTags.DamagePhysical)?.Glyph, HeldEffectIcons.DamageType(GameTags.DamagePhysicalSlashing)?.Glyph);
    }

    [TestMethod]
    public void EveryModifierTarget_HasAGlyph()
    {
        foreach (var target in Enum.GetValues<StatModifierTarget>())
        {
            Assert.AreNotEqual("?", HeldEffectIcons.Modifier(target, StatModifierPolarity.Buff, GameplayTag.None).Glyph, target.ToString());
        }
    }

    [TestMethod]
    public void AModifiersSprite_IsChosenByWhatItChanges_WhateverItsConditionOrPolarity()
    {
        var damage = HeldEffectIcons.Modifier(StatModifierTarget.OutgoingDamage, StatModifierPolarity.Buff, GameplayTag.None);

        Assert.AreEqual(PresentationSpriteIds.DamageDealtModifier, damage.SpriteId);
        Assert.AreEqual(damage.SpriteId, HeldEffectIcons.Modifier(StatModifierTarget.OutgoingDamage, StatModifierPolarity.Debuff, GameTags.DamageFire).SpriteId);
        Assert.AreEqual(PresentationSpriteIds.DamageTakenModifier, HeldEffectIcons.Modifier(StatModifierTarget.IncomingDamage, StatModifierPolarity.Buff, GameplayTag.None).SpriteId);
        Assert.AreEqual(PresentationSpriteIds.MovementSpeedModifier, HeldEffectIcons.Modifier(StatModifierTarget.MovementCooldownFrames, StatModifierPolarity.Buff, GameplayTag.None).SpriteId);
        Assert.AreEqual(PresentationSpriteIds.EffectDurationModifier, HeldEffectIcons.Modifier(StatModifierTarget.IncomingDebuffDuration, StatModifierPolarity.Buff, GameplayTag.None).SpriteId);
    }

    [TestMethod]
    public void EveryModifierTarget_AndEveryStatusEffect_HasASpriteInTheSpritesTable()
    {
        foreach (var target in Enum.GetValues<StatModifierTarget>())
        {
            Assert.IsNotNull(TestSprites.Resolver.FirstOrNull(HeldEffectIcons.Modifier(target, StatModifierPolarity.Buff, GameplayTag.None).SpriteId), target.ToString());
        }

        foreach (var effectType in Enum.GetValues<StatusEffectType>())
        {
            Assert.IsNotNull(TestSprites.Resolver.FirstOrNull(HeldEffectIcons.StatusEffect(effectType).SpriteId), effectType.ToString());
        }
    }

    [TestMethod]
    public void AModifier_IsMarkedByItsPolarity_AndColouredByItsConditionsDamageType()
    {
        var fireResist = HeldEffectIcons.Modifier(StatModifierTarget.IncomingDamage, StatModifierPolarity.Buff, GameTags.DamageFire);
        var maximumHealthDown = HeldEffectIcons.Modifier(StatModifierTarget.MaximumHealth, StatModifierPolarity.Debuff, GameplayTag.None);

        Assert.AreEqual(HeldEffectIconMark.Buff, fireResist.Mark);
        Assert.AreEqual(GameTextColorNames.Fire, fireResist.ColorName);
        Assert.AreEqual(HeldEffectIconMark.Debuff, maximumHealthDown.Mark);
        Assert.AreEqual(GameTextColorNames.Health, maximumHealthDown.ColorName);
    }

    [TestMethod]
    public void AnImmunity_IsItsFirstDamageTypesIcon_BeforeItsStatusEffects_InsideAShield()
    {
        var electrical = HeldEffectIcons.Immunity(Immunity(BuiltInImmunityIds.Electrical));

        Assert.AreEqual(HeldEffectIcons.DamageType(GameTags.DamageLightning)?.Glyph, electrical.Glyph);
        Assert.AreEqual(HeldEffectIconMark.InsideShield, electrical.Mark);
    }

    [TestMethod]
    public void AnImmunityStoppingNoStatusEffect_IsItsFirstDamageTypesIcon_InsideAShield()
    {
        var physical = HeldEffectIcons.Immunity(Immunity(BuiltInImmunityIds.Physical));

        Assert.AreEqual(HeldEffectIcons.DamageType(GameTags.DamagePhysical)?.Glyph, physical.Glyph);
        Assert.AreEqual(HeldEffectIconMark.InsideShield, physical.Mark);
    }

    [TestMethod]
    public void AnImmunityStoppingNoDamage_IsItsFirstStatusEffectsIcon()
    {
        var paralysis = HeldEffectIcons.Immunity(new ImmunityDefinition(Guid.NewGuid(), "Paralysis", default, [StatusEffectType.Paralysis]));

        Assert.AreEqual(StatusEffectTypeFacts.GlyphOf(StatusEffectType.Paralysis), paralysis.Glyph);
    }

    [TestMethod]
    public void ATypeWithNoIcon_AndATagThatIsNoDamageType_HaveNone()
    {
        Assert.IsNull(HeldEffectIcons.DamageType(GameplayTag.Get("Damage.HeldEffectIconsTestsVoid")));
        Assert.IsNull(HeldEffectIcons.DamageType(GameTags.Magic));
        Assert.IsNull(HeldEffectIcons.DamageType(GameplayTag.None));
    }
}
