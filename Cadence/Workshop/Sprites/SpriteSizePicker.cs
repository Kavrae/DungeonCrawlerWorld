using Engine.Text;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Workshop.Sprites;

/// <summary>A sprite's sizes as tiles to pick from: a heading, a line saying how an icon chooses among them, then each size at its real pixels with its size below, and a "+" that adds one.</summary>
/// <remarks>The tiles are the cell picker's (SpriteCellPicker), a size selected as a cell is (SpriteCellSelection.OfSize). A sprite that can't have sizes but holds some shows them to be removed, with no "+".</remarks>
public static class SpriteSizePicker
{
    public const float PixelsLabelHeight = 16f;

    private const float RowHeight = SpriteCellPicker.TileSize + PixelsLabelHeight + SpriteCellPicker.TileGap;

    /// <summary>The height count sizes take at width, their "+" included.</summary>
    public static float HeightOf(int count, float width) =>
        SpriteCellPicker.HeadingHeight * 2 + SpriteCellPicker.RowsOfOptions(count + 1, SpriteCellPicker.ColumnsAt(width)) * RowHeight;

    /// <summary>Builds view's sizes into host at width.</summary>
    /// <param name="problemOf">The worst problem of a size; null for none.</param>
    /// <param name="chosen">Called with a tile picked.</param>
    /// <param name="added">Called when "+" is pressed.</param>
    /// <param name="removed">Called with a tile whose close button was pressed.</param>
    public static void Build(ElementPoolService elementPool, Window host, float width, SpriteCellDrawer drawer, SpriteEntryView view, SpriteCellSelection? selected, Func<SpriteCellSelection, WorkshopProblemSeverity?> problemOf, Action<SpriteCellSelection> chosen, Action added, Action<SpriteCellSelection> removed)
    {
        var entry = view.Entry;
        var canHaveSizes = SpritePartEdits.CanHaveSizes(entry);
        SpriteCellPicker.AddLabel(elementPool, host, Vector2.Zero, width, SpriteCellPicker.HeadingHeight, entry.Sizes.Count == 1 ? "1 size" : $"{entry.Sizes.Count} sizes", WindowPalette.ControlLabelTextColor);
        SpriteCellPicker.AddLabel(elementPool, host, new Vector2(0f, SpriteCellPicker.HeadingHeight), width, SpriteCellPicker.HeadingHeight,
            canHaveSizes ? "Icons draw the exact size, else the next larger, else the largest. The map draws the cell." : "Only a sprite of one cell can have sizes: remove these.",
            WindowPalette.DimmedLabelTextColor);

        var columns = SpriteCellPicker.ColumnsAt(width);
        for (var sizeIndex = 0; sizeIndex < entry.Sizes.Count; sizeIndex++)
        {
            var size = entry.Sizes[sizeIndex];
            var selection = SpriteCellSelection.OfSize(sizeIndex);
            var isSelected = selection == selected;
            var position = PositionOf(sizeIndex);
            SpriteCellPicker.AddTile(elementPool, host, position, isSelected, TooltipOf(size, drawer.Sheets),
                tile => tile.Configure(drawer, entry.Face, size.Cell, fallback: null, isSelected, problemOf(selection), isAtRealPixels: true),
                () => chosen(selection),
                ($"Remove the {size.Pixels} px size", () => removed(selection)));
            SpriteCellPicker.AddLabel(elementPool, host, position + new Vector2(0f, SpriteCellPicker.TileSize), SpriteCellPicker.TileSize, PixelsLabelHeight, $"{size.Pixels} px", WindowPalette.ControlLabelTextColor);
        }

        if (canHaveSizes)
        {
            var next = SpritePartEdits.AddSize(entry, drawer.Sheets);
            SpriteCellPicker.AddPlusTile(elementPool, host, PositionOf(entry.Sizes.Count), $"{next.Description}. Another picture for it can then be clicked on the sheet.", added, next.IsRefused ? next.Description : null);
        }

        Vector2 PositionOf(int index) =>
            new(index % columns * (SpriteCellPicker.TileSize + SpriteCellPicker.TileGap), SpriteCellPicker.HeadingHeight * 2 + index / columns * RowHeight);
    }

    private static FormattedText TooltipOf(SpriteManifestSize size, SpriteSheets sheets)
    {
        var sheet = sheets.SheetOf(size.Cell) is { } found ? found.DisplayName : "a sheet no record holds";
        return FormattedText.Format($"[b]Size:[/b] {size.Pixels} px\n[b]Sheet:[/b] {sheet}\n[b]Column:[/b] {size.Cell.Column}\n[b]Row:[/b] {size.Cell.Row}\nWhile it is selected, a click on the sheet points it at the picture there.");
    }
}
