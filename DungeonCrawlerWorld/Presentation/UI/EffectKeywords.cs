using Engine.Tags;
using Engine.Text;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Tags;
using Microsoft.Xna.Framework;

namespace Presentation.UI;

/// <summary>How the word that says what an effect does is styled: bold, in its colour name (GameTextColorNames), wherever an effect is described.</summary>
/// <remarks>Only the keyword is styled; the rest of a line keeps the colour of whatever shows it. Physical damage and a modifier's subject are bold with no colour.</remarks>
public static class EffectKeywords
{
    /// <summary>A keyword in the colour colorName names, or bold alone when it is null.</summary>
    public static TextStyle Style(string? colorName) =>
        new(TextEmphasis.Bold, colorName is null ? TextColorReference.None : TextColorReference.FromName(colorName));

    /// <summary>A keyword in a colour of its own: an aura's name in its glow colour.</summary>
    public static TextStyle Style(Color color) => new(TextEmphasis.Bold, TextColorReference.FromPackedRgba(color.PackedValue));

    /// <summary>The colour of the first damage effects deal: its first hit's first portion's type (DamageTypeColorOf), or null when they deal none, or physical damage.</summary>
    /// <remarks>What a spell taught or a terrain stepped on is coloured by: Fireball and Lava are Fire.</remarks>
    public static string? FirstDamageColorOf(IReadOnlyList<Effect> effects)
    {
        foreach (var effect in effects)
        {
            foreach (var entry in effect.Entries)
            {
                if (entry is DirectDamage damage)
                {
                    return DamageTypeColorOf(damage.Portions[0].Type);
                }
            }
        }

        return null;
    }

    private static string? FirstDamageTypeColorOf(GameplayTagSet damageTypes)
    {
        foreach (var damageType in damageTypes)
        {
            return DamageTypeColorOf(damageType);
        }

        return null;
    }

    /// <summary>The colour of a Damage type tag ("Damage.Fire" is Fire, "Damage.Fire.Lava" too), or null for any other tag or a type with no colour name.</summary>
    public static string? DamageTypeColorOf(GameplayTag tag)
    {
        var prefix = GameTags.Damage.Name + ".";
        if (!tag.Name.StartsWith(prefix, StringComparison.Ordinal))
        {
            return tag == GameTags.Magic ? GameTextColorNames.Magic : null;
        }

        var typeName = tag.Name[prefix.Length..];
        var segmentEnd = typeName.IndexOf('.');
        var colorName = segmentEnd < 0 ? typeName : typeName[..segmentEnd];
        return GameTextColorNames.All.Contains(colorName) ? colorName : null;
    }

    /// <summary>A status effect's colour: Burning is Fire, Poison is Poison, Paralysis is Lightning; any other has none.</summary>
    public static string? StatusColorOf(StatusEffectType type) => type switch
    {
        StatusEffectType.Burning => GameTextColorNames.Fire,
        StatusEffectType.Poison => GameTextColorNames.Poison,
        StatusEffectType.Paralysis => GameTextColorNames.Lightning,
        _ => null,
    };

    /// <summary>An immunity's colour: that of the first damage type it stops, else of its first status effect.</summary>
    public static string? ImmunityColorOf(ImmunityDefinition immunity) =>
        FirstDamageTypeColorOf(immunity.DamageTypes) ?? (immunity.StatusEffects.Count > 0 ? StatusColorOf(immunity.StatusEffects[0]) : null);

    /// <summary>The colour of what a modifier on target changes: Health for health and healing, Mana for mana, else none.</summary>
    public static string? ModifierColorOf(StatModifierTarget target) => target switch
    {
        StatModifierTarget.MaximumHealth or StatModifierTarget.HealthRegen or StatModifierTarget.OutgoingHealing or StatModifierTarget.IncomingHealing
            or StatModifierTarget.OutgoingHealthDrain or StatModifierTarget.IncomingHealthDrain => GameTextColorNames.Health,
        StatModifierTarget.MaximumMana or StatModifierTarget.ManaRegen or StatModifierTarget.OutgoingManaRestore or StatModifierTarget.IncomingManaRestore
            or StatModifierTarget.OutgoingManaDrain or StatModifierTarget.IncomingManaDrain => GameTextColorNames.Mana,
        _ => null,
    };
}
