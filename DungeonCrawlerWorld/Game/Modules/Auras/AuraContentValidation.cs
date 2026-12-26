using Game.Effects;
using Game.Effects.Entries;
using Game.World;

namespace Game.Modules.Auras;

/// <summary>An aura's effects hold only entries its tick can apply: those placed on each entity it reaches (EffectPlacement.OnEachTarget).</summary>
/// <remarks>
/// An aura tick applies every entry to each entity in range (EffectSequence.Apply), so an entry placed once per
/// activation (AuraSourceGrant), at a location or on each tile (TerrainChange) means nothing there. Only an aura's own
/// entries are checked: a nested one is applied per target, as its chain is. PlacementOfEntryType answers by type, so an
/// editor can say so of an entry the moment its type is chosen, before the record decodes.
/// </remarks>
public static class AuraContentValidation
{
    /// <exception cref="InvalidOperationException">An aura the build holds has an entry its tick can't place, naming the aura and the entry.</exception>
    internal static void EnsureValid(GameModuleContext context)
    {
        var auras = context.Auras;
        for (var auraId = 0; auraId < auras.Count; auraId++)
        {
            var problems = ProblemsOf(auras.Get((byte)auraId));
            if (problems.Count > 0)
            {
                throw new InvalidOperationException(problems[0]);
            }
        }
    }

    /// <summary>Every entry of aura's effects its tick can't place, as a sentence naming the aura and the entry; none when it passes.</summary>
    public static IReadOnlyList<string> ProblemsOf(AuraDefinition aura)
    {
        var problems = new List<string>();
        if (!PathCosts.IsValid(aura.PathCost))
        {
            problems.Add(PathCosts.ProblemText("Aura", aura.Name, aura.PathCost));
        }

        if (aura.LightExtension > AuraDefinition.MaximumLightExtension)
        {
            problems.Add($"Aura \"{aura.Name}\" has a light extension of {aura.LightExtension}; the most is {AuraDefinition.MaximumLightExtension}.");
        }

        foreach (var effect in aura.Effects)
        {
            foreach (var entry in effect.Entries)
            {
                if (!CanBePlaced(entry.Placement))
                {
                    problems.Add(ProblemText(aura.Name, entry.GetType().Name, entry.Placement));
                }
            }
        }

        return problems;
    }

    /// <summary>Where every entry of entryType lands: the built-in entries placed otherwise declare it (PlacedAs), every other entry lands on each target.</summary>
    public static EffectPlacement PlacementOfEntryType(Type entryType) =>
        entryType == typeof(AuraSourceGrant) ? AuraSourceGrant.PlacedAs
        : entryType == typeof(TerrainChange) ? TerrainChange.PlacedAs
        : EffectPlacement.OnEachTarget;

    /// <summary>Whether an aura's effects may hold an entry of entryType, answered by type, before the entry decodes.</summary>
    public static bool AllowsEntryType(Type entryType) => CanBePlaced(PlacementOfEntryType(entryType));

    private static bool CanBePlaced(EffectPlacement placement) => placement == EffectPlacement.OnEachTarget;

    /// <summary>The problem an aura named auraName has holding an entry of entryTypeName placed so.</summary>
    public static string ProblemText(string auraName, string entryTypeName, EffectPlacement placement) =>
        $"Aura '{auraName}' holds a {entryTypeName} in its effects each tick, placed {PlacementText(placement)}: an aura's tick applies to each entity it reaches, so an entry placed once or per tile means nothing there.";

    private static string PlacementText(EffectPlacement placement) => placement switch
    {
        EffectPlacement.OncePerActivation => "once per activation",
        EffectPlacement.AtLocation => "once at a location",
        EffectPlacement.OnEachTile => "on each tile",
        _ => placement.ToString(),
    };
}
