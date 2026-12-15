using Engine.Math;
using Game.Modules.Core.Components;
using SpriteFormat;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.Rendering;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>What a MapDrawItem draws.</summary>
public enum MapDrawItemKind : byte
{
    /// <summary>A corpse lying on the floor, at its full footprint; drawn in its top row, under whatever stands on its lower tiles.</summary>
    Corpse,

    /// <summary>A living non-blocking occupant that is neither Tiny nor Phasing (an item pile), lying on the floor at its full footprint like a corpse, without the corpse marker.</summary>
    FloorObject,

    /// <summary>One of a tile's Tiny occupants, drawn into the tile's sub-grid in the order they come.</summary>
    Tiny,

    /// <summary>The tile's Blocking occupant, drawn from its footprint's anchor tile (ITileProjection.AnchorTileOf).</summary>
    Blocking,

    /// <summary>A Phasing occupant, drawn translucently over the Blocking one, from its footprint's anchor tile (ITileProjection.AnchorTileOf).</summary>
    Phasing,

    /// <summary>A tile's up/down arrows for occupied layers above and below the one shown, the Flying layer's left out while Ground is shown (it casts a Shadow instead); always after every occupant.</summary>
    LayerBadge,

    /// <summary>A wall's face or top that covers a tile something can stand on, drawn at the start of its wall's row, ahead of that row's occupants.</summary>
    Overhang,

    /// <summary>A Ground tile something on the Flying layer covers, drawn after its row's occupants, with the piece of the shadow set its LinkMask picks.</summary>
    Shadow,
}

/// <summary>One thing the map draws, in the order it must be drawn.</summary>
/// <param name="MapX">The footprint's top-left tile for an entity; the tile itself for a Tiny occupant or a layer badge; the tile it is drawn on for an overhang.</param>
/// <param name="EntityId">-1 for a layer badge or a shadow; the overhang's index in the overhang list for an overhang.</param>
/// <param name="Size">The footprint in tiles; 1x1 for a Tiny occupant, a layer badge, an overhang or a shadow.</param>
/// <param name="LinkMask">A shadow's Cardinal mask (SpriteLinks): which of its four neighbours are shadowed too; 0 for every other kind.</param>
public readonly record struct MapDrawItem(MapDrawItemKind Kind, int EntityId, int MapX, int MapY, Vector2Byte Size, bool HasHigherLayer = false, bool HasLowerLayer = false, byte LinkMask = 0);

/// <summary>A wall's face or top drawn live, in the row walk, because it covers a tile something can stand on.</summary>
/// <param name="WallX">The wall's own tile, whose row the piece is drawn in.</param>
/// <param name="AnchorX">The tile the piece sits on: the wall's own for a face, RaisedRows above it for a top.</param>
public readonly record struct MapOverhang(int WallX, int WallY, int AnchorX, int AnchorY, MapVisual Visual, bool IsTop)
{
    /// <summary>Row by row, then faces before tops (a top sits on its face), then left to right -- the order the walk draws them in.</summary>
    public static int CompareDrawOrder(MapOverhang first, MapOverhang second)
    {
        var byRow = first.WallY.CompareTo(second.WallY);
        if (byRow != 0)
        {
            return byRow;
        }

        var byPart = first.IsTop.CompareTo(second.IsTop);
        return byPart != 0 ? byPart : first.WallX.CompareTo(second.WallX);
    }
}

/// <summary>
/// Decides what the map's occupant pass draws and in what order, so MapRenderer only renders it and the order can be
/// tested without a window.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rows top to bottom, each row left to right.</b> Anything that stands up is drawn in the row of the lowest tile of
/// its footprint, and its sprite may reach up (and sideways) past it, so a later row overlaps an earlier one and never
/// the reverse: a goblin south of the player draws over the player's feet, and the player's head over the row above.
/// Blocking and Phasing occupants are drawn from the tile the projection anchors their footprint at (AnchorTileOf: the
/// bottom-left tile in 3/4); a corpse lies on the floor
/// and keeps its top-left anchor, so it is drawn ahead of anything standing on its lower tiles. The Tiny sub-grid is
/// single-tile.
/// </para>
/// <para>
/// <b>Overscan.</b> The walk covers the grid widened by the projection's reach box (TileOverscan.Reaching), the
/// farthest anything may draw from its anchor tile (which a Huge 3x3 footprint fills), so an entity anchored just outside the grid still draws the part
/// that reaches into view. Tiny occupants and layer badges, which stay inside their tile, are only planned for the
/// grid itself.
/// </para>
/// <para>
/// <b>Walls' overhangs first in their row.</b> A wall's face or top that covers a tile something can stand on (see
/// MapRenderer's structure pass) is drawn at the start of the wall's own row: over everything standing behind it in the
/// rows above, under anything standing beside it in its own row.
/// </para>
/// <para>
/// <b>Shadows after their row.</b> While Ground is shown, each grid tile the Flying layer occupies gets a shadow, planned
/// after its row's occupants: it lies over everything on its tile, and anything anchored in a lower row draws over it.
/// Its link mask reads the tiles one past the grid too, so a shadow the screen's edge cuts stays joined.
/// </para>
/// <para>
/// <b>Layer badges last.</b> They describe a tile, and a later row's tall sprite would paint over them, so they are
/// planned after every occupant, from a second scan of the grid over the other layers.
/// </para>
/// <para>
/// <b>Only occupied tiles are visited.</b> The walk reads the map's occupied cells (IMapViewQuery.GetOccupiedCellsIn),
/// whose order is the walk's own, so an empty or off-map tile costs nothing but its bit in a column mask.
/// </para>
/// </remarks>
public sealed class MapDrawOrder
{
    private readonly List<MapDrawItem> _items = [];
    private readonly List<MapDrawItem> _phasingOccupants = [];

