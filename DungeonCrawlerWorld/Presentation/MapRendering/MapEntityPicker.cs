using Engine.Math;
using Game.Modules.ItemPiles;
using Game.Views;
using Microsoft.Xna.Framework;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>What a pointer reader may pick.</summary>
public enum MapPickTarget : byte
{
    /// <summary>Any entity drawn there: selecting, the context menu, Target mode's mark.</summary>
    Anything,

    /// <summary>Any but the player, who never comes between the pointer and what is behind them: a press that walks.</summary>
    AnythingButPlayer,

    /// <summary>What a drop there would go into, when that is the front-most thing drawn: a container, a corpse or a shop, never the player.</summary>
    DropReceiver,
}

/// <summary>An entity picked by its drawn sprite or its item label.</summary>
/// <param name="Tile">The tile of its footprint nearest the ground under the pointer, which is where it was picked at for every rule that reads tiles.</param>
/// <param name="Position">Its footprint's top-left tile.</param>
public readonly record struct MapEntityPick(int EntityId, Vector3Int Tile, Point Position, Vector2Byte Size)
{
    /// <summary>Whether its item label was under the pointer (MapItemLabels), not its sprite.</summary>
    public bool IsOnItemLabel { get; init; }

    /// <summary>Whether a drop on its item label is refused: a drop on its tile would go into something else there. Asked only for MapPickTarget.DropReceiver.</summary>
    public bool RefusesDrop { get; init; }
}

/// <summary>Finds the entity drawn under the pointer: the one answer every pointer reader asks (MapViewState.EntityPicker).</summary>
public interface IMapEntityPicker
{
    /// <summary>The front-most entity the player sees on mapLayer whose item label or drawn sprite is under pointerPosition; false when the ground is.</summary>
    /// <param name="viewPosition">The screen position of the map view's top-left corner.</param>
    bool TryPick(Point pointerPosition, Vector2 viewPosition, int mapLayer, MapPickTarget target, out MapEntityPick pick);
}

/// <summary>Picks nothing: every pointer reader falls back to the tile under the pointer.</summary>
public sealed class NoMapEntityPicker : IMapEntityPicker
{
    public static readonly NoMapEntityPicker Instance = new();

    public bool TryPick(Point pointerPosition, Vector2 viewPosition, int mapLayer, MapPickTarget target, out MapEntityPick pick)
    {
        pick = default;
        return false;
    }
}

/// <summary>Picks by what MapRenderer draws: the same order (MapDrawOrder), looks and places (MapEntityLayout).</summary>
/// <remarks>
/// <para>
/// An entity is picked by the box around its sprite's opaque pixels, where it is drawn mid-step; one drawn as a glyph by the
/// ground of its footprint (an item's by the corner it lies in), and a Tiny one by its cell of the tile's sub-grid. Of several, the last drawn. Walls are never picked.
/// </para>
/// <para>
/// Each pick plans only the few tiles something could stand on and still reach the pointer, so a hover can ask every frame.
/// </para>
/// </remarks>
internal sealed class MapEntityPicker(IMapViewQuery mapView, TileMapCamera camera, MapEntityMotion entityMotion, MapEntityLayout layout, IMapSight sight) : IMapEntityPicker
{
    /// <summary>Past a sprite's reach: a footprint's width, for what is drawn from its far corner, and a step, for what is mid-step.</summary>
    private static readonly TileOverscan FootprintOverscan = new(3, 3, 3, 3);

    private readonly TileRegion _region = new();
    private readonly MapDrawOrder _drawOrder = new();

    /// <summary>What the player can see: nothing else is ever picked.</summary>
    public IMapSight Sight { get; set; } = sight;

