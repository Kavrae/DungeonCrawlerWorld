using Engine.Tags;
using Game.Content;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Tags;
using Presentation.UI;

namespace Tests.Presentation;

/// <summary>Every held or granted effect has one icon, read by every view: a status effect's glyph, a damage type's (or its ancestor's), a modifier's by what it changes, an immunity's by what it stops, struck through.</summary>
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
        Assert.AreEqual(HeldEffectIcons.StatusEffectSpriteNameOf(effectType), icon.SpriteName);
        Assert.AreEqual(HeldEffectIconMark.None, icon.Mark);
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
        var glyphs = GameTags.DamageTypes.Select(static damageType => HeldEffectIcons.DamageType(damageType).Glyph).ToList();

        CollectionAssert.DoesNotContain(glyphs, "?");
        CollectionAssert.AllItemsAreUnique(glyphs);
        Assert.AreEqual(HeldEffectIcons.DamageType(GameTags.DamagePhysical).Glyph, HeldEffectIcons.DamageType(GameTags.DamagePhysicalSlashing).Glyph);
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
    public void AnImmunity_IsItsFirstStatusEffectsIcon_StruckThrough()
    {
        var electrical = HeldEffectIcons.Immunity(Immunity(BuiltInImmunityIds.Electrical));

        Assert.AreEqual(StatusEffectTypeFacts.GlyphOf(StatusEffectType.Paralysis), electrical.Glyph);
        Assert.AreEqual(HeldEffectIconMark.StruckThrough, electrical.Mark);
    }

    [TestMethod]
    public void AnImmunityStoppingNoStatusEffect_IsItsFirstDamageTypesIcon_StruckThrough()
    {
        var physical = HeldEffectIcons.Immunity(Immunity(BuiltInImmunityIds.Physical));

        Assert.AreEqual(HeldEffectIcons.DamageType(GameTags.DamagePhysical).Glyph, physical.Glyph);
        Assert.AreEqual(HeldEffectIconMark.StruckThrough, physical.Mark);
    }
}
