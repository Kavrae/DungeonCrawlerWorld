using Engine.Tags;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;

namespace Presentation.UI.Content;

/// <summary>What a HUD held-effect icon stands for.</summary>
internal enum HudHeldEffectKind : byte
{
    StatusEffect,
    Modifier,
    Immunity,
    PotionCooldown,
}

/// <summary>One icon in the HUD's held-effect rows (PlayerStatusEffectsContent): a status effect, the modifiers sharing a target, operation, condition and polarity from any source, an immunity, or the potion cooldown.</summary>
/// <param name="Badge">The number in the icon's bottom-right corner: a status effect's stacks above one, the potion cooldown's seconds; null for none.</param>
/// <param name="StackCount">A status effect's stacks, as its title counts them.</param>
/// <param name="FirstModifier">The first of a modifier group's members in the Health window's order, with no time left: what the group's icon, title and order are read from.</param>
/// <param name="ModifierCount">How many modifiers share the icon.</param>
/// <param name="ConditionIcon">The icon of the damage type a modifier group is limited to, drawn in the icon's bottom-left corner; null for none.</param>
internal readonly record struct HudHeldEffect(
    HudHeldEffectKind Kind,
    HeldEffectIcon Icon,
    StatModifierPolarity Polarity,
    int? Badge = null,
    StatusEffectType StatusEffect = default,
    int StackCount = 0,
    HealthWindow.ModifierRow FirstModifier = default,
    int ModifierCount = 0,
    ImmunityDefinition? Immunity = null,
    HeldEffectIcon? ConditionIcon = null)
{
    public StatModifierTarget ModifierTarget => FirstModifier.Target;

    public GameplayTag ConditionTag => FirstModifier.ConditionTag;

    /// <summary>Whether row shares this modifier group's icon: the same target, operation and condition tag (the polarity is the row's).</summary>
    public bool IsGroupOf(HealthWindow.ModifierRow row) =>
        FirstModifier.Target == row.Target && FirstModifier.Operation == row.Operation && FirstModifier.ConditionTag == row.ConditionTag;

    /// <summary>This entry without what changes while it is held (its badge and stacks): what hovering it is tracked by.</summary>
    public HudHeldEffect Identity => this with { Badge = null, StackCount = 0 };
}
