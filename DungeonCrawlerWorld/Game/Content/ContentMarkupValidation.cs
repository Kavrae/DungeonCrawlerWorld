using Engine.Text;
using Game.Modules;
using Game.Modules.Actions;
using Game.Modules.Auras;

namespace Game.Content;

/// <summary>Checks that the markup of every registered action, item and aura (descriptions and summaries) has no mistakes and uses only declared colour names.</summary>
/// <remarks>
/// Content read from a file is checked as it is read, at its line and column. This covers what code declares too, and
/// ProblemsOf, the same rule for one definition, keeps one made at runtime from being saved as a record that can't be
/// read back (ContentChecks).
/// </remarks>
internal static class ContentMarkupValidation
{
    /// <exception cref="InvalidOperationException">A definition's markup has a mistake, naming the definition, the text and the mistake.</exception>
    public static void EnsureValid(GameModuleContext context)
    {
        var textColorNames = context.ContentTypes.TextColorNames;
        foreach (var action in context.Actions.Definitions)
        {
            ThrowFirst(ProblemsOf(textColorNames, action, $"Action '{action.Name}'"));
        }

        foreach (var item in context.Items.Definitions)
        {
            ThrowFirst(ProblemsOf(textColorNames, item, $"Item '{item.Name}'"));
        }

        for (var auraId = 0; auraId < context.Auras.Count; auraId++)
        {
            var aura = context.Auras.Get((byte)auraId);
            ThrowFirst(ProblemsOf(textColorNames, aura, $"Aura '{aura.Name}'"));
        }
    }

    /// <summary>Every mistake in definition's description and summary, as a sentence naming heldBy.</summary>
    public static IReadOnlyList<string> ProblemsOf(IReadOnlySet<string> textColorNames, ActivatableDefinition definition, string heldBy) =>
    [
        .. ProblemsOf(textColorNames, definition.Description, $"{heldBy}'s description"),
        .. ProblemsOf(textColorNames, definition.Summary, $"{heldBy}'s summary"),
    ];

    /// <summary>Every mistake in aura's description, as a sentence naming heldBy.</summary>
    public static IReadOnlyList<string> ProblemsOf(IReadOnlySet<string> textColorNames, AuraDefinition aura, string heldBy) =>
        ProblemsOf(textColorNames, aura.Description, $"{heldBy}'s description");

    private static IReadOnlyList<string> ProblemsOf(IReadOnlySet<string> textColorNames, string markup, string heldBy) =>
        FormattedText.TryParse(markup, out _, out var problems, textColorNames)
            ? []
            : [.. problems.Select(problem => $"{heldBy}, {problem.DescribeIn(markup)}")];

    private static void ThrowFirst(IReadOnlyList<string> problems)
    {
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(problems[0]);
        }
    }
}
