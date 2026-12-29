using System.Runtime.InteropServices;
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

    /// <summary>A living Phasing occupant, drawn translucently over the Blocking one, from its footprint's anchor tile (ITileProjection.AnchorTileOf).</summary>
    Phasing,


    /// <summary>A wall's face or top that covers a tile something can stand on, drawn at the start of its wall's band, ahead of that band's occupants.</summary>
    Overhang,

    /// <summary>A slab or pillar of a wall (TileWallSlab), drawn among what stands by the depth of its own ground.</summary>
    WallSlab,

    /// <summary>A Ground tile something on the Flying layer covers, with the piece of the shadow set its LinkMask picks.</summary>
    Shadow,
}

/// <summary>One thing the map draws, in the order it must be drawn.</summary>
/// <param name="MapX">The footprint's top-left tile for an entity; the tile itself for a Tiny occupant; the tile it is drawn on for an overhang.</param>
/// <param name="EntityId">-1 for a shadow; the piece's index in its list for an overhang or a wall slab.</param>
/// <param name="Size">The footprint in tiles; 1x1 for a Tiny occupant, an overhang or a shadow.</param>
/// <param name="LinkMask">A shadow's Cardinal mask (SpriteLinks): which of its four neighbours are shadowed too; 0 for every other kind.</param>
/// <param name="SlideOffset">How far in tiles from its footprint it is drawn, mid-step (MapEntityMotion); a shadow's is its caster's.</param>
public readonly record struct MapDrawItem(MapDrawItemKind Kind, int EntityId, int MapX, int MapY, Vector2Byte Size, byte LinkMask = 0, Vector2 SlideOffset = default)
{
    /// <summary>Whether it is an entity, which is drawn, and picked, only where the sight can see it (IMapSight.CanSee).</summary>
    public bool IsEntity =>
        Kind is MapDrawItemKind.Corpse or MapDrawItemKind.FloorObject or MapDrawItemKind.Tiny or MapDrawItemKind.Blocking or MapDrawItemKind.Phasing;
}

/// <summary>A wall's face or top drawn live, among what stands, because it covers a tile something can stand on.</summary>
/// <param name="WallX">The wall's own tile, whose band the piece is drawn in.</param>
/// <param name="AnchorX">The tile the piece sits on: the wall's own for a face, RaisedRows above it for a top.</param>
/// <param name="IsUnderTop">Whether it is the face of a wall that has a top too, which stands for the whole wall when it is cut low.</param>
/// <param name="HiddenTile">The tile nearest the wall it covers that something can stand on; null for one that covers only walls.</param>
public readonly record struct MapOverhang(int WallX, int WallY, int AnchorX, int AnchorY, MapVisual Visual, bool IsTop, bool IsUnderTop = false, Point? HiddenTile = null);

/// <summary>
/// Decides what the map's occupant pass draws and in what order, so MapRenderer only renders it and the order can be
/// tested without a window.
/// </summary>
/// <remarks>
/// <para>
/// <b>Bands back to front, in any projection.</b> Every item is planned into one list, counted into the bucket of its draw
/// band, and each bucket ordered by MapBandItem.CompareWithinBand. What stands up -- creatures and walls' slabs alike -- is
/// ordered by how near the viewer its ground is (ITileProjection.DepthOf), its band the one whose single-tile occupants stand
/// at or just behind that depth; its sprite may reach up and sideways past its ground, so what is nearer the viewer draws over
/// what is farther and never the reverse. What lies on the floor (corpses, item piles, Tiny occupants) is drawn in the band
/// of its top-left tile, ahead of what stands there.
/// </para>
/// <para>
/// <b>Floor under what stands on several tiles.</b> Something larger than a tile, or mid-step between two, also covers tiles
/// of later bands. What lies on those is drawn in its band instead of theirs, so a corpse never covers the feet standing on it.
/// </para>
/// <para>
/// <b>Mid-step.</b> An entity sliding between tiles (MapEntityMotion) stands at the depth it is drawn at, so it changes places
/// with another only as it passes it.
/// </para>
/// <para>
/// <b>Overscan.</b> The walk covers the grid widened by the projection's reach box (TileOverscan.Reaching), the
/// farthest anything may draw from its anchor tile (which a Huge 3x3 footprint fills), so an entity anchored just outside the grid still draws the part
/// that reaches into view. Tiny occupants, which stay inside their tile, are only planned for the grid itself.
/// </para>
/// <para>
/// <b>Walls' overhangs first in their band.</b> A wall's face or top that covers a tile something can stand on is drawn at the
/// start of the wall's own band, faces before tops: over everything standing behind it, under anything standing beside it.
/// </para>
/// <para>
/// <b>Shadows.</b> While Ground is shown, each grid tile the Flying layer occupies gets a shadow. Where what stands hides its
/// ground (ITileProjection.UprightSpritesFillTheirGround) it is planned after everything in its band, or nothing of it would
/// show; elsewhere it lies on the floor. Its link mask reads the tiles one past the grid too, so a shadow the screen's edge
/// cuts stays joined.
/// </para>

