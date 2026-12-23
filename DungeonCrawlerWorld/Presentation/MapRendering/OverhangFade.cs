using Engine.Math;
using Microsoft.Xna.Framework;
using Presentation.UI;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>Which live wall pieces fade so whoever is behind them stays visible: any overhang drawn over a watched entity's drawn sprite, or around the player.</summary>
/// <remarks>
/// <para>
/// Watched: the player always, and the inspected entity while inspection is Detail or Admin. Each is the entity's drawn
/// sprite (SpritePlacementMath), which for a 1x1 stretched sprite is exactly its tile and for a placed one covers a tall
/// head or a wide sprite reaching into the next column. The player's also reaches one tile past their footprint on every
/// side (PlayerRectangle), so a one-tile entrance through a tall wall shows its floor -- at most two rectangles, so no
/// spatial index.
/// </para>
/// <para>
/// Only overhangs fade: a cached piece covers only walls, where nobody stands, and a Phasing entity inside a wall already
/// draws over it. The fade is instant rather than eased in, since easing needs per-piece state for a cosmetic nicety.
/// Rectangles that only touch don't count.
/// </para>
/// </remarks>
public static class OverhangFade
{
    public const float FadedAlpha = 0.7f;

    /// <summary>Fills watchedEntityIds with the player and, in Detail or Admin inspection, the inspected entity (once, if they are the same).</summary>
    public static void CollectWatchedEntities(List<int> watchedEntityIds, int playerEntityId, InspectionMode inspectionMode, int inspectedEntityId)
    {
        watchedEntityIds.Clear();
        if (playerEntityId >= 0)
        {
            watchedEntityIds.Add(playerEntityId);
        }

        if (inspectionMode is InspectionMode.Detail or InspectionMode.Admin && inspectedEntityId >= 0 && inspectedEntityId != playerEntityId)
        {
            watchedEntityIds.Add(inspectedEntityId);
        }
    }

    /// <summary>Where a watched entity's picture is drawn: its sprite by its placement (SpritePlacementMath.UprightPlacement), or its footprint for a glyph.</summary>
    public static Rectangle WatchedRectangle(ITileProjection projection, TileFootprintScreen footprint, Vector2Byte footprintTiles, SpriteView? sprite)
    {
        var (topLeft, size) = sprite is { } spriteView
            ? SpritePlacementMath.DrawnRectangle(projection, footprint, footprintTiles, new Point(spriteView.SourceRectangle.Width, spriteView.SourceRectangle.Height), SpritePlacementMath.UprightPlacement(projection, new Point(spriteView.SourceRectangle.Width, spriteView.SourceRectangle.Height), spriteView.Placement))
            : (footprint.TopLeft, footprint.Size);

        return new Rectangle((int)topLeft.X, (int)topLeft.Y, (int)size.X, (int)size.Y);
    }

    /// <summary>The player's watched rectangle: their footprint grown by one tile on every side, grown further to hold their drawn sprite where it reaches past that.</summary>
    public static Rectangle PlayerRectangle(Rectangle drawnSprite, TileFootprintScreen footprint)
    {
        var surrounding = footprint.Bounds;
        surrounding.Inflate((int)footprint.TileScreenSize.X, (int)footprint.TileScreenSize.Y);

        return Rectangle.Union(surrounding, drawnSprite);
    }

    /// <summary>FadedAlpha when the overhang's drawn rectangle overlaps any watched rectangle, otherwise fully opaque.</summary>
    public static float AlphaFor(Rectangle overhang, IReadOnlyList<Rectangle> watched)
    {
        foreach (var rectangle in watched)
        {
            if (overhang.Intersects(rectangle))
            {
                return FadedAlpha;
            }
        }

        return 1f;
    }
}
