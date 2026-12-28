using Game.Effects;

namespace Game.Modules.Immunity;

/// <summary>Checks that every immunity the build's blueprints and content name is in the content's Immunities table.</summary>
/// <remarks>
/// Run once every module is configured, so a blueprint or an effect naming an immunity that doesn't exist (a typo, or a
/// mod's immunity whose mod isn't loaded) fails the build instead of at its first grant.
/// </remarks>
internal static class ImmunityContentValidation
{
    /// <summary>Checks what the blueprints name; a definition's effects are DefinitionContentValidation's.</summary>
    /// <exception cref="InvalidOperationException">A blueprint names an immunity no content layer holds, naming both.</exception>
    public static void EnsureBlueprintsValid(GameModuleContext context)
    {
        var immunities = context.Immunities;
        var blueprints = context.Definitions;
        for (var blueprintId = 1; blueprintId <= blueprints.Count; blueprintId++)
        {
            if (!blueprints.TryGet((ushort)blueprintId, out var blueprint))
            {
                continue;
            }

            foreach (var immunityId in blueprint.Immunities)
            {
                if (!immunities.TryGetId(immunityId, out _))
                {
                    throw new InvalidOperationException(MissingProblem($"Blueprint '{blueprint.Name}'", immunityId));
                }
            }
        }
    }

    /// <summary>Every immunity entry names that the catalog doesn't hold, as a sentence naming heldBy -- the per-record form, for a definition made at runtime.</summary>
    public static IEnumerable<string> ProblemsOf(ImmunityCatalog immunities, IEffectEntry entry, string heldBy)
    {
        foreach (var immunityId in entry.ReferencedImmunities)
        {
            if (!immunities.TryGetId(immunityId, out _))
            {
                yield return MissingProblem(heldBy, immunityId);
            }
        }
    }

    private static string MissingProblem(string heldBy, Guid immunityId) =>
        $"{heldBy} names the immunity {immunityId}, which no content layer's Immunities table holds.";
}