/// <para>
/// <b>Only occupied tiles are visited.</b> The walk reads the map's occupied cells (IMapViewQuery.GetOccupiedCellsIn), so an
/// empty or off-map tile costs nothing but its bit in a column mask.
/// </para>
/// <para>
/// <b>Only what is shown is planned.</b> An entity the sight doesn't show is passed over before anything is read of it, so a
/// crowd in the dark costs a question each, and whoever draws or picks from the plan need not ask again.
/// </para>
/// </remarks>
public sealed class MapDrawOrder
{
    private readonly List<MapDrawItem> _items = [];
    private readonly List<MapDrawItem> _phasingOccupants = [];
    private readonly List<MapBandItem> _bandedItems = [];
    private MapBandItem[] _sortedItems = [];
    private int[] _bucketStarts = [];

    /// <summary>The grid's shadowed tiles, Y then X.</summary>
    private readonly List<Point> _shadowTiles = [];

    /// <summary>Whether each tile of the grid grown by one on every side is shadowed, row-major; read for the link masks.</summary>
    private bool[] _shadowedTiles = [];

    /// <summary>How far each shadowed tile's caster is drawn from its tile, mid-step, laid out as _shadowedTiles; read only while something slides.</summary>
    private Vector2[] _shadowOffsets = [];

    /// <summary>The earliest band of anything standing on each tile whose own band is later (DrawFloorUnderWhatStandsOnIt).</summary>
    private readonly Dictionary<(int X, int Y), int> _standingBandByTile = [];

    private MapEntityMotion _motion = MapEntityMotion.None;

    private IMapSight _sight = FullMapSight.Instance;

    /// <summary>Whether this plan holds what the sight makes out below (PlanCreaturesBelow) rather than what it sees.</summary>
    private bool _plansCreaturesBelow;

    private int _shadowedTilesWidth;

    /// <summary>The last Plan's items, in draw order; good until the next Plan.</summary>
    public ReadOnlySpan<MapDrawItem> Items => CollectionsMarshal.AsSpan(_items);

    /// <param name="grid">The tiles the view shows: Tiny occupants and shadows are planned only there.</param>
    /// <param name="walk">The grid widened by the reach box (TileOverscan.Reaching), so anything anchored outside the view that reaches into it is planned.</param>
    /// <param name="projection">Decides the band and depth everything is drawn at.</param>
    /// <param name="layerCount">How many map layers there are, for which cast shadows onto mapLayer.</param>
    /// <param name="overhangs">The walls' live faces and tops, in any order.</param>
    /// <param name="slabs">The walls' slabs and pillars, in any order.</param>
    /// <param name="motion">Where what is mid-step is drawn.</param>
    /// <param name="sight">Which entities may be drawn (IMapSight.CanSee): no other is planned.</param>
    public void Plan(IMapViewQuery map, TileRegion grid, TileRegion walk, ITileProjection projection, int mapLayer, int layerCount, ReadOnlySpan<MapOverhang> overhangs, ReadOnlySpan<TileWallSlab> slabs, MapEntityMotion motion, IMapSight sight)
    {
        Begin(motion, sight, plansCreaturesBelow: false);

        CollectShadows(map, grid, FlyingShadows.CastingLayerMaskOnto(mapLayer, layerCount));

        AddWalls(projection, overhangs, slabs);
        AddOccupants(map, grid, walk, projection, mapLayer);
        var shadowLayer = projection.UprightSpritesFillTheirGround ? MapBandLayer.OverEverything : MapBandLayer.OnFloor;
        foreach (var tile in _shadowTiles)
        {
            var band = projection.DrawBandOf(tile);
            Add(ShadowItemAt(grid, tile), shadowLayer, band, band);
        }

        SortIntoItems(projection);
    }

