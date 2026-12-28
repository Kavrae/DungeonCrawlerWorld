using Engine.Tags;
using Engine.Text;
using FontStashSharp;
using Game.Effects;
using Game.Effects.Entries;
using Engine.Tiles;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Rarity;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.Rendering;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using Presentation.UI.Targeting;
using UIEngine.Fonts;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;
using TextStyle = Engine.Text.TextStyle;

namespace Presentation.UI.Details;

/// <summary>The sections a details window shows for anything activatable -- an item or an action: name row, effects, cost, activation, description and tags.</summary>
/// <remarks>
/// Each Build method adds rows to the host window, which tiles its children vertically and is WrapContent (see
/// ItemDetailsWindow's doc comment for why), so every row is built against an explicit width. Every TextWindow row is
/// given its font explicitly: a pooled TextWindow keeps whatever font its previous user set (see HealthWindow._bodyFont).
/// Lines that Item Details Comparison colours take their colour from the caller; a window that compares nothing passes
/// BodyTextColor.
/// </remarks>
public sealed class ActivatableDetailsSections(ElementPoolService elementPoolService, FontService fontService, EffectTextNames names)
{
    public const float IconSize = 32f;
    public const float RowHeight = 18f;
    public const float RowTextGap = 6f;

    /// <summary>How far the lines under an "Each second:" label sit in from it.</summary>
    public const float GroupIndent = 12f;

    /// <summary>A section divider's line spans the whole row, so its left end lines up with the sprite and the text under it.</summary>
    private const float DividerWidthFraction = 1f;

    public const string EachSecondLabel = "Each second:";

    public const string ToggleEffectsHeading = "Toggle - While On";

    /// <summary>A wrapping text line's height cap: taller than any screen, so a long line grows with its column, which scrolls, rather than stopping at the screen's height (an element's default cap).</summary>
    public const float MaximumTextRowHeight = 10000f;

    /// <summary>Height cap for a target schematic -- the Activation row's, and an aura's reach -- so it adds little height (the one-screen rule): TargetSchematicPlanner.PlanToFit shrinks its unit to fit.</summary>
    private const float TargetSchematicMaximumHeight = 96f;

    /// <summary>Height cap for the target schematic in Advanced mode, which stacks its callouts beside it.</summary>
    private const float AdvancedTargetSchematicMaximumHeight = 200f;

    private static readonly TargetSchematicLabel[] SchematicLabels = Enum.GetValues<TargetSchematicLabel>();


    /// <summary>A row with a picture beside its lines divides its width into this many equal zones: the lines in the first, the picture in the rest (the target schematic) or the last (an aura's reach).</summary>
    private const float TargetingRowZoneCount = 3f;

    public static readonly Color BodyTextColor = Color.White;

    /// <summary>A change to the user's advantage, and Item Details Comparison's better value.</summary>
    public static readonly Color BuffColor = Color.LightGreen;

    /// <summary>A change against the user, and Item Details Comparison's worse value. LightCoral, not IndianRed: IndianRed read too dark against the panel, hard to tell from BodyTextColor.</summary>
    public static readonly Color DebuffColor = Color.LightCoral;

    /// <summary>Room a TextWindow keeps around its text, added to a stat line's measured width.</summary>
    private const float LinePadding = 8f;

    public SpriteFontBase BodyFont { get; } = fontService.GetFont(FontChrome.DefaultFontSize);

    private readonly SpriteFontBase _nameFont = fontService.GetFont(GameFontChrome.ItemDetailsNameFontSize);

    /// <summary>The sprite or glyph beside the name in the doubled name font; the row, for a caller that puts buttons in the reservedRightWidth it leaves.</summary>
    public Window BuildNameRow(Window host, ActivatableDefinition definition, float width, float reservedRightWidth = 0f) =>
        BuildNameRow(host, definition.SpriteId, definition.Glyph, definition.GlyphColor, definition.Name, width, reservedRightWidth);

    /// <summary>The sprite or glyph beside name in the doubled name font, for something that isn't an action or item (an aura).</summary>
    /// <param name="rarity">The rarity its icon is framed for; null for no frame.</param>
    public Window BuildNameRow(Window host, Guid? spriteId, string glyph, Color glyphColor, string name, float width, float reservedRightWidth = 0f, ItemRarity? rarity = null)
    {
        // Row content height is the taller of the icon and the (doubled) name text -- not just IconSize, since
        // _nameFont's own line height can exceed it. The row's outer width is a hard constraint (must equal width
        // exactly, matching every other top-level row so the host's WrapContent measurement stays consistent); its
        // outer height is not, so it grows by ContentPadding on top and bottom instead -- see HealthWindow.AddBarRow.
        var nameLineHeight = _nameFont.LineHeight;
        var rowContentHeight = System.Math.Max(IconSize, nameLineHeight);
        var row = CreateRowWindow(host, width, rowContentHeight + host.ContentPadding.Y * 2);

        AddIcon(row, spriteId, glyph, glyphColor, rowContentHeight, rarity);

        // A row has no side padding (CreateRowWindow), so its content is the whole width -- a hard constraint, so the
        // text shrinks to fit instead.
        var availableWidth = width;
        var textX = IconSize + RowTextGap;
        var nameLine = elementPoolService.CreateElement<TextWindow>(row, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(textX, (rowContentHeight - nameLineHeight) / 2f), Size = new Vector2(System.Math.Max(0f, availableWidth - textX - reservedRightWidth), nameLineHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
            Text = new TextOptions { Text = name, TextColor = BodyTextColor },
        });
        nameLine.ContentFont = _nameFont;
        row.AddChild(nameLine);
        return row;
    }

