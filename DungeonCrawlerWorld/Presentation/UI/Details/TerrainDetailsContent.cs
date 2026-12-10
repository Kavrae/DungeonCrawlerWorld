using Game.Effects;
using Game.Modules.Auras;
using Game.Terrain;
using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Presentation.UI.Details;

/// <summary>A terrain's details from its definition alone: how it looks, what standing on it does, the auras it radiates, its description and its contact tags.</summary>
/// <remarks>
/// Header is the name row, then a 3x3 sample of the terrain as the map draws it (TerrainSampleElement). Effects is
/// "On stepping on" -- with a repeat, "then every N while standing" -- over the contact entries (or "None"), then
/// "Radiates" over each aura grant with its aura's section, left out when it radiates none. A terrain has no user, so
/// nothing it shows changes between refreshes; its lines compare as an item's do.
/// </remarks>
public sealed class TerrainDetailsContent(
    ElementServices services,
    SpriteSheetService spriteSheetService,
    EffectTextNames names)
    : IDetailsContent
{
    private const string OnSteppingOnHeading = "On stepping on";
    private const string RadiatesHeading = "Radiates";
    private const float SampleTilePixels = 32f;

    private readonly ActivatableDetailsSections _sections = new(services.ElementPoolService, services.FontService, names);

    private TerrainDefinition? _definition;

    /// <summary>The terrain shown.</summary>
    public TerrainDefinition TerrainDefinition => _definition!;

    public void Configure(TerrainDefinition definition) => _definition = definition;

    public void Refresh()
    {
    }

    public bool HasChanged() => false;

    public IReadOnlyList<ItemComparisonStat> ComparisonStats(DetailsMode mode) =>
        [.. ItemComparisonStatExtraction.ExtractEffectStats(ContactEffectsOf(_definition!), names, mode), .. ItemComparisonStatExtraction.ExtractEffectStats(AuraEffectsOf(_definition!), names, mode)];

    public void Build(DetailsSection section, Window host, float width, in DetailsColumn column)
    {
        var definition = _definition!;
        switch (section)
        {
            case DetailsSection.Header:
                _sections.BuildNameRowWithButtons(host, definition.SpriteName, definition.Glyph, definition.GlyphColor, definition.Name, width, column.HeaderButtons);
                BuildSample(host, definition, width);
                break;
            case DetailsSection.Effects:
                _sections.BuildEffectsSection(host, ContactEffectsOf(definition), ContactHeadingOf(definition), column.Mode, width, column.LineStyle);
                if (definition.Auras.Count > 0)
                {
                    _sections.BuildEffectsSection(host, AuraEffectsOf(definition), RadiatesHeading, column.Mode, width, column.LineStyle, showsAuraSections: true);
                }

                break;
            case DetailsSection.Description:
                _sections.BuildDescriptionSection(host, definition.Description, width);
                break;
            case DetailsSection.Tags:
                _sections.BuildTagsSection(host, definition.ContactTags, width);
                break;
        }
    }

    /// <summary>"On stepping on", and with a repeat ", then every 1s while standing".</summary>
    public static string ContactHeadingOf(TerrainDefinition definition) =>
        definition.ContactRepeatEveryFrames is { } frames
            ? $"{OnSteppingOnHeading}, then every {EffectFormatting.FormatDuration(frames)} while standing"
            : OnSteppingOnHeading;

    /// <summary>The terrain's contacts: every entry of its effects but its aura grants, in list order.</summary>
    public static IReadOnlyList<Effect> ContactEffectsOf(TerrainDefinition definition) =>
        [new Effect([.. definition.Effects.SelectMany(static effect => effect.Entries).Where(static entry => entry is not AuraSourceGrant)])];

    /// <summary>The terrain's aura grants, in list order.</summary>
    public static IReadOnlyList<Effect> AuraEffectsOf(TerrainDefinition definition) =>
        [new Effect([.. definition.Auras])];

    private void BuildSample(Window host, TerrainDefinition definition, float width)
    {
        var rows = TerrainSampleElement.SampleTiles + TerrainSampleElement.RaisedRowsOf(definition, spriteSheetService);
        var size = new Vector2(TerrainSampleElement.SampleTiles * SampleTilePixels, rows * SampleTilePixels);
        var row = services.ElementPoolService.CreateElement<Window>(host, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, size.Y), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        row.ContentPadding = Vector2.Zero;
        var sample = services.ElementPoolService.CreateElement<TerrainSampleElement>(row, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2((width - size.X) / 2f, 0f), Size = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        sample.Configure(definition, SampleTilePixels);
        row.AddChild(sample);
        host.AddChild(row);
    }
}
