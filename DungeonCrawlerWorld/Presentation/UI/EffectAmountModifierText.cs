using Game.Modules.StatModifiers;

namespace Presentation.UI;

/// <summary>Player-facing wording for a modifier on an amount an effect carries (EffectModifiers: mana restored and drained, status stacks, proc chance, aura power and size) or on an NPC drive (Aggression, Caution).</summary>
internal static class EffectAmountModifierText
{
    /// <summary>What the modifier changes, as a player reads it, or null for a target that is neither.</summary>
    public static string? SubjectOf(StatModifierTarget target) => target switch
    {
        StatModifierTarget.OutgoingManaRestore => "Mana Restoration Given",
        StatModifierTarget.IncomingManaRestore => "Mana Restoration Received",
        StatModifierTarget.OutgoingManaDrain => "Mana Drain Dealt",
        StatModifierTarget.IncomingManaDrain => "Mana Costs",
        StatModifierTarget.OutgoingHealthDrain => "Health Drain Dealt",
        StatModifierTarget.IncomingHealthDrain => "Health Costs",
        StatModifierTarget.OutgoingStatusStacks => "Status Effect Stacks",
        StatModifierTarget.IncomingStatusStacks => "Status Effect Stacks Received",
        StatModifierTarget.OutgoingProcChance => "Proc Chance",
        StatModifierTarget.IncomingProcChance => "Proc Chance Against You",
        StatModifierTarget.OutgoingAuraPower => "Aura Power",
        StatModifierTarget.IncomingAuraPower => "Aura Power Received",
        StatModifierTarget.OutgoingAuraSize => "Aura Size",
        StatModifierTarget.IncomingAuraSize => "Aura Size Received",
        StatModifierTarget.BehaviorAggression => "Aggression",
        StatModifierTarget.BehaviorCaution => "Caution",
        _ => null,
    };

    /// <summary>What a modifier on target changes, as a player reads it, for every target.</summary>
    public static string NameOf(StatModifierTarget target) => SubjectOf(target) ?? target switch
    {
        StatModifierTarget.OutgoingDamage => "Damage Dealt",
        StatModifierTarget.IncomingDamage => "Damage Taken",
        StatModifierTarget.MaximumHealth => "Maximum Health",
        StatModifierTarget.HealthRegen => "Health Regeneration",
        StatModifierTarget.MaximumMana => "Maximum Mana",
        StatModifierTarget.ManaRegen => "Mana Regeneration",
        StatModifierTarget.CritChance => "Critical Hit Chance",
        StatModifierTarget.CritMultiplier => "Critical Hit Damage",
        StatModifierTarget.MovementCooldownFrames => "Movement Delay",
        StatModifierTarget.ActionLockFrames => "Action Lock",
        StatModifierTarget.OutgoingHealing => "Healing Given",
        StatModifierTarget.IncomingHealing => "Healing Received",
        StatModifierTarget.OutgoingBuffDuration => "Buff Duration Given",
        StatModifierTarget.IncomingBuffDuration => "Buff Duration Received",
        StatModifierTarget.OutgoingDebuffDuration => "Debuff Duration Given",
        StatModifierTarget.IncomingDebuffDuration => "Debuff Duration Received",
        _ => target.ToString(),
    };

    /// <summary>What a modifier on target changes, in the fewest words an effect line can use ("damage", "Heal", "Mana costs"); NameOf is the full name, for a tooltip.</summary>
    public static string ShortNameOf(StatModifierTarget target) => target switch
    {
        StatModifierTarget.OutgoingDamage => "damage",
        StatModifierTarget.IncomingDamage => "damage taken",
        StatModifierTarget.MaximumHealth => "max Health",
        StatModifierTarget.HealthRegen => "Health regen",
        StatModifierTarget.MaximumMana => "max Mana",
        StatModifierTarget.ManaRegen => "Mana regen",
        StatModifierTarget.CritChance => "crit chance",
        StatModifierTarget.CritMultiplier => "crit damage",
        StatModifierTarget.MovementCooldownFrames => "move delay",
        StatModifierTarget.ActionLockFrames => "action lock",
        StatModifierTarget.OutgoingHealing => "Heal",
        StatModifierTarget.IncomingHealing => "Heal received",
        StatModifierTarget.OutgoingBuffDuration => "buff duration",
        StatModifierTarget.IncomingBuffDuration => "buff duration received",
        StatModifierTarget.OutgoingDebuffDuration => "debuff duration",
        StatModifierTarget.IncomingDebuffDuration => "debuff duration received",
        StatModifierTarget.OutgoingManaRestore => "Mana restored",
        StatModifierTarget.IncomingManaRestore => "Mana received",
        StatModifierTarget.OutgoingManaDrain => "Mana drained",
        StatModifierTarget.IncomingManaDrain => "Mana costs",
        StatModifierTarget.OutgoingHealthDrain => "Health drained",
        StatModifierTarget.IncomingHealthDrain => "Health costs",
        StatModifierTarget.OutgoingStatusStacks => "status stacks",
        StatModifierTarget.IncomingStatusStacks => "status stacks received",
        StatModifierTarget.OutgoingProcChance => "proc chance",
        StatModifierTarget.IncomingProcChance => "proc chance against you",
        StatModifierTarget.OutgoingAuraPower => "aura strength",
        StatModifierTarget.IncomingAuraPower => "aura strength received",
        StatModifierTarget.OutgoingAuraSize => "aura size",
        StatModifierTarget.IncomingAuraSize => "aura size received",
        StatModifierTarget.BehaviorAggression => "Aggression",
        StatModifierTarget.BehaviorCaution => "Caution",
        _ => target.ToString(),
    };

    /// <summary>The modifier's amount: a Multiplicative one that at least doubles as a multiplier ("x2"), any other Multiplicative one as a percentage ("-50%"), an Additive one as a signed amount ("+2").</summary>
    public static string FormatAmount(StatModifierOperation operation, float magnitude)
    {
        if (operation == StatModifierOperation.Additive)
        {
            return $"{(magnitude >= 0 ? "+" : "")}{magnitude:0.#}";
        }

        if (magnitude >= 1f)
        {
            return $"x{1f + magnitude:0.#}";
        }

        var percentage = (int)System.MathF.Round(magnitude * 100f);
        return $"{(percentage >= 0 ? "+" : "")}{percentage}%";
    }
}
