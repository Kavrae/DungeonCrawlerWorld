using Game.Content;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;

namespace Game.Modules.Inventory;

/// <summary>Checks that no item declares a cooldown it could never show: one on an item whose unit is used up when it is used.</summary>
/// <remarks>
/// An item's cooldown is its unit's own (InventoryItemStackComponent.CooldownReadyAtFrame), so a potion, scroll or
/// consumable -- each used up on use -- would start a cooldown on a unit that is already gone, and has none of either
/// kind. A wand or a toggle item keeps its unit and may declare one. ProblemsOf is the same rule for one definition, for one made at runtime. Run
/// beside TargetingContentValidation, so a mod breaking it fails its dry run.
/// </remarks>
internal static class ItemCooldownContentValidation
{
    /// <exception cref="InvalidOperationException">An item used up on use declares a cooldown, naming the item.</exception>
    public static void EnsureValid(GameModuleContext context)
    {
        foreach (var item in context.Items.Definitions)
        {
            var problems = ProblemsOf(item);
            if (problems.Count > 0)
            {
                throw new InvalidOperationException(problems[0]);
            }
        }
    }

    /// <summary>The cooldown rule item breaks, as a sentence naming it; none for an item with no activator.</summary>
    public static IReadOnlyList<string> ProblemsOf(ItemDefinition item) =>
        item.Activator is { } activator && ProblemWith(activator.Timing.Cooldown, activator.GetType(), $"Item '{item.Name}'") is { } problem ? [problem.Message] : [];

    /// <summary>Why an item with an activator of activatorType can't have cooldown; null when it can.</summary>
    public static ContentRuleProblem? ProblemWith(ActionCooldownKind cooldown, Type activatorType, string definedBy) =>
        cooldown == ActionCooldownKind.None || !IsUsedUpOnUse(activatorType) ? null
        : new ContentRuleProblem(ActionTimingKeys.Cooldown, cooldown == ActionCooldownKind.NumberOfFrames
            ? $"{definedBy} declares a cooldown but is used up when it is used: its cooldown belongs to the used unit, which is gone. Leave the cooldown out."
            : $"{definedBy} costs its user's movement but is used up when it is used: only what can be used again has a cooldown. Leave the cooldown out.");

    private static bool IsUsedUpOnUse(Type activatorType) =>
        activatorType == typeof(PotionActivator) || activatorType == typeof(ScrollActivator) || activatorType == typeof(ConsumableActivator);
}
