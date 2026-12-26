using Game.Content;
using Game.Modules.Actions.Activators;
using Game.Modules.Inventory;

namespace Game.Modules.Actions;

/// <summary>Checks that every action and item is activated by a kind of activator made for it: Direct and Spell are an action's; Potion, Scroll, Wand, ToggleItem and Consumable an item's. Its timing names one cooldown at most.</summary>
/// <remarks>An activator a mod defines suits either. ProblemsOf is the same rule for one definition, for one made at runtime. Run beside TargetingContentValidation, so a mod breaking it fails its dry run.</remarks>
internal static class ActivatorContentValidation
{
    /// <exception cref="InvalidOperationException">A definition has the other kind's activator, or a timing with both cooldowns, naming the definition.</exception>
    public static void EnsureValid(GameModuleContext context)
    {
        foreach (var action in context.Actions.Definitions)
        {
            ThrowFirst(ProblemsOf(action));
        }

        foreach (var item in context.Items.Definitions)
        {
            ThrowFirst(ProblemsOf(item));
        }
    }

    public static IReadOnlyList<string> ProblemsOf(ActionDefinition action)
    {
        var definedBy = $"Action '{action.Name}'";
        return ProblemsOf(ProblemWithAction(action.Activator.GetType(), definedBy), action.Activator, definedBy);
    }

    public static IReadOnlyList<string> ProblemsOf(ItemDefinition item)
    {
        var definedBy = $"Item '{item.Name}'";
        return item.Activator is { } activator ? ProblemsOf(ProblemWithItem(activator.GetType(), definedBy), activator, definedBy) : [];
    }

    private static List<string> ProblemsOf(ContentRuleProblem? kindProblem, IActionActivator activator, string definedBy)
    {
        var problems = new List<string>();
        if (kindProblem is { } problem)
        {
            problems.Add(problem.Message);
        }

        if (ActionTimingRules.RivalCooldownsProblem(activator.Timing, definedBy) is { } timingProblem)
        {
            problems.Add(timingProblem);
        }

        return problems;
    }

    public static ContentRuleProblem? ProblemWithAction(Type activatorType, string definedBy) =>
        activatorType == typeof(PotionActivator) || activatorType == typeof(ScrollActivator) || activatorType == typeof(WandActivator)
        || activatorType == typeof(ToggleItemActivator) || activatorType == typeof(ConsumableActivator)
            ? new ContentRuleProblem(ActivatableContent.ActivatorKey, $"{definedBy} has a {activatorType.Name}, which only an item can have.")
            : null;

    public static ContentRuleProblem? ProblemWithItem(Type activatorType, string definedBy) =>
        activatorType == typeof(DirectAction) || activatorType == typeof(SpellActivator)
            ? new ContentRuleProblem(ActivatableContent.ActivatorKey, $"{definedBy} has a {activatorType.Name}, which only an action can have.")
            : null;

    private static void ThrowFirst(IReadOnlyList<string> problems)
    {
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(problems[0]);
        }
    }
}
