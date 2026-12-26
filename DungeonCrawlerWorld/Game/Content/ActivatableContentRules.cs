using Game.Modules.Actions;
using Game.Modules.Inventory;

namespace Game.Content;

/// <summary>The rules an action's or item's activator, targeting, timing and toggle keep, each asked of that part alone and naming the field it blames: what ContentChecks checks, for a caller holding a record that may not decode yet.</summary>
/// <remarks>definedBy names the definition as ContentChecks does ("Item 'Torch'"), so a problem reads the same from both.</remarks>
public static class ActivatableContentRules
{
    /// <summary>Every rule targeting breaks, its fields TargetingKeys.</summary>
    public static IReadOnlyList<ContentRuleProblem> TargetingProblemsOf(TargetingSpec targeting, TargetingUse use, string definedBy) =>
    [
        .. use.IsToggleAction ? ToggleContentValidation.SelfOnlyProblemsOf(targeting, definedBy) : [],
        .. TargetingContentValidation.ProblemsOf(targeting, use, definedBy),
        .. use.IsPotion ? PotionTargetingContentValidation.ProblemsOf(targeting, definedBy) : [],
    ];

    /// <summary>The settings (TargetingKeys) that targeting never reads: any value but the default in one is refused.</summary>
    public static IReadOnlySet<string> UnreadTargetingKeysOf(TargetingSpec targeting, TargetingUse use) => TargetingContentValidation.UnreadKeysOf(targeting, use);

    /// <summary>Why an item with an activator of activatorType can't have effects of its own; null when it can.</summary>
    public static ContentRuleProblem? ItemEffectsProblem(Type? activatorType) => HeldSpellContentValidation.OwnEffectsProblem(activatorType);

    /// <summary>Why a timing of category can't have cooldown; null when it can.</summary>
    /// <param name="itemActivatorType">The activator holding it, when an item's.</param>
    public static ContentRuleProblem? CooldownProblem(ActionTimingCategory category, ActionCooldownKind cooldown, Type? itemActivatorType, string definedBy) =>
        (itemActivatorType is null ? null : ItemCooldownContentValidation.ProblemWith(cooldown, itemActivatorType, definedBy))
        ?? ActionTimingRules.ProblemWith(category, cooldown);

    /// <summary>Why an action can't have an activator of activatorType; null when it can.</summary>
    public static ContentRuleProblem? ActionActivatorProblem(Type activatorType, string definedBy) => ActivatorContentValidation.ProblemWithAction(activatorType, definedBy);

    /// <summary>Why an item can't have an activator of activatorType; null when it can.</summary>
    public static ContentRuleProblem? ItemActivatorProblem(Type activatorType, string definedBy) => ActivatorContentValidation.ProblemWithItem(activatorType, definedBy);

    /// <summary>Why a wand, or a scroll, can't hold spell, as a sentence naming the spell; null when it can.</summary>
    public static string? HeldSpellRefusal(ActionDefinition spell, bool isWand) => HeldSpellContentValidation.RefusalOf(spell, isWand);

    /// <summary>Why an item with an activator of activatorType (null: none) can't have, or go without, a toggle; null when it is right.</summary>
    public static ContentRuleProblem? ItemToggleProblem(Type? activatorType, bool hasToggle, string definedBy) => ToggleContentValidation.ItemToggleProblem(activatorType, hasToggle, definedBy);
}