    /// <summary>The grid's shadowed tiles, Y then X, as the walk emits them.</summary>
    private readonly List<Point> _shadowTiles = [];

    /// <summary>Whether each tile of the grid grown by one on every side is shadowed, row-major; read for the link masks.</summary>
    private bool[] _shadowedTiles = [];

    private int _shadowedTilesWidth;

    /// <summary>The last Plan's items, in draw order. Reused by the next Plan.</summary>
    public IReadOnlyList<MapDrawItem> Items => _items;

    /// <param name="grid">The tiles the view shows: Tiny occupants, shadows and layer badges are planned only there.</param>
    /// <param name="walk">The grid widened by the reach box (TileOverscan.Reaching), so anything anchored outside the view that reaches into it is planned.</param>
    /// <param name="projection">Decides the band each tile is drawn in; bands are planned in increasing order.</param>
    /// <param name="layerCount">How many map layers there are, for which layers count as above and below mapLayer.</param>
    /// <param name="overhangs">The walls' live faces and tops, sorted by MapOverhang.CompareDrawOrder; each row's are planned ahead of its occupants.</param>
    public void Plan(IMapViewQuery map, TileRegion grid, TileRegion walk, ITileProjection projection, int mapLayer, int layerCount, IReadOnlyList<MapOverhang> overhangs)
    {
        _items.Clear();

        var allLayersMask = (1 << layerCount) - 1;
        var shadowCastingLayerMask = FlyingShadows.CastingLayerMaskOnto(mapLayer, layerCount);
        var higherLayerMask = allLayersMask & ~((1 << (mapLayer + 1)) - 1) & ~shadowCastingLayerMask;
        var lowerLayerMask = (1 << mapLayer) - 1;
        var nextOverhang = 0;
        var nextShadow = 0;
        var gridOrigin = new Point(grid.MinX, grid.MinY);
        CollectShadows(map, grid, shadowCastingLayerMask);
        var occupiedCells = map.GetOccupiedCellsIn(walk.MinX, walk.MinY, walk.MaxXExclusive, walk.MaxYExclusive, mapLayer);
        var hasOccupiedCell = occupiedCells.MoveNext();

        var lastBand = projection.DrawBandOf(new Point(walk.MinX, walk.MaxYExclusive - 1));
        for (var band = projection.DrawBandOf(new Point(walk.MinX, walk.MinY)); band <= lastBand; band++)
        {
            while (nextOverhang < overhangs.Count && BandOf(projection, overhangs[nextOverhang]) <= band)
            {
                var overhang = overhangs[nextOverhang];
                if (BandOf(projection, overhang) == band && walk.Contains(overhang.WallX, overhang.WallY))
                {
                    _items.Add(new MapDrawItem(MapDrawItemKind.Overhang, nextOverhang, overhang.AnchorX, overhang.AnchorY, new Vector2Byte(1, 1)));
                }

                nextOverhang++;
            }

            while (hasOccupiedCell && projection.DrawBandOf(new Point(occupiedCells.Current.Position.X, occupiedCells.Current.Position.Y)) == band)
            {
                var cell = occupiedCells.Current;
                if (walk.Contains(cell.Position.X, cell.Position.Y))
                {
                    PlanTile(map, projection, cell.Position, cell.Occupants, isInGrid: grid.Contains(cell.Position.X, cell.Position.Y));
                }

                hasOccupiedCell = occupiedCells.MoveNext();
            }

            while (nextShadow < _shadowTiles.Count && projection.DrawBandOf(_shadowTiles[nextShadow]) == band)
            {
                var tile = _shadowTiles[nextShadow];
                _items.Add(new MapDrawItem(MapDrawItemKind.Shadow, -1, tile.X, tile.Y, new Vector2Byte(1, 1), LinkMask: ShadowMaskAt(tile.X - gridOrigin.X + 1, tile.Y - gridOrigin.Y + 1)));
                nextShadow++;
            }
        }

        foreach (var column in map.GetOccupiedColumnsIn(grid.MinX, grid.MinY, grid.MaxXExclusive, grid.MaxYExclusive, (byte)(higherLayerMask | lowerLayerMask)))
        {
            if (!grid.Contains(column.X, column.Y))
            {
                continue;
            }

            _items.Add(new MapDrawItem(MapDrawItemKind.LayerBadge, -1, column.X, column.Y, new Vector2Byte(1, 1), (column.LayerMask & higherLayerMask) != 0, (column.LayerMask & lowerLayerMask) != 0));
        }
    }

