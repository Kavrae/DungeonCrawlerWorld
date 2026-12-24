using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using UIEngine.TileMaps;
using SpriteFormat;

namespace Presentation.MapRendering;

/// <summary>
/// Decides, for every wall around the visible grid, which faces and tops go into the cached terrain image and which are
/// drawn live by the row walk -- so MapRenderer only draws the result and the decision can be tested without a window.
/// </summary>
/// <remarks>
/// <para>
/// A face stands on its wall's own tile. Under a top it shows only where the tile south of it isn't a wall -- so a thick
/// wall shows tops with faces along its exposed south edge -- while a wall with no top (glyph-only, or a mod's) draws its
/// face on every tile, as walls always did. A face may be up to two rows tall by its placement. A top sits on every wall,
/// TopRaisedRows above it (directly above its face's highest row).
/// </para>
/// <para>
/// A piece whose picture touches only walls and off-map tiles can't hide anything standing, so it is cached: faces in
/// CachedPieces first, then tops, so a top always lands on the faces under it whatever order the walk found them in. A
/// piece over a tile something can stand on must occlude whoever stands there, so it is an overhang, drawn live in its
/// wall's band (MapDrawOrder), and so is the top of a wall whose face is: the two are cut low together (MapWallSight). A one-row face covers nothing but its own wall and is always cached.
/// </para>
/// <para>
/// Walks the same region as the row walk -- the grid widened by the reach box (TileOverscan.Reaching) -- since a wall
/// just outside the grid can reach into it. Off the
/// map counts as a wall: nothing stands there, and a wall running off the loaded map shows no face at its edge that would
/// pop when the neighbour loads.
/// </para>
/// <para>
/// Where the view draws walls as slabs (TileWallStyle.SlabsOnOpenSides), a wall is slabs and pillars on its open sides (SpriteEdgeSlabs), all drawn live: each takes one light, its wall's,
/// over its whole height, which a cached image, lit pixel by pixel as it is drawn, can't give it. A wall whose sprite isn't linked by
/// Edges has none there, and the ground draws its cell black.
/// </para>
/// </remarks>
public sealed class MapWallPlan
{
    private readonly List<MapOverhang> _cachedPieces = [];
    private readonly List<MapOverhang> _cachedTops = [];
    private readonly List<MapOverhang> _overhangs = [];
    private readonly List<TileWallSlab> _slabs = [];
    private readonly TileWallLayout _layout = new();

    /// <summary>Goes up with every Plan, for what is worked out from its pieces.</summary>
    public int Version { get; private set; }

    /// <summary>The last Plan's cached faces, then its cached tops -- the order to draw them into the cached image.</summary>
    public ReadOnlySpan<MapOverhang> CachedPieces => CollectionsMarshal.AsSpan(_cachedPieces);

    /// <summary>Whether CachedPieces holds any top.</summary>
    public bool HasCachedTops => _cachedTops.Count > 0;

    /// <summary>The last Plan's live pieces; MapDrawOrder puts them in order.</summary>
    public ReadOnlySpan<MapOverhang> Overhangs => CollectionsMarshal.AsSpan(_overhangs);

    /// <summary>The last Plan's slabs and pillars, where the view draws walls as those; MapDrawOrder puts them in order.</summary>
    public ReadOnlySpan<TileWallSlab> Slabs => CollectionsMarshal.AsSpan(_slabs);

    /// <param name="cells">The terrain around the grid, read (MapTerrainCells.Read) for the same grid.</param>
    /// <param name="walk">The grid widened so a wall anchored outside it whose picture reaches in is planned (TileOverscan.Reaching).</param>
    /// <param name="projection">The projection drawn, whose WallStyle says which of a wall's pictures it draws.</param>
    public void Plan(MapTerrainCells cells, TileRegion walk, ITileProjection projection)
    {
        PlanNothing();
        if (projection.WallStyle == TileWallStyle.SlabsOnOpenSides)
        {
            PlanSlabs(cells, walk, projection);
            return;
        }

        var frame = projection.PlacementFrameFor(new Point(1, 1));

        for (var mapY = walk.MinY; mapY < walk.MaxYExclusive; mapY++)
        {
            for (var mapX = walk.RowMinX(mapY); mapX < walk.RowMaxXExclusive(mapY); mapX++)
            {
                if (!cells.HasStructure(mapX, mapY))
                {
                    continue;
                }

                var hasTop = cells.TryGetTop(mapX, mapY, out var top, out var raisedRows);
                var isFaceLive = false;
                if ((!hasTop || !IsWallOrOffMap(cells, mapX, mapY + 1)) && cells.TryGetFace(mapX, mapY, out var face))
                {
                    isFaceLive = Place(cells, new MapOverhang(mapX, mapY, mapX, mapY, face, IsTop: false, IsUnderTop: hasTop), frame, isLive: false);
                }

                if (hasTop)
                {
                    Place(cells, new MapOverhang(mapX, mapY, mapX, mapY - raisedRows, top, IsTop: true), frame, isLive: isFaceLive);
                }
            }
        }

        _cachedPieces.AddRange(_cachedTops);
    }

