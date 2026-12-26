using Engine.Tiles;
using Game.Content;
using Game.Modules.Actions.Activators;
using Game.Modules.Inventory;

namespace Game.Modules.Actions;

/// <summary>Checks that every potion is thrown and can be thrown at its user or anyone else: a Lobbed path, ending where it is aimed, with a range and no minimum range.</summary>
/// <remarks>
/// A potion is drunk by throwing it at your own feet and thrown at anyone else, so one targeting rule serves both: a Lobbed
/// path lands on its aim, a PathEnd anchor lays its shape there, and a minimum range of 0 lets the aim be its user's own
/// tile. ProblemsOf is the same rule for one definition, for one made at runtime. Run beside TargetingContentValidation,
/// so a mod breaking it fails its dry run.
/// </remarks>
internal static class PotionTargetingContentValidation
{
    /// <exception cref="InvalidOperationException">A potion isn't thrown or can't reach its user, naming the potion and why.</exception>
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

    /// <summary>Every potion targeting rule item breaks, as a sentence naming it; none for an item that isn't a potion.</summary>
    public static IReadOnlyList<string> ProblemsOf(ItemDefinition item) =>
        item.Activator is PotionActivator potion ? [.. ProblemsOf(potion.Targeting, $"Item '{item.Name}'").Select(static problem => problem.Message)] : [];

    /// <summary>Every potion rule targeting breaks, each blaming a field of the spec.</summary>
    public static IReadOnlyList<ContentRuleProblem> ProblemsOf(TargetingSpec targeting, string definedBy)
    {
        var problems = new List<ContentRuleProblem>();
        if (targeting.Path != TargetPath.Lobbed)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.Path, $"{definedBy} is a potion with a {targeting.Path} path: every potion is thrown, so its path must be Lobbed."));
        }

        if (targeting.Anchor != TargetAnchor.PathEnd)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.Anchor, $"{definedBy} is a potion anchored on its {targeting.Anchor}: a thrown potion lands where it is aimed, so its anchor must be PathEnd."));
        }

        if (targeting.MaximumRange == 0)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.MaximumRange, $"{definedBy} is a potion with no range: every potion can be thrown at someone else, so give it a range (3 for now)."));
        }

        if (targeting.MinimumRange > 0)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.MinimumRange, $"{definedBy} is a potion with a minimum range ({targeting.MinimumRange}): its user drinks it by throwing it at their own tile, so leave the minimum range out."));
        }

        return problems;
    }
}
