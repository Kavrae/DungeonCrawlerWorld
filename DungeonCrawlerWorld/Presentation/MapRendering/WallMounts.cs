using Game.Content;
using Microsoft.Xna.Framework;
using Presentation.Rendering;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>Where a fixture hangs.</summary>
/// <param name="Wall">The wall tile it hangs on: cut low, it shows nothing hung on it.</param>
/// <param name="SpriteId">What it is drawn as there.</param>
/// <param name="OffsetTiles">How far from its own tile it is drawn, in tiles.</param>
public readonly record struct WallMount(Point Wall, Guid SpriteId, Vector2 OffsetTiles);

/// <summary>Which wall a wall torch hangs on, and how it is drawn there: a display rule over the walls beside its tile, never stored.</summary>
/// <remarks>
/// Where walls are slabs, the two drawn tall behind its tile are the ones north and west of it, the north one first; its picture
/// is painted for a wall running along y and mirrored for one along x. Where walls are faces, only the one north of it turns its
/// face to the viewer, and the torch is drawn a tile up, on that face. With no such wall it stands on its tile as it is.
/// </remarks>
public static class WallMounts
{
    public static bool CanHang(Guid? spriteId) => spriteId == BuiltInSpriteIds.WallTorch;

    /// <summary>Where the fixture drawn as spriteId at (x, y) hangs; false for anything that hangs on no wall.</summary>
    public static bool TryGet(ITileProjection projection, MapTerrainCells cells, Guid? spriteId, int x, int y, out WallMount mount)
    {
        mount = default;
        if (!CanHang(spriteId))
        {
            return false;
        }

        if (projection.WallStyle == TileWallStyle.FacesAndTops)
        {
            if (!cells.HasStructure(x, y - 1) || !cells.TryGetFace(x, y - 1, out var face) || face.Sprite is null)
            {
                return false;
            }

            mount = new WallMount(new Point(x, y - 1), BuiltInSpriteIds.WallTorch, new Vector2(0f, -1f));
            return true;
        }

        if (cells.TryGetEdges(x, y - 1, out _, out _, out _))
        {
            mount = new WallMount(new Point(x, y - 1), PresentationSpriteIds.WallTorchMirrored, Vector2.Zero);
            return true;
        }

        if (cells.TryGetEdges(x - 1, y, out _, out _, out _))
        {
            mount = new WallMount(new Point(x - 1, y), BuiltInSpriteIds.WallTorch, Vector2.Zero);
            return true;
        }

        return false;
    }
}
