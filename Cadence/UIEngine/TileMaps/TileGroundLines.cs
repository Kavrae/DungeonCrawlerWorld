using Microsoft.Xna.Framework;
using UIEngine.Rendering;

namespace UIEngine.TileMaps;

/// <summary>Straight lines on a tile map's ground -- a line, a rectangle of tiles' outline, a grid -- as thin turned rectangles at the screen positions a TileScreenTransform gives, so they follow any view.</summary>
/// <remarks>Each line runs half its thickness past both ends, so lines meeting at an angle, and an outline's corners, close without a gap.</remarks>
public static class TileGroundLines
{
    /// <summary>A line from start to end on the screen, thickness pixels wide, centred on the line between them.</summary>
    public static void DrawSegment<TTarget>(TTarget target, Vector2 start, Vector2 end, float thickness, Color color)
        where TTarget : ISpriteDrawTarget
    {
        var span = end - start;
        var length = span.Length();
        if (length <= 0f)
        {
            return;
        }

        var direction = span / length;
        var extendedStart = start - direction * (thickness / 2f);
        target.FillRectangle(extendedStart, new Vector2(length + thickness, thickness), MathF.Atan2(direction.Y, direction.X), new Vector2(0f, 0.5f), color, SpriteDrawStyle.Plain);
    }

    /// <summary>Cuts the line from start to end down to its part within margin pixels of a view of viewSize, whose top-left corner is (0, 0); false when none of it is.</summary>
    public static bool TryCutToView(ref Vector2 start, ref Vector2 end, Vector2 viewSize, float margin)
    {
        var span = end - start;
        var firstFraction = 0f;
        var lastFraction = 1f;
        if (!NarrowToRange(start.X, span.X, -margin, viewSize.X + margin, ref firstFraction, ref lastFraction) ||
            !NarrowToRange(start.Y, span.Y, -margin, viewSize.Y + margin, ref firstFraction, ref lastFraction))
        {
            return false;
        }

        end = start + span * lastFraction;
        start += span * firstFraction;
        return true;
    }

    /// <summary>Narrows the fractions of a line between which its coordinate, starting at start and changing by span along it, is from minimum to maximum; false when it never is.</summary>
    private static bool NarrowToRange(float start, float span, float minimum, float maximum, ref float firstFraction, ref float lastFraction)
    {
        if (span == 0f)
        {
            return start >= minimum && start <= maximum;
        }

        var minimumFraction = (minimum - start) / span;
        var maximumFraction = (maximum - start) / span;
        firstFraction = MathF.Max(firstFraction, MathF.Min(minimumFraction, maximumFraction));
        lastFraction = MathF.Min(lastFraction, MathF.Max(minimumFraction, maximumFraction));
        return firstFraction <= lastFraction;
    }

    /// <summary>The four edges of the ground from start to end, two opposite corners in tile coordinates (a whole number is a tile's corner), drawn just inside it.</summary>
    public static void DrawOutline<TTarget>(TTarget target, TileScreenTransform transform, Vector2 start, Vector2 end, float thickness, Color color)
        where TTarget : ISpriteDrawTarget
    {
        Span<Vector2> corners =
        [
            transform.ToScreen(start),
            transform.ToScreen(new Vector2(end.X, start.Y)),
            transform.ToScreen(end),
            transform.ToScreen(new Vector2(start.X, end.Y)),
        ];
        MoveInward(corners, thickness / 2f);
        DrawOutline(target, corners, thickness, color);
    }

    /// <summary>A line between each corner and the next, and from the last back to the first.</summary>
    public static void DrawOutline<TTarget>(TTarget target, ReadOnlySpan<Vector2> corners, float thickness, Color color)
        where TTarget : ISpriteDrawTarget
    {
        for (var cornerIndex = 0; cornerIndex < corners.Length; cornerIndex++)
        {
            DrawSegment(target, corners[cornerIndex], corners[(cornerIndex + 1) % corners.Length], thickness, color);
        }
    }

    /// <summary>A glow just inside the edges of ground, strongest at them and gone depthPixels in.</summary>
    public static void DrawInwardFade<TTarget>(TTarget target, TileScreenTransform transform, TileGround ground, int depthPixels, Color color)
        where TTarget : ISpriteDrawTarget
    {
        var topLeft = ground.TopLeft;
        var bottomRight = ground.BottomRight;
        Span<Vector2> corners = stackalloc Vector2[4];
        for (var ring = 0; ring < depthPixels; ring++)
        {
            corners[0] = transform.ToScreen(topLeft);
            corners[1] = transform.ToScreen(new Vector2(bottomRight.X, topLeft.Y));
            corners[2] = transform.ToScreen(bottomRight);
            corners[3] = transform.ToScreen(new Vector2(topLeft.X, bottomRight.Y));
            MoveInward(corners, ring + 0.5f);
            DrawOutline(target, corners, 1f, color * (1f - ring / (float)depthPixels));
        }
    }

    /// <summary>The lines between the tiles from start up to end, their outer edges included, one pixel wide.</summary>
    public static void DrawGrid<TTarget>(TTarget target, TileScreenTransform transform, Point start, Point end, Color color)
        where TTarget : ISpriteDrawTarget
    {
        for (var x = start.X; x <= end.X; x++)
        {
            DrawSegment(target, transform.ToScreen(new Point(x, start.Y)), transform.ToScreen(new Point(x, end.Y)), 1f, color);
        }

        for (var y = start.Y; y <= end.Y; y++)
        {
            DrawSegment(target, transform.ToScreen(new Point(start.X, y)), transform.ToScreen(new Point(end.X, y)), 1f, color);
        }
    }

    /// <summary>Moves each corner by distance pixels toward the corners' centre, never past it.</summary>
    public static void MoveInward(Span<Vector2> corners, float distance)
    {
        var centre = Vector2.Zero;
        foreach (var corner in corners)
        {
            centre += corner / corners.Length;
        }

        for (var cornerIndex = 0; cornerIndex < corners.Length; cornerIndex++)
        {
            var towardCentre = centre - corners[cornerIndex];
            var distanceToCentre = towardCentre.Length();
            if (distanceToCentre > 0f)
            {
                corners[cornerIndex] += towardCentre / distanceToCentre * MathF.Min(distanceToCentre, distance);
            }
        }
    }
}
