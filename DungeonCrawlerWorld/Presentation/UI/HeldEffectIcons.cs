using Engine.Tags;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Tags;
using Microsoft.Xna.Framework;
using Presentation.Rendering;
using Presentation.UI.ColorPalettes;

namespace Presentation.UI;

/// <summary>What is drawn over an icon besides its glyph: nothing, whether a modifier helps or hurts, or the shield around what an immunity stops.</summary>
public enum HeldEffectIconMark : byte
{
    None,
    Buff,
    Debuff,
    InsideShield,
}

/// <summary>An effect's icon: a sprite if the manifest has one by SpriteId, else Glyph, in the colour ColorName names (GameTextColors), and its Mark.</summary>
public readonly record struct HeldEffectIcon(Guid? SpriteId, string Glyph, string? ColorName, HeldEffectIconMark Mark = HeldEffectIconMark.None)
{
    /// <summary>ColorName's colour on the game's dark panels, white when it names none.</summary>
    public Color Color => ColorName is not null && GameTextColors.ByName.TryGetValue(ColorName, out var color) ? color : Color.White;
}

/// <summary>The icon of everything an entity can hold or be granted -- a status effect, a damage type, a stat modifier, an immunity -- the one answer the HUD, the Health window, the details views and their tooltips read.</summary>
/// <remarks>Every glyph is in Symbola-Emoji.ttf, the game font family's fallback (GameFontFamily). A status effect's glyph is Game's (StatusEffectTypeFacts.GlyphOf); colours are EffectKeywords', so an icon is the colour its name is written in.</remarks>
public static class HeldEffectIcons
{
    private const string UnknownGlyph = "?";

    /// <summary>Less damage taken, and drawn around what an immunity stops (HeldEffectIconMark.InsideShield): an empty outline.</summary>
    public const string ShieldGlyph = "🛡";

    private static readonly StatusEffectType[] StatusEffectTypes = Enum.GetValues<StatusEffectType>();

    /// <summary>Its own sprite, or that of the damage type its ticks deal, else its glyph in its colour.</summary>
    public static HeldEffectIcon StatusEffect(StatusEffectType effectType) =>
        new(effectType == StatusEffectType.Paralysis ? PresentationSpriteIds.Paralysis : OwnDamageTypeIconOf(StatusEffectTypeFacts.DamageTypeOf(effectType))?.SpriteId, StatusEffectTypeFacts.GlyphOf(effectType), EffectKeywords.StatusColorOf(effectType));

    /// <summary>A damage type's sprite, or its glyph in its colour; a type with no icon of its own (Damage.Physical.Slashing) takes its nearest ancestor's. Null for one with none (a mod's Damage.Void) and for any other tag.</summary>
    public static HeldEffectIcon? DamageType(GameplayTag damageType) =>
        DamageTypeIconOf(damageType) is { } icon ? new HeldEffectIcon(icon.SpriteId, icon.Glyph, EffectKeywords.DamageTypeColorOf(damageType)) : null;

    /// <summary>The icon of the damage type or status effect word names in the colour its name is written in ("fire" in Fire, "Poison" in Toxic), in any capitalisation; null when no name matches both.</summary>
    public static HeldEffectIcon? OfColoredName(ReadOnlySpan<char> word, string colorName)
    {
        foreach (var (damageType, _, _) in DamageTypeIcons)
        {
            if (word.Equals(damageType.LastSegment, StringComparison.OrdinalIgnoreCase) && EffectKeywords.DamageTypeColorOf(damageType) == colorName)
            {
                return DamageType(damageType);
            }
        }

        foreach (var effectType in StatusEffectTypes)
        {
            if (word.Equals(StatusEffectTypeFacts.DisplayNameOf(effectType), StringComparison.OrdinalIgnoreCase) && EffectKeywords.StatusColorOf(effectType) == colorName)
            {
                return StatusEffect(effectType);
            }
        }

        return null;
    }

    /// <summary>A modifier's sprite, or its glyph, by what it changes, marked Buff or Debuff by its polarity: the glyph coloured by its condition's damage type when it has one ("50% Fire Resist"), else by its target (EffectKeywords.ModifierColorOf), as its line's keyword is.</summary>
    /// <remarks>A sprite keeps its own colours, so a view showing the icon alone also shows its condition's (DamageType).</remarks>
    public static HeldEffectIcon Modifier(StatModifierTarget target, StatModifierPolarity polarity, GameplayTag conditionTag) =>
        new(ModifierSpriteOf(target), ModifierGlyphOf(target), EffectKeywords.DamageTypeColorOf(conditionTag) ?? EffectKeywords.ModifierColorOf(target),
            polarity == StatModifierPolarity.Buff ? HeldEffectIconMark.Buff : HeldEffectIconMark.Debuff);

    /// <summary>The icon of what an immunity stops, inside a shield: its first damage type's, else its first status effect's, as its colour is chosen (EffectKeywords.ImmunityColorOf); "?" when neither has one.</summary>
    public static HeldEffectIcon Immunity(ImmunityDefinition immunity) =>
        ImmunityOrNone(immunity) ?? new HeldEffectIcon(null, UnknownGlyph, EffectKeywords.ImmunityColorOf(immunity), HeldEffectIconMark.InsideShield);

    /// <summary>Immunity's icon, or null where it would be "?": text names such an immunity with no icon.</summary>
    public static HeldEffectIcon? ImmunityOrNone(ImmunityDefinition immunity)
    {
        var stopped = FirstDamageTypeIcon(immunity.DamageTypes) ?? (immunity.StatusEffects.Count > 0 ? StatusEffect(immunity.StatusEffects[0]) : null);
        return stopped is { } icon ? icon with { ColorName = EffectKeywords.ImmunityColorOf(immunity), Mark = HeldEffectIconMark.InsideShield } : null;
    }

