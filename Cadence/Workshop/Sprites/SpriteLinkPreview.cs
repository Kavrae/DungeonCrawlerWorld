using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.UI;
using Workshop.Palettes;

namespace Workshop.Sprites;

/// <summary>A fixed test layout of walls drawn with an entry's linked pieces, each chosen by the mask the game computes for its joined sides, so a wrong piece shows at a glance.</summary>
/// <remarks>
/// Drawn row by row, top to bottom, the order the map's row walk uses, through the sprite effect. For a wall, each wall tile open to
/// the south draws its face -- the piece for its left and right neighbours -- and every wall tile draws its top on the tile above its
/// face, so thick walls read as tops with one row of faces. An empty slot draws its set's fallback piece, as the game does, outlined, and a
/// click on it selects the empty slot it stands in for, to be filled. The selected
/// cell's variant set is shown for its part, and every piece drawn from its slot is outlined; otherwise the first set. An entry with no
/// linked part shows nothing.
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

    private static Color FloorColor => SpritesTabPalette.LinkPreviewFloor;

    private SpriteCellDrawer _drawer = null!;
    private static Color SelectedColor => SpritesTabPalette.SelectedCell;
    private static Color FallbackColor => SpritesTabPalette.FallbackPiece;
    private const int SelectedOutlineThickness = 2;

    private SpriteEntryView? _entry;
    private SpriteCellSelection? _selected;

    /// <summary>Where each piece was drawn last, in draw order, with the slot it came from: what a click picks.</summary>
    private readonly List<(Rectangle Drawn, SpriteCellSelection Cell)> _drawnPieces = [];

    /// <summary>Raised when a click lands on a piece: the slot it was drawn from, the one drawn last where pieces overlap.</summary>
    public event Action<SpriteCellSelection>? CellClicked;

    protected override bool RequiresContentViewport => true;

    public void Configure(SpriteCellDrawer drawer) => _drawer = drawer;

    public void Show(SpriteEntryView? entry, SpriteCellSelection? selected)
    {
        _entry = entry;
        _selected = selected;
    }

    public override void DrawContent(GameTime gameTime)
    {
        if (_entry is not { } entry || !entry.Parts.Any(part => part.Layout is not null))
        {
            return;
        }

        var tilePixels = Math.Max(1, (int)Math.Min(ContentSize.X / TestLayout[0].Length, ContentSize.Y / TestLayout.Length));
        DrawLayout(Render.Batch, entry, tilePixels);
    }

    private void DrawLayout(SpriteEffectBatch batch, SpriteEntryView entry, int tilePixels)
    {
        _drawnPieces.Clear();
        batch.FillRectangle(new Rectangle(0, 0, TestLayout[0].Length * tilePixels, TestLayout.Length * tilePixels), FloorColor, SpriteDrawStyle.Plain);

        var face = entry.Kind == SpriteEntryKind.Wall ? entry.Parts[0] : null;
        var joinedIndex = entry.Kind == SpriteEntryKind.Wall ? 1 : 0;
        var joined = entry.Parts[joinedIndex];
        for (var y = 0; y < TestLayout.Length; y++)
        {
            for (var x = 0; x < TestLayout[y].Length; x++)
            {
                if (!IsWall(x, y))
                {
                    continue;
                }

                if (face is { Layout: { } faceLayout } && !IsWall(x, y + 1))
                {
                    DrawPiece(batch, face, 0, faceLayout, faceLayout.Compute(IsWall, x, y), x, y, tilePixels);
                }

                if (joined.Layout is { } layout)
                {
                    DrawPiece(batch, joined, joinedIndex, layout, layout.Compute(IsWall, x, y), x, y, tilePixels);
                }
            }
        }
    }

    private void DrawPiece(SpriteEffectBatch batch, SpriteEntryPartView part, int partIndex, SpriteLinkLayout layout, int mask, int x, int y, int tilePixels)
    {
        var setIndex = _selected is { } selected && selected.PartIndex == partIndex ? selected.CellIndex / layout.SlotCount : 0;
        var slots = SetOf(part, layout, setIndex);
        if (layout.PieceFor(slots, mask) is not { } piece || _drawer.Sheets.SheetOf(piece) is not { } sheet)
        {
            return;
        }

        var drawn = SpritePlacementTiles.DrawnTiles(1, 1, piece.SourceWidthOn(sheet), piece.SourceHeightOn(sheet), part.Part.PlacementFor(piece, sheet), _drawer.ReachBox, part.RaisedRows);
        var topLeft = new Vector2((x + drawn.Left) * tilePixels, (y + drawn.Top) * tilePixels);
        var size = new Vector2(drawn.Width * tilePixels, drawn.Height * tilePixels);
        _drawer.Draw(batch, piece, topLeft, size);
        var drawnRectangle = new Rectangle((int)topLeft.X, (int)topLeft.Y, (int)size.X, (int)size.Y);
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
            SpriteCellDrawer.DrawOutline(batch, new Rectangle((int)topLeft.X, (int)topLeft.Y, (int)size.X, (int)size.Y), SelectedColor, SelectedOutlineThickness);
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