    public bool TryPick(Point pointerPosition, Vector2 viewPosition, int mapLayer, MapPickTarget target, out MapEntityPick pick)
    {
        var pointInView = new Vector2(pointerPosition.X - viewPosition.X, pointerPosition.Y - viewPosition.Y);
        var pointInTiles = camera.TilePositionAt(pointerPosition, viewPosition);
        camera.FillRegionAround(pointInView, TileOverscan.Reaching(camera.Projection.ReachBox).Plus(FootprintOverscan), _region);
        _drawOrder.PlanEntities(mapView, _region, camera.Projection, mapLayer, entityMotion, Sight);

        var items = _drawOrder.Items;
        for (var index = items.Length - 1; index >= 0; index--)
        {
            ref readonly var item = ref items[index];
            if (!item.IsEntity ||
                (target != MapPickTarget.Anything && item.EntityId == mapView.PlayerEntityId) ||
                !IsUnder(pointInView, pointInTiles, item, index))
            {
                continue;
            }

            pick = PickOf(item, pointInTiles, mapLayer);
            return target != MapPickTarget.DropReceiver ||
                (mapView.FindDropReceiverAt(pick.Tile, out var receiverEntityId) != DropReceiverKind.Ground && receiverEntityId == pick.EntityId);
        }

        pick = default;
        return false;
    }

    private bool IsUnder(Vector2 pointInView, Vector2 pointInTiles, in MapDrawItem item, int index)
    {
        if (!layout.TryGetLook(item.EntityId, out var look) || look.IsHidden)
        {
            return false;
        }

        var pointOnGround = pointInTiles - item.SlideOffset - new Vector2(item.MapX, item.MapY);
        if (item.Kind == MapDrawItemKind.Tiny)
        {
            var column = (int)MathF.Floor(pointOnGround.X * MapRenderer.TinyGridDimension);
            var row = (int)MathF.Floor(pointOnGround.Y * MapRenderer.TinyGridDimension);
            return column is >= 0 and < MapRenderer.TinyGridDimension && row is >= 0 and < MapRenderer.TinyGridDimension &&
                TinyDrawnBefore(index) == column + row * MapRenderer.TinyGridDimension;
        }

        if (!layout.IsDrawnAsSprite(look.Visual, out var sprite))
        {
            var firstPart = look.Visual.IsItem ? 1f - MapEntityLayout.GroundItemTiles : 0f;
            return pointOnGround.X >= firstPart * item.Size.X && pointOnGround.X < item.Size.X && pointOnGround.Y >= firstPart * item.Size.Y && pointOnGround.Y < item.Size.Y;
        }

        var footprint = layout.FootprintDrawnAt(new Point(item.MapX, item.MapY), item.Size, item.SlideOffset + look.OffsetTiles);
        return layout.PaintedAreaOf(look.Visual, sprite, footprint, item.Size).Contains((int)pointInView.X, (int)pointInView.Y);
    }

    /// <summary>How many of the tile's Tiny occupants are drawn before the one at index, which is its cell in the tile's sub-grid.</summary>
    private int TinyDrawnBefore(int index)
    {
        var item = _drawOrder.Items[index];
        var drawnBefore = 0;
        for (var before = index - 1; before >= 0; before--)
        {
            var other = _drawOrder.Items[before];
            if (other.Kind != MapDrawItemKind.Tiny || other.MapX != item.MapX || other.MapY != item.MapY)
            {
                break;
            }

            if (layout.TryGetLook(other.EntityId, out _))
            {
                drawnBefore++;
            }
        }

        return drawnBefore;
    }

    private static MapEntityPick PickOf(in MapDrawItem item, Vector2 pointInTiles, int mapLayer)
    {
        var tile = new Vector3Int(
            Math.Clamp((int)MathF.Floor(pointInTiles.X), item.MapX, item.MapX + item.Size.X - 1),
            Math.Clamp((int)MathF.Floor(pointInTiles.Y), item.MapY, item.MapY + item.Size.Y - 1),
            mapLayer);
        return new MapEntityPick(item.EntityId, tile, new Point(item.MapX, item.MapY), item.Size);
    }
}
