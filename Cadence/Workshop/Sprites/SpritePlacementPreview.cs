using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.UI;
using Workshop.Palettes;

namespace Workshop.Sprites;

/// <summary>An entry's piece as the map places it: on a grid of tiles around its anchor tile, the footprint shaded, the reach box outlined, its pivot marked -- and, for a wall, its top raised onto its face.</summary>
/// <remarks>
/// Drawn through the sprite effect (SpriteEffectBatch), so a tint, a turn or a flip looks exactly as on the map. Placement is
/// SpritePlacementTiles' -- the game's -- at the chosen footprint; a piece breaking out of the reach box is outlined in red,
/// which only the 1x1 footprint can show (a larger one shrinks the sprite to fit, as the game does).
/// </remarks>
public sealed class SpritePlacementPreview(ElementServices services)
    : Element(services)
{
    private const int TilesLeftOfAnchor = 3;
    private const int TilesRightOfAnchor = 3;
    private const int TilesAboveAnchor = 3;
    private const int TilesBelowAnchor = 1;
    private const int ColumnCount = TilesLeftOfAnchor + 1 + TilesRightOfAnchor;
    private const int RowCount = TilesAboveAnchor + 1 + TilesBelowAnchor;
    private const int CrosshairHalfLength = 6;

    private static Color BackgroundColor => SpritesTabPalette.ViewBackground;
    private static Color GridColor => SpritesTabPalette.PlacementGrid;
    private static Color FootprintColor => SpritesTabPalette.Footprint;
    private static Color ReachBoxColor => SpritesTabPalette.ReachBox;
    private static Color BreachColor => SpritesTabPalette.Breach;
    private static Color PivotColor => SpritesTabPalette.Pivot;

    private SpriteCellDrawer _drawer = null!;
    private SpriteEntryView? _entry;
    private SpriteCellSelection? _selected;

    /// <summary>Where each part's piece was drawn last, in draw order, with the cell it is: what a click picks.</summary>
    private readonly List<(Rectangle Drawn, SpriteCellSelection Cell, int SourceWidth, int SourceHeight)> _drawnPieces = [];

    /// <summary>Raised when a click lands on a part's piece: the cell drawn there, the one drawn last where pieces overlap.</summary>
    public event Action<SpriteCellSelection>? CellClicked;

    /// <summary>Raised, while IsSettingPivot, when a click lands on a part's piece: the part, and the pixel of its cell clicked, from the cell's top-left.</summary>
    public event Action<int, int, int>? PivotPicked;

    /// <summary>Whether a click sets the pivot of the piece clicked (PivotPicked) rather than choosing it (CellClicked).</summary>
    public bool IsSettingPivot { get; set; }

    /// <summary>The footprint, in tiles a side, the piece is placed on: 1 to 3.</summary>
    public int FootprintTiles { get; set; } = 1;

    protected override bool RequiresContentViewport => true;

    public void Configure(SpriteCellDrawer drawer) => _drawer = drawer;

    /// <summary>Shows entry, its selected cell drawn for its part and every other part's usual piece (SpriteEntryPartView.PreviewCell).</summary>
    public void Show(SpriteEntryView? entry, SpriteCellSelection? selected)
    {
        _entry = entry;
        _selected = selected;
    }

    public override void DrawContent(GameTime gameTime)
    {
        var tilePixels = Math.Max(1, (int)Math.Min(ContentSize.X / ColumnCount, ContentSize.Y / RowCount));
        DrawPreview(Render.Batch, tilePixels);
    }

    private void DrawPreview(SpriteEffectBatch batch, int tilePixels)
    {
        _drawnPieces.Clear();
        batch.FillRectangle(new Rectangle(0, 0, (int)ContentSize.X, (int)ContentSize.Y), BackgroundColor, SpriteDrawStyle.Plain);
        batch.FillRectangle(ToPixels(new SpriteTileArea(0, 0, FootprintTiles, FootprintTiles), tilePixels), FootprintColor, SpriteDrawStyle.Plain);
        for (var column = 0; column <= ColumnCount; column++)
        {
            batch.FillRectangle(new Rectangle(column * tilePixels, 0, 1, RowCount * tilePixels), GridColor, SpriteDrawStyle.Plain);
        }

        for (var row = 0; row <= RowCount; row++)
        {
            batch.FillRectangle(new Rectangle(0, row * tilePixels, ColumnCount * tilePixels, 1), GridColor, SpriteDrawStyle.Plain);
        }

        var reachBox = ToPixels(SpritePlacementTiles.ReachBox(FootprintTiles, _drawer.ReachBox), tilePixels);
        if (_entry is { } entry)
        {
            for (var partIndex = 0; partIndex < entry.Parts.Count; partIndex++)
            {
                var part = entry.Parts[partIndex];
                var cell = _selected is { } selected && selected.PartIndex == partIndex && selected.CellIndex < part.Part.Cells.Count && part.Part.Cells[selected.CellIndex] is { } chosen ? chosen : part.PreviewCell;
                if (DrawPart(batch, part, cell, tilePixels, reachBox) is { } drawn && IndexOf(part.Part.Cells, cell) is { } cellIndex && _drawer.Sheets.SheetOf(cell!) is { } sheet)
                {
                    _drawnPieces.Add((drawn, new SpriteCellSelection(partIndex, cellIndex), cell!.SourceWidthOn(sheet), cell.SourceHeightOn(sheet)));
                }
            }
        }

        SpriteCellDrawer.DrawOutline(batch, reachBox, ReachBoxColor, 2);
    }

    /// <summary>Draws cell as part's piece and returns where; null when it draws nothing.</summary>
    private Rectangle? DrawPart(SpriteEffectBatch batch, SpriteEntryPartView part, SpriteManifestCell? cell, int tilePixels, Rectangle reachBox)
    {
        if (cell is null || _drawer.Sheets.SheetOf(cell) is not { } sheet)
        {
            return null;
        }

        var placement = part.Part.PlacementFor(cell, sheet);
        var drawn = ToPixels(SpritePlacementTiles.DrawnTiles(FootprintTiles, FootprintTiles, cell.SourceWidthOn(sheet), cell.SourceHeightOn(sheet), placement, _drawer.ReachBox, part.RaisedRows), tilePixels);
        _drawer.Draw(batch, cell, new Vector2(drawn.X, drawn.Y), new Vector2(drawn.Width, drawn.Height));

        if (!reachBox.Contains(drawn))
        {
            SpriteCellDrawer.DrawOutline(batch, drawn, BreachColor, 2);
        }

        if (placement is not null)
        {
            var pivot = ToPixels(new SpriteTileArea(FootprintTiles / 2f, FootprintTiles - part.RaisedRows, FootprintTiles / 2f, FootprintTiles - part.RaisedRows), tilePixels);
            batch.FillRectangle(new Rectangle(pivot.X - CrosshairHalfLength, pivot.Y, CrosshairHalfLength * 2 + 1, 1), PivotColor, SpriteDrawStyle.Plain);
            batch.FillRectangle(new Rectangle(pivot.X, pivot.Y - CrosshairHalfLength, 1, CrosshairHalfLength * 2 + 1), PivotColor, SpriteDrawStyle.Plain);
        }

        return drawn;
    }

    protected override bool OnContentClickAction(Point mousePosition)
    {
        var local = ToContentLocal(new Vector2(mousePosition.X, mousePosition.Y));
        for (var index = _drawnPieces.Count - 1; index >= 0; index--)
        {
            var (drawn, cell, sourceWidth, sourceHeight) = _drawnPieces[index];
            if (!drawn.Contains((int)local.X, (int)local.Y))
            {
                continue;
            }

            if (IsSettingPivot && drawn.Width > 0 && drawn.Height > 0)
            {
                PivotPicked?.Invoke(cell.PartIndex, (int)((local.X - drawn.X) * sourceWidth / drawn.Width), (int)((local.Y - drawn.Y) * sourceHeight / drawn.Height));
                return true;
            }

            CellClicked?.Invoke(cell);
            return true;
        }

        return false;
    }

    private static int? IndexOf(IReadOnlyList<SpriteManifestCell?> cells, SpriteManifestCell? cell)
    {
        for (var index = 0; index < cells.Count; index++)
        {
            if (cell is not null && ReferenceEquals(cells[index], cell))
            {
                return index;
            }
        }

        return null;
    }

    /// <summary>area, in tiles from the footprint's top-left corner (SpritePlacementTiles' frame), as pixels in this view: the anchor tile -- the footprint's bottom-left -- sits TilesLeftOfAnchor and TilesAboveAnchor tiles in.</summary>
    private Rectangle ToPixels(SpriteTileArea area, int tilePixels)
    {
        var top = area.Top + 1 - FootprintTiles + TilesAboveAnchor;
        var left = area.Left + TilesLeftOfAnchor;
        return new Rectangle(
            (int)MathF.Round(left * tilePixels),
            (int)MathF.Round(top * tilePixels),
            (int)MathF.Round(area.Width * tilePixels),
            (int)MathF.Round(area.Height * tilePixels));
    }
}