    /// <summary>Plans only the entities anchored in region that sight sees, in the order Plan draws them: no walls or shadows, for a reader that picks one (MapEntityPicker).</summary>
    public void PlanEntities(IMapViewQuery map, TileRegion region, ITileProjection projection, int mapLayer, MapEntityMotion motion, IMapSight sight)
    {
        Begin(motion, sight, plansCreaturesBelow: false);
        AddOccupants(map, region, region, projection, mapLayer);
        SortIntoItems(projection);
    }

    /// <summary>PlanEntities for the creatures sight makes out on mapLayer from above it (IMapSight.MakesOutBelow).</summary>
    public void PlanCreaturesBelow(IMapViewQuery map, TileRegion region, ITileProjection projection, int mapLayer, MapEntityMotion motion, IMapSight sight)
    {
        Begin(motion, sight, plansCreaturesBelow: true);
        AddOccupants(map, region, region, projection, mapLayer);
        SortIntoItems(projection);
    }

    private void Begin(MapEntityMotion motion, IMapSight sight, bool plansCreaturesBelow)
    {
        _items.Clear();
        _bandedItems.Clear();
        _motion = motion;
        _sight = sight;
        _plansCreaturesBelow = plansCreaturesBelow;
    }

    private bool IsShown(int entityId) => _plansCreaturesBelow ? _sight.MakesOutBelow(entityId) : _sight.CanSee(entityId);

    private void AddWalls(ITileProjection projection, ReadOnlySpan<MapOverhang> overhangs, ReadOnlySpan<TileWallSlab> slabs)
    {
        for (var index = 0; index < overhangs.Length; index++)
        {
            ref readonly var overhang = ref overhangs[index];
            var band = projection.DrawBandOf(new Point(overhang.WallX, overhang.WallY));
            Add(new MapDrawItem(MapDrawItemKind.Overhang, index, overhang.AnchorX, overhang.AnchorY, new Vector2Byte(1, 1)), overhang.IsTop ? MapBandLayer.WallTop : MapBandLayer.WallFace, band, band);
        }

        for (var index = 0; index < slabs.Length; index++)
        {
            var piece = slabs[index].Piece;
            Add(new MapDrawItem(MapDrawItemKind.WallSlab, index, piece.WallX, piece.WallY, new Vector2Byte(1, 1)), MapBandLayer.Standing, BandAt(piece.Depth), piece.Depth);
        }
    }

    private void AddOccupants(IMapViewQuery map, TileRegion grid, TileRegion walk, ITileProjection projection, int mapLayer)
    {
        _standingBandByTile.Clear();
        foreach (var cell in map.GetOccupiedCellsIn(walk.MinX, walk.MinY, walk.MaxXExclusive, walk.MaxYExclusive, mapLayer))
        {
            if (!walk.Contains(cell.Position.X, cell.Position.Y))
            {
                continue;
            }

            var firstItem = _items.Count;
            PlanTile(map, projection, cell.Position, cell.Occupants, isInGrid: grid.Contains(cell.Position.X, cell.Position.Y));
            for (var itemIndex = firstItem; itemIndex < _items.Count; itemIndex++)
            {
                var item = _items[itemIndex];
                if (item.Kind is MapDrawItemKind.Blocking or MapDrawItemKind.Phasing)
                {
                    AddStanding(projection, item);
                }
                else
                {
                    var band = projection.DrawBandOf(new Point(item.MapX, item.MapY));
                    Add(item, MapBandLayer.OnFloor, band, band);
                }
            }

            _items.RemoveRange(firstItem, _items.Count - firstItem);
        }

        DrawFloorUnderWhatStandsOnIt();
    }

