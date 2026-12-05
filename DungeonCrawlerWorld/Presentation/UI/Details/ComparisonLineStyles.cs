using Game.Modules.Actions;
using Game.Views;
using Microsoft.Xna.Framework;

namespace Presentation.UI.Details;

/// <summary>How the compared side of a comparison marks its lines, the target schematic's labels among them, against one baseline: Item Details' and Action Details' one rule.</summary>
/// <remarks>
/// Set the baseline (SetBaseline, as the player would use it, in the mode shown), then ask Resolve per line. With no baseline,
/// every line keeps its own style. The baseline's own lines are plain (Plain): in a comparison the suffix is the difference
/// from the baseline, never a line's advanced-mode change. Better and worse are a line's Mark, which the Comparison window
/// shows beside it, never its text colour: a line's own colours (damage types, status effects) stay readable.
/// </remarks>
public sealed class ComparisonLineStyles(EffectTextNames names)
{
    private static readonly Color BodyTextColor = ActivatableDetailsSections.BodyTextColor;

    private IReadOnlyList<ItemComparisonStat>? _baselineStats;

    /// <summary>Whether a baseline is set.</summary>
    public bool IsComparing => _baselineStats is not null;

    public void Clear() => _baselineStats = null;

    /// <summary>Compares against definition, as preview says the player would use it (null: its own values), its lines as mode shows them.</summary>
    public void SetBaseline(ActivatableDefinition definition, ActivatablePreview? preview, DetailsMode mode = DetailsMode.Simple) =>
        _baselineStats = ItemComparisonStatExtraction.Extract(definition, names, preview, mode);

    /// <summary>Compares against baselineStats, the lines a baseline shows.</summary>
    public void SetBaseline(IReadOnlyList<ItemComparisonStat> baselineStats) => _baselineStats = baselineStats;

    /// <summary>A baseline line's style: body text, with no suffix or mark.</summary>
    public static LineStyle Plain(ItemComparisonStat stat) => new(BodyTextColor);

    /// <summary>
    /// A line's style: its own (its advanced-mode change, if any) with no baseline. Against one, every line is body text; a
    /// line the baseline lacks is marked Better, unless the line says what lacking it is worth (ItemComparisonStat.ValueWhenAbsent:
    /// no cooldown, cost or action lock is 0), which is then compared like any other value, so a cooldown against none is
    /// worse. A line both have, with both values comparable, is marked Better or Worse and followed by its difference
    /// ("156 (+53)", "103 (-53)"); equal and non-numeric lines have neither.
    /// </summary>
    public LineStyle Resolve(ItemComparisonStat stat)
    {
        if (_baselineStats is not { } baselineStats)
        {
            return LineStyle.Of(stat);
        }

        double? baselineValue = null;
        var found = false;
        foreach (var baselineStat in baselineStats)
        {
            if (baselineStat.Key == stat.Key)
            {
                found = true;
                baselineValue = baselineStat.ComparableValue;
                break;
            }
        }

        if (!found)
        {
            if (stat.ValueWhenAbsent is not { } absentValue)
            {
                return new LineStyle(BodyTextColor, Mark: ComparisonMark.Better);
            }

            baselineValue = absentValue;
        }

        if (stat.ComparableValue is not { } ownValue || baselineValue is not { } otherValue)
        {
            return new LineStyle(BodyTextColor);
        }

        var difference = ownValue - otherValue;
        if (difference == 0)
        {
            return new LineStyle(BodyTextColor);
        }

        var isBetter = stat.HigherIsBetter ? difference > 0 : difference < 0;
        return new LineStyle(BodyTextColor, DifferenceText(difference, stat.Unit), BodyTextColor, isBetter ? ComparisonMark.Better : ComparisonMark.Worse);
    }

    /// <summary>A difference between two compared values, in their unit, in parentheses: "(+53)", "(+25%)", "(-3s)".</summary>
    public static string DifferenceText(double difference, StatUnit unit)
    {
        var sign = difference >= 0 ? "+" : "-";
        var magnitude = System.Math.Abs(difference);
        var text = unit switch
        {
            StatUnit.Percent => $"{magnitude:0.#}%",
            StatUnit.Frames => TimingText.Seconds((int)System.Math.Round(magnitude)),
            _ => $"{magnitude:0.#}",
        };

        return $"({sign}{text})";
    }
}
