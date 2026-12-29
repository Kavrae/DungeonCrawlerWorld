using Engine.Text;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Workshop.Sprites;

/// <summary>What a cell picker's controls call: a tile picked, "+", a set's chance, tint, New variant set and Delete, and the selected cell's actions.</summary>
/// <param name="Chosen">A tile picked, with its cell.</param>
/// <param name="Added">"+" pressed.</param>
/// <param name="ChanceChanged">A set and the percent typed for it.</param>
/// <param name="TintChanged">A set and the tint typed for it ("#RRGGBB"; null for white, none).</param>
/// <param name="NewSet">New variant set pressed.</param>
/// <param name="DeleteSet">A set whose Delete was pressed.</param>
/// <param name="Removed">A tile's close button pressed, with its cell.</param>
/// <param name="CopyTo">Copy to... pressed for the selected slot.</param>
/// <param name="FillEmpty">Fill empty... pressed.</param>
public sealed record SpriteCellPickerActions(
    Action<SpriteCellSelection> Chosen,
    Action Added,
    Action<int, int> ChanceChanged,
    Action<int, string?> TintChanged,
    Action NewSet,
    Action<int> DeleteSet,
    Action<SpriteCellSelection> Removed,
    Action CopyTo,
    Action FillEmpty);

/// <summary>One part's cells as tiles to pick from: a heading, a line saying how a tile chooses among them, then each cell drawn on a button and a "+" that adds one.</summary>
/// <remarks>
/// Options run left to right and wrap: one is drawn at random for each tile. A linked part shows each variant set as its
/// slot grid (SpriteLinkLayout.DisplayLayout: a wall's top as the pieces of a room, a run and a pillar; a face as left
/// end, middle, right end and standalone), so a piece sits where it is used; the next slot to fill is the "+" in its
/// place, a slot past it is faint, and New variant set after the sets adds one; with several sets, each set's heading holds
/// its chance as a percent field. The selected cell's tile is sunken and
/// outlined, a cell with a problem outlined in its colour; a filled tile has a close button at its top right that removes
/// an option or empties a slot, and an empty slot can be picked, to be filled from the sheet.
/// </remarks>
public static class SpriteCellPicker
{
    public const float TileSize = 44f;
    public const float TileGap = 4f;
    public const float HeadingHeight = 20f;
    public const float SetHeadingHeight = 26f;
    public const float NewSetButtonHeight = 26f;
    public const float NewSetButtonWidth = 140f;
    public const float ChanceFieldWidth = 56f;
    public const float DeleteSetButtonWidth = 64f;
    public const string DeleteSetText = "Delete";
    public const string NewSetText = "New variant set";
    public const string AddText = "+";
    public const float ActionButtonHeight = 24f;
    public const float ActionButtonWidth = 92f;
    public const float TintLabelWidth = 36f;
    public const float TintFieldWidth = 96f;
    public const float TintLeft = 262f;
    public const float CloseButtonSize = 14f;
    public const string CloseText = "X";

    /// <summary>The height part partIndex of view takes at width.</summary>
    public static float HeightOf(SpriteEntryView view, int partIndex, float width)
    {
        var part = view.Parts[partIndex];
        var height = HeadingHeight * 2;
        if (part.Layout is not { } layout)
        {
            return height + RowsOfOptions(part.Part.Cells.Count + 1, ColumnsAt(width)) * (TileSize + TileGap);
        }

        var sets = SetsShown(part.Part.Cells.Count, layout);
        return height + sets * (SetHeadingHeight + layout.DisplayLayout.GetLength(0) * (TileSize + TileGap)) + NewSetButtonHeight + TileGap + ActionRowsHeight;
    }

    /// <summary>The heading over part: "Face: 8 cells in 2 variant sets", "Options: 3 cells".</summary>
    public static string HeadingOf(SpriteEntryPartView part)
    {
        var cells = part.Part.Cells.Count(static cell => cell is not null);
        var cellsText = cells == 1 ? "1 cell" : $"{cells} cells";
        if (part.Layout is not { } layout)
        {
            return $"{part.Label}: {cellsText}";
        }

        var sets = SetsShown(part.Part.Cells.Count, layout);
        return sets == 1 ? $"{part.Label}: {cellsText}, {layout.Linking} linking" : $"{part.Label}: {cellsText} in {sets} variant sets, {layout.Linking} linking";
    }