    private void Add(in MapDrawItem item, MapBandLayer layer, int band, float depth) => _bandedItems.Add(new MapBandItem(item, layer, band, depth, _bandedItems.Count));

    /// <summary>The band whose single-tile occupants stand at depth, or are the next behind it.</summary>
    private static int BandAt(float depth) => (int)MathF.Floor(depth);

    /// <summary>Adds what stands at the depth it is drawn at, noting each tile under it that belongs to a later band.</summary>
    private void AddStanding(ITileProjection projection, in MapDrawItem item)
    {
        var ground = MapBandItem.GroundOf(item);
        var depth = projection.DepthOf(ground);
        var band = BandAt(depth);
        Add(item, MapBandLayer.Standing, band, depth);

        if (item.Size.X == 1 && item.Size.Y == 1 && item.SlideOffset == Vector2.Zero)
        {
            return;
        }

        var bottomRight = ground.BottomRight;
        for (var y = (int)MathF.Floor(ground.TopLeft.Y); y < bottomRight.Y; y++)
        {
            for (var x = (int)MathF.Floor(ground.TopLeft.X); x < bottomRight.X; x++)
            {
                if (projection.DrawBandOf(new Point(x, y)) > band && (!_standingBandByTile.TryGetValue((x, y), out var earliest) || band < earliest))
                {
                    _standingBandByTile[(x, y)] = band;
                }
            }
        }
    }

    /// <summary>Moves what lies on the floor under something standing in an earlier band to that band, so it is drawn before it.</summary>
    private void DrawFloorUnderWhatStandsOnIt()
    {
        if (_standingBandByTile.Count == 0)
        {
            return;
        }

        foreach (ref var banded in CollectionsMarshal.AsSpan(_bandedItems))
        {
            if (banded.Layer != MapBandLayer.OnFloor)
            {
                continue;
            }

            var band = banded.Band;
            for (var y = banded.Item.MapY; y < banded.Item.MapY + banded.Item.Size.Y; y++)
            {
                for (var x = banded.Item.MapX; x < banded.Item.MapX + banded.Item.Size.X; x++)
                {
                    if (_standingBandByTile.TryGetValue((x, y), out var standingBand))
                    {
                        band = Math.Min(band, standingBand);
                    }
                }
            }

            if (band != banded.Band)
            {
                banded = banded with { Band = band };
            }
        }
    }

    /// <summary>Counts _bandedItems into a bucket per band, orders each bucket, and appends them all to _items.</summary>
    private void SortIntoItems(ITileProjection projection)
    {
        if (_bandedItems.Count == 0)
        {
            return;
        }

        var bandedItems = CollectionsMarshal.AsSpan(_bandedItems);
        var firstBand = int.MaxValue;
        var lastBand = int.MinValue;
        foreach (ref readonly var banded in bandedItems)
        {
            firstBand = Math.Min(firstBand, banded.Band);
            lastBand = Math.Max(lastBand, banded.Band);
        }

        var bucketCount = lastBand - firstBand + 2;
        if (_bucketStarts.Length < bucketCount)
        {
            _bucketStarts = new int[bucketCount];
        }
        else
        {
            Array.Clear(_bucketStarts, 0, bucketCount);
        }

        foreach (ref readonly var banded in bandedItems)
        {
            _bucketStarts[banded.Band - firstBand + 1]++;
        }

        for (var bucket = 1; bucket < bucketCount; bucket++)
        {
            _bucketStarts[bucket] += _bucketStarts[bucket - 1];
        }

        if (_sortedItems.Length < bandedItems.Length)
        {
            _sortedItems = new MapBandItem[bandedItems.Length];
        }

        foreach (ref readonly var banded in bandedItems)
        {
            _sortedItems[_bucketStarts[banded.Band - firstBand]++] = banded;
        }

        var bandStart = 0;
        while (bandStart < bandedItems.Length)
        {
            var bandEnd = bandStart + 1;
            while (bandEnd < bandedItems.Length && _sortedItems[bandEnd].Band == _sortedItems[bandStart].Band)
            {
                bandEnd++;
            }

            for (var index = bandStart + 1; index < bandEnd; index++)
            {
                if (MapBandItem.CompareWithinBand(_sortedItems[index - 1], _sortedItems[index], projection) <= 0)
                {
                    continue;
                }

                var moving = _sortedItems[index];
                var into = index - 1;
                while (into >= bandStart && MapBandItem.CompareWithinBand(_sortedItems[into], moving, projection) > 0)
                {
                    _sortedItems[into + 1] = _sortedItems[into];
                    into--;
                }

                _sortedItems[into + 1] = moving;
            }

            for (var index = bandStart; index < bandEnd; index++)
            {
                _items.Add(_sortedItems[index].Item);
            }

            bandStart = bandEnd;
        }
    }