    private static HeldEffectIcon? FirstDamageTypeIcon(GameplayTagSet damageTypes)
    {
        foreach (var damageType in damageTypes)
        {
            return DamageType(damageType);
        }

        return null;
    }

    private static (Guid SpriteId, string Glyph)? DamageTypeIconOf(GameplayTag damageType)
    {
        for (var tag = damageType; !tag.IsNone; tag = tag.Parent)
        {
            if (OwnDamageTypeIconOf(tag) is { } icon)
            {
                return icon;
            }
        }

        return null;
    }

    private static readonly (GameplayTag DamageType, Guid SpriteId, string Glyph)[] DamageTypeIcons =
    [
        (GameTags.DamagePhysical, PresentationSpriteIds.PhysicalDamage, "⚔"),
        (GameTags.DamageMagic, PresentationSpriteIds.MagicDamage, "✦"),
        (GameTags.DamageLightning, PresentationSpriteIds.LightningDamage, "☇"),
        (GameTags.DamageEnergy, PresentationSpriteIds.EnergyDamage, "✺"),
        (GameTags.DamageFire, PresentationSpriteIds.FireDamage, "🔥"),
        (GameTags.DamageToxic, PresentationSpriteIds.ToxicDamage, "☠"),
        (GameTags.DamageBlast, PresentationSpriteIds.BlastDamage, "💥"),
    ];

    private static (Guid SpriteId, string Glyph)? OwnDamageTypeIconOf(GameplayTag tag)
    {
        foreach (var (damageType, spriteId, glyph) in DamageTypeIcons)
        {
            if (damageType == tag)
            {
                return (spriteId, glyph);
            }
        }

        return null;
    }

    /// <summary>The sprite of what a modifier changes; null for a target this doesn't know.</summary>
    private static Guid? ModifierSpriteOf(StatModifierTarget target) => target switch
    {
        StatModifierTarget.OutgoingDamage => PresentationSpriteIds.DamageDealtModifier,
        StatModifierTarget.IncomingDamage => PresentationSpriteIds.DamageTakenModifier,
        StatModifierTarget.MovementCooldownFrames => PresentationSpriteIds.MovementSpeedModifier,
        StatModifierTarget.OutgoingBuffDuration or StatModifierTarget.IncomingBuffDuration
            or StatModifierTarget.OutgoingDebuffDuration or StatModifierTarget.IncomingDebuffDuration => PresentationSpriteIds.EffectDurationModifier,
        StatModifierTarget.CritChance or StatModifierTarget.CritMultiplier => PresentationSpriteIds.CriticalHitModifier,
        StatModifierTarget.MaximumHealth or StatModifierTarget.HealthRegen or StatModifierTarget.OutgoingHealing or StatModifierTarget.IncomingHealing
            or StatModifierTarget.OutgoingHealthDrain or StatModifierTarget.IncomingHealthDrain => PresentationSpriteIds.HealthModifier,
        StatModifierTarget.MaximumMana or StatModifierTarget.ManaRegen or StatModifierTarget.OutgoingManaRestore or StatModifierTarget.IncomingManaRestore
            or StatModifierTarget.OutgoingManaDrain or StatModifierTarget.IncomingManaDrain => PresentationSpriteIds.ManaModifier,
        StatModifierTarget.ActionLockFrames => PresentationSpriteIds.ActionSpeedModifier,
        StatModifierTarget.Strength or StatModifierTarget.Intelligence or StatModifierTarget.Constitution or StatModifierTarget.Dexterity
            or StatModifierTarget.Charisma or StatModifierTarget.Luck or StatModifierTarget.Wisdom => PresentationSpriteIds.AbilityScoreModifier,
        StatModifierTarget.OutgoingStatusStacks or StatModifierTarget.IncomingStatusStacks => PresentationSpriteIds.StatusStacksModifier,
        StatModifierTarget.OutgoingProcChance or StatModifierTarget.IncomingProcChance => PresentationSpriteIds.ProcChanceModifier,
        StatModifierTarget.OutgoingAuraPower or StatModifierTarget.IncomingAuraPower
            or StatModifierTarget.OutgoingAuraSize or StatModifierTarget.IncomingAuraSize => PresentationSpriteIds.AuraModifier,
        StatModifierTarget.BehaviorAggression => PresentationSpriteIds.AggressionModifier,
        StatModifierTarget.BehaviorCaution => PresentationSpriteIds.CautionModifier,
        _ => null,
    };

    private static string ModifierGlyphOf(StatModifierTarget target) => target switch
    {
        StatModifierTarget.OutgoingDamage => "🗡",
        StatModifierTarget.IncomingDamage => ShieldGlyph,
        StatModifierTarget.CritChance or StatModifierTarget.CritMultiplier => "🎯",
        StatModifierTarget.MaximumHealth or StatModifierTarget.HealthRegen or StatModifierTarget.OutgoingHealing or StatModifierTarget.IncomingHealing
            or StatModifierTarget.OutgoingHealthDrain or StatModifierTarget.IncomingHealthDrain => "♥",
        StatModifierTarget.MaximumMana or StatModifierTarget.ManaRegen or StatModifierTarget.OutgoingManaRestore or StatModifierTarget.IncomingManaRestore
            or StatModifierTarget.OutgoingManaDrain or StatModifierTarget.IncomingManaDrain => "💧",
        StatModifierTarget.MovementCooldownFrames => "👣",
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