    /// <summary>How a tile chooses among part's cells, in a line.</summary>
    public static string ChoiceOf(SpriteEntryPartView part) => part.Layout switch
    {
        null => "Each tile draws one of these at random.",
        { } layout when SetsShown(part.Part.Cells.Count, layout) > 1 => "Each tile picks a set at random, then draws the slot its neighbours call for.",
        _ => "Each tile draws the slot its neighbours call for, by where it sits below.",
    };

    /// <summary>Builds part partIndex of view into host at width, its controls calling actions: the tiles, each set's heading (its chance and Delete while there are several sets, its tint), New variant set, and the selected cell's actions.</summary>
    /// <param name="problemOf">The worst problem of a cell; null for none.</param>
    public static void Build(ElementPoolService elementPool, Window host, float width, SpriteCellDrawer drawer, SpriteEntryView view, int partIndex, SpriteCellSelection? selected, Func<SpriteCellSelection, WorkshopProblemSeverity?> problemOf, SpriteCellPickerActions actions)
    {
        var part = view.Parts[partIndex];
        AddLabel(elementPool, host, new Vector2(0f, 0f), width, HeadingHeight, HeadingOf(part), WindowPalette.ControlLabelTextColor);
        AddLabel(elementPool, host, new Vector2(0f, HeadingHeight), width, HeadingHeight, ChoiceOf(part), WindowPalette.DimmedLabelTextColor);
        var y = HeadingHeight * 2;
        var cells = part.Part.Cells;
        if (part.Layout is not { } layout)
        {
            var columns = ColumnsAt(width);
            for (var cellIndex = 0; cellIndex <= cells.Count; cellIndex++)
            {
                var position = new Vector2(cellIndex % columns * (TileSize + TileGap), y + cellIndex / columns * (TileSize + TileGap));
                if (cellIndex == cells.Count)
                {
                    AddPlusTile(elementPool, host, position, $"Add a cell to the {part.Label.ToLowerInvariant()}", actions.Added, view.Entry.Sizes.Count > 0 && cells.Count > 0 ? SpritePartEdits.OneCellWithSizes : null);
                }
                else
                {
                    AddCellTile(elementPool, host, position, drawer, view, new SpriteCellSelection(partIndex, cellIndex), selected, problemOf, actions);
                }
            }

            return;
        }

        var sets = SetsShown(cells.Count, layout);
        var chances = ChancesOf(part.Part, sets);
        for (var set = 0; set < sets; set++)
        {
            if (sets == 1)
            {
                AddLabel(elementPool, host, new Vector2(0f, y), TintLeft - TileGap, SetHeadingHeight, "Slots by neighbours", WindowPalette.ControlLabelTextColor);
            }
            else
            {
                AddSetHeading(elementPool, host, new Vector2(0f, y), set, chances[set], actions.ChanceChanged, actions.DeleteSet);
            }

            AddSetTint(elementPool, host, new Vector2(TintLeft, y), set, SpritePartEdits.SetTintOf(cells, layout, set), actions.TintChanged);

            y += SetHeadingHeight;
            for (var row = 0; row < layout.DisplayLayout.GetLength(0); row++)
            {
                for (var column = 0; column < layout.DisplayLayout.GetLength(1); column++)
                {
                    var mask = layout.DisplayLayout[row, column];
                    var cellIndex = set * layout.SlotCount + mask;
                    var position = new Vector2(column * (TileSize + TileGap), y + row * (TileSize + TileGap));
                    if (cellIndex == cells.Count)
                    {
                        AddPlusTile(elementPool, host, position, $"Fill slot {layout.Describe(mask)} of set {set + 1}", actions.Added);
                    }
                    else
                    {
                        AddCellTile(elementPool, host, position, drawer, view, new SpriteCellSelection(partIndex, cellIndex), selected, problemOf, actions);
                    }
                }
            }

            y += layout.DisplayLayout.GetLength(0) * (TileSize + TileGap);
        }

        var newSetButton = elementPool.CreateElement<Button>(host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0f, y), Size = new Vector2(NewSetButtonWidth, NewSetButtonHeight), DisplayMode = ElementDisplayMode.Fixed },
        });
        newSetButton.SetText(NewSetText);
        newSetButton.TooltipText = $"Add variant set {sets + 1}, a copy of set {sets} to change: each tile picks one set at random, by the chances above each";
        newSetButton.Clicked += _ => actions.NewSet();
        host.AddChild(newSetButton);
        AddActionRows(elementPool, host, y + NewSetButtonHeight + TileGap, width, view, partIndex, selected, actions);
    }

    /// <summary>How tall a linked part's actions are: one row, Copy to... and Fill empty....</summary>
    private static float ActionRowsHeight => ActionButtonHeight + TileGap;

    /// <summary>A linked part's actions: Copy to..., greyed unless a filled slot of this part is selected, and Fill empty....</summary>
    private static void AddActionRows(ElementPoolService elementPool, Window host, float top, float width, SpriteEntryView view, int partIndex, SpriteCellSelection? selected, SpriteCellPickerActions actions)
    {
        var hasCell = selected is { } chosen && chosen.PartIndex == partIndex && chosen.CellIn(view) is not null;
        AddAction(elementPool, host, new Vector2(0f, top), "Copy to...", hasCell ? "Copy the selected piece into other slots of its set, as it is, turned or mirrored." : "Select a filled slot of this part to copy it into others.", hasCell, actions.CopyTo);
        AddAction(elementPool, host, new Vector2(ActionButtonWidth + TileGap, top), "Fill empty...", "Fill every empty slot from the filled ones, mirrored or turned to join the right sides.", true, actions.FillEmpty);
    }

    private static void AddAction(ElementPoolService elementPool, Window host, Vector2 position, string text, string tooltip, bool enabled, Action pressed)
    {
        var button = elementPool.CreateElement<Button>(host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(ActionButtonWidth, ActionButtonHeight), DisplayMode = ElementDisplayMode.Fixed },
        });
        button.SetText(text);
        button.TooltipText = tooltip;
        button.Enabled = enabled;
        button.Clicked += _ => pressed();
        host.AddChild(button);
    }

    /// <summary>"Tint" and a colour field holding set's tint (white for none), which calls tintChanged with the set and the tint typed.</summary>
    private static void AddSetTint(ElementPoolService elementPool, Window host, Vector2 position, int set, string? tint, Action<int, string?> tintChanged)
    {
        AddLabel(elementPool, host, position, TintLabelWidth, SetHeadingHeight, "Tint", WindowPalette.ControlLabelTextColor);
        var field = elementPool.CreateElement<ColorField>(host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position + new Vector2(TintLabelWidth, 2f), Size = new Vector2(TintFieldWidth, SetHeadingHeight - 4f), DisplayMode = ElementDisplayMode.Fixed },
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false },
            Content = new ElementContentOptions { ContentColor = WindowPalette.EditableControlBackground },
            Text = new TextOptions { TextColor = WindowPalette.BodyTextColor },
        });
        field.Configure(tint is not null && SpriteTint.TryParse(tint, out var parsed) ? new Color(parsed.R, parsed.G, parsed.B, parsed.A) : Color.White);
        field.TooltipText = $"Multiplies the colours of every piece in set {set + 1}, and of every piece put in it later: a set can be another set's pieces in another colour. White for none.";
        field.ValueChanged += color => tintChanged(set, color == Color.White ? null : SpriteTint.Format(new SpriteColor(color.R, color.G, color.B, color.A)));
        host.AddChild(field);
    }

    /// <summary>Each of sets' chances in percent: the part's own when it has one per set, else equal shares, the remainder to the first sets.</summary>
    public static int[] ChancesOf(SpriteManifestPart part, int sets)
    {
        if (part.VariantWeights is { } weights && weights.Count == sets)
        {
            return [.. weights];
        }

        var chances = new int[sets];
        for (var set = 0; set < sets; set++)
        {
            chances[set] = SpriteLinks.PercentileRange / sets + (set < SpriteLinks.PercentileRange % sets ? 1 : 0);
        }

        return chances;
    }

    /// <summary>"Variant set 2", then its chance as a percent field, which calls chanceChanged with the set and what is typed, then Delete, which calls deleteSet with it -- shown only while there are several sets, so the last is never deleted.</summary>
    private static void AddSetHeading(ElementPoolService elementPool, Window host, Vector2 position, int set, int chance, Action<int, int> chanceChanged, Action<int> deleteSet)
    {
        const float labelWidth = 110f;
        AddLabel(elementPool, host, position, labelWidth, SetHeadingHeight, $"Variant set {set + 1}", WindowPalette.ControlLabelTextColor);
        var field = elementPool.CreateElement<NumericField>(host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position + new Vector2(labelWidth, 2f), Size = new Vector2(ChanceFieldWidth, SetHeadingHeight - 4f), DisplayMode = ElementDisplayMode.Fixed },
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false },
            Content = new ElementContentOptions { ContentColor = WindowPalette.EditableControlBackground },
            Text = new TextOptions { TextColor = WindowPalette.BodyTextColor },
        });
        field.Configure(chance, 0, SpriteLinks.PercentileRange);
        field.TooltipText = $"The chance, in percent, that a tile draws from set {set + 1}. The other sets share the rest, keeping their proportions, so the chances always add up to {SpriteLinks.PercentileRange}.";
        field.ValueChanged += value => chanceChanged(set, (int)Math.Round(value));
        host.AddChild(field);
        const float percentWidth = 20f;
        AddLabel(elementPool, host, position + new Vector2(labelWidth + ChanceFieldWidth + 4f, 0f), percentWidth, SetHeadingHeight, "%", WindowPalette.ControlLabelTextColor);
        var deleteButton = elementPool.CreateElement<Button>(host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position + new Vector2(labelWidth + ChanceFieldWidth + 4f + percentWidth, 2f), Size = new Vector2(DeleteSetButtonWidth, SetHeadingHeight - 4f), DisplayMode = ElementDisplayMode.Fixed },
        });
        deleteButton.SetText(DeleteSetText);
        deleteButton.TooltipText = $"Delete variant set {set + 1} and its cells. Its chance is shared among the sets left, in proportion.";
        deleteButton.Clicked += _ => deleteSet(set);
        host.AddChild(deleteButton);
    }

    internal static void AddLabel(ElementPoolService elementPool, Window host, Vector2 position, float width, float height, string text, Color color)
    {
        var label = elementPool.CreateElement<Label>(host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(width, height), DisplayMode = ElementDisplayMode.Fixed },
            Text = new TextOptions { Text = text, TextColor = color },
        });
        label.TooltipText = text;
        host.AddChild(label);
    }

    private static void AddCellTile(ElementPoolService elementPool, Window host, Vector2 position, SpriteCellDrawer drawer, SpriteEntryView view, SpriteCellSelection cell, SpriteCellSelection? selected, Func<SpriteCellSelection, WorkshopProblemSeverity?> problemOf, SpriteCellPickerActions actions)
    {
        var manifestCell = cell.CellIn(view);
        var isSelected = cell == selected;
        var part = view.Parts[cell.PartIndex];
        var fallback = part.Layout is { } layout ? FallbackFor(part.Part.Cells, layout, cell.CellIndex) : null;
        AddTile(elementPool, host, position, isSelected, TooltipOf(view, cell, manifestCell, drawer.Sheets),
            tile => tile.Configure(drawer, part.Part, manifestCell, fallback, isSelected, manifestCell is null ? null : problemOf(cell)),
            () => actions.Chosen(cell),
            manifestCell is null ? null : (part.Layout is null ? "Remove this option" : "Empty this slot", () => actions.Removed(cell)));
    }

    /// <summary>A picture on a button that picks it, with a close button at its top right when close has a tooltip and an action.</summary>
    internal static void AddTile(ElementPoolService elementPool, Window host, Vector2 position, bool isSelected, FormattedText tooltip, Action<SpriteCellTile> configure, Action chosen, (string Tooltip, Action Pressed)? close)
    {
        var button = TileButton(elementPool, host, position);
        button.IsSelected = isSelected;
        button.TooltipText = tooltip;
        var tile = elementPool.CreateElement<SpriteCellTile>(button, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, DisplayMode = ElementDisplayMode.Fill, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        configure(tile);
        button.AddChild(tile);
        button.Clicked += _ => chosen();
        if (close is { } closing)
        {
            var closeButton = elementPool.CreateElement<Button>(button, new ElementOptions
            {
                Layout = new ElementLayoutOptions { RelativePosition = new Vector2(TileSize - CloseButtonSize - 2f, 2f), Size = new Vector2(CloseButtonSize, CloseButtonSize), DisplayMode = ElementDisplayMode.Fixed },
            });
            closeButton.SetText(CloseText);
            closeButton.TooltipText = closing.Tooltip;
            closeButton.Clicked += _ => closing.Pressed();
            button.AddChild(closeButton);
        }

        host.AddChild(button);
    }

    /// <param name="refusal">Why nothing can be added now, which greys the tile and is its tooltip; null when something can.</param>
    internal static void AddPlusTile(ElementPoolService elementPool, Window host, Vector2 position, string tooltip, Action added, string? refusal = null)
    {
        var button = TileButton(elementPool, host, position);
        button.SetText(AddText);
        button.TooltipText = refusal ?? tooltip;
        button.Enabled = refusal is null;
        button.Clicked += _ => added();
        host.AddChild(button);
    }

    private static Button TileButton(ElementPoolService elementPool, Window host, Vector2 position) =>
        elementPool.CreateElement<Button>(host, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(TileSize, TileSize), DisplayMode = ElementDisplayMode.Fixed },
        });

    /// <summary>A line each, its heading in bold: which slot and set it is, or which option; then where it is cut from -- sheet, column, row, its size when larger than one grid cell -- or, when empty, what a tile needing it draws instead.</summary>
    public static FormattedText TooltipOf(SpriteEntryView view, SpriteCellSelection cell, SpriteManifestCell? manifestCell, SpriteSheets sheets)
    {
        var part = view.Parts[cell.PartIndex];
        var lines = new List<FormattedText>(6);
        if (part.Layout is { } layout)
        {
            var mask = cell.CellIndex % layout.SlotCount;
            lines.Add(FormattedText.Format($"[b]Slot:[/b] {layout.Describe(mask)}"));
            lines.Add(FormattedText.Format($"[b]Drawn where:[/b] {NeighboursOf(layout, mask)}"));
            lines.Add(FormattedText.Format($"[b]Variant set:[/b] {cell.CellIndex / layout.SlotCount + 1}"));
        }
        else
        {
            lines.Add(FormattedText.Format($"[b]Option:[/b] {cell.CellIndex + 1} of {part.Part.Cells.Count}"));
        }

        if (manifestCell is null)
        {
            if (part.Layout is not { } emptyLayout)
            {
                lines.Add(FormattedText.Parse("[b]Empty[/b]"));
            }
            else if (FallbackFor(part.Part.Cells, emptyLayout, cell.CellIndex) is not null)
            {
                lines.Add(FormattedText.Format($"[b]Empty:[/b] a tile needing it draws slot {emptyLayout.Describe(emptyLayout.FallbackMaskFor(cell.CellIndex % emptyLayout.SlotCount))} in its place, shown faintly here.\nSelect it, then click or drag on the sheet to fill it."));
            }
            else
            {
                lines.Add(cell.CellIndex % emptyLayout.SlotCount == emptyLayout.FallbackMaskFor(cell.CellIndex % emptyLayout.SlotCount)
                    ? FormattedText.Format($"[b]Empty:[/b] a tile needing it draws nothing, nor does any empty slot that draws this one in its place.\nSelect it, then click or drag on the sheet to fill it.")
                    : FormattedText.Format($"[b]Empty:[/b] a tile needing it draws nothing until it or slot {emptyLayout.Describe(emptyLayout.FallbackMaskFor(cell.CellIndex % emptyLayout.SlotCount))} is filled.\nSelect it, then click or drag on the sheet to fill it."));
            }

            return FormattedText.Join("\n", lines);
        }

        var sheet = sheets.SheetOf(manifestCell) is { } found ? found.DisplayName : "a sheet no record holds";
        lines.Add(FormattedText.Format($"[b]Sheet:[/b] {sheet}"));
        lines.Add(FormattedText.Format($"[b]Column:[/b] {manifestCell.Column}"));
        lines.Add(FormattedText.Format($"[b]Row:[/b] {manifestCell.Row}"));
        if (manifestCell.EffectiveColumnSpan > 1 || manifestCell.EffectiveRowSpan > 1)
        {
            lines.Add(FormattedText.Format($"[b]Size:[/b] {manifestCell.EffectiveColumnSpan} x {manifestCell.EffectiveRowSpan} grid cells"));
        }

        return FormattedText.Join("\n", lines);
    }

    /// <summary>Which neighbours a slot is drawn for, joined and open, naming only the sides its layout reads: "a wall joins it to the north and east; none to the south or west".</summary>
    public static string NeighboursOf(SpriteLinkLayout layout, int mask)
    {
        if (layout.Linking == SpriteLinking.Edges)
        {
            return mask switch
            {
                SpriteLinks.EdgeSlabAlongXTall => "the wall's open south side, as a room's far wall",
                SpriteLinks.EdgeSlabAlongYTall => "the wall's open east side, as a room's far wall",
                SpriteLinks.EdgeSlabAlongXCut => "the wall's open north side, and in place of the tall slab where the map draws the wall cut low",
                SpriteLinks.EdgeSlabAlongYCut => "the wall's open west side, and in place of the tall slab where the map draws the wall cut low",
                SpriteLinks.EdgePillarTall => "a room's corner, all but the one nearest the viewer",
                _ => "a room's corner nearest the viewer, and in place of the tall pillar where the map draws the wall cut low",
            };
        }

        var (north, east, south, west) = layout.SidesOf(mask);
        var sides = layout.Linking == SpriteLinking.Horizontal
            ? new[] { ("east", east), ("west", west) }
            : [("north", north), ("east", east), ("south", south), ("west", west)];
        var joined = sides.Where(static side => side.Item2).Select(static side => side.Item1).ToArray();
        var open = sides.Where(static side => !side.Item2).Select(static side => side.Item1).ToArray();
        if (joined.Length == 0)
        {
            return $"no wall joins it on any side it reads ({SideList(open, "or")})";
        }

        return open.Length == 0
            ? $"a wall joins it on every side it reads ({SideList(joined, "and")})"
            : $"a wall joins it to the {SideList(joined, "and")}; none to the {SideList(open, "or")}";
    }

    /// <summary>The piece an empty slot of a linked part's cells draws in its place: its set's fallback slot's, when that is filled; null for a filled slot, the fallback slot itself, or an empty fallback.</summary>
    public static SpriteManifestCell? FallbackFor(IReadOnlyList<SpriteManifestCell?> cells, SpriteLinkLayout layout, int cellIndex)
    {
        if (cellIndex < cells.Count && cells[cellIndex] is not null || cellIndex % layout.SlotCount == layout.FallbackMaskFor(cellIndex % layout.SlotCount))
        {
            return null;
        }

        var fallbackIndex = cellIndex / layout.SlotCount * layout.SlotCount + layout.FallbackMaskFor(cellIndex % layout.SlotCount);
        return fallbackIndex < cells.Count ? cells[fallbackIndex] : null;
    }

    private static string SideList(string[] sides, string conjunction) =>
        sides.Length <= 1 ? string.Concat(sides) : $"{string.Join(", ", sides[..^1])} {conjunction} {sides[^1]}";

    /// <summary>The variant sets a linked part shows: every set it has begun, at least one.</summary>
    internal static int SetsShown(int cellCount, SpriteLinkLayout layout) => Math.Max(1, (cellCount + layout.SlotCount - 1) / layout.SlotCount);

    internal static int ColumnsAt(float width) => Math.Max(1, (int)((width + TileGap) / (TileSize + TileGap)));

    internal static int RowsOfOptions(int tiles, int columns) => (tiles + columns - 1) / columns;
}
