using Microsoft.Xna.Framework;

namespace Presentation.UI.Details;

/// <summary>How a details window draws one stat line: the text's colour, an optional suffix after it in its own colour, and how it compares with its baseline.</summary>
/// <param name="Suffix">Shown after the line: advanced mode's change ("(+7)"), or a comparison's difference from its baseline (ComparisonLineStyles).</param>
/// <param name="Mark">Whether the line is better or worse than its baseline's -- the Comparison window's middle column shows it; None outside a comparison.</param>
public readonly record struct LineStyle(Color TextColor, string? Suffix = null, Color SuffixColor = default, ComparisonMark Mark = ComparisonMark.None)
{
    /// <summary>stat in body text, with its advanced-mode change, if any, green for the user's advantage and red against it.</summary>
    public static LineStyle Of(ItemComparisonStat stat) =>
        new(ActivatableDetailsSections.BodyTextColor, stat.ChangeText, stat.ChangeIsBuff ? ActivatableDetailsSections.BuffColor : ActivatableDetailsSections.DebuffColor);
}

/// <summary>How a compared line stands against its baseline's.</summary>
public enum ComparisonMark : byte
{
    /// <summary>Equal, not comparable, or not compared.</summary>
    None,

    /// <summary>To the user's advantage: a better value, or a line the baseline lacks.</summary>
    Better,

    /// <summary>Against the user.</summary>
    Worse,
}
