using Game.Content;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;

namespace Game.Modules.Inventory;

/// <summary>Checks that every scroll and wand holds something it can cast: a spell that isn't a toggle.</summary>
/// <remarks>
/// Each casts its spell once per use (ISpellHoldingActivator), so what it holds must be a spell (a SpellActivator
/// action) and must not be a toggle, which neither a used-up scroll nor a spent charge could switch off. ProblemsOf is
/// the same rule for one definition, for one made at runtime. Run beside ItemCooldownContentValidation, so a mod
/// breaking it fails its dry run.
/// </remarks>
internal static class HeldSpellContentValidation
{
    /// <exception cref="InvalidOperationException">A scroll or wand holds something it can't cast, naming the item.</exception>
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

    /// <summary>Every rule item breaks, as a sentence naming it; none for an item that holds no spell.</summary>
    public static IReadOnlyList<string> ProblemsOf(ItemDefinition item) =>
        item.Activator is ISpellHoldingActivator holder
            ? [.. ReasonsAgainst(holder.Spell, holder is WandActivator).Select(reason => $"Item '{item.Name}' is a {KindOf(holder is WandActivator)} of '{holder.Spell.Name}', which {reason}.")]
            : [];

    /// <summary>Why an item with an activator of activatorType can't have effects of its own; null when it can.</summary>
    public static ContentRuleProblem? OwnEffectsProblem(Type? activatorType) =>
        HoldsSpell(activatorType)
            ? new ContentRuleProblem(ActivatableContent.EffectsKey, $"A {KindOf(activatorType == typeof(WandActivator))}'s effects are its spell's: a {KindOf(activatorType == typeof(WandActivator))} holds no \"{ActivatableContent.EffectsKey}\" of its own.")
            : null;

    public static bool HoldsSpell(Type? activatorType) => typeof(ISpellHoldingActivator).IsAssignableFrom(activatorType);

    /// <summary>Why a wand, or a scroll, can't hold spell, as a sentence naming the spell; null when it can.</summary>
    public static string? RefusalOf(ActionDefinition spell, bool isWand) =>
        ReasonsAgainst(spell, isWand) is [var reason, ..] ? $"{spell.Name} {reason}." : null;

    private static List<string> ReasonsAgainst(ActionDefinition spell, bool isWand)
    {
        var reasons = new List<string>();
        if (spell.Activator is not SpellActivator)
        {
            reasons.Add($"isn't a spell: a {KindOf(isWand)} binds an action with a Spell activator");
        }

        if (spell.Toggle is not null)
        {
            reasons.Add($"is a toggle: {(isWand ? "a wand casts its spell once for each charge" : "a scroll is used up when it is read")}, so nothing could switch it off");
        }

        return reasons;
    }

    private static string KindOf(bool isWand) => isWand ? "wand" : "scroll";
}
