using Engine.Text;
using Game;
using Game.Effects;
using Game.Modules.Actions;

namespace Presentation.UI;

/// <summary>What using an action or item takes, in text, the same wherever it is described: its activation effects, and a toggle's upkeep while on.</summary>
/// <remarks>Used by the inventory tooltip and the hotbar summary, in the words Item Details' Cost section uses. Always in simple mode: a cost's body part or stacking is never worth a summary's space.</remarks>
public static class CostText
{
    /// <summary>What using it takes ("Mana Drain 3") -- "On: ..." for a toggle, since turning one off takes nothing -- or null when it takes nothing.</summary>
    public static FormattedText? ActivationLine(ActivatableDefinition definition, EffectTextNames names) =>
        Join(definition.ActivationEffects, names, definition) is { } text
            ? definition.Toggle is null ? text : Prefixed("On: ", text)
            : (FormattedText?)null;

    /// <summary>"Every 1s: ..." when a toggle does anything while on, or null.</summary>
    public static FormattedText? UpkeepLine(ActivatableDefinition definition, EffectTextNames names) =>
        definition.Toggle?.Periodic is { } periodic && Join(periodic.Effects, names, definition) is { } text
            ? Prefixed($"Every {FormatInterval(periodic.IntervalFrames)}: ", text)
            : (FormattedText?)null;

    /// <summary>The lines ActivationLine and UpkeepLine give, those that apply, for a summary that lists them after its own text.</summary>
    public static IEnumerable<FormattedText> Lines(ActivatableDefinition definition, EffectTextNames names)
    {
        if (ActivationLine(definition, names) is { } activation)
        {
            yield return activation;
        }

        if (UpkeepLine(definition, names) is { } upkeep)
        {
            yield return upkeep;
        }
    }

    /// <summary>A toggle's Cost-section label above what turning it on takes.</summary>
    public const string TurnOnLabel = "To turn on:";

    /// <summary>A toggle's Cost-section label above what it takes every interval while on: "Each second:", as the aura section words it, else "Every 2s:".</summary>
    public static string UpkeepLabel(ushort intervalFrames) =>
        intervalFrames == GameFrameRate.FramesPerSecond ? "Each second:" : $"Every {FormatInterval(intervalFrames)}:";

    private static FormattedText Prefixed(string prefix, FormattedText text) => new FormattedTextBuilder().Append(prefix).Append(text).Build();

    private static FormattedText? Join(IReadOnlyList<Effect> effects, EffectTextNames names, ActivatableDefinition definition)
    {
        var lines = effects.SelectMany(static effect => effect.Entries)
            .Select(entry => EffectFormatting.FormatEntry(entry, new EffectTextContext(names, DetailsMode.Simple, Tags: definition.Tags)))
            .Where(static line => line.Text.Length > 0)
            .ToList();
        return lines.Count == 0 ? (FormattedText?)null : FormattedText.Join("; ", lines);
    }

    private static string FormatInterval(ushort intervalFrames)
    {
        var seconds = intervalFrames / (float)GameFrameRate.FramesPerSecond;
        return seconds == MathF.Round(seconds) ? $"{seconds:0}s" : $"{seconds:0.##}s";
    }
}
