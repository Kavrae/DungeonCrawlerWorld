using Builders.Browsing;
using Builders.References;
using Engine.Tags;
using Engine.Tiles;
using Game.Modules.Auras;

namespace Builders.Auras;

/// <summary>The Auras browser's groups -- by what puts the aura in the world, the most permanent first -- and its filters' values.</summary>
/// <remarks>Terrain radiates its aura everywhere it lies, a blueprint's (a fixture's) wherever one is spawned, and an item's or action's only while used; an aura with several sources goes under the first of these it has, and one nothing names under "Unused".</remarks>
public static class AuraBrowserSections
{
    public const string TerrainHeading = "Terrain";
    public const string FixturesHeading = "Fixtures";
    public const string ItemsAndActionsHeading = "Items and actions";
    public const string UnusedHeading = "Unused";

    public const string HasEffectsChoice = "Has effects";
    public const string GlowOnlyChoice = "Glow only";

    public static IReadOnlyList<string> HeadingsInOrder { get; } = [TerrainHeading, FixturesHeading, ItemsAndActionsHeading, UnusedHeading];

    public static IReadOnlyList<string> MagnitudesInOrder { get; } = [nameof(AuraMagnitude.Scaling), nameof(AuraMagnitude.Flat)];

    public static IReadOnlyList<string> FalloffsInOrder { get; } = [nameof(AuraFalloff.Linear), nameof(AuraFalloff.None)];

    public static IReadOnlyList<string> EffectChoicesInOrder { get; } = [HasEffectsChoice, GlowOnlyChoice];

    /// <param name="namingKindsOf">The kind of each record that names an aura, a kind once or more.</param>
    public static IReadOnlyList<RecordBrowserSection<AuraDefinition>> Build(IEnumerable<AuraDefinition> auras, Func<Guid, IEnumerable<ContentRecordKind>> namingKindsOf, string search, GameplayTagRegistry gameplayTags) =>
        RecordBrowserSections.Build(auras, HeadingsInOrder, aura => HeadingOf(namingKindsOf(aura.Id)), static aura => aura.Name, static aura => aura.Tags, search, gameplayTags);

    /// <summary>The section of an aura named by records of namingKinds.</summary>
    public static string HeadingOf(IEnumerable<ContentRecordKind> namingKinds)
    {
        var kinds = namingKinds.ToHashSet();
        if (kinds.Contains(ContentRecordKind.Terrain))
        {
            return TerrainHeading;
        }

        if (kinds.Contains(ContentRecordKind.Blueprint))
        {
            return FixturesHeading;
        }

        return kinds.Count > 0 ? ItemsAndActionsHeading : UnusedHeading;
    }

    public static string EffectChoiceOf(AuraDefinition aura) =>
        aura.Effects.Any(static effect => effect.Entries.Count > 0) ? HasEffectsChoice : GlowOnlyChoice;
}
