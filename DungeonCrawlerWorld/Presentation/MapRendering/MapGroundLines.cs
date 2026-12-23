using Engine.Math;
using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>Draws the ground marks made of straight lines -- a line between two points on the ground, a footprint's outline -- in screen positions the camera's projection gives, so they follow any view (TileGroundLines).</summary>
public static class MapGroundLines
{
    /// <summary>The fraction of a tile's smaller side a line is thick.</summary>
    private const float ThicknessToTile = 0.08f;

    private const float MinimumThicknessPixels = 2f;

    /// <summary>How thick a line is at tileScreenSize pixels a tile.</summary>
    public static float ThicknessFor(Point tileScreenSize) =>
        MathF.Max(MinimumThicknessPixels, MathF.Round(MathF.Min(tileScreenSize.X, tileScreenSize.Y) * ThicknessToTile));

    /// <summary>A line from start to end on the screen, thickness pixels wide, centred on the line between them.</summary>
    public static void DrawSegment<TTarget>(TTarget target, Vector2 start, Vector2 end, float thickness, Color color)
        where TTarget : ISpriteDrawTarget =>
        TileGroundLines.DrawSegment(target, start, end, thickness, color);

    /// <summary>The four ground edges of the footprint of size tiles at position, as camera lays them out, drawn just inside the footprint so the outlines of two touching footprints never overlap.</summary>
    public static void DrawOutline<TTarget>(TTarget target, TileMapCamera camera, Point position, Vector2Byte size, float thickness, Color color)
        where TTarget : ISpriteDrawTarget
    {
        Span<Vector2> corners = stackalloc Vector2[4];
        FillOutlineCorners(camera, position, size, thickness, corners);
        TileGroundLines.DrawOutline(target, corners, thickness, color);
    }

    /// <summary>Fills corners (four long) with the outline's corners on the screen, clockwise from the footprint's top-left corner, each moved toward the footprint's centre by half a line's thickness.</summary>
    private static void FillOutlineCorners(TileMapCamera camera, Point position, Vector2Byte size, float thickness, Span<Vector2> corners)
    {
        corners[0] = camera.TileToScreen(new Vector2(position.X, position.Y));
        corners[1] = camera.TileToScreen(new Vector2(position.X + size.X, position.Y));
        corners[2] = camera.TileToScreen(new Vector2(position.X + size.X, position.Y + size.Y));
        corners[3] = camera.TileToScreen(new Vector2(position.X, position.Y + size.Y));
        TileGroundLines.MoveInward(corners, thickness / 2f);
    }
}
