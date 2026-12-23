using Engine.Math;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.Rendering;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>What an entity is drawn as now.</summary>
/// <param name="IsHidden">It hangs on a wall drawn cut low, so it isn't drawn.</param>
/// <param name="OffsetTiles">How far from its own tiles it is drawn, hanging on a wall (WallMount.OffsetTiles).</param>
internal readonly record struct MapEntityLook(MapVisual Visual, bool IsHidden, Vector2 OffsetTiles);

/// <summary>What an entity on the map is drawn as and where on the screen: the one answer the renderer draws from and the pointer picks by (MapEntityPicker).</summary>
/// <param name="terrainCells">The walls around the view, for what hangs on one (WallMounts).</param>
/// <param name="cutWalls">The walls drawn cut low this frame, which show nothing hung on them.</param>
internal sealed class MapEntityLayout(IMapViewQuery mapView, TileMapCamera camera, MapEntityMotion entityMotion, SpriteSheetService spriteSheetService, MapTerrainCells terrainCells, HashSet<Point> cutWalls)
{
    /// <summary>What entityId is drawn as now; false when it has no look at all.</summary>
    public bool TryGetLook(int entityId, out MapEntityLook look)
    {
        look = default;
        var offsetTiles = Vector2.Zero;
        if (!mapView.TryGetVisual(entityId, out var entityVisual))
        {
            return false;
        }

        if (WallMounts.CanHang(entityVisual.SpriteId) && mapView.TryGetOccupant(entityId, out var occupant) &&
            WallMounts.TryGet(camera.Projection, terrainCells, entityVisual.SpriteId, occupant.Position.X, occupant.Position.Y, out var mount))
        {
            if (cutWalls.Contains(mount.Wall))
            {
                look = new MapEntityLook(default, IsHidden: true, Vector2.Zero);
                return true;
            }

            entityVisual = entityVisual with { SpriteId = mount.SpriteId };
            offsetTiles = mount.OffsetTiles;
        }

        look = new MapEntityLook(spriteSheetService.Sprites.Resolve(entityVisual), IsHidden: false, offsetTiles);
        return true;
    }

    /// <summary>The footprint of size tiles at position as drawn now, slideOffset tiles from there mid-step (MapEntityMotion).</summary>
    public TileFootprintScreen FootprintDrawnAt(Point position, Vector2Byte size, Vector2 slideOffset)
    {
        var footprint = camera.FootprintOnScreen(position, new Point(size.X, size.Y));
        return slideOffset == Vector2.Zero ? footprint : footprint.Translated(camera.TileOffsetOnScreen(slideOffset));
    }

    /// <summary>FootprintDrawnAt for entityId standing as occupant says, wherever it is mid-step.</summary>
    public TileFootprintScreen FootprintOf(int entityId, OccupantView occupant) =>
        FootprintDrawnAt(new Point(occupant.Position.X, occupant.Position.Y), occupant.Size, entityMotion.OffsetOf(entityId, occupant.Position));

    /// <summary>Whether visual is drawn as a sprite now, rather than as its glyph: it has one and its sheet can be read.</summary>
    public bool IsDrawnAsSprite(MapVisual visual, out SpriteView sprite)
    {
        sprite = visual.Sprite.GetValueOrDefault();
        return visual.Sprite is not null && spriteSheetService.GetTexture(sprite.Sheet) is not null;
    }

    /// <summary>Where sprite is drawn for a footprint of footprintTiles, by its placement: it may reach above and beside the footprint.</summary>
    public (Vector2 TopLeft, Vector2 Size) DrawnAreaOf(SpriteView sprite, TileFootprintScreen footprint, Vector2Byte footprintTiles)
    {
        var sourceSize = new Point(sprite.SourceRectangle.Width, sprite.SourceRectangle.Height);
        return SpritePlacementMath.DrawnRectangle(camera.Projection, footprint, footprintTiles, sourceSize, SpritePlacementMath.UprightPlacement(camera.Projection, sourceSize, sprite.Placement));
    }

    /// <summary>The part of DrawnAreaOf the sprite's opaque pixels cover (SpriteSheetService.PaintedArea).</summary>
    public Rectangle PaintedAreaOf(SpriteView sprite, TileFootprintScreen footprint, Vector2Byte footprintTiles)
    {
        var (topLeft, size) = DrawnAreaOf(sprite, footprint, footprintTiles);
        return spriteSheetService.PaintedArea(sprite, topLeft, size);
    }

    /// <summary>How far above the drawn sprite the health bar and the charging badge sit, in pixels.</summary>
    public const float CueGapPixels = 3f;

    /// <summary>Where the health bar and the charging badge anchor: CueGapPixels above the top of the drawn sprite, so a tall sprite's head doesn't cover them, but never lower than that above the footprint's top.</summary>
    public static float CueTop(float drawnTop, float footprintTop) => System.Math.Min(drawnTop, footprintTop) - CueGapPixels;
}
