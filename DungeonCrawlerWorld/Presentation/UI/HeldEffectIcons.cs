using Engine.Tags;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Tags;
using Microsoft.Xna.Framework;
using Presentation.UI.ColorPalettes;

namespace Presentation.UI;

/// <summary>What is drawn over an icon besides its glyph: nothing, whether a modifier helps or hurts, or the line struck through an immunity.</summary>
public enum HeldEffectIconMark : byte
{
    None,
    Buff,
    Debuff,
    StruckThrough,
}

/// <summary>An effect's icon: a sprite if the manifest has one by SpriteName, else Glyph, in the colour ColorName names (GameTextColors), and its Mark.</summary>
public readonly record struct HeldEffectIcon(string? SpriteName, string Glyph, string? ColorName, HeldEffectIconMark Mark = HeldEffectIconMark.None)
{
    /// <summary>ColorName's colour on the game's dark panels, white when it names none.</summary>
    public Color Color => ColorName is not null && GameTextColors.ByName.TryGetValue(ColorName, out var color) ? color : Color.White;
}

/// <summary>The icon of everything an entity can hold or be granted -- a status effect, a damage type, a stat modifier, an immunity -- the one answer the HUD, the Health window, the details views and their tooltips read.</summary>
/// <remarks>Every glyph is in Symbola-Emoji.ttf, the game font family's fallback (GameFontFamily). A status effect's glyph is Game's (StatusEffectTypeFacts.GlyphOf); colours are EffectKeywords', so an icon is the colour its name is written in.</remarks>
public static class HeldEffectIcons
{
    private const string UnknownGlyph = "?";

    /// <summary>The status effect's glyph in its colour, or its "StatusEffect-{type}" sprite where the manifest has one.</summary>
    public static HeldEffectIcon StatusEffect(StatusEffectType effectType) =>
        new(StatusEffectSpriteNameOf(effectType), StatusEffectTypeFacts.GlyphOf(effectType), EffectKeywords.StatusColorOf(effectType));

    /// <summary>The manifest entry a status effect's icon is drawn from where the manifest has one.</summary>
    public static string StatusEffectSpriteNameOf(StatusEffectType effectType) => $"StatusEffect-{effectType}";

    /// <summary>A damage type's glyph in its colour; a type with no glyph of its own (Damage.Physical.Slashing) takes its nearest ancestor's.</summary>
    public static HeldEffectIcon DamageType(GameplayTag damageType) =>
        new(null, DamageTypeGlyphOf(damageType), EffectKeywords.DamageTypeColorOf(damageType));

    /// <summary>A modifier's glyph, by what it changes, marked Buff or Debuff by its polarity: coloured by its condition's damage type when it has one ("50% Fire Resist"), else by its target (EffectKeywords.ModifierColorOf), as its line's keyword is.</summary>
    public static HeldEffectIcon Modifier(StatModifierTarget target, StatModifierPolarity polarity, GameplayTag conditionTag) =>
        new(null, ModifierGlyphOf(target), EffectKeywords.DamageTypeColorOf(conditionTag) ?? EffectKeywords.ModifierColorOf(target),
            polarity == StatModifierPolarity.Buff ? HeldEffectIconMark.Buff : HeldEffectIconMark.Debuff);

    /// <summary>The icon of what an immunity stops, struck through: its first status effect's, else its first damage type's.</summary>
    public static HeldEffectIcon Immunity(ImmunityDefinition immunity)
    {
        var stopped = immunity.StatusEffects.Count > 0 ? StatusEffect(immunity.StatusEffects[0]) : FirstDamageTypeIcon(immunity.DamageTypes);
        return stopped with { ColorName = EffectKeywords.ImmunityColorOf(immunity), Mark = HeldEffectIconMark.StruckThrough };
    }

    private static HeldEffectIcon FirstDamageTypeIcon(GameplayTagSet damageTypes)
    {
        foreach (var damageType in damageTypes)
        {
            return DamageType(damageType);
        }

        return new HeldEffectIcon(null, UnknownGlyph, null);
    }

    private static string DamageTypeGlyphOf(GameplayTag damageType)
    {
        for (var tag = damageType; !tag.IsNone; tag = tag.Parent)
        {
            if (OwnDamageTypeGlyphOf(tag) is { } glyph)
            {
                return glyph;
            }
        }

        return UnknownGlyph;
    }

    private static readonly (GameplayTag DamageType, string Glyph)[] DamageTypeGlyphs =
    [
        (GameTags.DamagePhysical, "⚔"),
        (GameTags.DamageMagic, "✦"),
        (GameTags.DamageLightning, "☇"),
        (GameTags.DamageEnergy, "✺"),
        (GameTags.DamageFire, "🔥"),
        (GameTags.DamageToxic, "☠"),
        (GameTags.DamageBlast, "💥"),
    ];

    private static string? OwnDamageTypeGlyphOf(GameplayTag tag)
    {
        foreach (var (damageType, glyph) in DamageTypeGlyphs)
        {
            if (damageType == tag)
            {
                return glyph;
            }
        }

        return null;
    }

    private static string ModifierGlyphOf(StatModifierTarget target) => target switch
    {
        StatModifierTarget.OutgoingDamage => "🗡",
        StatModifierTarget.IncomingDamage => "🛡",
        StatModifierTarget.CritChance or StatModifierTarget.CritMultiplier => "🎯",
        StatModifierTarget.MaximumHealth or StatModifierTarget.HealthRegen or StatModifierTarget.OutgoingHealing or StatModifierTarget.IncomingHealing
            or StatModifierTarget.OutgoingHealthDrain or StatModifierTarget.IncomingHealthDrain => "♥",
        StatModifierTarget.MaximumMana or StatModifierTarget.ManaRegen or StatModifierTarget.OutgoingManaRestore or StatModifierTarget.IncomingManaRestore
            or StatModifierTarget.OutgoingManaDrain or StatModifierTarget.IncomingManaDrain => "💧",
        StatModifierTarget.MovementLockFrames => "👣",
        StatModifierTarget.ActionLockFrames => "⏱",
        StatModifierTarget.OutgoingBuffDuration or StatModifierTarget.IncomingBuffDuration
            or StatModifierTarget.OutgoingDebuffDuration or StatModifierTarget.IncomingDebuffDuration => "⏳",
        StatModifierTarget.Strength or StatModifierTarget.Intelligence or StatModifierTarget.Constitution or StatModifierTarget.Dexterity
            or StatModifierTarget.Charisma or StatModifierTarget.Luck or StatModifierTarget.Wisdom => "★",
        StatModifierTarget.OutgoingStatusStacks or StatModifierTarget.IncomingStatusStacks => "⁂",
        StatModifierTarget.OutgoingProcChance or StatModifierTarget.IncomingProcChance => "💫",
        StatModifierTarget.OutgoingAuraPower or StatModifierTarget.IncomingAuraPower
            or StatModifierTarget.OutgoingAuraSize or StatModifierTarget.IncomingAuraSize => "◎",
        StatModifierTarget.BehaviorAggression => "💢",
        StatModifierTarget.BehaviorCaution => "😨",
        _ => UnknownGlyph,
    };
}
