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
    public static IReadOnlyList<string> ProblemsOf(ItemDefinition item)
    {
        if (item.Activator is not ISpellHoldingActivator holder)
        {
            return [];
        }

        var isWand = holder is WandActivator;
        var kind = isWand ? "wand" : "scroll";
        var problems = new List<string>();
        if (holder.Spell.Activator is not SpellActivator)
        {
            problems.Add($"Item '{item.Name}' is a {kind} of '{holder.Spell.Name}', which isn't a spell: a {kind} binds an action with a Spell activator.");
        }

        if (holder.Spell.Toggle is not null)
        {
            var reason = isWand
                ? "a wand casts its spell once for each charge"
                : "a scroll is used up when it is read";
            problems.Add($"Item '{item.Name}' is a {kind} of '{holder.Spell.Name}', a toggle: {reason}, so nothing could switch it off.");
        }

        return problems;
    }
}
