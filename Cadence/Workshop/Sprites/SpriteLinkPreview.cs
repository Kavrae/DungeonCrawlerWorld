using System.Diagnostics.CodeAnalysis;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;
using UIEngine.UI;
using Workshop.Palettes;

namespace Workshop.Sprites;

/// <summary>A fixed test layout of walls drawn with an entry's linked pieces, each chosen by the mask the game computes for its joined sides, so a wrong piece shows at a glance.</summary>
/// <remarks>
/// Laid out by the game's projection and drawn band by band, back to front, the order the map draws in, through the sprite effect. For
/// a wall, each wall tile open to the south draws its face -- the piece for its left and right neighbours -- and every wall tile draws
/// its top on the tile above its face, so thick walls read as tops with one row of faces. An Edges set shows a small room in solid
/// rock instead (ShowsARoom): tall slabs along its far sides, cut ones along its near sides, a pillar at each corner. An empty slot
/// draws its set's fallback piece, as the game does, outlined, and a click on it selects the empty slot it stands in for, to be filled.
/// The selected cell's variant set is shown for its part, and every piece drawn from its slot is outlined; otherwise the first set. An
/// entry with no linked part shows nothing.
/// </remarks>
public sealed class SpriteLinkPreview(ElementServices services)
    : Element(services)
{
    /// <summary>A horizontal run, a vertical run, a 3x3 block, an L, a T, a + junction and a lone pillar, with room above and beside for anything to reach.</summary>
    private static readonly string[] TestLayout =
    [
        "......................",
        "......................",
        "...#####...#...###....",
        "...........#...###....",
        "...#.......#...###....",
        "...#..................",
        "...###..###...#...#...",
        ".........#...###......",
        ".........#....#.......",
        "......................",
    ];

    /// <summary>A room three tiles across in solid rock: every wall off the layout is joined, so only the room's sides show slabs.</summary>
    private static readonly string[] RoomLayout =
    [
        "#####",
        "#...#",
        "#...#",
        "#...#",
        "#####",
    ];

    private readonly TileWallLayout _roomWalls = new();

    private static Color FloorColor => SpritesTabPalette.LinkPreviewFloor;

    private SpriteCellDrawer _drawer = null!;
    private static Color SelectedColor => SpritesTabPalette.SelectedCell;
    private static Color FallbackColor => SpritesTabPalette.FallbackPiece;
    private const int SelectedOutlineThickness = 2;

    private SpriteEntryView? _entry;
    private SpriteCellSelection? _selected;

    /// <summary>Where each piece was drawn last, in draw order, with the slot it came from: what a click picks.</summary>
    private readonly List<(Rectangle Drawn, SpriteCellSelection Cell)> _drawnPieces = [];

    /// <summary>Where each piece was drawn last, in draw order, with the slot it came from.</summary>
    internal IReadOnlyList<(Rectangle Drawn, SpriteCellSelection Cell)> DrawnPieces => _drawnPieces;

    /// <summary>Raised when a click lands on a piece: the slot it was drawn from, the one drawn last where pieces overlap.</summary>
    public event Action<SpriteCellSelection>? CellClicked;

    protected override bool RequiresContentViewport => true;

    public void Configure(SpriteCellDrawer drawer) => _drawer = drawer;

    public void Show(SpriteEntryView? entry, SpriteCellSelection? selected)
    {
        _entry = entry;
        _selected = selected;
    }

    /// <summary>Whether entry's pieces are shown as a room of slabs, which needs more height than the flat test layout.</summary>
    /// <remarks>Decided by the entry, not the game's view: this shows an entry's own pieces, whether or not the game draws walls with them.</remarks>
    public static bool ShowsARoom(SpriteEntryView entry) => entry.Parts[0].Layout is { Linking: SpriteLinking.Edges };

    public override void DrawContent(GameTime gameTime) => DrawPreview(Render.Batch, ContentSize);

    internal void DrawPreview<TTarget>(TTarget batch, Vector2 viewSize)
        where TTarget : ISpriteDrawTarget
    {
        _drawnPieces.Clear();
        if (_entry is not { } entry || !entry.Parts.Any(static part => part.Layout is not null))
        {
            return;
        }

        if (ShowsARoom(entry))
        {
            DrawRoom(batch, entry.Parts[0], viewSize);
        }
        else
        {
            DrawLayout(batch, entry, viewSize);
        }
    }

    /// <summary>Where a layout columns by rows is laid out in a view of viewSize: whole and centred, headroomTiles tile widths left above it, as large as fits.</summary>
    private TileScreenTransform TransformFor(int columns, int rows, float headroomTiles, Vector2 viewSize)
    {
        var projection = _drawer.Projection;
        var layoutTiles = new Point(columns, rows);
        var headroom = new Vector2(0f, headroomTiles);
        var scale = SpritePreviewPlacement.ScaleToFit(projection, projection.FootprintOnScreen(projection.TransformFor(1f), Point.Zero, layoutTiles).Size + headroom, viewSize);
        var transform = projection.TransformFor(scale);
        var ground = projection.FootprintOnScreen(transform, Point.Zero, layoutTiles);
        var origin = (viewSize - ground.Size + headroom * scale) / 2f - ground.TopLeft;
        return transform.Translated(new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y)));
    }

    /// <summary>Every slab and pillar of RoomLayout's walls, back to front by the depth of the ground each stands on, as the map draws them (MapDrawOrder).</summary>
    private void DrawRoom<TTarget>(TTarget batch, SpriteEntryPartView part, Vector2 viewSize)
        where TTarget : ISpriteDrawTarget
    {
        var layout = part.Layout!;
        var tallestPiece = 0f;
        foreach (var cell in part.Part.Cells)
        {
            if (cell is not null && _drawer.Sheets.SheetOf(cell) is { } sheet && part.Part.PlacementFor(cell, sheet) is { } placement)
            {
                tallestPiece = MathF.Max(tallestPiece, placement.PivotY / (float)placement.PixelsPerTile);
            }
        }

        var transform = TransformFor(RoomLayout[0].Length, RoomLayout.Length, tallestPiece, viewSize);
        _roomWalls.Clear();
        for (var y = 0; y < RoomLayout.Length; y++)
        {
            for (var x = 0; x < RoomLayout[y].Length; x++)
            {
                if (!IsRoomWall(x, y))
                {
                    _drawer.Projection.FillGround(batch, _drawer.Projection.FootprintOnScreen(transform, new Point(x, y), new Point(1, 1)), FloorColor, SpriteDrawStyle.Plain);
                    continue;
                }

                _roomWalls.AddWall(_drawer.Projection, x, y, SpriteEdgeSlabs.MaskOf(0, static (_, wallX, wallY) => IsRoomWall(wallX, wallY), x, y), part.Part.EdgeThicknessTiles);
            }
        }

        _roomWalls.SortBackToFront();
        foreach (ref readonly var wallPiece in _roomWalls.Pieces)
        {
            if (TryGetPiece(part, 0, layout, wallPiece.Slot, out var piece, out var sheet) && part.Part.PlacementFor(piece, sheet) is { } placement)
            {
                var placed = SpritePreviewPlacement.OfSlab(_drawer.Projection, transform, wallPiece.PivotTile, placement, new Point(piece.SourceWidthOn(sheet), piece.SourceHeightOn(sheet)));
                DrawPiece(batch, part, 0, layout, wallPiece.Slot, piece, placed, TileWallPiece.CoverOf(transform.BoundsOf(wallPiece.Ground), placed.Drawn.Y));
            }
        }
    }

    private static bool IsRoomWall(int x, int y) =>
        y < 0 || y >= RoomLayout.Length || x < 0 || x >= RoomLayout[y].Length || RoomLayout[y][x] == '#';

    private void DrawLayout<TTarget>(TTarget batch, SpriteEntryView entry, Vector2 viewSize)
        where TTarget : ISpriteDrawTarget
    {
        var projection = _drawer.Projection;
        var columns = TestLayout[0].Length;
        var transform = TransformFor(columns, TestLayout.Length, 0f, viewSize);
        projection.FillGround(batch, projection.FootprintOnScreen(transform, Point.Zero, new Point(columns, TestLayout.Length)), FloorColor, SpriteDrawStyle.Plain);

        var face = entry.Kind == SpriteEntryKind.Wall ? entry.Parts[0] : null;
        var joinedIndex = entry.Kind == SpriteEntryKind.Wall ? 1 : 0;
        var joined = entry.Parts[joinedIndex];
        var lastBand = projection.DrawBandOf(new Point(columns - 1, TestLayout.Length - 1));
        for (var band = projection.DrawBandOf(Point.Zero); band <= lastBand; band++)
        {
            for (var y = 0; y < TestLayout.Length; y++)
            {
                for (var x = 0; x < columns; x++)
                {
                    if (projection.DrawBandOf(new Point(x, y)) != band || !IsWall(x, y))
                    {
                        continue;
                    }

                    if (face is { Layout: { } faceLayout } && !IsWall(x, y + 1))
                    {
                        DrawLinkedPiece(batch, face, 0, faceLayout, faceLayout.Compute(IsWall, x, y), new Point(x, y), transform);
                    }

                    if (joined.Layout is { } layout)
                    {
                        DrawLinkedPiece(batch, joined, joinedIndex, layout, layout.Compute(IsWall, x, y), new Point(x, y), transform);
                    }
                }
            }
        }
    }

    private void DrawLinkedPiece<TTarget>(TTarget batch, SpriteEntryPartView part, int partIndex, SpriteLinkLayout layout, int mask, Point position, TileScreenTransform transform)
        where TTarget : ISpriteDrawTarget
    {
        if (TryGetPiece(part, partIndex, layout, mask, out var piece, out var sheet))
        {
            var placed = SpritePreviewPlacement.Of(_drawer.Projection, transform, position, new Point(1, 1), part, piece, mask, sheet);
            DrawPiece(batch, part, partIndex, layout, mask, piece, placed, placed.Drawn);
        }
    }

    /// <summary>The cell the shown variant set draws for mask, its own or the one standing in for it, and its sheet.</summary>
    private bool TryGetPiece(SpriteEntryPartView part, int partIndex, SpriteLinkLayout layout, int mask, [NotNullWhen(true)] out SpriteManifestCell? piece, [NotNullWhen(true)] out SpriteSheetRecord? sheet)
    {
        piece = layout.PieceFor(SetOf(part, layout, ShownSetIndexOf(partIndex, layout)), mask);
        sheet = piece is null ? null : _drawer.Sheets.SheetOf(piece);
        return piece is not null && sheet is not null;
    }

    private int ShownSetIndexOf(int partIndex, SpriteLinkLayout layout) =>
        _selected is { } selected && selected.PartIndex == partIndex ? selected.CellIndex / layout.SlotCount : 0;

    /// <summary>Draws piece where placed says, outlining drawnRectangle when it stands in for an empty slot or its slot is the selected one, and noting it for clicks.</summary>
    private void DrawPiece<TTarget>(TTarget batch, SpriteEntryPartView part, int partIndex, SpriteLinkLayout layout, int mask, SpriteManifestCell piece, SpritePreviewPlacement placed, Rectangle drawnRectangle)
        where TTarget : ISpriteDrawTarget
    {
        var setIndex = ShownSetIndexOf(partIndex, layout);
        var slots = SetOf(part, layout, setIndex);
        _drawer.Draw(batch, piece, placed.TopLeft, placed.Size);
        var standsIn = slots[mask] is null;
        if (standsIn)
        {
            SpriteCellDrawer.DrawOutline(batch, drawnRectangle, FallbackColor, 1);
        }

        var standsInFor = setIndex * layout.SlotCount + mask;
        if (standsIn && standsInFor < part.Part.Cells.Count)
        {
            _drawnPieces.Add((drawnRectangle, new SpriteCellSelection(partIndex, standsInFor)));
        }
        else if (IndexOf(slots, piece) is { } slot)
        {
            _drawnPieces.Add((drawnRectangle, new SpriteCellSelection(partIndex, setIndex * layout.SlotCount + slot)));
        }

        if (_selected is { } chosen && chosen.PartIndex == partIndex && chosen.CellIndex % layout.SlotCount == mask)
        {
            SpriteCellDrawer.DrawOutline(batch, drawnRectangle, SelectedColor, SelectedOutlineThickness);
        }
    }

    protected override bool OnContentClickAction(Point mousePosition)
    {
        var local = ToContentLocal(new Vector2(mousePosition.X, mousePosition.Y));
        for (var index = _drawnPieces.Count - 1; index >= 0; index--)
        {
            if (_drawnPieces[index].Drawn.Contains((int)local.X, (int)local.Y))
            {
                CellClicked?.Invoke(_drawnPieces[index].Cell);
                return true;
            }
        }

        return false;
    }

    private static int? IndexOf(SpriteManifestCell?[] slots, SpriteManifestCell piece)
    {
        for (var index = 0; index < slots.Length; index++)
        {
            if (ReferenceEquals(slots[index], piece))
            {
                return index;
            }
        }

        return null;
    }

    private static SpriteManifestCell?[] SetOf(SpriteEntryPartView part, SpriteLinkLayout layout, int setIndex) =>
        part.Part.Cells.Count >= (setIndex + 1) * layout.SlotCount ? [.. part.Part.Cells.Skip(setIndex * layout.SlotCount).Take(layout.SlotCount)] : layout.NewVariantSet();

    private static bool IsWall(int x, int y) =>
        y >= 0 && y < TestLayout.Length && x >= 0 && x < TestLayout[y].Length && TestLayout[y][x] == '#';
}
