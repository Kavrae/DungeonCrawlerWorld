using Game.Effects;
using Game.Modules;
using Game.Modules.Auras;
using Game.World;

namespace Game.Terrain;

/// <summary>A terrain's effects hold only what a cell can do: contacts, applied to whatever stands on it, and the auras it radiates.</summary>
/// <remarks>
/// An entry placed on each target (EffectPlacement.OnEachTarget) is a contact, applied on stepping on and at the repeat.
/// An AuraSourceGrant is an aura every cell of the terrain radiates, for as long as it is there, so it may not have a
/// duration, and a terrain radiates an aura at most once: two grants of one aura on one cell would be one source. Any
/// other entry -- one placed once at a location or on each tile (TerrainChange) -- means nothing on a cell, and fails.
/// </remarks>
public static class TerrainContentValidation
{
    /// <exception cref="InvalidOperationException">A terrain the build registers holds an entry a cell can't apply, naming the terrain and the entry.</exception>
    internal static void EnsureValid(GameModuleContext context)
    {
        var terrain = context.Terrain;
        for (var typeId = 1; typeId <= terrain.Count; typeId++)
        {
            if (terrain.TryGet((ushort)typeId, out var definition) && ProblemsOf(definition) is { Count: > 0 } problems)
            {
                throw new InvalidOperationException(problems[0]);
            }
        }
    }

    /// <summary>Every entry of terrain's effects a cell can't apply, as a sentence naming the terrain and the entry; none when it passes.</summary>
    public static IReadOnlyList<string> ProblemsOf(TerrainDefinition terrain)
    {
        var problems = new List<string>();
        var radiated = new HashSet<Guid>();
        if (!PathCosts.IsValid(terrain.PathCost))
        {
            problems.Add(PathCosts.ProblemText("Terrain", terrain.Name, terrain.PathCost));
        }

        foreach (var effect in terrain.Effects)
        {
            foreach (var entry in effect.Entries)
            {
                if (entry is AuraSourceGrant grant)
                {
                    if (grant.DurationFrames is not null)
                    {
                        problems.Add($"Terrain '{terrain.Name}' radiates aura '{grant.Aura.Name}' for a set time: a terrain radiates its auras for as long as it is there, so its grants have no duration.");
                    }

                    if (!radiated.Add(grant.Aura.Id))
                    {
                        problems.Add($"Terrain '{terrain.Name}' radiates aura '{grant.Aura.Name}' twice: a cell is one source of an aura, so a terrain grants each aura once.");
                    }
                }
                else if (entry.Placement != EffectPlacement.OnEachTarget)
                {
                    problems.Add(ProblemText(terrain.Name, entry.GetType().Name));
                }
            }
        }

        return problems;
    }

    /// <summary>Whether a terrain's effects may hold an entry of entryType: a contact (placed on each target) or an AuraSourceGrant -- answered by type, so an editor can mark an entry the moment its type is chosen, before the record decodes.</summary>
    public static bool AllowsEntryType(Type entryType) =>
        entryType == typeof(AuraSourceGrant) || AuraContentValidation.PlacementOfEntryType(entryType) == EffectPlacement.OnEachTarget;

    /// <summary>The problem a terrain named terrainName has holding an entry of entryTypeName, which lands once or per tile.</summary>
    public static string ProblemText(string terrainName, string entryTypeName) =>
        $"Terrain '{terrainName}' holds a {entryTypeName}, which lands once or per tile: a terrain's effects are contacts, applied to whatever stands on it, and the auras it radiates.";
}
