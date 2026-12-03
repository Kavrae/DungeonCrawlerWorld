using Engine.Tags;
using Engine.Text;
using Game.Content;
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

    /// <summary>The type of damage with tags, as its line names it: its first Damage type tag, else Magic for magic, else None -- physical.</summary>
    /// <remarks>A hit with several Damage types takes the first; TODO "Advanced damage types" names each.</remarks>
    public static GameplayTag DamageTypeOf(GameplayTagSet tags)
    {
        var prefix = GameTags.Damage.Name + ".";
        foreach (var tag in tags)
        {
            if (tag.Name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return tag;
            }
        }

        return tags.Has(GameTags.Magic) ? GameTags.Magic : default;
    }

    /// <summary>The colour of damage with tags: its type's (DamageTypeOf, DamageTypeColorOf), or none -- physical.</summary>
    public static string? DamageColorOf(GameplayTagSet tags) => DamageTypeOf(tags) is { IsNone: false } type ? DamageTypeColorOf(type) : null;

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

    /// <summary>A status effect's colour: Burning is Fire, Poison is Poison, Paralysis is Energy; any other has none.</summary>
    public static string? StatusColorOf(StatusEffectType type) => type switch
    {
        StatusEffectType.Burning => GameTextColorNames.Fire,
        StatusEffectType.Poison => GameTextColorNames.Poison,
        StatusEffectType.Paralysis => GameTextColorNames.Energy,
        _ => null,
    };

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