    /// <summary>Plans no walls: a view over the ground that shows none.</summary>
    public void PlanNothing()
    {
        Version++;
        _cachedPieces.Clear();
        _cachedTops.Clear();
        _overhangs.Clear();
        _slabs.Clear();
    }

    /// <summary>Drops the slabs of every wall none of whose slabs reach into view, each covering screenRectangleOf it as its tall picture.</summary>
    /// <remarks>
    /// The walk reaches as far as the tallest sprite may, which no wall is, so many of its walls lie wholly below the view. A wall
    /// is kept or dropped whole, since any of its sides may decide whether it is cut low.
    /// </remarks>
    public void KeepWallsReaching(Rectangle view, Func<TileWallSlab, Rectangle> screenRectangleOf)
    {
        var kept = 0;
        for (var wallStart = 0; wallStart < _slabs.Count;)
        {
            var wallEnd = wallStart;
            var reachesView = false;
            while (wallEnd < _slabs.Count && _slabs[wallEnd].Piece.WallX == _slabs[wallStart].Piece.WallX && _slabs[wallEnd].Piece.WallY == _slabs[wallStart].Piece.WallY)
            {
                reachesView |= screenRectangleOf(_slabs[wallEnd]).Intersects(view);
                wallEnd++;
            }

            for (var index = wallStart; reachesView && index < wallEnd; index++)
            {
                _slabs[kept++] = _slabs[index];
            }

            wallStart = wallEnd;
        }

        _slabs.RemoveRange(kept, _slabs.Count - kept);
    }

    /// <summary>Every slab and pillar of the walk's Edges walls.</summary>
    private void PlanSlabs(MapTerrainCells cells, TileRegion walk, ITileProjection projection)
    {
        for (var mapY = walk.MinY; mapY < walk.MaxYExclusive; mapY++)
        {
            for (var mapX = walk.RowMinX(mapY); mapX < walk.RowMaxXExclusive(mapY); mapX++)
            {
                if (!cells.TryGetEdges(mapX, mapY, out var sprites, out var seed, out var joinedMask) || joinedMask == SpriteEdgeSlabs.FullyJoined)
                {
                    continue;
                }

                _layout.Clear();
                _layout.AddWall(projection, mapX, mapY, joinedMask, sprites.EdgeThicknessTiles);
                foreach (ref readonly var piece in _layout.Pieces)
                {
                    if (TileWallSlab.For(sprites, seed, piece) is { } planned)
                    {
                        _slabs.Add(planned);
                    }
                }
            }
        }
    }

    /// <summary>Which tiles piece's drawn picture touches, relative to the tile it sits on.</summary>
    /// <param name="frame">A single tile's frame in a view that draws walls as faces and tops, whose units are tiles.</param>
    public static SpriteTileArea AreaOf(MapOverhang piece, SpritePlacementFrame frame) =>
        piece.Visual.Sprite is { } sprite
            ? SpritePlacementTiles.DrawnTiles(frame, sprite.SourceRectangle.Width, sprite.SourceRectangle.Height, sprite.Placement)
            : new SpriteTileArea(0, 0, 1, 1);

    /// <summary>Adds piece to the live pieces when isLive or when it covers a tile something can stand on, else to the cached ones.</summary>
    /// <returns>Whether it is live.</returns>
    private bool Place(MapTerrainCells cells, MapOverhang piece, SpritePlacementFrame frame, bool isLive)
    {
        var hidesTile = TryFindHiddenTile(cells, piece, frame, out var hiddenTile);
        if (isLive || hidesTile)
        {
            _overhangs.Add(hidesTile ? piece with { HiddenTile = hiddenTile } : piece);
            return true;
        }

        if (piece.IsTop)
        {
            _cachedTops.Add(piece);
        }
        else
        {
            _cachedPieces.Add(piece);
        }

        return false;
    }

    /// <summary>The tile nearest the wall that piece covers and something can stand on; false when it covers only walls.</summary>
    private static bool TryFindHiddenTile(MapTerrainCells cells, MapOverhang piece, SpritePlacementFrame frame, out Point hiddenTile)
    {
        var area = AreaOf(piece, frame);
        for (var row = (int)MathF.Ceiling(area.Bottom) - 1; row >= (int)MathF.Floor(area.Top); row--)
        {
            for (var column = (int)MathF.Floor(area.Left); column < (int)MathF.Ceiling(area.Right); column++)
            {
                if (!IsWallOrOffMap(cells, piece.AnchorX + column, piece.AnchorY + row))
                {
                    hiddenTile = new Point(piece.AnchorX + column, piece.AnchorY + row);
                    return true;
                }
            }
        }

        hiddenTile = default;
        return false;
    }

    private static bool IsWallOrOffMap(MapTerrainCells cells, int mapX, int mapY) =>
        !cells.IsOnMap(mapX, mapY) || cells.HasStructure(mapX, mapY);
}