    private static int BandOf(ITileProjection projection, MapOverhang overhang) => projection.DrawBandOf(new Point(overhang.WallX, overhang.WallY));

    /// <summary>Marks every tile of the grid, and one past it on every side, that the shadow-casting layers occupy, and lists the grid's own; nothing when no layer casts shadows.</summary>
    private void CollectShadows(IMapViewQuery map, TileRegion grid, byte shadowCastingLayerMask)
    {
        _shadowTiles.Clear();
        if (shadowCastingLayerMask == 0)
        {
            return;
        }

        _shadowedTilesWidth = grid.MaxXExclusive - grid.MinX + 2;
        var tileCount = _shadowedTilesWidth * (grid.RowCount + 2);
        if (_shadowedTiles.Length < tileCount)
        {
            _shadowedTiles = new bool[tileCount];
        }
        else
        {
            Array.Clear(_shadowedTiles, 0, tileCount);
        }

        foreach (var column in map.GetOccupiedColumnsIn(grid.MinX - 1, grid.MinY - 1, grid.MaxXExclusive + 1, grid.MaxYExclusive + 1, shadowCastingLayerMask))
        {
            var gridX = column.X - grid.MinX;
            var gridY = column.Y - grid.MinY;
            _shadowedTiles[gridX + 1 + (gridY + 1) * _shadowedTilesWidth] = true;
            if (grid.Contains(column.X, column.Y))
            {
                _shadowTiles.Add(new Point(column.X, column.Y));
            }
        }
    }

    /// <summary>The Cardinal mask (SpriteLinks) of the tile at (x, y) of the grown grid: which of its four neighbours are shadowed.</summary>
    private byte ShadowMaskAt(int x, int y) => (byte)(
        (_shadowedTiles[x + (y - 1) * _shadowedTilesWidth] ? SpriteLinks.North : 0) |
        (_shadowedTiles[x + 1 + y * _shadowedTilesWidth] ? SpriteLinks.East : 0) |
        (_shadowedTiles[x + (y + 1) * _shadowedTilesWidth] ? SpriteLinks.South : 0) |
        (_shadowedTiles[x - 1 + y * _shadowedTilesWidth] ? SpriteLinks.West : 0));

    /// <summary>The tile's floor-level occupants (corpses, Tiny), then its Blocking occupant, then its Phasing ones -- each only from its anchor tile.</summary>
    private void PlanTile(IMapViewQuery map, ITileProjection projection, Vector3Int tile, ReadOnlySpan<int> occupants, bool isInGrid)
    {
        var mapX = tile.X;
        var mapY = tile.Y;
        var blockingEntityId = map.GetBlockingEntityId(tile);
        _phasingOccupants.Clear();

        foreach (var entityId in occupants)
        {
            if (entityId == blockingEntityId || !map.TryGetOccupant(entityId, out var occupant))
            {
                continue;
            }

            if ((occupant.Kind & NonBlockingKind.Phasing) != 0)
            {
                if (IsAnchorTile(projection, occupant, mapX, mapY))
                {
                    _phasingOccupants.Add(new MapDrawItem(MapDrawItemKind.Phasing, entityId, occupant.Position.X, occupant.Position.Y, occupant.Size));
                }

                continue;
            }

            if ((occupant.Kind & NonBlockingKind.Tiny) != 0)
            {
                if (isInGrid)
                {
                    _items.Add(new MapDrawItem(MapDrawItemKind.Tiny, entityId, mapX, mapY, new Vector2Byte(1, 1)));
                }

                continue;
            }

            if (!occupant.IsDead && occupant.Position.X == mapX && occupant.Position.Y == mapY)
            {
                _items.Add(new MapDrawItem(MapDrawItemKind.FloorObject, entityId, occupant.Position.X, occupant.Position.Y, occupant.Size));
                continue;
            }

            if (occupant.IsDead && occupant.Position.X == mapX && occupant.Position.Y == mapY)
            {
                _items.Add(new MapDrawItem(MapDrawItemKind.Corpse, entityId, occupant.Position.X, occupant.Position.Y, occupant.Size));
            }
        }

        if (blockingEntityId != -1 && map.TryGetOccupant(blockingEntityId, out var blocking) && IsAnchorTile(projection, blocking, mapX, mapY))
        {
            _items.Add(new MapDrawItem(MapDrawItemKind.Blocking, blockingEntityId, blocking.Position.X, blocking.Position.Y, blocking.Size));
        }

        _items.AddRange(_phasingOccupants);
    }

    private static bool IsAnchorTile(ITileProjection projection, OccupantView occupant, int mapX, int mapY) =>
        projection.AnchorTileOf(new Point(occupant.Position.X, occupant.Position.Y), new Point(occupant.Size.X, occupant.Size.Y)) == new Point(mapX, mapY);
}
