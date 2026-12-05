using Engine.Tags;
using Game.Modules.StatModifiers;
using Game.Tags;

namespace Game.Modules.StatusEffects;

/// <summary>What is true of a status effect type wherever it is read: whether it helps or hurts its holder, the name a player sees, its glyph and what it does.</summary>
/// <remarks>
/// Read by content (a grant's duration modifiers), by the grant's duration scaling and by every display, none of
/// which may disagree, and by the IDE's inspector, which has no registry -- so it is one table here rather than a
/// member of each effect's applier or display.
/// </remarks>
public static class StatusEffectTypeFacts
{
    /// <summary>Buff for an effect that helps its holder, Debuff for one that hurts it.</summary>
    public static StatModifierPolarity PolarityOf(StatusEffectType effectType) => effectType switch
    {
        _ => StatModifierPolarity.Debuff,
    };

    /// <summary>The effect's name as a player reads it.</summary>
    public static string DisplayNameOf(StatusEffectType effectType) => effectType switch
    {
        _ => effectType.ToString(),
    };

    /// <summary>The symbol drawn for the effect wherever it is shown -- its icon, and before its name -- so it can be told apart without its colour.</summary>
    /// <remarks>Each is in Symbola-Emoji.ttf, the game font family's fallback (GameFontFamily).</remarks>
    public static string GlyphOf(StatusEffectType effectType) => effectType switch
    {
        StatusEffectType.Burning => "🔥",
        StatusEffectType.Poison => "☠",
        StatusEffectType.Paralysis => "⚡",
        _ => "?",
    };

    /// <summary>One sentence saying what the effect does to whoever holds it.</summary>
    public static string DescriptionOf(StatusEffectType effectType) => effectType switch
    {
        StatusEffectType.Burning => "Takes 1 fire damage per stack every second, and one stack burns away each second.",
        StatusEffectType.Poison => "Takes 1 toxic damage per stack every second until it wears off.",
        StatusEffectType.Paralysis => "Can't move or act until it wears off, but can still use Freecast actions and items -- a Dodge dodges in place.",
        _ => string.Empty,
    };

    /// <summary>The damage type the effect deals each tick (Burning fire, Poison toxic), so a resistance to that type reduces it, never below HealthDamage.MinimumStatusEffectTickDamage; None for an effect that deals none.</summary>
    public static GameplayTag DamageTypeOf(StatusEffectType effectType) => effectType switch
    {
        StatusEffectType.Burning => GameTags.DamageFire,
        StatusEffectType.Poison => GameTags.DamageToxic,
        _ => default,
    };
}
