using Engine.Tiles;
using Game.Modules.Auras;
using UIEngine.UI;

namespace Presentation.UI.Details;

/// <summary>An aura's details from its definition alone: its glow, how its strength spreads, the effects each tick applies, its description and its tags.</summary>
/// <remarks>
/// Header is the name row with a swatch of the glow colour in place of a sprite (an aura has none); Effects is
/// "Strength" (StrengthStats; left out for a glow-only aura), then "Each tick" (the effects, or "None"). An aura
/// has no user, so nothing it shows changes between refreshes. Its effect lines compare as an item's do; its strength
/// lines are never better or worse than another's.
/// </remarks>
public sealed class AuraDetailsContent(
    ElementServices services,
    EffectTextNames names)
    : IDetailsContent
{
    private const string GlowSwatchGlyph = "●";
    private const string StrengthHeading = "Strength";
    private const string EachTickHeading = "Each tick";

    private readonly ActivatableDetailsSections _sections = new(services.ElementPoolService, services.FontService, names);

    private AuraDefinition? _definition;

    /// <summary>The aura shown.</summary>
    public AuraDefinition AuraDefinition => _definition!;

    public void Configure(AuraDefinition definition) => _definition = definition;

    public void Refresh()
    {
    }

    public bool HasChanged() => false;

    public IReadOnlyList<ItemComparisonStat> ComparisonStats(DetailsMode mode) =>
        [.. StrengthStats(_definition!), .. ItemComparisonStatExtraction.ExtractEffectStats(_definition!.Effects, names, mode)];

    public void Build(DetailsSection section, Window host, float width, in DetailsColumn column)
    {
        var definition = _definition!;
        switch (section)
        {
            case DetailsSection.Header:
                _sections.BuildNameRowWithButtons(host, null, GlowSwatchGlyph, definition.GlowColor, definition.Name, width, column.HeaderButtons);
                break;
            case DetailsSection.Effects:
                _sections.BuildStatSection(host, width, StrengthHeading, StrengthStats(definition), column.LineStyle);
                _sections.BuildEffectsSection(host, definition.Effects, EachTickHeading, column.Mode, width, column.LineStyle);
                break;
            case DetailsSection.Description:
                _sections.BuildDescriptionSection(host, definition.Description, width);
                break;
            case DetailsSection.Tags:
                _sections.BuildTagsSection(host, definition.Tags, width);
                break;
        }
    }

    /// <summary>The "Strength" section's lines: how the aura's effects scale with its strength (a Scaling aura's only -- a Flat one's are at full amount wherever it reaches) and how that strength changes toward the edge of its reach; none for an aura with no effects, whose strength changes only its glow.</summary>
    public static IReadOnlyList<string> StrengthLines(AuraDefinition definition) =>
        [.. StrengthStats(definition).Select(static stat => stat.DisplayText.Text)];

    /// <summary>How an aura's strength changes from its source to the edge of its reach.</summary>
    public static string FalloffText(AuraFalloff falloff) => falloff switch
    {
        AuraFalloff.Linear => "Strength fading to the edge of its reach",
        AuraFalloff.None => "Full strength to the edge of its reach",
        _ => falloff.ToString(),
    };

    /// <summary>StrengthLines as lines a comparison lines up, none of them ranked.</summary>
    private static IReadOnlyList<ItemComparisonStat> StrengthStats(AuraDefinition definition)
    {
        if (!definition.Effects.Any(static effect => effect.Entries.Count > 0))
        {
            return [];
        }

        var falloff = new ItemComparisonStat("aura:falloff", FalloffText(definition.Falloff), null, HigherIsBetter: true, ValueWhenAbsent: 0);
        return definition.Magnitude == AuraMagnitude.Scaling
            ? [new ItemComparisonStat("aura:magnitude", "Effects scale with its strength", null, HigherIsBetter: true, ValueWhenAbsent: 0), falloff]
            : [falloff];
    }
}