    private MapDrawItem ShadowItemAt(TileRegion grid, Point tile)
    {
        var column = tile.X - grid.MinX + 1;
        var row = tile.Y - grid.MinY + 1;
        return new MapDrawItem(MapDrawItemKind.Shadow, -1, tile.X, tile.Y, new Vector2Byte(1, 1), LinkMask: ShadowMaskAt(column, row),
            SlideOffset: _motion.IsAnythingSliding ? _shadowOffsets[column + row * _shadowedTilesWidth] : Vector2.Zero);
    }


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

        if (_motion.IsAnythingSliding && _shadowOffsets.Length < tileCount)
        {
            _shadowOffsets = new Vector2[tileCount];
        }

        foreach (var column in map.GetOccupiedColumnsIn(grid.MinX - 1, grid.MinY - 1, grid.MaxXExclusive + 1, grid.MaxYExclusive + 1, shadowCastingLayerMask))
        {
            var gridX = column.X - grid.MinX;
            var gridY = column.Y - grid.MinY;
            _shadowedTiles[gridX + 1 + (gridY + 1) * _shadowedTilesWidth] = true;
            if (_motion.IsAnythingSliding)
            {
                _shadowOffsets[gridX + 1 + (gridY + 1) * _shadowedTilesWidth] = CasterOffsetAt(map, column.X, column.Y);
            }

            if (grid.Contains(column.X, column.Y))
            {
                _shadowTiles.Add(new Point(column.X, column.Y));
            }
        }
    }

    /// <summary>How far what flies over (x, y) is drawn from its tile: the first mid-step one's, or nothing.</summary>
    private Vector2 CasterOffsetAt(IMapViewQuery map, int x, int y)
    {
        foreach (var entityId in map.GetOccupants(new Vector3Int(x, y, (int)MapLayer.Flying)))
        {
            if (map.TryGetOccupant(entityId, out var occupant) && _motion.OffsetOf(entityId, occupant.Position) is var offset && offset != Vector2.Zero)
            {
                return offset;
            }
        }

        return Vector2.Zero;
    }

    /// <summary>The Cardinal mask (SpriteLinks) of the tile at (x, y) of the grown grid: which of its four neighbours are shadowed, and move with it.</summary>
    private byte ShadowMaskAt(int x, int y)
    {
        var index = x + y * _shadowedTilesWidth;
        return (byte)(
            (IsJoinedShadow(index, index - _shadowedTilesWidth) ? SpriteLinks.North : 0) |
            (IsJoinedShadow(index, index + 1) ? SpriteLinks.East : 0) |
            (IsJoinedShadow(index, index + _shadowedTilesWidth) ? SpriteLinks.South : 0) |
            (IsJoinedShadow(index, index - 1) ? SpriteLinks.West : 0));
    }

    private bool IsJoinedShadow(int index, int neighbourIndex) =>
        _shadowedTiles[neighbourIndex] && (!_motion.IsAnythingSliding || _shadowOffsets[index] == _shadowOffsets[neighbourIndex]);

    /// <summary>The tile's floor-level occupants (corpses, Tiny), then its Blocking occupant, then its Phasing ones -- each only from its anchor tile.</summary>
    private void PlanTile(IMapViewQuery map, ITileProjection projection, Vector3Int tile, ReadOnlySpan<int> occupants, bool isInGrid)
    {
        var mapX = tile.X;
        var mapY = tile.Y;
        var blockingEntityId = map.GetBlockingEntityId(tile);
        _phasingOccupants.Clear();

        foreach (var entityId in occupants)
        {
            if (entityId == blockingEntityId || !IsShown(entityId) || !map.TryGetOccupant(entityId, out var occupant))
            {
                continue;
            }

            if (!occupant.IsDead && (occupant.Kind & NonBlockingKind.Phasing) != 0)
            {
                if (IsAnchorTile(projection, occupant, mapX, mapY))
                {
                    _phasingOccupants.Add(new MapDrawItem(MapDrawItemKind.Phasing, entityId, occupant.Position.X, occupant.Position.Y, occupant.Size, SlideOffset: _motion.OffsetOf(entityId, occupant.Position)));
                }

                continue;
            }

            if ((occupant.Kind & NonBlockingKind.Tiny) != 0)
            {
                if (isInGrid)
                {
                    _items.Add(new MapDrawItem(MapDrawItemKind.Tiny, entityId, mapX, mapY, new Vector2Byte(1, 1), SlideOffset: _motion.OffsetOf(entityId, occupant.Position)));
                }

                continue;
            }

            if (!occupant.IsDead && occupant.Position.X == mapX && occupant.Position.Y == mapY)
            {
                _items.Add(new MapDrawItem(MapDrawItemKind.FloorObject, entityId, occupant.Position.X, occupant.Position.Y, occupant.Size, SlideOffset: _motion.OffsetOf(entityId, occupant.Position)));
                continue;
            }

            if (occupant.IsDead && occupant.Position.X == mapX && occupant.Position.Y == mapY)
            {
                _items.Add(new MapDrawItem(MapDrawItemKind.Corpse, entityId, occupant.Position.X, occupant.Position.Y, occupant.Size));
            }
        }

        if (blockingEntityId != -1 && IsShown(blockingEntityId) && map.TryGetOccupant(blockingEntityId, out var blocking) && IsAnchorTile(projection, blocking, mapX, mapY))
        {
            _items.Add(new MapDrawItem(MapDrawItemKind.Blocking, blockingEntityId, blocking.Position.X, blocking.Position.Y, blocking.Size, SlideOffset: _motion.OffsetOf(blockingEntityId, blocking.Position)));
        }

        _items.AddRange(_phasingOccupants);
    }

    private static bool IsAnchorTile(ITileProjection projection, OccupantView occupant, int mapX, int mapY) =>
        projection.AnchorTileOf(new Point(occupant.Position.X, occupant.Position.Y), new Point(occupant.Size.X, occupant.Size.Y)) == new Point(mapX, mapY);
}

