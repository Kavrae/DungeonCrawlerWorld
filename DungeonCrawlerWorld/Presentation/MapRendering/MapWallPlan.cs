using UIEngine.TileMaps;
using Microsoft.Xna.Framework;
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
/// wall's row (MapDrawOrder). A one-row face covers nothing but its own wall and is always cached.
/// </para>
/// <para>
/// Walks the same region as the row walk -- the grid widened by the reach box (TileOverscan.Reaching) -- since a wall
/// just outside the grid can reach into it. Off the
/// map counts as a wall: nothing stands there, and a wall running off the loaded map shows no face at its edge that would
/// pop when the neighbour loads.
/// </para>
/// </remarks>
public sealed class MapWallPlan
{
    private readonly List<MapOverhang> _cachedPieces = [];
    private readonly List<MapOverhang> _cachedTops = [];
    private readonly List<MapOverhang> _overhangs = [];

    /// <summary>The last Plan's cached faces, then its cached tops -- the order to draw them into the cached image.</summary>
    public IReadOnlyList<MapOverhang> CachedPieces => _cachedPieces;

    /// <summary>The last Plan's live pieces, sorted by MapOverhang.CompareDrawOrder for the row walk.</summary>
    public IReadOnlyList<MapOverhang> Overhangs => _overhangs;

    /// <param name="cells">The terrain around the grid, read (MapTerrainCells.Read) for the same grid.</param>
    /// <param name="walk">The grid widened so a wall anchored outside it whose picture reaches in is planned (TileOverscan.Reaching).</param>
    /// <param name="reach">The box sprites are held to in the projection drawn.</param>
    public void Plan(MapTerrainCells cells, TileRegion walk, SpriteReachBox reach)
    {
        _cachedPieces.Clear();
        _cachedTops.Clear();
        _overhangs.Clear();

        for (var mapY = walk.MinY; mapY < walk.MaxYExclusive; mapY++)
        {
            for (var mapX = walk.RowMinX(mapY); mapX < walk.RowMaxXExclusive(mapY); mapX++)
            {
                if (!cells.HasStructure(mapX, mapY))
                {
                    continue;
                }

                var hasTop = cells.TryGetTop(mapX, mapY, out var top, out var raisedRows);
                if ((!hasTop || !IsWallOrOffMap(cells, mapX, mapY + 1)) && cells.TryGetFace(mapX, mapY, out var face))
                {
                    Place(cells, new MapOverhang(mapX, mapY, mapX, mapY, face, IsTop: false), reach);
                }

                if (hasTop)
                {
                    Place(cells, new MapOverhang(mapX, mapY, mapX, mapY - raisedRows, top, IsTop: true), reach);
                }
            }
        }

        _cachedPieces.AddRange(_cachedTops);
        _overhangs.Sort(MapOverhang.CompareDrawOrder);
    }

    /// <summary>Which tiles piece's drawn picture touches, relative to the tile it sits on.</summary>
    public static SpriteTileArea AreaOf(MapOverhang piece, SpriteReachBox reach) =>
        piece.Visual.Sprite is { } sprite
            ? SpritePlacementTiles.DrawnTiles(1, 1, sprite.SourceRectangle.Width, sprite.SourceRectangle.Height, sprite.Placement, reach)
            : new SpriteTileArea(0, 0, 1, 1);

    private void Place(MapTerrainCells cells, MapOverhang piece, SpriteReachBox reach)
    {
        if (!CoversOnlyWalls(cells, piece, reach))
        {
            _overhangs.Add(piece);
        }
        else if (piece.IsTop)
        {
            _cachedTops.Add(piece);
        }
        else
        {
            _cachedPieces.Add(piece);
        }
    }

    private static bool CoversOnlyWalls(MapTerrainCells cells, MapOverhang piece, SpriteReachBox reach)
    {
        var area = AreaOf(piece, reach);
        for (var row = (int)MathF.Floor(area.Top); row < (int)MathF.Ceiling(area.Bottom); row++)
        {
            for (var column = (int)MathF.Floor(area.Left); column < (int)MathF.Ceiling(area.Right); column++)
            {
                if (!IsWallOrOffMap(cells, piece.AnchorX + column, piece.AnchorY + row))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool IsWallOrOffMap(MapTerrainCells cells, int mapX, int mapY) =>
        !cells.IsOnMap(mapX, mapY) || cells.HasStructure(mapX, mapY);
}