    /// <summary>Height of a button on the name row.</summary>
    private const float NameRowButtonHeight = 20f;

    /// <summary>Space around a name-row button's label, and between two buttons.</summary>
    private const float NameRowButtonGap = 6f;

    /// <summary>The name row with buttons right-aligned at its top, left to right, the name shortened to leave them room -- Item Details' and Action Details' Compare, Stop Comparison and mode buttons.</summary>
    public Window BuildNameRowWithButtons(Window host, Guid? spriteId, string glyph, Color glyphColor, string name, float width, IReadOnlyList<(string Label, Action OnClicked)> buttons, ItemRarity? rarity = null)
    {
        var row = BuildNameRow(host, spriteId, glyph, glyphColor, name, width, reservedRightWidth: ButtonsWidth(buttons), rarity);
        AddRightAlignedButtons(row, width, buttons);
        return row;
    }

    /// <summary>A row of buttons right-aligned, left to right, with text on its left, shortened to leave them room -- the Comparison window's top row.</summary>
    /// <param name="buttonWidth">Every button's width, for a set that must match (arrows); null to fit each to its label.</param>
    public Window BuildButtonRow(Window host, float width, string text, IReadOnlyList<(string Label, Action OnClicked)> buttons, float? buttonWidth = null)
    {
        var row = CreateRowWindow(host, width, System.Math.Max(NameRowButtonHeight, RowHeight) + host.ContentPadding.Y * 2);
        AddText(row, Vector2.Zero, System.Math.Max(0f, width - ButtonsWidth(buttons, buttonWidth)), text, WindowPalette.DimmedLabelTextColor);
        AddRightAlignedButtons(row, width, buttons, buttonWidth);
        return row;
    }

    private float ButtonWidth(string label) => BodyFont.MeasureString(label).X + NameRowButtonGap * 2;

    /// <summary>The room buttons take at a row's right, the gap before each included.</summary>
    private float ButtonsWidth(IReadOnlyList<(string Label, Action OnClicked)> buttons, float? buttonWidth = null)
    {
        var buttonsWidth = 0f;
        foreach (var (label, _) in buttons)
        {
            buttonsWidth += (buttonWidth ?? ButtonWidth(label)) + NameRowButtonGap;
        }

        return buttonsWidth;
    }