/// <summary>What is drawn over what within one band, lowest first.</summary>
internal enum MapBandLayer : byte
{
    WallFace,
    WallTop,
    OnFloor,
    Standing,
    OverEverything,
}

/// <summary>A planned item with the band it is drawn in, how near the viewer its ground is, and the order it was planned in.</summary>
internal readonly record struct MapBandItem(MapDrawItem Item, MapBandLayer Layer, int Band, float Depth, int Sequence)
{
    /// <summary>By layer, then the nearer the viewer later, then the greater x later, then the order planned.</summary>
    /// <remarks>Two at the same depth, one of them on ground longer one way than the other, are told apart by which stands in front.</remarks>
    public static int CompareWithinBand(in MapBandItem first, in MapBandItem second, ITileProjection projection)
    {
        if (first.Layer != second.Layer)
        {
            return first.Layer.CompareTo(second.Layer);
        }

        var byDepth = first.Depth.CompareTo(second.Depth);
        if (byDepth != 0)
        {
            return byDepth;
        }

        if (first.Item.Size.X != first.Item.Size.Y || second.Item.Size.X != second.Item.Size.Y)
        {
            var firstGround = GroundOf(first.Item);
            var secondGround = GroundOf(second.Item);
            if (projection.IsInFrontOf(firstGround, secondGround))
            {
                return 1;
            }

            if (projection.IsInFrontOf(secondGround, firstGround))
            {
                return -1;
            }
        }

        var byX = first.Item.MapX.CompareTo(second.Item.MapX);
        return byX != 0 ? byX : first.Sequence.CompareTo(second.Sequence);
    }

    public static TileGround GroundOf(in MapDrawItem item) =>
        new(new Vector2(item.MapX, item.MapY) + item.SlideOffset, new Vector2(item.Size.X, item.Size.Y));
}
