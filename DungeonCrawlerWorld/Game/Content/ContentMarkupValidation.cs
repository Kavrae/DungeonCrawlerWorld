using Engine.Text;
using Game.Modules;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Terrain;

namespace Game.Content;

/// <summary>Checks that the markup of every registered action, item, aura and terrain (descriptions and summaries) has no mistakes and uses only declared colour names.</summary>
/// <remarks>
/// Content read from a file is checked as it is read, at its line and column. This covers what code declares too, and
/// ProblemsOf, the same rule for one definition, keeps one made at runtime from being saved as a record that can't be
/// read back (ContentChecks).
/// </remarks>
internal static class ContentMarkupValidation
{
    /// <summary>Every mistake in definition's description and summary, as a sentence naming heldBy.</summary>
    public static IReadOnlyList<string> ProblemsOf(IReadOnlySet<string> textColorNames, ActivatableDefinition definition, string heldBy) =>
    [
        .. ProblemsOf(textColorNames, definition.Description, $"{heldBy}'s description"),
        .. ProblemsOf(textColorNames, definition.Summary, $"{heldBy}'s summary"),
    ];

    /// <summary>Every mistake in aura's description, as a sentence naming heldBy.</summary>
    public static IReadOnlyList<string> ProblemsOf(IReadOnlySet<string> textColorNames, AuraDefinition aura, string heldBy) =>
        ProblemsOf(textColorNames, aura.Description, $"{heldBy}'s description");

    /// <summary>Every mistake in terrain's description, as a sentence naming heldBy.</summary>
    public static IReadOnlyList<string> ProblemsOf(IReadOnlySet<string> textColorNames, TerrainDefinition terrain, string heldBy) =>
        ProblemsOf(textColorNames, terrain.Description, $"{heldBy}'s description");

    private static IReadOnlyList<string> ProblemsOf(IReadOnlySet<string> textColorNames, string markup, string heldBy) =>
        FormattedText.TryParse(markup, out _, out var problems, textColorNames)
            ? []
            : [.. problems.Select(problem => $"{heldBy}, {problem.DescribeIn(markup)}")];
}