    private void AddRightAlignedButtons(Window row, float width, IReadOnlyList<(string Label, Action OnClicked)> buttons, float? fixedButtonWidth = null)
    {
        var buttonX = width;
        for (var index = buttons.Count - 1; index >= 0; index--)
        {
            var (label, onClicked) = buttons[index];
            var buttonWidth = fixedButtonWidth ?? ButtonWidth(label);
            buttonX -= buttonWidth;
            var button = elementPoolService.CreateElement<Button>(row, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
                Layout = new ElementLayoutOptions { RelativePosition = new Vector2(buttonX, 0), Size = new Vector2(buttonWidth, NameRowButtonHeight), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = true },
                Content = new ElementContentOptions { ContentColor = WindowPalette.ControlBackground },
                Text = new TextOptions { TextColor = WindowPalette.ControlLabelTextColor },
            });
            button.SetText(label);
            button.Clicked += _ => onClicked();
            row.AddChild(button);
            buttonX -= NameRowButtonGap;
        }
    }

    /// <summary>An icon beside lines of a label and a value, stacked and centred against it, the labels in one column and the values right-aligned in the next -- the name row's shape without the doubled font (Item Details' prices).</summary>
    public void BuildIconTextRow(Window host, Guid? spriteId, string glyph, Color glyphColor, IReadOnlyList<(string Label, string Value)> lines, float width)
    {
        var linesHeight = lines.Count * RowHeight;
        var rowContentHeight = System.Math.Max(IconSize, linesHeight);
        var row = CreateRowWindow(host, width, rowContentHeight + host.ContentPadding.Y * 2);

        AddIcon(row, spriteId, glyph, glyphColor, rowContentHeight);

        var labelWidth = 0f;
        var valueWidth = 0f;
        foreach (var (label, value) in lines)
        {
            labelWidth = System.Math.Max(labelWidth, BodyFont.MeasureString(label).X + LinePadding);
            valueWidth = System.Math.Max(valueWidth, BodyFont.MeasureString(value).X + LinePadding);
        }

        var labelX = IconSize + RowTextGap;
        var valuesRight = labelX + labelWidth + valueWidth;
        var textTop = MathF.Floor((rowContentHeight - linesHeight) / 2f);
        for (var index = 0; index < lines.Count; index++)
        {
            var y = textTop + index * RowHeight;
            AddIconRowText(row, lines[index].Label, new Vector2(labelX, y), labelWidth);
            var lineValueWidth = BodyFont.MeasureString(lines[index].Value).X + LinePadding;
            AddIconRowText(row, lines[index].Value, new Vector2(MathF.Floor(valuesRight - lineValueWidth), y), lineValueWidth);
        }
    }

    private void AddIconRowText(Window row, string text, Vector2 position, float textWidth)
    {
        var line = elementPoolService.CreateElement<TextWindow>(row, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(textWidth, RowHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
            Text = new TextOptions { Text = text, TextColor = BodyTextColor },
        });
        line.ContentFont = BodyFont;
        row.AddChild(line);
    }

    /// <summary>"Effects" (or "Toggle - While On" for a toggle, whose own effects are what it holds while on), one line per effect entry, each aura grant followed by its aura's section (BuildAuraSection), or "None".</summary>
    /// <param name="preview">The definition as the player would use it; null shows its own amounts.</param>
    /// <param name="auraPreviews">An aura's effects at a strength (Game.Views.ActivationPreviews.PreviewAura); null shows them per point of strength, as content gives them.</param>
    /// <remarks>An activation that places its auras draws their reach in its Activation schematic (AurasPlacedBy), so their sections show no reach of their own; a toggle's, or one with no activator, does.</remarks>
    public void BuildEffectsSection(Window host, ActivatableDefinition definition, DetailsMode mode, float width, Func<ItemComparisonStat, LineStyle> lineStyle, ActivatablePreview? preview = null, AuraEffectPreviews? auraPreviews = null) =>
        BuildEffectsSection(host, definition.Effects, definition.Toggle is null ? "Effects" : ToggleEffectsHeading, mode, width, lineStyle, preview?.Entries, auraPreviews, showsAuraSections: true, showsAuraReach: !PlacesAurasInActivation(definition));

    /// <summary>Whether definition's Activation schematic draws the auras it grants where they land: it is used, not held, and has an activator to draw.</summary>
    private static bool PlacesAurasInActivation(ActivatableDefinition definition) => definition.Toggle is null && definition.ActivatorOrNone is not null;

    /// <summary>The auras definition places where its activation lands, as used: what its Activation schematic draws there. None for one that holds them instead (a toggle).</summary>
    public static IReadOnlyList<TargetSchematicAura> AurasPlacedBy(ActivatableDefinition definition, ActivatablePreview? preview)
    {
        if (!PlacesAurasInActivation(definition))
        {
            return [];
        }

        var auras = new List<TargetSchematicAura>();
        foreach (var effect in definition.Effects)
        {
            foreach (var entry in effect.Entries)
            {
                if (entry is AuraSourceGrant grant)
                {
                    auras.Add(AuraAsUsed(grant, preview?.Entries?.GetValueOrDefault(grant)));
                }
            }
        }

        return auras;
    }

    /// <summary>grant's aura at the power and size it is used with (grantAmounts), else its own.</summary>
    private static TargetSchematicAura AuraAsUsed(AuraSourceGrant grant, EffectAmountPreview? grantAmounts) =>
        new(grant.Aura,
            (int)MathF.Round(grantAmounts?.ValueOr(EffectAmount.AuraPower, grant.Power) ?? grant.Power),
            (int)MathF.Round(grantAmounts?.ValueOr(EffectAmount.AuraSize, grant.Size) ?? grant.Size));

    /// <summary>heading, then one line per entry of effects -- with showsAuraSections, each aura grant followed by its aura's section -- or "None".</summary>
    /// <param name="previews">Each entry's amounts as used; null shows the entries' own.</param>
    /// <param name="showsAuraReach">Whether each aura section draws its own reach; false when the Activation schematic draws it where it lands.</param>
    public void BuildEffectsSection(Window host, IReadOnlyList<Effect> effects, string heading, DetailsMode mode, float width, Func<ItemComparisonStat, LineStyle> lineStyle, IReadOnlyDictionary<IEffectEntry, EffectAmountPreview>? previews = null, AuraEffectPreviews? auraPreviews = null, bool showsAuraSections = false, bool showsAuraReach = true)
    {
        BuildDivider(host, width, heading, 0.125f);

        var anyLine = false;
        foreach (var effect in effects)
        {
            foreach (var entry in effect.Entries)
            {
                foreach (var stat in ItemComparisonStatExtraction.ExtractEntryStats(entry, names, mode, previews))
                {
                    BuildStatRow(host, width, stat, lineStyle(stat));
                    anyLine = true;
                }

                if (showsAuraSections && entry is AuraSourceGrant grant)
                {
                    BuildAuraSection(host, grant, previews?.GetValueOrDefault(grant), mode, width, auraPreviews, showsAuraReach);
                }
            }
        }

        if (!anyLine)
        {
            BuildFixedTextLine(host, width, "None", BodyTextColor);
        }
    }

    /// <summary>
    /// What an aura grant's aura does, under the line that grants it (which names it in its glow colour): in Simple, one
    /// line per effect at the grant's strength, leaving out a status topped up to a level (the grant line sums it up),
    /// then the aura's description. Advanced puts "Each second:" over every effect, indented under it, adds the effects
    /// at the edge too where they differ, and draws the reach (with showsReach: its source's station in a diamond of the
    /// grant's size, or a circle of its light's radius for one that only gives light, shaded by its strength, and its radius).
    /// </summary>
    /// <remarks>
    /// Strength and size are the grant's as used (grantAmounts). The effects' lines carry no change in parentheses: an
    /// aura's amounts are given per point of strength, so the "change" would only restate it; their tooltips still show
    /// the breakdown. A glow-only aura (no effects) shows its reach alone (the grant line above it names it).
    /// </remarks>
    /// <param name="showsReach">False when the Activation schematic draws the reach where the activation places it. Only Advanced draws a reach; Simple, which has no schematics, never does.</param>
    public void BuildAuraSection(Window host, AuraSourceGrant grant, EffectAmountPreview? grantAmounts, DetailsMode mode, float width, AuraEffectPreviews? auraPreviews, bool showsReach = true)
    {
        var used = AuraAsUsed(grant, grantAmounts);
        var aura = used.Aura;
        var power = used.Power;
        var size = used.Size;
        var edgePower = aura.Falloff.ValueAt(power, size, size);
        var effectsDifferAtEdge = mode == DetailsMode.Advanced && aura.Magnitude == AuraMagnitude.Scaling && edgePower != power && auraPreviews is not null;

        var lines = new List<(ItemComparisonStat Stat, LineStyle Style, float Indent)>();

        if (aura.HasEffects)
        {
            var effectIndent = 0f;
            if (mode == DetailsMode.Advanced)
            {
                lines.Add((new ItemComparisonStat("aura:eachSecond", EachSecondLabel, null, HigherIsBetter: true), new LineStyle(BodyTextColor), 0f));
                effectIndent = GroupIndent;
            }

            AddAuraEffectLines(lines, aura, auraPreviews?.Invoke(aura, power), mode, effectsDifferAtEdge ? " at the source" : string.Empty, showsToppedUpStatuses: mode == DetailsMode.Advanced, effectIndent);
            if (effectsDifferAtEdge)
            {
                AddAuraEffectLines(lines, aura, auraPreviews!.Invoke(aura, edgePower), DetailsMode.Simple, " at the edge", showsToppedUpStatuses: true, effectIndent);
            }
        }

        if (showsReach && mode == DetailsMode.Advanced)
        {
            BuildLinesBesideReach(host, width, lines, used);
        }
        else
        {
            foreach (var (stat, style, indent) in lines)
            {
                BuildStatRow(host, width, stat, style, indent);
            }
        }

        if (!string.IsNullOrWhiteSpace(aura.Description))
        {
            BuildWrappingTextLine(host, width, AuthoredText.Parse(aura.Description));
        }
    }

    /// <summary>aura's effect lines, each with suffix; without showsToppedUpStatuses (Simple), a status topped up to a level is left out, since the grant line above already sums it up.</summary>
    private void AddAuraEffectLines(List<(ItemComparisonStat Stat, LineStyle Style, float Indent)> lines, AuraDefinition aura, IReadOnlyDictionary<IEffectEntry, EffectAmountPreview>? previews, DetailsMode mode, string suffix, bool showsToppedUpStatuses, float indent)
    {
        var shownEffects = showsToppedUpStatuses
            ? aura.Effects
            : aura.Effects.Select(static effect => new Effect(effect.Entries.Where(static entry => entry is not StatusEffectGrant { Mode: StatusEffectGrantMode.TopUpTo }).ToArray())).ToArray();
        foreach (var stat in ItemComparisonStatExtraction.ExtractEffectStats(shownEffects, names, mode, previews))
        {
            var isQualifier = stat.Key.EndsWith($":{EffectFormatting.LockedDuration}", StringComparison.Ordinal);
            var shown = stat with { DisplayText = isQualifier ? stat.DisplayText : new FormattedTextBuilder().Append(stat.DisplayText).Append(suffix).Build(), ChangeText = null };
            lines.Add((shown, new LineStyle(BodyTextColor), indent));
        }
    }

    /// <summary>lines in a column on the left, and the aura's reach to their right: its source's station in its shaded reach, with its radius.</summary>
    private void BuildLinesBesideReach(Window host, float width, IReadOnlyList<(ItemComparisonStat Stat, LineStyle Style, float Indent)> lines, TargetSchematicAura aura)
    {
        var radius = ItemComparisonStatExtraction.AuraRadiusStat(aura);
        var radiusStyle = LineStyle.Of(radius);
        var radiusWidth = StatLineWidth(radius, radiusStyle);
        var schematic = TargetSchematicPlanner.PlanAuraReachToFit(aura, new Vector2(radiusWidth, RowHeight), new Vector2(width / TargetingRowZoneCount, TargetSchematicMaximumHeight));
        var rowHeight = System.Math.Max(lines.Count * RowHeight, schematic.Size.Y);
        var textWidth = System.Math.Max(0f, width - schematic.Size.X - RowTextGap);

        var row = CreateRowWindow(host, width, rowHeight + host.ContentPadding.Y * 2);
        var textTop = MathF.Floor((rowHeight - lines.Count * RowHeight) / 2f);
        for (var index = 0; index < lines.Count; index++)
        {
            AddStatLine(row, new Vector2(lines[index].Indent, textTop + index * RowHeight), System.Math.Max(0f, textWidth - lines[index].Indent), lines[index].Stat, lines[index].Style);
        }

        var origin = new Vector2(MathF.Floor(width - schematic.Size.X), MathF.Floor((rowHeight - schematic.Size.Y) / 2f));
        AddSchematic(row, schematic, origin, [(radius, radiusStyle, radiusWidth)]);
    }

    /// <summary>schematic drawn in row at origin, each of its label slots filled by the label whose key it names, as a stat line.</summary>
    private void AddSchematic(Window row, TargetSchematic schematic, Vector2 origin, IReadOnlyList<(ItemComparisonStat Stat, LineStyle Style, float Width)> labels)
    {
        var schematicElement = elementPoolService.CreateElement<TargetSchematicElement>(row, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = origin, Size = schematic.Size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        schematicElement.Configure(schematic);
        row.AddChild(schematicElement);

        foreach (var slot in schematic.Labels)
        {
            var key = ItemComparisonStatExtraction.TargetingKeyOf(slot.Label);
            foreach (var (stat, style, labelWidth) in labels)
            {
                if (stat.Key == key)
                {
                    var topLeft = origin + slot.TopLeftFor(new Vector2(labelWidth, RowHeight));
                    AddStatLine(row, new Vector2(MathF.Floor(topLeft.X), MathF.Floor(topLeft.Y)), labelWidth, stat, style);
                    break;
                }
            }
        }
    }

    /// <summary>A divider labelled heading and one line per stat, styled by lineStyle -- nothing when stats is empty.</summary>
    public void BuildStatSection(Window host, float width, string heading, IReadOnlyList<ItemComparisonStat> stats, Func<ItemComparisonStat, LineStyle> lineStyle)
    {
        if (stats.Count == 0)
        {
            return;
        }

        BuildDivider(host, width, heading, 0.125f);
        foreach (var stat in stats)
        {
            BuildStatRow(host, width, stat, lineStyle(stat));
        }
    }

    private void BuildStatRow(Window host, float width, ItemComparisonStat stat, LineStyle style, float indent = 0f)
    {
        var row = CreateRowWindow(host, width, RowHeight);
        row.ContentPadding = Vector2.Zero;
        AddStatLine(row, new Vector2(indent, 0f), System.Math.Max(0f, width - indent), stat, style);
    }

    /// <summary>"Cost" and one line per cost entry (ItemComparisonStatExtraction.ExtractCostStats), coloured by lineStyle against what it is compared with -- nothing at all when using it costs nothing.</summary>
    /// <remarks>A toggle's lines sit under two labels, "To turn on:" and "Each second:" (the upkeep, its lines indented under it), which carry the timing so no line has to.</remarks>
    public void BuildCostSection(Window host, ActivatableDefinition definition, float width, Func<ItemComparisonStat, LineStyle> lineStyle, ActivatablePreview? preview = null)
    {
        var stats = ItemComparisonStatExtraction.ExtractCostStats(definition, names, preview);
        if (stats.Count == 0)
        {
            return;
        }

        BuildDivider(host, width, "Cost", 0.125f);
        if (definition.Toggle is not { } toggle)
        {
            foreach (var stat in stats)
            {
                BuildStatRow(host, width, stat, lineStyle(stat));
            }

            return;
        }

        BuildCostGroup(host, width, CostText.TurnOnLabel, stats.Where(static stat => !ItemComparisonStatExtraction.IsUpkeep(stat)), lineStyle);
        if (toggle.Periodic is { } periodic)
        {
            BuildCostGroup(host, width, CostText.UpkeepLabel(periodic.IntervalFrames), stats.Where(ItemComparisonStatExtraction.IsUpkeep), lineStyle, GroupIndent);
        }
    }

    /// <summary>label in the dimmed label colour, then stats under it, indent in from it -- nothing when there are none.</summary>
    private void BuildCostGroup(Window host, float width, string label, IEnumerable<ItemComparisonStat> stats, Func<ItemComparisonStat, LineStyle> lineStyle, float indent = 0f)
    {
        var labelShown = false;
        foreach (var stat in stats)
        {
            if (!labelShown)
            {
                BuildStatRow(host, width, new ItemComparisonStat($"cost:label:{label}", label, null, HigherIsBetter: true), new LineStyle(WindowPalette.DimmedLabelTextColor));
                labelShown = true;
            }

            BuildStatRow(host, width, stat, lineStyle(stat), indent);
        }
    }

    /// <summary>
    /// "Activation", then the activator's lines stacked in the left third and its target schematic (TargetSchematicPlanner)
    /// centred in the other two thirds, the two vertically centred against the taller. Each schematic label is a targeting
    /// stat (ItemComparisonStatExtraction.ExtractTargetingStats) placed at its slot as a stat line, styled by lineStyle like
    /// any other line. Everything is sized up front, before the row is created.
    /// </summary>
    /// <param name="definition">What holds activator: its body-part line (BodyPartText) follows the activator's lines.</param>
    /// <param name="preview">The activation as the player would use it: the schematic and its labels show its targeting (a scroll's scaled by Intelligence). Null shows the activator's own.</param>
    /// <param name="mode">Which lines show, and whether a label carries its change. Only Advanced draws the schematic; Simple lists its range and size as lines ahead of the others, and shows no section when it has no lines.</param>
    /// <param name="isToggle">A toggle's reach is its aura's (BuildAuraSection), so it gets no schematic; a toggle item's lines end with where each mode puts it (ToggleText.ItemPlacement), and with no lines to show, no section at all.</param>
    /// <param name="auras">The auras the activation places where it lands (AurasPlacedBy), drawn there in the schematic with the first one's radius.</param>
    public void BuildActivationSection(Window host, ActivatableDefinition definition, IActionActivator activator, DetailsMode mode, float width, Func<ItemComparisonStat, LineStyle> lineStyle, ActivatablePreview? preview = null, bool isToggle = false, IReadOnlyList<TargetSchematicAura>? auras = null)
    {
        var stats = new List<ItemComparisonStat>();
        if (mode == DetailsMode.Simple && !isToggle)
        {
            stats.AddRange(ItemComparisonStatExtraction.ExtractTargetingStats(activator, preview, mode, names));
        }

        stats.AddRange(ItemComparisonStatExtraction.ExtractActivatorStats(activator, preview, mode, names));
        stats.AddRange(BodyPartText.StatsOf(definition));
        if (isToggle || mode == DetailsMode.Simple)
        {
            var showsItemPlacement = ToggleText.IsToggleItem(definition);
            if (stats.Count > 0 || showsItemPlacement)
            {
                BuildDivider(host, width, "Activation", 0.125f);
                foreach (var stat in stats)
                {
                    BuildStatRow(host, width, stat, lineStyle(stat));
                }

                if (showsItemPlacement)
                {
                    BuildFixedTextLine(host, width, ToggleText.ItemPlacement, BodyTextColor);
                }
            }

            return;
        }

        BuildDivider(host, width, "Activation", 0.125f);
        var targeting = preview?.Targeting ?? activator.Targeting;

        // A row has no side padding (CreateRowWindow), so the text column and the schematic divide its whole width.
        var textColumnWidth = width / TargetingRowZoneCount;
        var schematicZoneWidth = width - textColumnWidth;

        var labelStats = new List<ItemComparisonStat>(ItemComparisonStatExtraction.ExtractTargetingStats(activator, preview, mode, names));
        if (auras is { Count: > 0 })
        {
            labelStats.Add(ItemComparisonStatExtraction.AuraRadiusStat(auras[0]));
        }

        var labels = new List<(ItemComparisonStat Stat, LineStyle Style, float Width)>(labelStats.Count);
        var labelSizes = new Dictionary<TargetSchematicLabel, Vector2>(labelStats.Count);
        foreach (var labelStat in labelStats)
        {
            var style = lineStyle(labelStat);
            var labelWidth = StatLineWidth(labelStat, style);
            labels.Add((labelStat, style, labelWidth));
            foreach (var label in SchematicLabels)
            {
                if (ItemComparisonStatExtraction.TargetingKeyOf(label) == labelStat.Key)
                {
                    labelSizes[label] = new Vector2(labelWidth, RowHeight);
                }
            }
        }

        var maximumHeight = mode == DetailsMode.Advanced ? AdvancedTargetSchematicMaximumHeight : TargetSchematicMaximumHeight;
        var schematic = TargetSchematicPlanner.PlanToFit(targeting, mode, new Vector2(RowHeight, RowHeight), labelSizes, new Vector2(schematicZoneWidth, maximumHeight), auras);
        var rowHeight = System.Math.Max(stats.Count * RowHeight, schematic.Size.Y);

        // The row's outer height is not externally constrained (unlike its width), so it grows by ContentPadding on top
        // and bottom instead -- rowHeight itself still means the row's own content height below.
        var row = CreateRowWindow(host, width, rowHeight + host.ContentPadding.Y * 2);

        var textTop = MathF.Floor((rowHeight - stats.Count * RowHeight) / 2f);
        for (var i = 0; i < stats.Count; i++)
        {
            AddStatLine(row, new Vector2(0, textTop + i * RowHeight), textColumnWidth, stats[i], lineStyle(stats[i]));
        }

        var schematicOrigin = new Vector2(MathF.Floor(textColumnWidth + (schematicZoneWidth - schematic.Size.X) / 2f), MathF.Floor((rowHeight - schematic.Size.Y) / 2f));
        AddSchematic(row, schematic, schematicOrigin, labels);
    }

    /// <summary>stat's text, then style's suffix in its own colour.</summary>
    private static FormattedText StatLineText(ItemComparisonStat stat, LineStyle style)
    {
        if (style.Suffix is not { } suffix)
        {
            return stat.DisplayText;
        }

        var suffixStyle = new TextStyle(TextEmphasis.None, TextColorReference.FromPackedRgba(style.SuffixColor.PackedValue));
        return new FormattedTextBuilder().Append(stat.DisplayText).Append(" ").Append(suffix, suffixStyle).Build();
    }

    /// <summary>How wide AddStatLine draws stat in style when given all the room it needs: its text with style's suffix, then its tooltip indicator when it has a tooltip.</summary>
    private float StatLineWidth(ItemComparisonStat stat, LineStyle style)
    {
        var width = fontService.GetTextMeasurer(BodyFont).MeasureLineWidth(StatLineText(stat, style)) + LinePadding;
        return stat.TooltipText is null ? width : width + WindowChrome.TooltipIndicatorGap + WindowChrome.TooltipIndicatorSize;
    }

    /// <summary>"Active" for a toggle that is on, why it can't be used now, and how long its cooldown has left -- nothing when none applies.</summary>
    public void BuildStatusSection(Window host, float width, bool isActive, ActivationBlocker blocker, int cooldownSeconds)
    {
        if (isActive)
        {
            BuildFixedTextLine(host, width, ToggleText.Active, GameWindowPalette.ToggleActiveText);
        }

        if (blocker != ActivationBlocker.None)
        {
            BuildFixedTextLine(host, width, ActivationBlockerText.Describe(blocker), ActivationBlockerText.ReasonColor);
        }

        if (cooldownSeconds > 0)
        {
            BuildFixedTextLine(host, width, $"Cooling down: {cooldownSeconds}s", ActivationBlockerText.ReasonColor);
        }
    }

    /// <summary>"Resources", then what using it spends that it holds itself -- a wand's charges, later ammunition -- or nothing at all when it holds none.</summary>
    public void BuildResourcesSection(Window host, IActionActivator activator, float width, Func<ItemComparisonStat, LineStyle> lineStyle)
    {
        if (ItemComparisonStatExtraction.ExtractResourceStats(activator) is not { Count: > 0 } stats)
        {
            return;
        }

        BuildDivider(host, width, "Resources", 0.125f);
        foreach (var stat in stats)
        {
            var row = CreateRowWindow(host, width, RowHeight);
            row.ContentPadding = Vector2.Zero;
            AddStatLine(row, Vector2.Zero, width, stat, lineStyle(stat));
        }
    }

    /// <summary>A plain divider and the full description -- nothing when the description is blank.</summary>
    public void BuildDescriptionSection(Window host, ActivatableDefinition definition, float width) => BuildDescriptionSection(host, definition.Description, width);

    /// <summary>A plain divider and description, read as markup -- nothing when it is blank.</summary>
    public void BuildDescriptionSection(Window host, string description, float width)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return;
        }

        BuildDivider(host, width);
        BuildWrappingTextLine(host, width, AuthoredText.Parse(description));
    }

    /// <summary>One line of text in color, a row high.</summary>
    public TextWindow BuildTextLine(Window host, float width, string text, Color color)
    {
        var size = new Vector2(width, RowHeight);
        var line = elementPoolService.CreateElement<TextWindow>(host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = size, MinimumSize = size, MaximumSize = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
            Text = new TextOptions { Text = text, TextColor = color },
        });
        line.ContentFont = BodyFont;
        host.AddChild(line);
        return line;
    }

    /// <summary>A plain divider and the tags' display names, comma-separated, each tag's description in the line's tooltip.</summary>
    public void BuildTagsSection(Window host, ActivatableDefinition definition, float width) => BuildTagsSection(host, definition.Tags, width);

    /// <summary>A plain divider and tags' display names, comma-separated, each tag's description in the line's tooltip.</summary>
    /// <param name="withDivider">False for a caller that put its own divider and lines above the tags (Item Details' restrictions).</param>
    public void BuildTagsSection(Window host, GameplayTagSet tags, float width, bool withDivider = true)
    {
        if (withDivider)
        {
            BuildDivider(host, width);
        }

        var line = BuildWrappingTextLine(host, width, TagDisplayText(tags));
        line.TooltipText = TagDescriptionText(tags);
        line.ShowsTooltipIndicator = true;
    }

    /// <summary>stat's line at position in parent, at most width wide, in style: its text, then style's suffix in its own colour, with stat's tooltip and, in a comparison, its mark as the line's Tag.</summary>
    public void AddStatLine(Window parent, Vector2 position, float width, ItemComparisonStat stat, LineStyle style)
    {
        var line = AddText(parent, position, width, StatLineText(stat, style), style.TextColor, stat.TooltipText, stat.TooltipTitle);
        if (style.Mark != ComparisonMark.None)
        {
            line.Tag = style.Mark;
        }
    }

    /// <summary>One line of text, marked with the tooltip indicator when it has a tooltip.</summary>
    private TextWindow AddText(Window parent, Vector2 position, float width, FormattedText text, Color color, FormattedText? tooltip = null, FormattedText? tooltipTitle = null)
    {
        var line = elementPoolService.CreateElement<TextWindow>(parent, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(width, RowHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
            Text = new TextOptions { Text = text, TextColor = color },
        });
        line.ContentFont = BodyFont;
        line.TooltipText = tooltip;
        line.TooltipTitle = tooltip is null ? null : tooltipTitle;
        line.ShowsTooltipIndicator = true;
        parent.AddChild(line);
        return line;
    }

    public TextWindow BuildFixedTextLine(Window host, float width, string text, Color color)
    {
        var line = elementPoolService.CreateElement<TextWindow>(host, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, RowHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
            Text = new TextOptions { Text = text, TextColor = color },
        });
        line.ContentFont = BodyFont;
        host.AddChild(line);
        return line;
    }

    /// <summary>Description/Tags -- length varies, so these wrap and auto-size rather than clipping at a fixed RowHeight (mirrors InspectionWindowContent.BuildDescriptionRow).</summary>
    public TextWindow BuildWrappingTextLine(Window host, float width, FormattedText text)
    {
        var line = elementPoolService.CreateElement<TextWindow>(host, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { MaximumSize = new Vector2(width, MaximumTextRowHeight), DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
            Text = new TextOptions { Text = text, TextColor = BodyTextColor },
        });
        line.ContentFont = BodyFont;
        host.AddChild(line);
        return line;
    }

    /// <summary>Section-opening divider -- a single TextDivider row, its line the row's whole width so it starts where the sprite and every line start, in GameWindowPalette.HeaderTextColor. Plain (mirroring InspectionWindowContent.BuildSpacer) when label/textPosition are left at their defaults; labeled, with the line broken at textPosition, when a section has its own label.</summary>
    public void BuildDivider(Window host, float width, string label = "", float textPosition = 0f)
    {
        var divider = elementPoolService.CreateElement<TextDivider>(host, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, RowHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        host.AddChild(divider);
        divider.Configure(label, GameWindowPalette.HeaderTextColor, DividerWidthFraction, textPosition);
    }

    /// <summary>tags' display names, comma-separated, a damage type's with its icon (EffectFormatting.AppendTagName).</summary>
    public FormattedText TagDisplayText(GameplayTagSet tags)
    {
        var displayText = new FormattedTextBuilder();
        var isFirst = true;
        foreach (var tag in tags)
        {
            EffectFormatting.AppendTagName(isFirst ? displayText : displayText.Append(", "), tag, names);
            isFirst = false;
        }

        return displayText.Build();
    }

    /// <summary>One line per tag: its name as TagDisplayText writes it, and its description; null for no tags.</summary>
    public FormattedText? TagDescriptionText(GameplayTagSet tags)
    {
        if (tags.IsEmpty)
        {
            return null;
        }

        var lines = new List<FormattedText>(tags.Count);
        foreach (var tag in tags)
        {
            lines.Add(EffectFormatting.AppendTagName(new FormattedTextBuilder(), tag, names).Append($": {names.DescriptionOf(tag)}").Build());
        }

        return FormattedText.Join("\n", lines);
    }

    /// <summary>A row of width, the host's own vertical padding above and below its content and none at its sides, so everything in it starts at the host's left edge as a line added straight to the host does.</summary>
    private Window CreateRowWindow(Window host, float width, float rowHeight)
    {
        var row = elementPoolService.CreateElement<Window>(host, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, rowHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        row.ContentPadding = new Vector2(0f, host.ContentPadding.Y);
        host.AddChild(row);
        return row;
    }

    private void AddIcon(Window row, Guid? spriteId, string glyph, Color glyphColor, float rowContentHeight, ItemRarity? rarity = null)
    {
        var position = new Vector2(0, (rowContentHeight - IconSize) / 2f);
        var size = new Vector2(IconSize, IconSize);
        if (rarity is { } framedRarity)
        {
            var frame = elementPoolService.CreateElement<RarityFrameElement>(row, IconOptions(position, size));
            frame.Configure(framedRarity);
            row.AddChild(frame);
            (position, size) = RarityFrameRenderer.IconAreaWithin(position, size);
        }

        var icon = elementPoolService.CreateElement<IconElement>(row, IconOptions(position, size));
        icon.Configure(spriteId, glyph, glyphColor, size);
        row.AddChild(icon);
    }

    private static ElementOptions IconOptions(Vector2 position, Vector2 size) => new()
    {
        Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
        Layout = new ElementLayoutOptions { RelativePosition = position, Size = size, DisplayMode = ElementDisplayMode.Fixed },
        Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        Content = new ElementContentOptions { ContentColor = Color.Transparent },
    };
}
