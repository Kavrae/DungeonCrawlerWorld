using Engine.Content;
using Game.Modules;
using Game.Modules.StatModifiers;

namespace Game.Content;

/// <summary>Runs every per-record content check (ContentChecks) over every action, item, aura and terrain the build registered.</summary>
/// <remarks>
/// Run once every module is configured, so a mod whose content breaks a rule fails its dry run. The checks one definition
/// passes are listed in ContentChecks alone, so a definition is held to the same rules in a build, when one is made or overridden
/// during a session, and in the Workshop. Sprites are the exception: SpriteReferenceValidation reads every record's from the
/// tables' indexes, those this build didn't load included.
/// </remarks>
internal static class DefinitionContentValidation
{
    /// <summary>Throws on the definitions that break a rule, at their records' files and lines when they were read from content -- or, in a build that CollectsContentFailures, reports those records.</summary>
    /// <exception cref="InvalidOperationException">A definition breaks a rule, naming both.</exception>
    public static void EnsureValid(GameModuleContext context)
    {
        var checks = new ContentChecks(context.GameplayTags, context.ContentTypes.TextColorNames, context.Auras, context.Terrain, context.StatusEffectAppliers, context.Immunities);
        var failures = new List<ContentFailure>();
        foreach (var action in context.Actions.Definitions)
        {
            Check(context, GameContent.ActionsTable, action.Id, checks.ProblemsOf(action), failures);
        }

        foreach (var item in context.Items.Definitions)
        {
            Check(context, GameContent.ItemsTable, item.Id, checks.ProblemsOf(item), failures);
        }

        var auras = context.Auras;
        for (var auraId = 0; auraId < auras.Count; auraId++)
        {
            var aura = auras.Get((byte)auraId);
            Check(context, GameContent.AurasTable, aura.Id, checks.ProblemsOf(aura), failures);
        }

        var terrain = context.Terrain;
        for (var typeId = 1; typeId <= terrain.Count; typeId++)
        {
            if (terrain.TryGet((ushort)typeId, out var definition))
            {
                Check(context, GameContent.TerrainTable, definition.Id, checks.ProblemsOf(definition), failures);
            }
        }

        if (failures.Count == 0)
        {
            return;
        }

        if (context.CollectsContentFailures)
        {
            context.ReportContentFailures(failures);
            return;
        }

        context.Content.ThrowIfFailed(failures);
    }

    private static void Check(GameModuleContext context, string tableName, Guid id, IReadOnlyList<string> problems, List<ContentFailure> failures)
    {
        if (problems.Count == 0)
        {
            return;
        }

        var problem = problems[0];
        if (!context.Content.TryGetLocation(tableName, id, out var location))
        {
            throw new InvalidOperationException(problem);
        }

        var column = StatModifierContentValidation.IsRepeatedGrant(problem) && GameContent.RecordBytesAt(location) is { } recordBytes
            ? StatModifierContentValidation.ColumnOfRepeatedGrant(recordBytes, location.File)
            : 0;
        failures.Add(new ContentFailure(location.File, location.Line, id, problem, column, location.Layer.Name));
    }
}
