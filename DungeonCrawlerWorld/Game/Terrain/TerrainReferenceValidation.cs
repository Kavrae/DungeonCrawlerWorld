using Game.Effects;
using Game.Modules;

namespace Game.Terrain;

/// <summary>Checks that every terrain the build's registered content names is registered in its TerrainRegistry.</summary>
/// <remarks>
/// Run once every module is configured, so content naming a terrain that doesn't exist (a typo, or a mod's terrain whose
/// mod isn't loaded) fails the build instead of quietly changing nothing. Reaches every entry through EffectContent and
/// asks it what it names (IEffectEntry.ReferencedTerrain).
/// </remarks>
internal static class TerrainReferenceValidation
{
    /// <exception cref="InvalidOperationException">A definition's effect names a terrain nothing registered, naming both.</exception>
    public static void EnsureRegistered(GameModuleContext context)
    {
        var terrain = context.Terrain;
        EffectContent.ForEachEntry(context, (entry, heldBy) =>
        {
            foreach (var problem in ProblemsOf(terrain, entry, heldBy))
            {
                throw new InvalidOperationException(problem);
            }
        });
    }

    /// <summary>Every terrain entry names that terrain doesn't register, as a sentence naming heldBy -- the per-record form, for a definition made at runtime.</summary>
    public static IEnumerable<string> ProblemsOf(TerrainRegistry terrain, IEffectEntry entry, string heldBy) =>
        ProblemsOf(id => terrain.TryGetId(id, out _), entry, heldBy);

    /// <summary>Every terrain entry names that terrainExists doesn't find, as a sentence naming heldBy.</summary>
    public static IEnumerable<string> ProblemsOf(Func<Guid, bool> terrainExists, IEffectEntry entry, string heldBy)
    {
        foreach (var terrainId in entry.ReferencedTerrain)
        {
            if (!terrainExists(terrainId))
            {
                yield return $"{heldBy} has an effect that names terrain {terrainId}, which no content layer's Terrain table holds.";
            }
        }
    }
}
