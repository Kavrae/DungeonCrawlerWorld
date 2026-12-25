using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;
using UIEngine.UI;
using Workshop.Palettes;

namespace Workshop.Sprites;

/// <summary>An entry's piece as the map places it: on the ground around its footprint in the game's projection, the footprint shaded, the reach box outlined, its pivot marked -- and, for a wall, its top raised onto its face or its slab on its side of the tile.</summary>
/// <remarks>
/// Drawn through the sprite effect (SpriteEffectBatch), so a tint, a turn or a flip looks exactly as on the map. Placement is
/// SpritePreviewPlacement's -- the game's -- at the chosen footprint; a piece breaking out of the reach box is outlined in red,
/// which only the 1x1 footprint can show (a larger one shrinks the sprite to fit, as the game does).
/// </remarks>
public sealed class SpritePlacementPreview(ElementServices services)
    : Element(services)
{
    /// <summary>How many tiles of ground the grid shows around the footprint.</summary>
    private const int GridTilesAround = 2;

    /// <summary>How far past the reach box a piece may be drawn before it counts as a breach: a pixel's rounding.</summary>
    private const float BreachTolerancePixels = 0.5f;

    private const int CrosshairHalfLength = 6;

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

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);
        SetContentColor(options.Content?.ContentColor ?? SpritesTabPalette.ViewBackground);
    }

    public void Configure(SpriteCellDrawer drawer) => _drawer = drawer;

    /// <summary>Shows entry, its selected cell drawn for its part and every other part's usual piece (SpriteEntryPartView.PreviewCell).</summary>
    public void Show(SpriteEntryView? entry, SpriteCellSelection? selected)
    {
        _entry = entry;
        _selected = selected;
    }

    public override void DrawContent(GameTime gameTime) => DrawPreview(Render.Batch, ContentSize);

    /// <summary>Where the ground is laid out in a view of viewSize: the reach box and a tile around the footprint in its middle, as large as fits.</summary>
    internal TileScreenTransform TransformFor(Vector2 viewSize)
    {
        var projection = _drawer.Projection;
        var (topLeftAtOnePixel, sizeAtOnePixel) = ShownAreaOnScreen(projection.TransformFor(1f));
        var transform = projection.TransformFor(SpritePreviewPlacement.ScaleToFit(projection, sizeAtOnePixel, viewSize));
        var (topLeft, size) = ShownAreaOnScreen(transform);
        var origin = (viewSize - size) / 2f - topLeft;
        return transform.Translated(new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y)));
    }

    /// <summary>The box around the reach box and the ground one tile past the footprint on every side.</summary>
    private (Vector2 TopLeft, Vector2 Size) ShownAreaOnScreen(TileScreenTransform transform)
    {
        var ground = _drawer.Projection.FootprintOnScreen(transform, new Point(-1, -1), new Point(FootprintTiles + 2, FootprintTiles + 2));
        var (reachTopLeft, reachSize) = ReachBoxOnScreen(transform);
        var topLeft = Vector2.Min(ground.TopLeft, reachTopLeft);
        return (topLeft, Vector2.Max(ground.TopLeft + ground.Size, reachTopLeft + reachSize) - topLeft);
    }

    private (Vector2 TopLeft, Vector2 Size) ReachBoxOnScreen(TileScreenTransform transform)
    {
        var footprintTiles = new Point(FootprintTiles, FootprintTiles);
        return _drawer.Projection.SpriteBoxOnScreen(_drawer.Projection.FootprintOnScreen(transform, Point.Zero, footprintTiles), footprintTiles, _drawer.Projection.PlacementFrameFor(footprintTiles).Room);
    }

    internal void DrawPreview<TTarget>(TTarget batch, Vector2 viewSize)
        where TTarget : ISpriteDrawTarget
    {
        _drawnPieces.Clear();
        var transform = TransformFor(viewSize);
        _drawer.Projection.FillGround(batch, _drawer.Projection.FootprintOnScreen(transform, Point.Zero, new Point(FootprintTiles, FootprintTiles)), FootprintColor, SpriteDrawStyle.Plain);
        TileGroundLines.DrawGrid(batch, transform, new Point(-GridTilesAround, -GridTilesAround), new Point(FootprintTiles + GridTilesAround, FootprintTiles + GridTilesAround), GridColor);

        var (reachTopLeft, reachSize) = ReachBoxOnScreen(transform);
        if (_entry is { } entry)
        {
            for (var partIndex = 0; partIndex < entry.Parts.Count; partIndex++)
            {
                var part = entry.Parts[partIndex];
                var cell = _selected is { } selected && selected.PartIndex == partIndex && selected.CellIndex < part.Part.Cells.Count && part.Part.Cells[selected.CellIndex] is { } chosen ? chosen : part.PreviewCell;
                if (IndexOf(part.Part.Cells, cell) is { } cellIndex && _drawer.Sheets.SheetOf(cell!) is { } sheet && DrawPart(batch, part, cell!, cellIndex, sheet, transform, reachTopLeft, reachSize) is var drawn)
                {
                    _drawnPieces.Add((drawn, new SpriteCellSelection(partIndex, cellIndex), cell!.SourceWidthOn(sheet), cell.SourceHeightOn(sheet)));
                }
            }
        }

        SpriteCellDrawer.DrawOutline(batch, new Rectangle((int)reachTopLeft.X, (int)reachTopLeft.Y, (int)reachSize.X, (int)reachSize.Y), ReachBoxColor, 2);
    }

    /// <summary>Draws cell as part's piece and returns where.</summary>
    private Rectangle DrawPart<TTarget>(TTarget batch, SpriteEntryPartView part, SpriteManifestCell cell, int cellIndex, SpriteSheetRecord sheet, TileScreenTransform transform, Vector2 reachTopLeft, Vector2 reachSize)
        where TTarget : ISpriteDrawTarget
    {
        var slot = part.Layout is { } layout ? cellIndex % layout.SlotCount : cellIndex;
        var placed = SpritePreviewPlacement.Of(_drawer.Projection, transform, Point.Zero, new Point(FootprintTiles, FootprintTiles), part, cell, slot, sheet);
        _drawer.Draw(batch, cell, placed.TopLeft, placed.Size);

        var pastTopLeft = reachTopLeft - placed.TopLeft;
        var pastBottomRight = placed.TopLeft + placed.Size - reachTopLeft - reachSize;
        if (MathF.Max(MathF.Max(pastTopLeft.X, pastTopLeft.Y), MathF.Max(pastBottomRight.X, pastBottomRight.Y)) > BreachTolerancePixels)
        {
            SpriteCellDrawer.DrawOutline(batch, placed.Drawn, BreachColor, 2);
        }

        if (placed.Pivot is { } pivot)
        {
            batch.FillRectangle(new Rectangle((int)pivot.X - CrosshairHalfLength, (int)pivot.Y, CrosshairHalfLength * 2 + 1, 1), PivotColor, SpriteDrawStyle.Plain);
            batch.FillRectangle(new Rectangle((int)pivot.X, (int)pivot.Y - CrosshairHalfLength, 1, CrosshairHalfLength * 2 + 1), PivotColor, SpriteDrawStyle.Plain);
        }

        return placed.Drawn;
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
}
