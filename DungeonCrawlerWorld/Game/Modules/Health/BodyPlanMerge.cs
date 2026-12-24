using Game.Blueprints;

namespace Game.Modules.Health;

/// <summary>The one body an entity of several races has: matching parts become one, and parts only some races have are added.</summary>
/// <remarks>
/// <para>
/// A part matches one of the same BodyPartType, by name first and then in order, and each part matches once -- so the
/// body has the larger of the races' counts of each type. Its maximum health is the average over the races that have it,
/// every race counting equally.
/// </para>
/// <para>
/// The first race's parts come first, in its own order, and later races only add after them, so a part id never moves when
/// an entity gains a race. The first race also sets the posture: a matched part stays at the height the body already had
/// it, and an added one is placed between the parts the two share (see <see cref="PlaceBetweenSharedParts"/>).
/// </para>
/// <para>
/// A race with no body parts adds none. Its simple maximum health scales every part alike instead, so the body's total is
/// the average over all the races.
/// </para>
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
public static class BodyPlanMerge
{
    /// <summary>Merges the races' body plans, first race first. Empty when none has body parts.</summary>
    public static BodyPartTemplate[] Merge(params ReadOnlySpan<RaceFacet> races)
    {
        var merged = new List<MergedPart>();
        foreach (var race in races)
        {
            AddRace(merged, race.BodyParts);
        }

        var scale = SimpleHealthScale(merged.Sum(static part => part.MaximumHealthSum / part.RaceCount), races);
        return [.. merged.Select(part => part.Template with { BaseMaximumHealth = part.MaximumHealthSum / part.RaceCount * scale })];
    }

    /// <summary>What each part's maximum is multiplied by so that a body of total health, shared by every race with body parts, averages in the simple health of the races without.</summary>
    private static float SimpleHealthScale(float total, ReadOnlySpan<RaceFacet> races)
    {
        var bodyRaceCount = 0;
        var simpleRaceCount = 0;
        var simpleSum = 0f;
        foreach (var race in races)
        {
            if (race.BodyParts.Length > 0)
            {
                bodyRaceCount++;
            }
            else if (race.SimpleMaximumHealth > 0)
            {
                simpleRaceCount++;
                simpleSum += race.SimpleMaximumHealth;
            }
        }

        return simpleRaceCount == 0 || total <= 0f ? 1f
            : (total * bodyRaceCount + simpleSum) / (bodyRaceCount + simpleRaceCount) / total;
    }

    private static void AddRace(List<MergedPart> merged, BodyPartTemplate[] raceParts)
    {
        var matches = MatchParts(merged, raceParts);
        var sharedHeights = new List<SharedHeight>();
        for (var index = 0; index < raceParts.Length; index++)
        {
            if (matches[index] >= 0)
            {
                sharedHeights.Add(new SharedHeight(raceParts[index].VerticalPosition, merged[matches[index]].Template.VerticalPosition));
            }
        }

        var bodyHeights = merged.Count == 0 ? (Lowest: 0f, Highest: 0f) : HeightsOf(merged.Select(static part => part.Template));
        var raceHeights = raceParts.Length == 0 ? (Lowest: 0f, Highest: 0f) : HeightsOf(raceParts);
        var isFirstBody = merged.Count == 0;

        for (var index = 0; index < raceParts.Length; index++)
        {
            var racePart = raceParts[index];
            if (matches[index] >= 0)
            {
                var existing = merged[matches[index]];
                merged[matches[index]] = new MergedPart(
                    existing.Template with { IsVital = existing.Template.IsVital || racePart.IsVital },
                    existing.MaximumHealthSum + racePart.BaseMaximumHealth,
                    existing.RaceCount + 1);
                continue;
            }

            var height = isFirstBody ? racePart.VerticalPosition
                : sharedHeights.Count > 0 ? PlaceBetweenSharedParts(racePart.VerticalPosition, sharedHeights)
                : Interpolate(racePart.VerticalPosition, raceHeights.Lowest, raceHeights.Highest, bodyHeights.Lowest, bodyHeights.Highest);
            merged.Add(new MergedPart(racePart with { VerticalPosition = height }, racePart.BaseMaximumHealth, RaceCount: 1));
        }
    }

    /// <summary>For each of the race's parts, the index of the merged part it becomes one with, or -1 to be added.</summary>
    private static int[] MatchParts(List<MergedPart> merged, BodyPartTemplate[] raceParts)
    {
        var matches = new int[raceParts.Length];
        Array.Fill(matches, -1);
        var isTaken = new bool[merged.Count];

        foreach (var requiresSameName in (ReadOnlySpan<bool>)[true, false])
        {
            for (var index = 0; index < raceParts.Length; index++)
            {
                for (var candidate = 0; matches[index] < 0 && candidate < merged.Count; candidate++)
                {
                    var template = merged[candidate].Template;
                    if (!isTaken[candidate] && template.Type == raceParts[index].Type && (!requiresSameName || template.Name == raceParts[index].Name))
                    {
                        matches[index] = candidate;
                        isTaken[candidate] = true;
                    }
                }
            }
        }

        return matches;
    }

    /// <summary>Where a part at raceHeight on its own race goes on the merged body: at the same point between the nearest shared parts below and above it, or as far beyond the lowest or highest shared part as it was.</summary>
    /// <remarks>Shared parts level on the race but not on the body count as the lowest of them.</remarks>
    private static float PlaceBetweenSharedParts(float raceHeight, List<SharedHeight> sharedHeights)
    {
        SharedHeight? below = null;
        SharedHeight? above = null;
        foreach (var shared in sharedHeights)
        {
            if (shared.OnRace <= raceHeight && (below is not { } lower || shared.OnRace > lower.OnRace || (shared.OnRace == lower.OnRace && shared.OnBody < lower.OnBody)))
            {
                below = shared;
            }

            if (shared.OnRace >= raceHeight && (above is not { } higher || shared.OnRace < higher.OnRace || (shared.OnRace == higher.OnRace && shared.OnBody < higher.OnBody)))
            {
                above = shared;
            }
        }

        return (below, above) switch
        {
            ({ } lower, { } higher) => Interpolate(raceHeight, lower.OnRace, higher.OnRace, lower.OnBody, higher.OnBody),
            ({ } lower, null) => lower.OnBody + (raceHeight - lower.OnRace),
            (null, { } higher) => higher.OnBody - (higher.OnRace - raceHeight),
            _ => raceHeight,
        };
    }

    /// <summary>Maps value from one range of heights onto another; a range with no extent maps to the lower end.</summary>
    private static float Interpolate(float value, float fromLowest, float fromHighest, float toLowest, float toHighest) =>
        fromHighest == fromLowest ? toLowest : toLowest + (value - fromLowest) / (fromHighest - fromLowest) * (toHighest - toLowest);

    private static (float Lowest, float Highest) HeightsOf(IEnumerable<BodyPartTemplate> parts) =>
        (parts.Min(static part => part.VerticalPosition), parts.Max(static part => part.VerticalPosition));

    private readonly record struct MergedPart(BodyPartTemplate Template, float MaximumHealthSum, int RaceCount);

    /// <summary>One shared part's height on the race being added and on the merged body.</summary>
    private readonly record struct SharedHeight(float OnRace, float OnBody);
}
